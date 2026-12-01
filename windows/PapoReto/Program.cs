using System.Diagnostics;
using System.Media;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PapoReto.Core;
using PapoReto.Sherpa;

namespace PapoReto;

static class Program
{
    [STAThread]
    static void Main()
    {
        // A second instance would overwrite the log and load another model.
        using var instance = new Mutex(true, @"Local\PapoReto", out var first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        // The model load resumes here, on the UI thread, once Application.Run pumps messages.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Log.Start();
        Application.Run(new TrayContext());
    }
}

/// <summary>Tray only: no window and no taskbar button.</summary>
sealed class TrayContext : ApplicationContext
{
    readonly NotifyIcon tray = new() { Text = "Papo Reto", Visible = true };
    // NotifyIcon.Dispose leaves its menu alive.
    readonly ContextMenuStrip menu = new();
    // The download's progress, or the Retry after a failure; hidden otherwise.
    readonly ToolStripMenuItem modelStatus = new();
    string downloadStatus = "";
    // Disabled until the first dictation, so it never opens empty.
    readonly ToolStripMenuItem recentMenu = new("Recent") { Enabled = false };
    readonly DictationHistory history = new();
    readonly ForegroundWindow foreground = new();
    readonly ToolStripMenuItem microphoneMenu = new("Microphone");
    readonly AudioRecorder recorder = new();
    readonly WindowsClipboard clipboard = new();
    readonly WindowsKeyboard keyboard = new();
    readonly HotkeyMonitor? hotkey;
    // One shot per recording, on the UI thread; restarted at each start, so a stale one never cuts the next recording.
    readonly System.Windows.Forms.Timer recordingLimit = new() { Interval = (int)AppState.RecordingLimit.TotalMilliseconds };
    // Confirms push-to-talk for the start sound; the Core ignores it outside a push-to-talk recording.
    readonly System.Windows.Forms.Timer holdThreshold = new() { Interval = (int)AppState.HoldThreshold.TotalMilliseconds };
    // Windows' own speech recognition cues (W10); null when the file is missing or unreadable, which stays silent.
    readonly SoundPlayer? startSound = LoadSound("Speech On.wav");
    readonly SoundPlayer? stopSound = LoadSound("Speech Off.wav");
    AppState state = new();
    // Resident (ADR-003).
    Transcriber? transcriber;
    // Stopped audio waiting for the model or the transcription.
    Task<float[]>? pendingAudio;
    // Endpoint ID; null follows the Windows default. Kept while the device is gone (ADR-015).
    string? savedMicrophone = Microphones.Load();
    // The profile .ico files next to the exe, each loaded once at the tray's size; null when absent or unreadable.
    readonly Dictionary<string, Icon?> profiles = [];
    // Read at launch and when a preference changes, not at each render.
    bool lightTaskbar = ReadLightTaskbar();

    public TrayContext()
    {
        modelStatus.Click += (_, _) => Apply(new AppEvent.RetryRequested());
        menu.Items.Add(modelStatus);
        menu.Items.Add(recentMenu);
        // A child until the first opening, or the submenu shows no arrow.
        microphoneMenu.DropDownItems.Add("System Default");
        // Listed on each opening, so a device plugged in later shows up without polling.
        microphoneMenu.DropDownOpening += (_, _) => ListMicrophones();
        menu.Items.Add(microphoneMenu);
        menu.Items.Add("Quit", null, (_, _) => ExitThread());
        tray.ContextMenuStrip = menu;
        // The taskbar's light or dark theme picks the profile's ink.
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        // Waking usually passes through the lock screen: a second chance if the disk was still too slow on resume.
        SystemEvents.SessionSwitch += OnSessionSwitch;
        Render();
        recorder.Failed += () =>
        {
            holdThreshold.Stop();
            recordingLimit.Stop();
            Apply(new AppEvent.RecordingFailed());
        };
        holdThreshold.Tick += (_, _) =>
        {
            holdThreshold.Stop();
            // A tap released just before the tick may still wait in the UI queue: it must not sound.
            if ((GetAsyncKeyState(VK_RMENU) & 0x8000) != 0) Apply(new AppEvent.HotkeyHeldPastThreshold());
        };
        recordingLimit.Tick += (_, _) =>
        {
            recordingLimit.Stop();
            Log.Write("audio", "Recording limit reached");
            Apply(new AppEvent.RecordingLimitReached());
        };
        try
        {
            hotkey = new HotkeyMonitor(
                sinceRelease => Apply(new AppEvent.HotkeyPressed(sinceRelease)),
                held => Apply(new AppEvent.HotkeyReleased(held)),
                isEscape => Apply(new AppEvent.KeyPressed(isEscape)));
        }
        catch (Exception e)
        {
            Log.Write("hotkey", $"Keyboard hook failed: {e.Message}");
        }
        AudioRecorder.WarmUp();
        CursorContext.Load();
        _ = PrepareModel(hashing: false);
    }

