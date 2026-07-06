using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenWithCleaner;

public static class QrCodeManager
{
    private static string _wechatSvgPath = "";
    private static string _alipaySvgPath = "";

    public static string WeChatSvgPath => _wechatSvgPath;
    public static string AliPaySvgPath => _alipaySvgPath;

    public static void Load(string qrCodeDir)
    {
        try
        {
            if (!Directory.Exists(qrCodeDir)) return;
            _wechatSvgPath = DecodeSvg(qrCodeDir, "wechat.txt", "wechat");
            _alipaySvgPath = DecodeSvg(qrCodeDir, "ali.txt", "ali");
        }
        catch { }
    }

    private static string DecodeSvg(string dir, string fileName, string name)
    {
        var filePath = Path.Combine(dir, fileName);
        if (!File.Exists(filePath)) return "";

        var content = File.ReadAllText(filePath, Encoding.UTF8).Trim();

        var prefix = "data:image/svg+xml;base64,";
        if (content.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            content = content.Substring(prefix.Length);

        var bytes = Convert.FromBase64String(content);
        var svgXml = Encoding.UTF8.GetString(bytes);

        // Resize SVG to 180x180 so it fits in the form
        svgXml = Regex.Replace(svgXml, @"width=""\d+""", "width=\"180\"");
        svgXml = Regex.Replace(svgXml, @"height=""\d+""", "height=\"180\"");

        var tempDir = Path.Combine(Path.GetTempPath(), "OpenWithCleaner_QR");
        Directory.CreateDirectory(tempDir);
        var outPath = Path.Combine(tempDir, $"{name}.svg");
        File.WriteAllText(outPath, svgXml, Encoding.UTF8);
        return outPath;
    }
}
