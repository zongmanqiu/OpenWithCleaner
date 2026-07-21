using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OpenWithCleaner;

public partial class MainForm : Form
{
    // ── Controls ────────────────────────────────────────────────────
    private DataGridView _dgv = null!;
    private ToolStrip _ts = null!;
    private ToolStripTextBox _txtSearch = null!;
    private ToolStripComboBox _cmbLang = null!;
    private ToolStripButton _btnRefresh = null!;
    private ToolStripButton _btnDelete = null!;
    private ToolStripButton _btnSelectAll = null!;
    private ToolStripButton _btnHistory = null!;
    private ToolStripButton _btnAbout = null!;
    private StatusStrip _statusStrip = null!;
    private ToolStripStatusLabel _lblStatus = null!;
    private DataGridViewCheckBoxColumn _colCheck = null!;
    private DataGridViewTextBoxColumn _colExtension = null!;

    // ── Data ────────────────────────────────────────────────────────
    private List<OpenWithEntry> _allEntries = new();
    private BindingList<OpenWithEntry> _filteredEntries = new();
    private System.Windows.Forms.Timer _searchTimer = null!;
    private bool _isScanning;
    private static readonly string BackupDir;
    private string _searchPlaceholder = "";

    // ── Static cctor ────────────────────────────────────────────────
    static MainForm()
    {
        // History folder: same directory as the exe
        var exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
        BackupDir = Path.Combine(exeDir, "history");
        try { Directory.CreateDirectory(BackupDir); } catch { }
    }

    // ── Constructor ─────────────────────────────────────────────────

    public MainForm()
    {
        var appDir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
        SettingsManager.Initialize(appDir);

        // Check saved language preference first, fall back to system detection
        var savedLang = SettingsManager.LoadLanguage();
        LanguageManager.Initialize(Path.Combine(appDir, "lang"), savedLang);

        var icon = AppIcon.GetIcon();
        if (icon != null) this.Icon = icon;

        BuildUI();
        ApplyLanguage();

        this.Load += (_, _) => BtnRefresh_Click(null, EventArgs.Empty);
    }

    // ── UI construction ─────────────────────────────────────────────

    private void BuildUI()
    {
        Text = "OpenWithCleaner";
        Size = new Size(1100, 650);
        MinimumSize = new Size(800, 450);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.25F);

        // ── ToolStrip layout: Lang | Refresh | SelectAll | ╎ | Search | Delete ──
        _ts = new ToolStrip();
        _ts.RenderMode = ToolStripRenderMode.System;

