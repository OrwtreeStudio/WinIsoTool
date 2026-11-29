using System.Text;
using System.Xml.Linq;
using DiscUtils;

namespace WinIsoTool;

public sealed record WimImage(
    int Index,
    string Name,
    string? Description,
    string? EditionId,
    string? InstallationType,
    string? Architecture,
    int? Build,
    int? SpBuild,
    string? Language,
    long TotalBytes);

public sealed record WimMetadata(
    string Path,
    string ContainerKind,
    int ImageCount,
    IReadOnlyList<WimImage> Images,
    bool XmlParsed);

public static class WimReader
{
    private const int HeaderSize = 0xD0;
    private static readonly byte[] Magic = "MSWIM\0\0\0"u8.ToArray();

    // WIM 头部偏移：0x2C = 映像数量；0x48/0x50/0x58 = XML 资源头的 flags/size/offset
    private const int ImageCountOffset = 0x2C;
    private const int XmlResourceOffset = 0x48;

    public static WimMetadata? TryRead(DiscFileSystem fs, string path, string containerKind)
    {
        try
        {
            using var stream = fs.OpenFile(path, FileMode.Open, FileAccess.Read);
            if (stream.Length < HeaderSize) return null;

            var header = new byte[HeaderSize];
            ReadExactly(stream, header);

            if (!header.AsSpan(0, 8).SequenceEqual(Magic)) return null;

            int imageCount = BitConverter.ToInt32(header, ImageCountOffset);
            long xmlSize = BitConverter.ToInt64(header, XmlResourceOffset + 0x08);
            long xmlOffset = BitConverter.ToInt64(header, XmlResourceOffset + 0x10);

            if (xmlSize <= 0 || xmlSize > 128L * 1024 * 1024 || xmlOffset <= 0 || xmlOffset + xmlSize > stream.Length)
                return new WimMetadata(path, containerKind, imageCount, Array.Empty<WimImage>(), false);

            stream.Seek(xmlOffset, SeekOrigin.Begin);
            var xmlBytes = new byte[xmlSize];
            ReadExactly(stream, xmlBytes);

            return new WimMetadata(path, containerKind, imageCount, ParseImages(xmlBytes), true);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<WimImage> ParseImages(byte[] xmlBytes)
    {
        string xml = DecodeXml(xmlBytes);
        var doc = XDocument.Parse(xml);
        var root = doc.Root;
        if (root == null) return Array.Empty<WimImage>();

        int? rootBuild = ParseInt(root.Element("VERSION")?.Element("BUILD")?.Value);

        var list = new List<WimImage>();
        foreach (var image in root.Elements("IMAGE"))
        {
            var windows = image.Element("WINDOWS");
            var version = windows?.Element("VERSION");
            var languages = windows?.Element("LANGUAGES");

            list.Add(new WimImage(
                Index: ParseInt(image.Attribute("INDEX")?.Value) ?? (list.Count + 1),
                Name: (image.Element("NAME")?.Value ?? image.Element("DISPLAYNAME")?.Value ?? "未知映像").Trim(),
                Description: Clean(image.Element("DESCRIPTION")?.Value ?? image.Element("DISPLAYDESCRIPTION")?.Value),
                EditionId: Clean(windows?.Element("EDITIONID")?.Value),
                InstallationType: Clean(windows?.Element("INSTALLATIONTYPE")?.Value),
                Architecture: Clean(windows?.Element("ARCH")?.Value),
                Build: ParseInt(version?.Element("BUILD")?.Value) ?? rootBuild,
                SpBuild: ParseInt(version?.Element("SPBUILD")?.Value),
                Language: Clean(languages?.Element("DEFAULT")?.Value ?? languages?.Element("LANGUAGE")?.Value),
                TotalBytes: ParseLong(image.Element("TOTALBYTES")?.Value)));
        }

        return list;
    }

    private static string DecodeXml(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        // 微软的 WIM XML 基本都是 UTF-16LE；先按 UTF-16 解，失败再退回 UTF-8
        try
        {
            string utf16 = Encoding.Unicode.GetString(bytes);
            if (utf16.TrimStart().StartsWith('<')) return utf16;
        }
        catch { }

        return Encoding.UTF8.GetString(bytes);
    }

    private static void ReadExactly(Stream stream, byte[] buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read <= 0) throw new EndOfStreamException();
            offset += read;
        }
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim();
    }

    private static int? ParseInt(string? value) =>
        int.TryParse(value?.Trim(), out int result) ? result : null;

    private static long ParseLong(string? value) =>
        long.TryParse(value?.Trim(), out long result) ? result : 0;
}