    /// <summary>Checks every file (by size; by SHA-256 on Retry), downloads the ones that fail, then loads.</summary>
    async Task PrepareModel(bool hashing)
    {
        var dir = Transcriber.DefaultModelDir;
        var clock = Stopwatch.StartNew();
        // The whole body: fire-and-forget would drop an exception and leave the menu with no Retry.
        try
        {
            var invalid = await Task.Run(() =>
            {
                ModelStore.DeleteLeftovers(dir);
                return hashing ? ModelStore.InvalidFiles(dir) : ModelStore.MissingFiles(dir);
            });
            Log.Write("model", $"Checked {(hashing ? "by SHA-256" : "by size")} in {clock.ElapsedMilliseconds} ms, {invalid.Count} files to download");
            if (invalid.Count > 0)
            {
                // Else a Retry would show the last failure's percent until the first report.
                downloadStatus = ParakeetModel.DownloadStatus(0, invalid.Sum(f => f.Bytes));
                Apply(new AppEvent.DownloadStarted());
                // Created here, on the UI thread, so each report is posted back to it in order.
                var progress = new Progress<string>(status =>
                {
                    downloadStatus = status;
                    Render();
                });
                clock.Restart();
                // Off the UI thread: the hash of each 1 MB runs where the read resumes.
                await Task.Run(() => ModelStore.Download(invalid, dir, progress));
                Log.Write("model", $"Downloaded in {clock.Elapsed.TotalSeconds:F1} s");
            }
        }
        catch (Exception e)
        {
            // The folder carries the Windows user name, and this log is what gets shared.
            Log.Write("model", $"Model check or download failed after {clock.Elapsed.TotalSeconds:F1} s: {e.GetType().Name}: {e.Message.Replace(dir, "<model dir>")}");
            Apply(new AppEvent.ModelFailed());
            return;
        }
        await LoadModel();
    }

    async Task LoadModel()
    {
        // A corrupt file of the right size can abort in native code: this line without a "Loaded" one says so.
        Log.Write("model", "Loading");
        var clock = Stopwatch.StartNew();
        try
        {
            transcriber = await Task.Run(() => new Transcriber());
        }
        catch (Exception e)
        {
            Log.Write("model", $"Load failed after {clock.Elapsed.TotalSeconds:F2} s: {e.Message}");
            Apply(new AppEvent.ModelFailed());
            return;
        }
        Log.Write("model", $"Loaded in {clock.Elapsed.TotalSeconds:F2} s, {transcriber.Threads} threads");
        Apply(new AppEvent.ModelLoaded());
    }

    void Apply(AppEvent e)
    {
        (state, var effects) = state.Handling(e);
        Render();
        foreach (var effect in effects) Run(effect);
    }

    void Run(AppEffect effect)
    {
        switch (effect)
        {
            case AppEffect.StartRecording:
                try
                {
                    var clock = Stopwatch.StartNew();
                    // Before the microphone, whose start can take a while; Start alone keeps a running timer's interval.
                    holdThreshold.Stop();
                    holdThreshold.Start();
                    var source = StartRecorder();
                    recordingLimit.Stop();
                    recordingLimit.Start();
                    Log.Write("audio", $"Recording from {source} started in {clock.ElapsedMilliseconds} ms");
                }
                catch (Exception e)
                {
                    holdThreshold.Stop();
                    Log.Write("audio", $"Recording failed to start: {e.Message}");
                    Apply(new AppEvent.RecordingFailed());
                }
                break;
            case AppEffect.StopRecording:
                holdThreshold.Stop();
                recordingLimit.Stop();
                pendingAudio = recorder.Stop();
                break;
            case AppEffect.DiscardRecording:
                holdThreshold.Stop();
                recordingLimit.Stop();
                Log.Write("audio", "Recording discarded");
                recorder.Stop();
                pendingAudio = null;
                break;
            case AppEffect.Transcribe:
                _ = Transcribe(pendingAudio!);
                break;
            case AppEffect.ReloadModel:
                // Destroyed first: both at once would peak at twice the RAM (ADR-016).
                transcriber!.Dispose();
                transcriber = null;
                _ = LoadModel();
                break;
            case AppEffect.PrepareModel:
                _ = PrepareModel(hashing: true);
                break;
            case AppEffect.PlayStartSound:
                Play(startSound, "Start");
                break;
            case AppEffect.PlayStopSound:
                Play(stopSound, "Stop");
                break;
        }
    }