        _cmbLang = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 40, DropDownWidth = 40 };
        _cmbLang.Control.Width = 40;
        foreach (var lang in LanguageManager.AvailableLanguages)
            _cmbLang.Items.Add(lang);
        if (_cmbLang.Items.Count > 0)
        {
            var idx = _cmbLang.Items.IndexOf(LanguageManager.CurrentLanguage);
            _cmbLang.SelectedIndex = idx >= 0 ? idx : 0;
        }
        _cmbLang.SelectedIndexChanged += CmbLang_SelectedIndexChanged;

        _btnRefresh = new ToolStripButton("  Refresh", null, BtnRefresh_Click!);
        _btnSelectAll = new ToolStripButton("  Select All", null, BtnSelectAll_Click!);
        _btnDelete = new ToolStripButton("  Delete", null, BtnDelete_Click!);

        _ts.Items.Add(_cmbLang);
        _ts.Items.Add(new ToolStripSeparator());
        _ts.Items.Add(_btnRefresh);
        _ts.Items.Add(new ToolStripSeparator());
        _ts.Items.Add(_btnSelectAll);
        _ts.Items.Add(new ToolStripSeparator());

        // Search box with placeholder text
        _txtSearch = new ToolStripTextBox { Width = 270 };
        _txtSearch.Enter += (_, _) =>
        {
            if (_txtSearch.Text == _searchPlaceholder)
                _txtSearch.Text = "";
        };
        _txtSearch.Leave += (_, _) =>
        {
            if (string.IsNullOrEmpty(_txtSearch.Text.Trim()))
                _txtSearch.Text = _searchPlaceholder;
        };
        _txtSearch.TextChanged += TxtSearch_TextChanged;
        _ts.Items.Add(_txtSearch);
        _ts.Items.Add(new ToolStripSeparator());
        _ts.Items.Add(_btnDelete);
        _ts.Items.Add(new ToolStripSeparator());

        _btnHistory = new ToolStripButton("  History", null, BtnHistory_Click!);
        _btnAbout = new ToolStripButton("  About", null, BtnAbout_Click!);
        _ts.Items.Add(_btnHistory);
        _ts.Items.Add(new ToolStripSeparator());
        _ts.Items.Add(_btnAbout);

        // ── DataGridView ──
        _dgv = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 28,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells,
            BackgroundColor = SystemColors.Window,
            RowHeadersVisible = false,
            CellBorderStyle = DataGridViewCellBorderStyle.None,
        };

        // Alternating row colors
        _dgv.RowsDefaultCellStyle.BackColor = Color.White;
        _dgv.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(0xF0, 0xF5, 0xFA);

        _dgv.AutoGenerateColumns = false;

        _colCheck = new DataGridViewCheckBoxColumn
        {
            Name = "colCheck",
            DataPropertyName = "IsSelected",
            HeaderText = "✓",
            Width = 30,
            SortMode = DataGridViewColumnSortMode.Automatic,
        };

        _colExtension = new DataGridViewTextBoxColumn
        {
            Name = "colExtension",
            DataPropertyName = "Extension",
            HeaderText = "Extension",
            Width = 65,
            SortMode = DataGridViewColumnSortMode.Automatic,
        };

        _dgv.Columns.AddRange(new DataGridViewColumn[]
        {
            _colCheck,
            new DataGridViewButtonColumn { Name = "colCopy", HeaderText = LanguageManager.GetString("col.copyPath"), Width = 28, Text = "📋", UseColumnTextForButtonValue = true, FlatStyle = FlatStyle.Flat },
            _colExtension,
            new DataGridViewTextBoxColumn { Name = "colProgram",      DataPropertyName = "Program",      HeaderText = "Program / ProgId", Width = 200, SortMode = DataGridViewColumnSortMode.Automatic },
            new DataGridViewTextBoxColumn { Name = "colFriendlyName", DataPropertyName = "FriendlyName", HeaderText = "Friendly Name",   Width = 160, SortMode = DataGridViewColumnSortMode.Automatic },
            new DataGridViewTextBoxColumn { Name = "colStatus",       DataPropertyName = "Status",       HeaderText = "Status",          Width = 70,  SortMode = DataGridViewColumnSortMode.Automatic },
            new DataGridViewTextBoxColumn { Name = "colSource",       DataPropertyName = "SourceType",   HeaderText = "Source",          Width = 80,  SortMode = DataGridViewColumnSortMode.Automatic },
        });

        // Immediate checkbox toggle
        _dgv.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_dgv.CurrentCell is DataGridViewCheckBoxCell)
                _dgv.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _dgv.CellValueChanged += (_, _) => UpdateStatusBar();

        // Cell formatting — translate status + source
        _dgv.CellFormatting += (_, e) =>
        {
            if (_dgv.Columns[e.ColumnIndex].Name == "colStatus" && e.Value is string status)
            {
                e.Value = LanguageManager.GetString("status." + status.ToLowerInvariant());
                e.CellStyle.ForeColor = status switch
                {
                    "Exists"  => Color.Green,
                    "Missing" => Color.DarkOrange,
                    _         => Color.Gray,
                };
                e.CellStyle.Font = new Font(_dgv.Font, FontStyle.Bold);
                e.FormattingApplied = true;
            }
            if (_dgv.Columns[e.ColumnIndex].Name == "colSource" && e.Value is string source)
            {
                var key = source switch
                {
                    "MRU List" => "source.mru",
                    "ProgId" => "source.progid",
                    "Application" => "source.application",
                    "Global MRU List" => "source.globalMRU",
                    "Global ProgId" => "source.globalProgid",
                    "System MRU List" => "source.systemMRU",
                    "App Path" => "source.appPath",
                    "Recent App" => "source.recentApp",
                    "Store App" => "source.storeApp",
                    "ProgId Registration" => "source.progidReg",
                    _ => null,
                };
                if (key != null) { e.Value = LanguageManager.GetString(key); e.FormattingApplied = true; }
            }
        };

        _dgv.CellMouseDown += Dgv_CellMouseDown;
        _dgv.KeyDown += Dgv_KeyDown;

        // ── Search debounce timer ──
        _searchTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); ApplyFilter(); };

        // ── StatusStrip ──
        _statusStrip = new StatusStrip();
        _lblStatus = new ToolStripStatusLabel("");
        _statusStrip.Items.Add(_lblStatus);

        // ── Layout ──
        Controls.Add(_dgv);
        Controls.Add(_ts);
        Controls.Add(_statusStrip);
    }

    // ── Language ────────────────────────────────────────────────────

    private void ApplyLanguage()
    {
        Text = LanguageManager.GetString("app.title");
        _btnRefresh.Text = LanguageManager.GetString("btn.refresh");
        _btnDelete.Text = LanguageManager.GetString("btn.delete");
        _btnSelectAll.Text = LanguageManager.GetString("btn.selectAll");
        _btnHistory.Text = LanguageManager.GetString("btn.history");
        _btnAbout.Text = LanguageManager.GetString("btn.about");
        _searchPlaceholder = LanguageManager.GetString("tip.search");
        if (string.IsNullOrEmpty(_txtSearch.Text.Trim()) || _txtSearch.Text == _searchPlaceholder)
            _txtSearch.Text = _searchPlaceholder;
        _cmbLang.ToolTipText = LanguageManager.GetString("tip.lang");

        _colCheck.HeaderText = LanguageManager.GetString("col.check");
        _colExtension.HeaderText = LanguageManager.GetString("col.extension");
        _dgv.Columns["colProgram"]!.HeaderText = LanguageManager.GetString("col.program");
        _dgv.Columns["colFriendlyName"]!.HeaderText = LanguageManager.GetString("col.friendlyName");
        _dgv.Columns["colStatus"]!.HeaderText = LanguageManager.GetString("col.status");
        _dgv.Columns["colSource"]!.HeaderText = LanguageManager.GetString("col.source");
        _dgv.Columns["colCopy"]!.HeaderText = LanguageManager.GetString("col.copyPath");

        UpdateStatusBar();
    }

    // ── Event handlers ──────────────────────────────────────────────

    private async void BtnRefresh_Click(object? sender, EventArgs e)
    {
        if (_isScanning) return;
        _isScanning = true;
        _btnRefresh.Enabled = false;
        _lblStatus.Text = LanguageManager.GetString("status.ready");
        Application.DoEvents();

        try
        {
            var result = await Task.Run(RegistryHelper.ScanAll);
            _allEntries = result;
            // Reset search on refresh
            _txtSearch.Text = _searchPlaceholder;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _isScanning = false;
            _btnRefresh.Enabled = true;
        }
    }

    private void BtnDelete_Click(object? sender, EventArgs e)
    {
        var checkedItems = _filteredEntries.Where(entry => entry.IsSelected).ToList();
        if (checkedItems.Count == 0)
        {
            ShowInfo(LanguageManager.GetString("msg.noSelection"), "");
            return;
        }

        var count = checkedItems.Count;
        var msg = LanguageManager.GetString("msg.confirmDelete", count, count == 1 ? "y" : "ies");
        if (MessageBox.Show(msg, LanguageManager.GetString("msg.resultTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        DeleteEntries(checkedItems);
    }

    private void BtnSelectAll_Click(object? sender, EventArgs e)
    {
        var allSelected = _filteredEntries.All(entry => entry.IsSelected);
        bool newState = !allSelected;

        foreach (var entry in _filteredEntries)
            entry.IsSelected = newState;

        _dgv.Refresh();
        UpdateStatusBar();
    }

    private void TxtSearch_TextChanged(object? sender, EventArgs e)
    {
        // Don't search on placeholder text
        if (_txtSearch.Text == _searchPlaceholder) return;
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void CmbLang_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_cmbLang.SelectedItem is string lang)
        {
            LanguageManager.LoadLanguage(lang);
            ApplyLanguage();
            SettingsManager.SaveLanguage(lang);
            BtnRefresh_Click(null, EventArgs.Empty);
        }
    }

    // ── History / Restore ───────────────────────────────────────────

    private void BtnHistory_Click(object? sender, EventArgs e)
    {
        using var dialog = new HistoryForm(HistoryForm.GetHistoryDir());
        dialog.ShowDialog(this);
        BtnRefresh_Click(null, EventArgs.Empty);
    }

    // ── About ───────────────────────────────────────────────────────

    private void BtnAbout_Click(object? sender, EventArgs e)
    {
        var exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
        var qrDir = Path.Combine(exeDir, "resource", "QRcode");
        QrCodeManager.Load(qrDir);
        using var dialog = new AboutForm();
        dialog.ShowDialog(this);
    }

    // ── Cell click — copy path ───────────────────────────────────

    private void Dgv_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.ColumnIndex == _dgv.Columns["colCopy"]?.Index && e.RowIndex >= 0)
        {
            if (_dgv.Rows[e.RowIndex].DataBoundItem is OpenWithEntry entry)
            {
                Clipboard.SetText(entry.FullPath);
                var msg = LanguageManager.GetString("msg.copied");
                var toast = new ToastForm(this, msg);
                toast.Show(this);
            }
        }
    }


    private void Dgv_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete)
        {
            e.Handled = true;
            BtnDelete_Click(null, EventArgs.Empty);
        }
    }

    // ── Filtering — includes translated status search ───────────────

    private void ApplyFilter()
    {
        var search = _txtSearch?.Text?.Trim() ?? "";

        // If placeholder showing, treat as empty
        if (search == _searchPlaceholder) search = "";

        List<OpenWithEntry> filtered;

        if (string.IsNullOrEmpty(search))
        {
            filtered = _allEntries;
        }
        else
        {
            // Pre-compute translated status strings so they're searchable
            var statusTranslated = new Dictionary<string, string>
            {
                ["Exists"] = LanguageManager.GetString("status.exists").ToLowerInvariant(),
                ["Missing"] = LanguageManager.GetString("status.missing").ToLowerInvariant(),
                ["Unknown"] = LanguageManager.GetString("status.unknown").ToLowerInvariant(),
            };
            var searchLow = search.ToLowerInvariant();

            filtered = _allEntries
                .Where(e =>
                    e.Extension.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.Program.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.FriendlyName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.SourceType.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    e.FullPath.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    // Also search translated status
                    (statusTranslated.TryGetValue(e.Status, out var ts) && ts.IndexOf(searchLow) >= 0))
                .ToList();
        }

        _filteredEntries = new BindingList<OpenWithEntry>(filtered);
        _dgv.DataSource = _filteredEntries;
        UpdateStatusBar();
    }

    // ── Delete + Backup ─────────────────────────────────────────────

    private void DeleteEntries(List<OpenWithEntry> targets)
    {
        BackupEntries(targets);

        int ok = 0, fail = 0;
        foreach (var entry in targets)
        {
            if (RegistryHelper.DeleteEntry(entry))
                ok++;
            else
                fail++;
        }

        var summary = LanguageManager.GetString("msg.deleteResult", ok, ok == 1 ? "y" : "ies");
        if (fail > 0)
        {
            summary += " " + LanguageManager.GetString("msg.deleteResultFail", fail);
            summary += "\n" + LanguageManager.GetString("msg.needsAdmin", fail, fail == 1 ? "y" : "ies");
        }

        ShowInfo(summary, LanguageManager.GetString("msg.resultTitle"), fail > 0);

        if (fail > 0)
        {
            var restartMsg = LanguageManager.GetString("msg.restartAsAdmin");
            if (MessageBox.Show(restartMsg, LanguageManager.GetString("msg.resultTitle"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                RestartAsAdmin();
            }
        }

        BtnRefresh_Click(null, EventArgs.Empty);
    }

    private void RestartAsAdmin()
    {
        var exePath = Application.ExecutablePath;
        var workingDir = Path.GetDirectoryName(exePath) ?? ".";
        var startInfo = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            Arguments = $"/c timeout /t 2 >nul & start \"\" \"{exePath}\"",
            Verb = "runas",
            UseShellExecute = true,
            CreateNoWindow = true,
            WorkingDirectory = workingDir,
        };
        try
        {
            System.Diagnostics.Process.Start(startInfo);
            Environment.Exit(0);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            if (ex.NativeErrorCode == 1223)
            {
                ShowInfo(LanguageManager.GetString("msg.adminCanceled"),
                    LanguageManager.GetString("msg.resultTitle"));
            }
            else
            {
                ShowInfo(LanguageManager.GetString("msg.adminFailed"),
                    LanguageManager.GetString("msg.resultTitle"));
            }
        }
        catch (Exception)
        {
            ShowInfo(LanguageManager.GetString("msg.adminFailed"),
                LanguageManager.GetString("msg.resultTitle"));
        }
    }

    private static void BackupEntries(List<OpenWithEntry> targets)
    {
        try
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var path = Path.Combine(BackupDir, $"backup_{timestamp}.txt");
            var lines = targets.Select((e, i) =>
                $"[{i + 1}] Hive={e.Hive}\tKey={e.KeyPath}\tValue={e.ValueName}\t" +
                $"Type={(e.IsSubKey ? "SubKey" : "Value")}\t" +
                $"Program={e.Program}\tExt={e.Extension}\tFullPath={e.FullPath}");
            File.WriteAllLines(path, lines);
        }
        catch { }
    }

    // ── Status bar ──────────────────────────────────────────────────

    private void UpdateStatusBar()
    {
        if (_allEntries.Count == 0)
        {
            _lblStatus.Text = LanguageManager.GetString("status.ready");
            return;
        }

        var extCount = _filteredEntries.Select(x => x.Extension).Distinct().Count();
        var missing = _filteredEntries.Count(e => e.Status == "Missing");
        var checkedCount = _filteredEntries.Count(e => e.IsSelected);
        var isFiltered = _filteredEntries.Count != _allEntries.Count;

        var parts = new List<string>();

        if (isFiltered)
            parts.Add(LanguageManager.GetString("status.filtered", _filteredEntries.Count, _allEntries.Count, extCount));
        else
            parts.Add(LanguageManager.GetString("status.found", _filteredEntries.Count, extCount));

        if (missing > 0 && !isFiltered)
            parts.Add(LanguageManager.GetString("status.missingFormatSuffix", missing));

        if (checkedCount > 0)
            parts.Add($"☑ {checkedCount}");

        _lblStatus.Text = string.Join(" | ", parts);
    }

    private void ShowInfo(string message, string title, bool isWarning = false)
    {
        MessageBox.Show(message, title,
            MessageBoxButtons.OK,
            isWarning ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }
}
