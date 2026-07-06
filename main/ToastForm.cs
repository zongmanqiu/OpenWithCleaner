using System;
using System.Drawing;
using System.Windows.Forms;

namespace OpenWithCleaner;

public class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer _timer;

    public ToastForm(Form parent, string message)
    {
        Text = "";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        ShowIcon = false;
        TopMost = false;
        BackColor = Color.FromArgb(50, 50, 50);
        Opacity = 0.85;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(0);

        var label = new Label
        {
            Text = message,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F),
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(24, 12, 24, 12),
            BackColor = Color.Transparent,
        };
        Controls.Add(label);

        // Center on parent
        if (parent != null)
        {
            Location = new Point(
                parent.Location.X + (parent.Width - label.Width) / 2,
                parent.Location.Y + (parent.Height - label.Height) / 2);
        }

        _timer = new System.Windows.Forms.Timer { Interval = 3000 };
        _timer.Tick += (_, _) => { _timer.Stop(); Close(); };
        _timer.Start();

        // Click to dismiss
        Click += (_, _) => { _timer.Stop(); Close(); };
        label.Click += (_, _) => { _timer.Stop(); Close(); };

        // Self-dispose when closed
        FormClosed += (_, _) => Dispose();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer?.Stop();
        base.OnFormClosing(e);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT - allow clicks to pass through
            return cp;
        }
    }
}
