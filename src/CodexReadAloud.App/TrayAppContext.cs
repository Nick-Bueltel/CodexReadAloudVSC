namespace CodexReadAloud.App;

internal sealed class TrayAppContext : ApplicationContext
{
    private const int PendingLimitPerProject = 5;

    private readonly SettingsStore _settingsStore = new();
    private readonly AppSettings _settings;
    private readonly SpeechService _speech = new();
    private readonly CodexSessionWatcher _watcher = new();
    private readonly HotKeyWindow _hotKey = new();
    private readonly Dictionary<string, ProjectState> _projects = new(StringComparer.OrdinalIgnoreCase);
    private readonly NotifyIcon _notifyIcon;
    private ToolStripMenuItem? _commentaryMenuItem;
    private ToolStripMenuItem? _skipCodeBlocksMenuItem;
    private StatusForm? _statusForm;
    private OptionsForm? _optionsForm;
    private CodexSpeechMessage? _lastMessage;

    public TrayAppContext()
    {
        _settings = _settingsStore.Load();
        _settings.HotKeys ??= new HotKeySettings();
        _settings.Projects ??= new Dictionary<string, ProjectSettings>(StringComparer.OrdinalIgnoreCase);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Codex Read Aloud",
            Visible = true,
            ContextMenuStrip = BuildMenu()
        };
        _notifyIcon.DoubleClick += (_, _) => ShowStatus();

        _speech.Error += (_, message) => ShowBalloon("Speech error", message, ToolTipIcon.Error);
        _speech.Speaking += (_, message) => _notifyIcon.Text = TrimToolTip($"Reading {message.ProjectName}");
        _speech.QueueChanged += (_, _) => _statusForm?.RefreshProjects();

        _watcher.ProjectDiscovered += (_, root) => EnsureProject(root);
        _watcher.MessageReceived += (_, message) => HandleMessage(message);
        _watcher.Error += (_, message) => ShowBalloon("Watcher error", message, ToolTipIcon.Error);

        _hotKey.ToggleProjectPressed += (_, _) => ToggleActiveProject();
        _hotKey.ReplayLastPressed += (_, _) => ReplayLastMessage();
        _hotKey.ToggleProgressPressed += (_, _) => ToggleProgressUpdates();
        _hotKey.StopSpeechPressed += (_, _) => StopSpeech();
        _hotKey.ReadSelectedTextPressed += (_, _) => ReadSelectedText();
        RegisterHotKeys();

        foreach (var pair in _settings.Projects)
        {
            var project = EnsureProject(pair.Key);
            project.Enabled = pair.Value.Enabled;
            project.VoiceName = pair.Value.VoiceName;
        }

