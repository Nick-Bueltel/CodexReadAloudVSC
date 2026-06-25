namespace CodexReadAloud.App;

internal sealed class StatusForm : Form
{
    private readonly TrayAppContext _context;
    private readonly DataGridView _grid = new();
    private readonly CheckBox _includeCommentary = new();
    private readonly CheckBox _skipCodeBlocks = new();
    private readonly Label _queueStatus = new();
    private readonly Label _hotkeyLabel = new();
    private readonly Button _toggleActive = new();
    private readonly Button _testSelected = new();
    private readonly Button _stopSpeech = new();
    private readonly Button _close = new();
    private bool _refreshing;

    public StatusForm(TrayAppContext context)
    {
        _context = context;

        Text = "Codex Read Aloud";
        StartPosition = FormStartPosition.CenterScreen;
        Width = 980;
        Height = 520;
        MinimumSize = new Size(760, 380);

        BuildLayout();
    }

    public void RefreshProjects()
    {
        if (InvokeRequired)
        {
            BeginInvoke(RefreshProjects);
            return;
        }

        _refreshing = true;
        try
        {
            _grid.Rows.Clear();
            var voices = _context.Voices;

            foreach (var project in _context.Projects)
            {
                var rowIndex = _grid.Rows.Add(
                    project.Enabled,
                    project.Name,
                    "",
                    project.PendingCount,
                    project.LastSeenUtc == default ? "" : project.LastSeenUtc.ToLocalTime().ToString("g"),
                    project.Root);

                _grid.Rows[rowIndex].Tag = project;
                if (_grid.Rows[rowIndex].Cells["Voice"] is DataGridViewComboBoxCell voiceCell)
                {
                    voiceCell.Items.Clear();
                    voiceCell.Items.Add("");
                    foreach (var voice in voices)
                    {
                        voiceCell.Items.Add(voice);
                    }

                    voiceCell.Value = voiceCell.Items.Contains(project.VoiceName ?? "")
                        ? project.VoiceName ?? ""
                        : "";
                }
            }

            _includeCommentary.Checked = _context.IncludeCommentary;
            _skipCodeBlocks.Checked = _context.SkipCodeBlocks;
            _queueStatus.Text = _context.IsSpeaking
                ? $"Speaking, {_context.SpeechQueueCount} queued"
                : $"{_context.SpeechQueueCount} queued";
            _hotkeyLabel.Text = $"Hotkeys: {_context.HotKeySummary}";
        }
        finally
        {
            _refreshing = false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false
        };

        _includeCommentary.Text = "Read progress updates";
        _includeCommentary.AutoSize = true;
        _includeCommentary.CheckedChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _context.SetIncludeCommentary(_includeCommentary.Checked);
            }
        };
        top.Controls.Add(_includeCommentary);

        _skipCodeBlocks.Text = "Skip code blocks";
        _skipCodeBlocks.AutoSize = true;
        _skipCodeBlocks.CheckedChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _context.SetSkipCodeBlocks(_skipCodeBlocks.Checked);
            }
        };
        top.Controls.Add(_skipCodeBlocks);

        _queueStatus.AutoSize = true;
        _queueStatus.Padding = new Padding(18, 3, 0, 0);
        top.Controls.Add(_queueStatus);

        _hotkeyLabel.Text = $"Hotkeys: {_context.HotKeySummary}";
        _hotkeyLabel.AutoSize = true;
        _hotkeyLabel.Padding = new Padding(18, 3, 0, 0);
        top.Controls.Add(_hotkeyLabel);
        root.Controls.Add(top, 0, 0);

        ConfigureGrid();
        root.Controls.Add(_grid, 0, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };

        _close.Text = "Close";
        _close.AutoSize = true;
        _close.Click += (_, _) => Hide();
        buttons.Controls.Add(_close);

        _testSelected.Text = "Test selected voice";
        _testSelected.AutoSize = true;
        _testSelected.Click += (_, _) => TestSelected();
        buttons.Controls.Add(_testSelected);

        _stopSpeech.Text = "Stop speech";
        _stopSpeech.AutoSize = true;
        _stopSpeech.Click += (_, _) => _context.StopSpeech();
        buttons.Controls.Add(_stopSpeech);

        var replayLast = new Button
        {
            Text = "Replay last",
            AutoSize = true
        };
        replayLast.Click += (_, _) => _context.ReplayLastMessage();
        buttons.Controls.Add(replayLast);

        _toggleActive.Text = "Toggle active project";
        _toggleActive.AutoSize = true;
        _toggleActive.Click += (_, _) => _context.ToggleActiveProject();
        buttons.Controls.Add(_toggleActive);

        root.Controls.Add(buttons, 0, 2);
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.RowHeadersVisible = false;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;

        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled",
            HeaderText = "On",
            FillWeight = 36
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Project",
            HeaderText = "Project",
            ReadOnly = true,
            FillWeight = 120
        });
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "Voice",
            HeaderText = "Voice",
            FlatStyle = FlatStyle.Flat,
            FillWeight = 180
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Pending",
            HeaderText = "Queued",
            ReadOnly = true,
            FillWeight = 55
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "LastSeen",
            HeaderText = "Last Seen",
            ReadOnly = true,
            FillWeight = 85
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Path",
            HeaderText = "Path",
            ReadOnly = true,
            FillWeight = 230
        });

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };

        _grid.CellValueChanged += (_, args) =>
        {
            if (_refreshing || args.RowIndex < 0)
            {
                return;
            }

            var row = _grid.Rows[args.RowIndex];
            if (row.Tag is not ProjectState project)
            {
                return;
            }

            var enabled = row.Cells["Enabled"].Value is bool value && value;
            var voice = row.Cells["Voice"].Value?.ToString();
            _context.UpdateProject(project, enabled, voice);
        };

        _grid.DataError += (_, args) => args.ThrowException = false;
    }

    private void TestSelected()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not ProjectState project)
        {
            _context.TestSpeech();
            return;
        }

        _context.TestSpeech(project);
    }
}
