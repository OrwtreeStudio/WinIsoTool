using System.Diagnostics;
using DiscUtils;

namespace WinIsoTool;

public static class IsoTools
{
    public static void Extract(DiscFileSystem fs, string destination, Action<int, int, long>? onProgress = null)
    {
        var files = EnumerateFiles(fs, string.Empty).ToList();
        Directory.CreateDirectory(destination);

        int done = 0;
        long bytes = 0;

        foreach (var path in files)
        {
            string relative = path.TrimStart('\\', '/').Replace('\\', '/');
            string target = Path.Combine(destination,
                relative.Replace('/', Path.DirectorySeparatorChar));

            string? dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(ToLongPath(dir));

            using (var input = fs.OpenFile(path, FileMode.Open, FileAccess.Read))
            using (var output = new FileStream(ToLongPath(target), FileMode.Create, FileAccess.Write,
                       FileShare.None, 1 << 20))
            {
                input.CopyTo(output);
                bytes += output.Length;
            }

            done++;
            if (onProgress != null && (done % 100 == 0 || done == files.Count))
                onProgress(done, files.Count, bytes);
        }
    }

    private static IEnumerable<string> EnumerateFiles(DiscFileSystem fs, string directory)
    {
        foreach (var file in fs.GetFiles(directory)) yield return file;
        foreach (var sub in fs.GetDirectories(directory))
            foreach (var file in EnumerateFiles(fs, sub))
                yield return file;
    }

    public static string? FindOscdimg()
    {
        string fileName = OperatingSystem.IsWindows() ? "oscdimg.exe" : "oscdimg";

        string? fromPath = FindOnPath(fileName);
        if (fromPath != null) return fromPath;

        var roots = new[]
        {
            Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramW6432")
        };

        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            foreach (var arch in new[] { "amd64", "x86", "arm64" })
            {
                string candidate = Path.Combine(root!,
                    "Windows Kits", "10", "Assessment and Deployment Kit", "Deployment Tools",
                    arch, "Oscdimg", "oscdimg.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }

        foreach (var local in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, "oscdimg.exe"),
                     Path.Combine(AppContext.BaseDirectory, "tools", "oscdimg.exe")
                 })
        {
            if (File.Exists(local)) return local;
        }

        return null;
    }

    public static void BuildIso(string sourceDir, string outputIso)
    {
        string? oscdimg = FindOscdimg()
            ?? throw new InvalidOperationException(
                "未找到 oscdimg.exe。请安装 Windows ADK（部署工具），或把 oscdimg.exe 放到本程序目录 / tools 子目录下。");

        string biosBoot = Path.Combine(sourceDir, "boot", "etfsboot.com");
        string efiBoot = Path.Combine(sourceDir, "efi", "microsoft", "boot", "efisys.bin");

        bool hasBiosBoot = File.Exists(biosBoot);
        bool hasEfiBoot = File.Exists(efiBoot);

        if (!hasBiosBoot && !hasEfiBoot)
            throw new InvalidOperationException(
                "未找到引导文件（boot\\etfsboot.com 或 efi\\microsoft\\boot\\efisys.bin），" +
                "无法生成可引导 ISO。请确认源文件是完整的 Windows 安装 ISO。");

        var args = new List<string> { "-m", "-o", "-u2", "-udfver102" };

        if (hasBiosBoot && hasEfiBoot)
        {
            // 同时支持 BIOS / UEFI 启动（Win8 及以后常见）
            args.Add($"-bootdata:2#p0,e,b{Quote(biosBoot)}#pEF,e,b{Quote(efiBoot)}");
        }
        else if (hasBiosBoot)
        {
            // 仅有 BIOS 引导文件（Win7 及部分旧镜像）
            args.Add("-b" + Quote(biosBoot));
        }
        else
        {
            // 仅有 UEFI 引导文件
            args.Add($"-bootdata:1#pEF,e,b{Quote(efiBoot)}");
        }

        args.Add(Quote(sourceDir));
        args.Add(Quote(outputIso));

        string? outputDir = Path.GetDirectoryName(outputIso);
        if (!string.IsNullOrEmpty(outputDir)) Directory.CreateDirectory(outputDir);

        Console.WriteLine();
        Console.WriteLine($"调用 oscdimg 生成 ISO: {outputIso}");

        var startInfo = new ProcessStartInfo(oscdimg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            Arguments = string.Join(' ', args)
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 oscdimg");

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        if (!string.IsNullOrWhiteSpace(stdout.Result)) Console.WriteLine(stdout.Result.TrimEnd());
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"oscdimg 执行失败（退出码 {process.ExitCode}）: {stderr.Result.Trim()}");
        }
    }

    private static string? FindOnPath(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path)) return null;

        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim('"'), fileName);
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }

        return null;
    }

    private static string Quote(string value) => $"\"{value}\"";

    private static string ToLongPath(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;
        if (path.Length < 240) return path;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        return path.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;
    }
}