        _watcher.Start(_settings.IncludeCommentary);
        ShowBalloon("Codex Read Aloud", $"Running. {HotKeySummary}", ToolTipIcon.Info);
    }

    public IReadOnlyCollection<ProjectState> Projects => _projects.Values.OrderBy(project => project.Name).ToArray();
    public IReadOnlyList<string> Voices => _speech.GetVoices();
    public bool IncludeCommentary => _settings.IncludeCommentary;
    public bool SkipCodeBlocks => _settings.SkipCodeBlocks;
    public int SpeechQueueCount => _speech.QueuedCount;
    public bool IsSpeaking => _speech.IsSpeaking;
    public HotKeySettings HotKeys => _settings.HotKeys.Clone();
    public string HotKeySummary =>
        $"{_settings.HotKeys.ToggleProject} toggle project, {_settings.HotKeys.ReplayLast} replay last, {_settings.HotKeys.ToggleProgress} progress, {_settings.HotKeys.StopSpeech} stop, {_settings.HotKeys.ReadSelectedText} read selection";

    public void UpdateProject(ProjectState project, bool enabled, string? voiceName)
    {
        project.Enabled = enabled;
        project.VoiceName = string.IsNullOrWhiteSpace(voiceName) ? null : voiceName;
        SaveProject(project);
        _statusForm?.RefreshProjects();
    }

    public void SetIncludeCommentary(bool include)
    {
        _settings.IncludeCommentary = include;
        _watcher.SetIncludeCommentary(include);
        _settingsStore.Save(_settings);
        if (_commentaryMenuItem is not null)
        {
            _commentaryMenuItem.Checked = include;
        }
        _statusForm?.RefreshProjects();
    }

    public void SetSkipCodeBlocks(bool skip)
    {
        _settings.SkipCodeBlocks = skip;
        _settingsStore.Save(_settings);
        if (_skipCodeBlocksMenuItem is not null)
        {
            _skipCodeBlocksMenuItem.Checked = skip;
        }
        _statusForm?.RefreshProjects();
    }

    public void UpdateHotKeys(HotKeySettings hotKeys)
    {
        _settings.HotKeys = hotKeys;
        _settingsStore.Save(_settings);
        RegisterHotKeys();
        RebuildMenu();
        _statusForm?.RefreshProjects();
        ShowBalloon("Codex Read Aloud", "Hotkeys updated.", ToolTipIcon.Info);
    }

    public void TestSpeech(ProjectState? project = null)
    {
        if (project is null)
        {
            _speech.SpeakSystemMessage("Codex read aloud is working.");
            return;
        }

        _speech.Enqueue(new CodexSpeechMessage(
            $"test:{Guid.NewGuid()}",
            project.Root,
            project.Name,
            project.VoiceName,
            "This is the configured voice for this project.",
            "test",
            DateTime.UtcNow));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _settingsStore.Save(_settings);
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _watcher.Dispose();
            _speech.Dispose();
            _hotKey.Dispose();
        }

        base.Dispose(disposing);
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add($"Toggle active project ({_settings.HotKeys.ToggleProject})", null, (_, _) => ToggleActiveProject());
        menu.Items.Add($"Replay last message ({_settings.HotKeys.ReplayLast})", null, (_, _) => ReplayLastMessage());
        menu.Items.Add($"Toggle progress updates ({_settings.HotKeys.ToggleProgress})", null, (_, _) => ToggleProgressUpdates());
        menu.Items.Add($"Stop speech ({_settings.HotKeys.StopSpeech})", null, (_, _) => StopSpeech());
        menu.Items.Add($"Read selected text ({_settings.HotKeys.ReadSelectedText})", null, (_, _) => ReadSelectedText());
        menu.Items.Add("Status...", null, (_, _) => ShowStatus());
        menu.Items.Add("Options...", null, (_, _) => ShowOptions());
        menu.Items.Add("Test speech", null, (_, _) => TestSpeech());
        menu.Items.Add(new ToolStripSeparator());
        _commentaryMenuItem = new ToolStripMenuItem("Read progress updates")
        {
            Checked = _settings.IncludeCommentary,
            CheckOnClick = true
        };
        _commentaryMenuItem.CheckedChanged += (_, _) =>
        {
            if (_commentaryMenuItem.Checked != _settings.IncludeCommentary)
            {
                SetIncludeCommentary(_commentaryMenuItem.Checked);
            }
        };
        menu.Items.Add(_commentaryMenuItem);
        _skipCodeBlocksMenuItem = new ToolStripMenuItem("Skip code blocks")
        {
            Checked = _settings.SkipCodeBlocks,
            CheckOnClick = true
        };
        _skipCodeBlocksMenuItem.CheckedChanged += (_, _) =>
        {
            if (_skipCodeBlocksMenuItem.Checked != _settings.SkipCodeBlocks)
            {
                SetSkipCodeBlocks(_skipCodeBlocksMenuItem.Checked);
            }
        };
        menu.Items.Add(_skipCodeBlocksMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        return menu;
    }

    private void RegisterHotKeys()
    {
        var failedHotKeys = _hotKey.Register(_settings.HotKeys);
        if (failedHotKeys.Count > 0)
        {
            ShowBalloon("Hotkey unavailable", $"Could not register {string.Join(", ", failedHotKeys)}.", ToolTipIcon.Warning);
        }
    }

    private void RebuildMenu()
    {
        var oldMenu = _notifyIcon.ContextMenuStrip;
        _notifyIcon.ContextMenuStrip = BuildMenu();
        oldMenu?.Dispose();
    }

    private void ShowStatus()
    {
        try
        {
            _statusForm ??= new StatusForm(this);
            _statusForm.RefreshProjects();
            _statusForm.Show();
            _statusForm.WindowState = FormWindowState.Normal;
            _statusForm.Activate();
            _statusForm.BringToFront();
        }
        catch (Exception ex)
        {
            ShowBalloon("Status error", ex.Message, ToolTipIcon.Error);
        }
    }

    private void ShowOptions()
    {
        try
        {
            _optionsForm ??= new OptionsForm(this);
            _optionsForm.LoadSettings(HotKeys);
            _optionsForm.Show();
            _optionsForm.WindowState = FormWindowState.Normal;
            _optionsForm.Activate();
            _optionsForm.BringToFront();
        }
        catch (Exception ex)
        {
            ShowBalloon("Options error", ex.Message, ToolTipIcon.Error);
        }
    }

    private ProjectState EnsureProject(string root)
    {
        root = NormalizeRoot(root);
        if (_projects.TryGetValue(root, out var existing))
        {
            return existing;
        }

        var project = new ProjectState(root);
        if (_settings.Projects.TryGetValue(root, out var saved))
        {
            project.Enabled = saved.Enabled;
            project.VoiceName = saved.VoiceName;
        }
        else
        {
            project.VoiceName = PickVoiceForProject(project.Root);
            SaveProject(project);
        }

        _projects[root] = project;
        _statusForm?.RefreshProjects();
        return project;
    }

    private void HandleMessage(CodexSessionMessage message)
    {
        var project = EnsureProject(message.ProjectRoot);
        project.LastSeenUtc = message.TimestampUtc;

        var text = PrepareTextForSpeech(message.Text);
        if (string.IsNullOrWhiteSpace(text))
        {
            text = "Message contained only a code block.";
        }

        var speechMessage = new CodexSpeechMessage(
            message.Id,
            project.Root,
            project.Name,
            project.VoiceName,
            text,
            message.Phase,
            message.TimestampUtc);

        project.LastMessage = speechMessage;
        _lastMessage = speechMessage;

        if (project.Enabled)
        {
            _speech.Enqueue(speechMessage);
        }
        else
        {
            project.Pending.Enqueue(speechMessage);
            while (project.Pending.Count > PendingLimitPerProject)
            {
                project.Pending.Dequeue();
            }
        }

        _statusForm?.RefreshProjects();
    }

    public void ToggleActiveProject()
    {
        var project = FindProjectForActiveWindow() ?? _projects.Values.OrderByDescending(item => item.LastSeenUtc).FirstOrDefault();
        if (project is null)
        {
            ShowBalloon("No Codex project found", "Open a Codex project first, then press Ctrl+Alt+F12.", ToolTipIcon.Warning);
            return;
        }

        project.Enabled = !project.Enabled;
        SaveProject(project);
        _statusForm?.RefreshProjects();

        if (project.Enabled)
        {
            ShowBalloon("Codex Read Aloud", $"Enabled {project.Name}.", ToolTipIcon.Info);
            _speech.SpeakSystemMessage($"Enabled {project.Name}.");
            while (project.Pending.Count > 0)
            {
                _speech.Enqueue(project.Pending.Dequeue());
            }
        }
        else
        {
            ShowBalloon("Codex Read Aloud", $"Muted {project.Name}.", ToolTipIcon.Info);
            _speech.SpeakSystemMessage($"Muted {project.Name}.");
        }
    }

    public void ReplayLastMessage()
    {
        var project = FindProjectForActiveWindow();
        var message = project?.LastMessage ?? _lastMessage;
        if (message is null)
        {
            ShowBalloon("No message yet", "No Codex messages have been seen yet.", ToolTipIcon.Warning);
            _speech.SpeakSystemMessage("No Codex message has been seen yet.");
            return;
        }

        _speech.Enqueue(message with { Id = $"replay:{Guid.NewGuid()}" });
    }

    public void ToggleProgressUpdates()
    {
        var enabled = !_settings.IncludeCommentary;
        SetIncludeCommentary(enabled);
        ShowBalloon("Codex Read Aloud", enabled ? "Progress updates enabled." : "Progress updates muted.", ToolTipIcon.Info);
        _speech.SpeakSystemMessage(enabled ? "Progress updates enabled." : "Progress updates muted.");
    }

    public void StopSpeech()
    {
        _speech.Stop();
        ShowBalloon("Codex Read Aloud", "Speech stopped.", ToolTipIcon.Info);
    }

    public void ReadSelectedText()
    {
        var foregroundWindow = NativeMethods.GetForegroundWindow();
        var timer = new System.Windows.Forms.Timer
        {
            Interval = 350
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            ReadSelectedTextFromForeground(foregroundWindow);
        };
        timer.Start();
    }

    private ProjectState? FindProjectForActiveWindow()
    {
        var title = NativeMethods.GetForegroundWindowTitle();
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        return _projects.Values
            .OrderByDescending(project => project.Root.Length)
            .FirstOrDefault(project =>
                title.Contains(project.Name, StringComparison.OrdinalIgnoreCase) ||
                title.Contains(project.Root, StringComparison.OrdinalIgnoreCase));
    }

    private void ReadSelectedTextFromForeground(IntPtr foregroundWindow)
    {
        IDataObject? previousClipboard = null;
        try
        {
            previousClipboard = Clipboard.GetDataObject();
            WaitForHotKeyRelease();
            if (foregroundWindow != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(foregroundWindow);
                Thread.Sleep(100);
            }

            Clipboard.Clear();
            var sentInput = NativeMethods.SendCtrlC();
            if (!sentInput)
            {
                Thread.Sleep(100);
            }

            var text = WaitForClipboardText() ?? TryGetSelectedTextFromUiAutomation();
            if (string.IsNullOrWhiteSpace(text))
            {
                _speech.SpeakSystemMessage("No selected text found.");
                return;
            }

            _speech.Enqueue(new CodexSpeechMessage(
                $"selected:{Guid.NewGuid()}",
                string.Empty,
                "Selected text",
                null,
                PrepareTextForSpeech(text),
                "selected_text",
                DateTime.UtcNow));
        }
        catch (Exception ex)
        {
            ShowBalloon("Read selected text failed", ex.Message, ToolTipIcon.Error);
        }
        finally
        {
            if (previousClipboard is not null)
            {
                try
                {
                    Clipboard.SetDataObject(previousClipboard, copy: true);
                }
                catch
                {
                    // Leave the copied text in place if Windows will not restore the prior clipboard object.
                }
            }
        }
    }

    private static string? WaitForClipboardText()
    {
        for (var i = 0; i < 40; i++)
        {
            if (Clipboard.ContainsText())
            {
                return Clipboard.GetText();
            }

            Thread.Sleep(50);
            Application.DoEvents();
        }

        return null;
    }

    private static string? TryGetSelectedTextFromUiAutomation()
    {
        try
        {
            var automationType = Type.GetTypeFromProgID("UIAutomationClient.CUIAutomation");
            if (automationType is null)
            {
                return null;
            }

            dynamic automation = Activator.CreateInstance(automationType)!;
            dynamic focused = automation.GetFocusedElement();
            if (focused is null)
            {
                return null;
            }

            const int textPatternId = 10014;
            dynamic textPattern = focused.GetCurrentPattern(textPatternId);
            if (textPattern is null)
            {
                return null;
            }

            dynamic ranges = textPattern.GetSelection();
            var parts = new List<string>();
            for (var i = 0; i < ranges.Length; i++)
            {
                dynamic range = ranges.GetElement(i);
                string value = range.GetText(-1);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add(value);
                }
            }

            var text = string.Join(Environment.NewLine, parts);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    private static void WaitForHotKeyRelease()
    {
        for (var i = 0; i < 60; i++)
        {
            var modifiersDown =
                NativeMethods.IsKeyDown(NativeMethods.VkControl) ||
                NativeMethods.IsKeyDown(NativeMethods.VkShift) ||
                NativeMethods.IsKeyDown(NativeMethods.VkMenu);
            if (!modifiersDown)
            {
                return;
            }

            Thread.Sleep(50);
            Application.DoEvents();
        }
    }

    private string? PickVoiceForProject(string root)
    {
        var voices = Voices;
        if (voices.Count == 0)
        {
            return null;
        }

        var index = Math.Abs(StringComparer.OrdinalIgnoreCase.GetHashCode(root)) % voices.Count;
        return voices[index];
    }

    private void SaveProject(ProjectState project)
    {
        _settings.Projects[project.Root] = new ProjectSettings
        {
            Enabled = project.Enabled,
            VoiceName = project.VoiceName
        };
        _settingsStore.Save(_settings);
    }

    private void ShowBalloon(string title, string text, ToolTipIcon icon)
    {
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = text;
        _notifyIcon.BalloonTipIcon = icon;
        _notifyIcon.ShowBalloonTip(3000);
    }

    private static string NormalizeRoot(string root)
    {
        try
        {
            return Path.GetFullPath(root.Trim());
        }
        catch
        {
            return root.Trim();
        }
    }

    private static string TrimToolTip(string value)
    {
        return value.Length <= 63 ? value : value[..60] + "...";
    }

    private string PrepareTextForSpeech(string text)
    {
        if (!_settings.SkipCodeBlocks)
        {
            return text;
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var kept = new List<string>();
        var inCodeBlock = false;
        var skippedAny = false;

        foreach (var line in lines)
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inCodeBlock = !inCodeBlock;
                skippedAny = true;
                continue;
            }

            if (inCodeBlock)
            {
                skippedAny = true;
                continue;
            }

            kept.Add(line);
        }

        var result = string.Join(Environment.NewLine, kept).Trim();
        if (skippedAny && !string.IsNullOrWhiteSpace(result))
        {
            result += Environment.NewLine + "Code block skipped.";
        }

        return result;
    }
}
