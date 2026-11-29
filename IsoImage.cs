using DiscUtils;
using DiscUtils.Iso9660;
using DiscUtils.Udf;

namespace WinIsoTool;

public sealed class IsoImage : IDisposable
{
    private readonly FileStream _stream;

    public DiscFileSystem Fs { get; }
    public string Path { get; }
    public bool IsUdf { get; }

    private IsoImage(string path, FileStream stream, DiscFileSystem fs, bool isUdf)
    {
        Path = path;
        _stream = stream;
        Fs = fs;
        IsUdf = isUdf;
    }

    public static IsoImage Open(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);

        try
        {
            var udf = new UdfReader(stream);
            return new IsoImage(path, stream, udf, true);
        }
        catch
        {
            stream.Position = 0;
        }

        try
        {
            var iso = new CDReader(stream, true, true);
            return new IsoImage(path, stream, iso, false);
        }
        catch
        {
            stream.Dispose();
            throw new InvalidDataException("无法识别这个 ISO 文件（既不是 UDF 也不是 ISO9660 格式）：" + path);
        }
    }

    public void Dispose()
    {
        try { Fs.Dispose(); } catch { }
        _stream.Dispose();
    }
}
