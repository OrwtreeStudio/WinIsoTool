using System.Text;
using DiscUtils;

namespace WinIsoTool;

public sealed class IsoInfo
{
    public string Path { get; init; } = "";
    public long Size { get; init; }
    public string? InstallImagePath { get; init; }
    public WimMetadata? Wim { get; init; }
    public BuildInfo Build { get; init; } = new(null, null, null, null, null);
    public string? Language { get; init; }

    public bool IsServer => Wim?.Images.Any(i =>
        (i.InstallationType?.Contains("Server", StringComparison.OrdinalIgnoreCase) ?? false) ||
        (i.EditionId?.Contains("Server", StringComparison.OrdinalIgnoreCase) ?? false)) ?? false;

    public int? PrimaryBuild => Wim?.Images.Select(i => i.Build).FirstOrDefault(b => b != null) ?? Build.Build;

    public string MarketingName => WindowsBuild.MarketingName(PrimaryBuild, IsServer);

    public WimImage? ImageAt(int index) => Wim?.Images.FirstOrDefault(i => i.Index == index);

    public string Architecture => WindowsBuild.ArchitectureName(
        Wim?.Images.FirstOrDefault()?.Architecture);
}

public static class IsoInspector
{
    public static IsoInfo Inspect(IsoImage iso, string? languageOverride)
    {
        var fs = iso.Fs;
        var imagePath = FindInstallImage(fs);

        WimMetadata? wim = null;
        if (imagePath != null)
        {
            string kind = imagePath.EndsWith(".esd", StringComparison.OrdinalIgnoreCase) ? "ESD" : "WIM";
            wim = WimReader.TryRead(fs, imagePath, kind);
        }

        var idw = ReadKeyValue(fs, FindFile(fs, @"\sources", "idwbinfo.txt"));
        var build = WindowsBuild.ParseBuildLab(
            idw.GetValueOrDefault("buildlabex"),
            idw.GetValueOrDefault("buildlab"),
            idw.GetValueOrDefault("buildnumber"));

        string? language = languageOverride
            ?? wim?.Images.Select(i => i.Language).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))
            ?? ReadFirstLanguage(fs);

        return new IsoInfo
        {
            Path = iso.Path,
            Size = new FileInfo(iso.Path).Length,
            InstallImagePath = imagePath,
            Wim = wim,
            Build = build,
            Language = language
        };
    }

    public static void Print(IsoInfo info)
    {
        Console.WriteLine();
        Console.WriteLine("============================================================");
        Console.WriteLine(" Windows ISO 信息");
        Console.WriteLine("============================================================");
        Console.WriteLine($" ISO 文件  : {info.Path}");
        Console.WriteLine($" 文件大小  : {FormatSize(info.Size)}");
        Console.WriteLine($" 产品版本  : {info.MarketingName}");

        string buildText = info.Build.Build is null && info.PrimaryBuild is int primaryBuild
            ? primaryBuild.ToString()
            : info.Build.Display;
        Console.WriteLine($" 内部版本  : {buildText}" +
                          (string.IsNullOrWhiteSpace(info.Build.Raw) ? "" : $"  ({info.Build.Raw})"));
        Console.WriteLine($" 系统架构  : {info.Architecture}");
        Console.WriteLine($" 默认语言  : {info.Language ?? "未知"}");

        if (info.InstallImagePath == null)
        {
            Console.WriteLine(" 安装映像  : 未找到 sources\\install.wim 或 install.esd");
            Console.WriteLine("============================================================");
            return;
        }

        var wim = info.Wim;
        string container = wim == null ? "无法解析" : $"{wim.ContainerKind}, {wim.ImageCount} 个映像";
        Console.WriteLine($" 安装映像  : {info.InstallImagePath}  [{container}]");

        if (wim is { Images.Count: > 0 })
        {
            Console.WriteLine("------------------------------------------------------------");
            Console.WriteLine("  " + Pad("#", 4) + Pad("映像名称", 34) + Pad("EditionID", 22) + Pad("Build", 8) + "大小");
            foreach (var image in wim.Images)
            {
                Console.WriteLine("  "
                    + Pad(image.Index.ToString(), 4)
                    + Pad(Trim(image.Name, 32), 34)
                    + Pad(Trim(image.EditionId ?? "-", 20), 22)
                    + Pad((image.Build?.ToString() ?? "-"), 8)
                    + (image.TotalBytes > 0 ? FormatSize(image.TotalBytes) : "-"));
            }
        }
        else if (wim is { XmlParsed: false })
        {
            Console.WriteLine("  提示: 映像内的 XML 元数据被压缩（常见于 install.esd），暂时无法列出各版本，");
            Console.WriteLine("        但版本号已从 sources\\idwbinfo.txt 读取。");
        }

        Console.WriteLine("============================================================");
    }

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : $"{value:F2} {units[unit]}";
    }

    private static string? FindInstallImage(DiscFileSystem fs)
    {
        return FindFile(fs, @"\sources", "install.wim", "install.esd");
    }

    private static string? FindFile(DiscFileSystem fs, string directory, params string[] names)
    {
        try
        {
            if (!fs.DirectoryExists(directory)) return null;
            foreach (var file in fs.GetFiles(directory))
            {
                string name = System.IO.Path.GetFileName(file.Replace('\\', '/'));
                foreach (var candidate in names)
                {
                    if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase))
                        return file;
                }
            }
        }
        catch { }
        return null;
    }

    private static Dictionary<string, string> ReadKeyValue(DiscFileSystem fs, string? path)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (path == null) return map;

        try
        {
            using var stream = fs.OpenFile(path, FileMode.Open, FileAccess.Read);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line[..eq].Trim();
                string value = line[(eq + 1)..].Trim();
                if (key.Length > 0) map[key] = value;
            }
        }
        catch { }

        return map;
    }

    private static string? ReadFirstLanguage(DiscFileSystem fs)
    {
        string? path = FindFile(fs, @"\sources", "lang.ini");
        if (path == null) return null;

        try
        {
            using var stream = fs.OpenFile(path, FileMode.Open, FileAccess.Read);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string? line;
            bool inSection = false;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith('['))
                {
                    inSection = trimmed.Contains("Available UI Languages", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inSection || trimmed.Length == 0) continue;
                int eq = trimmed.IndexOf('=');
                if (eq > 0) return trimmed[..eq].Trim();
            }
        }
        catch { }

        return null;
    }

    private static int DisplayWidth(string text) =>
        text.Sum(c => c > 0x2E7F ? 2 : 1);

    private static string Pad(string text, int width) =>
        text + new string(' ', Math.Max(1, width - DisplayWidth(text)));

    private static string Trim(string text, int maxWidth)
    {
        if (DisplayWidth(text) <= maxWidth) return text;
        var sb = new StringBuilder();
        int width = 0;
        foreach (char c in text)
        {
            int w = c > 0x2E7F ? 2 : 1;
            if (width + w > maxWidth - 1) break;
            sb.Append(c);
            width += w;
        }
        return sb + "…";
    }
}
