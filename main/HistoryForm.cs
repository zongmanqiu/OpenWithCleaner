using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Windows.Forms;

namespace OpenWithCleaner;

public class HistoryForm : Form
{
    private readonly ListBox _listBox;
    private readonly Button _btnRestore;
    private readonly Button _btnView;
    private readonly Button _btnClose;
    private readonly string _historyDir;
    private List<string> _historyFiles = new();

    public HistoryForm(string historyDir)
    {
        _historyDir = historyDir;
        Text = LanguageManager.GetString("history.title");
        Size = new Size(620, 420);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.25F);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        _listBox = new ListBox
        {
            Dock = DockStyle.Fill,
            DisplayMember = "Text",
        };
        _listBox.SelectedIndexChanged += (_, _) => UpdateButtons();

        var btnPanel = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(4) };
        _btnView = new Button { Text = LanguageManager.GetString("history.view"), Width = 80, Height = 28, Enabled = false };
        _btnView.Click += BtnView_Click;
        _btnRestore = new Button { Text = LanguageManager.GetString("history.restore"), Width = 80, Height = 28, Enabled = false };
        _btnRestore.Click += BtnRestore_Click;
        _btnClose = new Button { Text = LanguageManager.GetString("history.close"), Width = 80, Height = 28, DialogResult = DialogResult.Cancel };

        var flow = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, Width = 260 };
        flow.Controls.Add(_btnClose);
        flow.Controls.Add(_btnRestore);
        flow.Controls.Add(_btnView);
        btnPanel.Controls.Add(flow);

        Controls.Add(_listBox);
        Controls.Add(btnPanel);

        LoadHistoryList();
        UpdateButtons();
    }

    public static string GetHistoryDir()
    {
        // History folder: same directory as the exe
        var exePath = System.Windows.Forms.Application.ExecutablePath;
        var exeDir = Path.GetDirectoryName(exePath) ?? ".";
        var dir = Path.Combine(exeDir, "history");
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }

    private void LoadHistoryList()
    {
        try
        {
            if (!Directory.Exists(_historyDir)) return;
            _historyFiles = Directory.GetFiles(_historyDir, "*.txt")
                .OrderByDescending(f => f)
                .ToList();

            _listBox.Items.Clear();
            foreach (var file in _historyFiles)
            {
                try
                {
                    var info = new FileInfo(file);
                    var lines = File.ReadAllLines(file);
                    _listBox.Items.Add(new HistoryItem
                    {
                        FilePath = file,
                        Text = $"{info.CreationTime:yyyy-MM-dd HH:mm:ss}  ({lines.Length} entries)"
                    });
                }
                catch { }
            }
        }
        catch { }
    }

    private void UpdateButtons()
    {
        var has = _listBox.SelectedItem != null;
        _btnView.Enabled = has;
        _btnRestore.Enabled = has && _listBox.SelectedItem is HistoryItem hi && File.Exists(hi.FilePath);
    }

    private void BtnView_Click(object? sender, EventArgs e)
    {
        if (_listBox.SelectedItem is HistoryItem item)
        {
            try
            {
                // Open the file with the default text editor
                System.Diagnostics.Process.Start("notepad.exe", item.FilePath);
            }
            catch
            {
                try { System.Diagnostics.Process.Start("explorer.exe", item.FilePath); } catch { }
            }
        }
    }

    private void BtnRestore_Click(object? sender, EventArgs e)
    {
        if (_listBox.SelectedItem is not HistoryItem item) return;

        var msg = LanguageManager.GetString("history.confirmRestore") + "\n\n" + item.Text;
        if (MessageBox.Show(msg, LanguageManager.GetString("history.restore"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        int ok = 0, fail = 0;
        try
        {
            var lines = File.ReadAllLines(item.FilePath);
            foreach (var line in lines)
            {
                if (RestoreEntry(line))
                    ok++;
                else
                    fail++;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(LanguageManager.GetString("history.restoreFail") + ex.Message,
                LanguageManager.GetString("history.title"),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        MessageBox.Show(
            LanguageManager.GetString("history.restoreResult", ok) +
            (fail > 0 ? "\n" + LanguageManager.GetString("msg.deleteResultFail", fail) : ""),
            LanguageManager.GetString("history.title"),
            MessageBoxButtons.OK, fail > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        DialogResult = DialogResult.OK;
    }

    private static bool RestoreEntry(string line)
    {
        try
        {
            // Strip leading [N] prefix if present
            if (line.StartsWith("["))
            {
                var closeBracket = line.IndexOf(']');
                if (closeBracket > 0)
                    line = line.Substring(closeBracket + 1).TrimStart();
            }

            var parts = line.Split('\t');
            if (parts.Length < 3) return false;

            string hive = "", key = "", value = "", type = "Value", program = "";
            foreach (var p in parts)
            {
                if (p.StartsWith("Hive=")) hive = p.Substring(5);
                else if (p.StartsWith("Key=")) key = p.Substring(4);
                else if (p.StartsWith("Value=")) value = p.Substring(6);
                else if (p.StartsWith("Type=")) type = p.Substring(5);
                else if (p.StartsWith("Program=")) program = p.Substring(8);
            }

            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value)) return false;

            var hiveKey = hive switch
            {
                "CurrentUser" => Microsoft.Win32.Registry.CurrentUser,
                "LocalMachine" => Microsoft.Win32.Registry.LocalMachine,
                "ClassesRoot" => Microsoft.Win32.Registry.ClassesRoot,
                _ => null,
            };
            if (hiveKey == null) return false;

            if (type == "SubKey")
            {
                // Recreate subkey with default value = program
                using var created = hiveKey.CreateSubKey(key + "\\" + value, writable: true);
                if (created == null) return false;
                if (!string.IsNullOrEmpty(program))
                    created.SetValue("", program);
                return true;
            }
            else
            {
                // Value type: recreate the value with program as data
                using var regKey = hiveKey.OpenSubKey(key, writable: true);
                if (regKey == null)
                {
                    // Need to create parent key first
                    using var created = hiveKey.CreateSubKey(key, writable: true);
                    if (created == null) return false;
                    created.SetValue(value, program ?? "", RegistryValueKind.String);
                }
                else
                {
                    regKey.SetValue(value, program ?? "", RegistryValueKind.String);
                }
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    private class HistoryItem
    {
        public string FilePath { get; set; } = "";
        public string Text { get; set; } = "";
        public override string ToString() => Text;
    }
}