    static SoundPlayer? LoadSound(string file)
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", file);
            // Read into memory once: from a path, each Play would reopen the file on the UI thread.
            var player = new SoundPlayer(new MemoryStream(File.ReadAllBytes(path)));
            player.Load();
            return player;
        }
        catch (Exception e)
        {
            Log.Write("audio", $"{file} unavailable, dictating without it: {e.Message}");
            return null;
        }
    }

    static void Play(SoundPlayer? sound, string name)
    {
        if (sound is null) return;
        // Asynchronous; a new one cuts the last, so two quick dictations each get theirs.
        // A failure must not skip the effects after it (the transcription, the microphone).
        try
        {
            sound.Stop();
            sound.Play();
            Log.Write("audio", $"{name} sound");
        }
        catch (Exception e)
        {
            Log.Write("audio", $"{name} sound failed: {e.Message}");
        }
    }

    /// <summary>Returns what the log names: the chosen device's hash or the system default.</summary>
    string StartRecorder()
    {
        // Without a saved choice there is nothing to look up.
        if (savedMicrophone is not null && CurrentMicrophone(Microphones.Active()) is { } chosen)
        {
            var hash = Microphones.Hash(chosen.Name);
            try
            {
                recorder.Start(chosen.Id);
                return hash;
            }
            catch (Exception e)
            {
                // Gone between the listing and the start.
                Log.Write("audio", $"Could not record from {hash} ({e.Message}), trying the system default");
            }
        }
        recorder.Start(null);
        return "the system default";
    }

    /// <summary>The saved microphone while it is active; null records from the Windows default.</summary>
    InputDevice? CurrentMicrophone(List<InputDevice> active)
    {
        var id = Microphone.InUse(savedMicrophone, active.Select(d => d.Id).ToList());
        return active.Find(d => d.Id == id);
    }

    void ListMicrophones()
    {
        var active = Microphones.Active();
        var inUse = CurrentMicrophone(active)?.Id;
        var old = microphoneMenu.DropDownItems.Cast<ToolStripItem>().ToList();
        microphoneMenu.DropDownItems.Clear();
        old.ForEach(item => item.Dispose());
        microphoneMenu.DropDownItems.Add(MicrophoneChoice("System Default", null, inUse));
        foreach (var device in active) microphoneMenu.DropDownItems.Add(MicrophoneChoice(device.Name, device.Id, inUse));
    }

    ToolStripMenuItem MicrophoneChoice(string title, string? id, string? inUse) =>
        new(title, null, (_, _) => Microphones.Save(savedMicrophone = id)) { Checked = id == inUse };

    /// <summary>Copied next to the exe by `make win-app` (ADR-020); absent under `dotnet run`, which then transcribes everything.</summary>
    static readonly string DetectorModel = Path.Combine(AppContext.BaseDirectory, "silero_vad.onnx");

    /// <summary>Created per dictation and disposed on return: no RAM at rest (ADR-020). A detector that fails says speech.</summary>
    static bool ContainsSpeech(float[] samples)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var detector = new SpeechDetector(DetectorModel);
            var found = detector.ContainsSpeech(samples);
            if (found) Log.Write("dictation", $"Speech found in {clock.ElapsedMilliseconds} ms");
            return found;
        }
        catch (Exception e)
        {
            Log.Write("dictation", $"Speech detector failed, transcribing anyway: {e.Message}");
            return true;
        }
    }

    // The Core serializes transcriptions: one at a time on the resident recognizer.
    async Task Transcribe(Task<float[]> audio)
    {
        try
        {
            // From the stop, so the device's last buffer counts in what the user waits.
            var clock = Stopwatch.StartNew();
            var samples = await audio;
            var seconds = (double)samples.Length / AudioRecorder.SampleRate;
            var check = Stopwatch.StartNew();
            var verdict = await Task.Run(() => AppState.AudioVerdictOf(samples.Length, AudioRecorder.SampleRate,
                File.Exists(DetectorModel) ? () => ContainsSpeech(samples) : null));
            if (verdict != AudioVerdict.Transcribe)
                // Nothing pasted; Transcribed still runs below, back to idle.
                Log.Write("dictation", $"Skipped {seconds:F2} s of audio: {verdict}, checked in {check.ElapsedMilliseconds} ms");
            else
            {
                var text = await Task.Run(() => transcriber!.Transcribe(samples, AudioRecorder.SampleRate));
                Log.Write("dictation", $"{seconds:F2} s of audio transcribed in {clock.Elapsed.TotalSeconds:F2} s, private {PrivateMB():F0} MB");
                // Back on the UI thread, which owns the clipboard's window.
                if (FinalText.Of(text) is { } final)
                {
                    _ = RestoreLater(Paster.Paste(FinalText.ToPaste(final, CursorContext.Read()), clipboard, keyboard), clipboard);
                    // After the paste: rebuilding the menu adds no latency, and a menu failure cannot skip it.
                    Remember(final);
                }
            }
        }
        catch (Exception e)
        {
            // The message of a sherpa, clipboard or SendInput error, never the text.
            Log.Write("dictation", $"Failed: {e.Message}");
        }
        pendingAudio = null;
        var memory = PrivateMB();
        if (memory >= AppState.ReloadAtPrivateMB) Log.Write("model", $"Reloading the model at {memory:F0} MB private");
        Apply(new AppEvent.Transcribed(memory));
    }

    void Remember(string text)
    {
        history.Add(text);
        var old = recentMenu.DropDownItems.Cast<ToolStripItem>().ToList();
        recentMenu.DropDownItems.Clear();
        old.ForEach(item => item.Dispose());
        // "&&": a lone "&" would underline the next letter as a mnemonic.
        foreach (var entry in history.Entries)
            recentMenu.DropDownItems.Add(DictationHistory.Title(entry).Replace("&", "&&"), null, (_, _) => PasteAgain(entry));
        recentMenu.Enabled = true;
    }

    /// <summary>Pastes into the app the menu was opened over and leaves the text on the clipboard as it pasted: with no
    /// app to go back to, the plain text is still there for Ctrl+V. Inside the click, while this app is still allowed to
    /// give the focus away.</summary>
    void PasteAgain(string text)
    {
        try
        {
            if (foreground.Restore())
            {
                clipboard.Write(FinalText.ToPaste(text, CursorContext.Read()));
                keyboard.PressCtrlV();
            }
            else clipboard.Write(text);
        }
        catch (Exception e)
        {
            Log.Write("paste", $"Recent paste failed: {e.Message}");
        }
    }

    // Private bytes, as the bench reports: the working set is trimmed by Windows under pressure.
    static double PrivateMB()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 / 1e6;
    }

    static async Task RestoreLater<T>(PendingRestore<T> pending, IClipboard<T> clipboard)
    {
        // Time for the focused app to read the text before the user's clipboard comes back.
        await Task.Delay(250);
        try
        {
            pending.RestoreOn(clipboard);
        }
        catch (Exception e)
        {
            Log.Write("paste", $"Restore failed: {e.Message}");
        }
    }

    void Render()
    {
        tray.Icon = IconFor(state.Icon);
        var unavailable = state.Model == AppState.ModelState.Unavailable;
        modelStatus.Visible = unavailable || state.Model == AppState.ModelState.Downloading;
        modelStatus.Enabled = unavailable;
        modelStatus.Text = unavailable ? "Model unavailable. Retry" : downloadStatus;
    }

    void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        lightTaskbar = ReadLightTaskbar();
        Render();
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) hotkey?.Reinstall("resume");
    }

    void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionUnlock) hotkey?.Reinstall("unlock");
    }

    Icon IconFor(TrayIcon icon)
    {
        var file = TrayIcons.FileFor(icon, lightTaskbar);
        return (file is null ? null : Profile(file)) ?? SystemIconFor(icon);
    }

    Icon? Profile(string file)
    {
        if (profiles.TryGetValue(file, out var cached)) return cached;
        Icon? loaded = null;
        try
        {
            loaded = new Icon(Path.Combine(AppContext.BaseDirectory, file), SystemInformation.SmallIconSize);
            Log.Write("icon", $"{file} at {loaded.Width} px");
        }
        catch (Exception e)
        {
            Log.Write("icon", $"{file} unavailable, using the system icon: {e.Message}");
        }
        return profiles[file] = loaded;
    }

    const int VK_RMENU = 0xA5;

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    static bool ReadLightTaskbar() => TrayIcons.LightTaskbar(
        SystemInformation.HighContrast,
        SystemColors.Window.GetBrightness() > 0.5f,
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", null) as int?);

    // The rare states always, and any state whose profile file is missing.
    static Icon SystemIconFor(TrayIcon icon) => icon switch
    {
        TrayIcon.Loading => SystemIcons.Application,
        TrayIcon.Downloading => SystemIcons.Shield,
        TrayIcon.Ready => SystemIcons.Information,
        TrayIcon.Unavailable => SystemIcons.Warning,
        TrayIcon.Listening => SystemIcons.Error,
        TrayIcon.Thinking => SystemIcons.Question,
        _ => throw new ArgumentOutOfRangeException(nameof(icon)),
    };

    protected override void ExitThreadCore()
    {
        // Hidden first, or the icon lingers in the tray until the mouse passes over it.
        hotkey?.Dispose();
        foreground.Dispose();
        // A static event: it would keep this context alive.
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        recordingLimit.Dispose();
        holdThreshold.Dispose();
        startSound?.Dispose();
        stopSound?.Dispose();
        clipboard.Dispose();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        foreach (var icon in profiles.Values) icon?.Dispose();
        base.ExitThreadCore();
    }
}
