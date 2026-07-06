using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace OpenWithCleaner;

public static class AppIcon
{
    private static Icon? _cachedIcon;

    public static Icon? GetIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
            var pngPath = Path.Combine(exeDir, "resource", "icon.png");
            if (!File.Exists(pngPath)) return null;

            using var bmp = new Bitmap(pngPath);
            var iconHandle = bmp.GetHicon();
            _cachedIcon = Icon.FromHandle(iconHandle);
            return _cachedIcon;
        }
        catch
        {
            return null;
        }
    }
}
