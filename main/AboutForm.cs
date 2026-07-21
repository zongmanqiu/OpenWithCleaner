using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace OpenWithCleaner;

public class AboutForm : Form
{
    public AboutForm()
    {
        Text = LanguageManager.GetString("about.title");
        Size = new Size(350, 280);
        MinimumSize = new Size(300, 280);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Microsoft YaHei", 9F);
        BackColor = Color.White;
        AutoScroll = true;

        var icon = AppIcon.GetIcon();
        if (icon != null) this.Icon = icon;

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(14, 10, 14, 10),
            AutoSize = false,
            AutoScroll = true,
        };

        LinkLabel MakeLabel(string text)
        {
            return new LinkLabel { Text = text, AutoSize = true, Font = this.Font, LinkBehavior = LinkBehavior.NeverUnderline, LinkColor = SystemColors.ControlText, ActiveLinkColor = SystemColors.ControlText, Margin = new Padding(0, 0, 0, 2) };
        }

        // Info
        // First line: OpenWithCleaner v1.0.0 + [Check Update]
        var firstRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
        firstRow.Controls.Add(MakeLabel("OpenWithCleaner " + LanguageManager.GetString("about.version")));
        var linkUpdate = new LinkLabel
        {
            Text = LanguageManager.GetString("about.checkUpdate"),
            AutoSize = true,
            Font = this.Font,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(6, 0, 0, 0),
        };
        linkUpdate.LinkClicked += async (_, _) =>
        {
            linkUpdate.Text = LanguageManager.GetString("about.checking");
            linkUpdate.Enabled = false;
            var remoteVersion = await CheckForUpdateAsync();
            if (remoteVersion == null)
            {
                MessageBox.Show(LanguageManager.GetString("about.upToDate"),
                    LanguageManager.GetString("about.checkUpdate"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                linkUpdate.Text = LanguageManager.GetString("about.checkUpdate");
                linkUpdate.Enabled = true;
                return;
            }
            var ask = MessageBox.Show(LanguageManager.GetString("about.updateConfirm"),
                LanguageManager.GetString("about.checkUpdate"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ask != DialogResult.Yes)
            {
                linkUpdate.Text = LanguageManager.GetString("about.checkUpdate");
                linkUpdate.Enabled = true;
                return;
            }
            PerformUpdate(remoteVersion);
            linkUpdate.Text = LanguageManager.GetString("about.checkUpdate");
            linkUpdate.Enabled = true;
        };
        firstRow.Controls.Add(linkUpdate);
        panel.Controls.Add(firstRow);

        // Author line - single LinkLabel, only "Qiu Zongman" / "邱宗满" is linked
        var authorLine = LanguageManager.GetString("about.authorLine");
        var authorPrefix = LanguageManager.GetString("about.authorPrefix");
        var linkAuthor = new LinkLabel { Text = authorLine, AutoSize = true, Font = this.Font, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(0, 0, 0, 2) };
        var aLen = authorLine.Length - authorPrefix.Length;
        if (aLen > 0) linkAuthor.Links.Add(authorPrefix.Length, aLen, null);
        linkAuthor.LinkClicked += (_, args) => { if (args.Link.Start == authorPrefix.Length) try { System.Diagnostics.Process.Start("https://space.bilibili.com/423767625"); } catch { } };
        panel.Controls.Add(linkAuthor);

        // Project line - only "Gitee" is linked
        var projectLine = LanguageManager.GetString("about.projectLine");
        var projectPrefix = LanguageManager.GetString("about.projectPrefix");
        var linkProject = new LinkLabel { Text = projectLine, AutoSize = true, Font = this.Font, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(0, 0, 0, 2) };
        var pLen = projectLine.Length - projectPrefix.Length;
        if (pLen > 0) linkProject.Links.Add(projectPrefix.Length, pLen, null);
        linkProject.LinkClicked += (_, args) => { if (args.Link.Start == projectPrefix.Length) try { System.Diagnostics.Process.Start("https://gitee.com/qiuzongman/open-with-cleaner"); } catch { } };
        panel.Controls.Add(linkProject);

        panel.Controls.Add(MakeLabel(LanguageManager.GetString("about.license")));

        // Tools line - "Reasonix" and "Deepseek" are linked, " + " is plain text
        var toolsLine = LanguageManager.GetString("about.toolsLine");
        var linkTools = new LinkLabel { Text = toolsLine, AutoSize = true, Font = this.Font, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(0, 0, 0, 2) };
        var rxPos = toolsLine.IndexOf("Reasonix");
        if (rxPos >= 0) linkTools.Links.Add(rxPos, "Reasonix".Length, null);
        var dsPos = toolsLine.IndexOf("Deepseek");
        if (dsPos >= 0) linkTools.Links.Add(dsPos, "Deepseek".Length, null);
        linkTools.LinkClicked += (_, args) =>
        {
            if (args.Link.Start == rxPos) try { System.Diagnostics.Process.Start("https://reasonix.io/"); } catch { }
            if (args.Link.Start == dsPos) try { System.Diagnostics.Process.Start("https://www.deepseek.com/"); } catch { }
        };
        panel.Controls.Add(linkTools);

        // ── Donation section ──
        panel.Controls.Add(new Label
        {
            Text = "─────────────────────",
            AutoSize = true,
            Font = this.Font,
            ForeColor = Color.LightGray,
            Margin = new Padding(0, 4, 0, 4),
        });

        panel.Controls.Add(MakeLabel(LanguageManager.GetString("about.donate")));

        // Spacer before QR codes
        panel.Controls.Add(new Panel { Size = new Size(1, 6), BackColor = Color.Transparent });

        // Helper to create a QR code WebBrowser wrapped in a clipping panel
        Action<string, string, string> addQr = (svgPath, labelKey, _) =>
        {
            if (string.IsNullOrEmpty(svgPath)) return;
            panel.Controls.Add(MakeLabel(LanguageManager.GetString(labelKey)));
            var clipPanel = new Panel { Size = new Size(200, 190), AutoSize = false, Margin = new Padding(0, 0, 0, 2) };
            var wb = new WebBrowser
            {
                Dock = DockStyle.Fill,
                ScrollBarsEnabled = false,
                AllowNavigation = false,
                AllowWebBrowserDrop = false,
                IsWebBrowserContextMenuEnabled = false,
                ScriptErrorsSuppressed = true,
            };
            wb.Navigate(svgPath);
            clipPanel.Controls.Add(wb);
            panel.Controls.Add(clipPanel);
        };

        addQr(QrCodeManager.WeChatSvgPath, "about.wechat", "wechat");
        addQr(QrCodeManager.AliPaySvgPath, "about.alipay", "ali");

        Controls.Add(panel);
    }

    private const string CurrentVersion = "1.0.1";
    private const string ApiUrl = "https://gitee.com/api/v5/repos/qiuzongman/open-with-cleaner/releases/latest";
    private const string DownloadZipUrl = "https://gitee.com/qiuzongman/open-with-cleaner/releases/download/{0}/OpenWithCleaner_{1}.zip";

    private static async System.Threading.Tasks.Task<string?> CheckForUpdateAsync()
    {
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var json = await http.GetStringAsync(ApiUrl);

            // Parse tag_name from JSON: {"tag_name":"v1.0.0",...}
            var tagKey = "\"tag_name\":\"";
            var idx = json.IndexOf(tagKey);
            if (idx < 0) return null;
            idx += tagKey.Length;
            var end = json.IndexOf("\"", idx);
            if (end < 0) return null;

            var tagName = json.Substring(idx, end - idx);
            // Strip leading "v" if present
            var remoteVersion = tagName.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tagName.Substring(1) : tagName;

            return string.Compare(remoteVersion, CurrentVersion, StringComparison.OrdinalIgnoreCase) > 0
                ? remoteVersion : null;
        }
        catch
        {
            return null;
        }
    }

    private static void PerformUpdate(string newVersion)
    {
        var exeDir = System.IO.Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
        var batPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "update_OpenWithCleaner.bat");
        var tagName = newVersion; // Gitee tag, no "v" prefix
        var zipUrl = string.Format(DownloadZipUrl, tagName, newVersion);

        // Build batch file using list + Join, no verbatim strings
        var l = new System.Collections.Generic.List<string>();
        l.Add("@echo off");
        l.Add("chcp 65001 >nul");
        l.Add("title Updating OpenWithCleaner...");
        l.Add("set \"LOGDIR=" + exeDir + "\\log\"");
        l.Add("if not exist \"%LOGDIR%\" mkdir \"%LOGDIR%\"");
        l.Add("set LOGFILE=%LOGDIR%\\update_OpenWithCleaner.log");
        l.Add("echo [%DATE% %TIME%] Update started > \"%LOGFILE%\"");
        l.Add("");
        l.Add(":wait");
        l.Add("echo [%DATE% %TIME%] Waiting for app to exit... >> \"%LOGFILE%\"");
        l.Add("tasklist /fi \"ImageName eq OpenWithCleaner.exe\" 2>nul | find /i \"OpenWithCleaner.exe\" >nul");
        l.Add("if %ERRORLEVEL% equ 0 (");
        l.Add("    timeout /t 1 /nobreak >nul");
        l.Add("    goto wait");
        l.Add(")");
        l.Add("echo [%DATE% %TIME%] App exited. >> \"%LOGFILE%\"");
        l.Add("");
        l.Add("echo Downloading update...");
        l.Add("echo [%DATE% %TIME%] Downloading " + zipUrl + " >> \"%LOGFILE%\"");
        l.Add("powershell -Command \"Invoke-WebRequest -Uri '" + zipUrl + "' -OutFile '%TEMP%\\update.zip'\" >> \"%LOGFILE%\" 2>&1");
        l.Add("echo [%DATE% %TIME%] Download complete. >> \"%LOGFILE%\"");
        l.Add("");
        l.Add("echo Extracting...");
        l.Add("echo [%DATE% %TIME%] Extracting... >> \"%LOGFILE%\"");
        l.Add("powershell -Command \"Expand-Archive -Path '%TEMP%\\update.zip' -DestinationPath '%TEMP%\\update\\' -Force\" >> \"%LOGFILE%\" 2>&1");
        l.Add("echo [%DATE% %TIME%] Extract complete. >> \"%LOGFILE%\"");
        l.Add("");
        l.Add("echo Installing...");
        l.Add("echo [%DATE% %TIME%] Copying files to " + exeDir + " >> \"%LOGFILE%\"");
        l.Add("xcopy /e /y /i /q \"%TEMP%\\update\\*\" \"" + exeDir + "\\\" >> \"%LOGFILE%\" 2>&1");
        l.Add("echo [%DATE% %TIME%] Copy complete. >> \"%LOGFILE%\"");
        l.Add("");
        l.Add("echo Starting...");
        l.Add("echo [%DATE% %TIME%] Starting new version... >> \"%LOGFILE%\"");
        l.Add("start \"\" \"" + exeDir + "\\OpenWithCleaner.exe\"");
        l.Add("");
        l.Add("echo Cleaning up...");
        l.Add("echo [%DATE% %TIME%] Cleaning up. >> \"%LOGFILE%\"");
        l.Add("del /f /q \"%TEMP%\\update.zip\" >nul 2>&1");
        l.Add("rmdir /s /q \"%TEMP%\\update\" >nul 2>&1");
        l.Add("del /f /q \"%~f0\"");

        System.IO.File.WriteAllText(batPath, string.Join("\r\n", l), new System.Text.UTF8Encoding(true));
        System.Diagnostics.Process.Start(new ProcessStartInfo(batPath) { UseShellExecute = true });
        Application.Exit();
    }
}
