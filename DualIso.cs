using System.Diagnostics;
using System.Text.RegularExpressions;

namespace WinIsoTool;

/// <summary>双系统处理中的一个步骤：要处理的 ISO、是否为 Linux、是否需要把第二个 ISO 合并进来</summary>
public sealed record DualStep(string IsoPath, bool IsLinux, bool MergeSecond);

/// <summary>双系统的处理计划。Merged 为 true 时 Steps 只有一个合并步骤</summary>
public sealed record DualPlan(IReadOnlyList<DualStep> Steps, bool Merged, string? MergeSourceIso);

public static class DualIso
{
    /// <summary>开机选择系统的说明（2A：只用主板 UEFI 启动菜单，不安装第三方引导器）</summary>
    public static string BootGuide =>
        "双系统启动说明（使用主板 UEFI 启动菜单，不安装 rEFInd / GRUB）：" + Environment.NewLine +
        "  1. 两个系统安装时都会在 EFI 系统分区写入各自的启动项（Windows Boot Manager / Linux 引导）。" + Environment.NewLine +
        "  2. 开机时按 F12（或主板对应的启动菜单键）打开启动菜单，选择要进入的系统。" + Environment.NewLine +
        "  3. 需要修改默认系统时，进入 BIOS/UEFI 设置调整启动顺序即可。";

    /// <summary>判断 ISO 是否为 Linux 镜像</summary>
    public static bool IsLinuxIso(string isoPath)
    {
        using var iso = IsoImage.Open(isoPath);
        return LinuxDetector.Detect(iso.Fs) != null;
    }

    /// <summary>
    /// 规划双系统处理顺序：
    /// - 两个 Windows：合并时只处理第一个（追加第二个的映像），否则依次配置两个；
    /// - Linux + Windows：默认先 Linux 后 Windows，windowsFirst 时交换；
    /// - 两个 Linux：暂不支持。
    /// </summary>
    public static DualPlan Plan(string firstIso, string secondIso, bool merge, bool windowsFirst)
    {
        bool firstLinux = IsLinuxIso(firstIso);
        bool secondLinux = IsLinuxIso(secondIso);

        if (firstLinux && secondLinux)
            throw new ArgumentException("两个都是 Linux 镜像，暂不支持双系统融合。");

        if (!firstLinux && !secondLinux)
        {
            // 两个 Windows：可以合并成一个安装 ISO，也可以分别配置
            if (merge)
                return new DualPlan(new[] { new DualStep(firstIso, false, true) }, true, secondIso);

            return new DualPlan(new[]
            {
                new DualStep(firstIso, false, false),
                new DualStep(secondIso, false, false)
            }, false, null);
        }

        string windowsIso = firstLinux ? secondIso : firstIso;
        string linuxIso = firstLinux ? firstIso : secondIso;

        var steps = windowsFirst
            ? new[] { new DualStep(windowsIso, false, false), new DualStep(linuxIso, true, false) }
            : new[] { new DualStep(linuxIso, true, false), new DualStep(windowsIso, false, false) };

        return new DualPlan(steps, false, null);
    }

    public static string SuggestWindowsOutput(string isoPath) =>
        Path.Combine(Path.GetDirectoryName(isoPath) ?? "",
            Path.GetFileNameWithoutExtension(isoPath) + "-windows.iso");

    public static string SuggestMergedOutput(string isoPath) =>
        Path.Combine(Path.GetDirectoryName(isoPath) ?? "",
            Path.GetFileNameWithoutExtension(isoPath) + "-merged.iso");

    /// <summary>
    /// 用 DISM /Export-Image 把第二个 Windows 镜像的全部映像追加到目标 install.wim。
    /// 返回追加的映像数量。需要管理员权限。
    /// </summary>
    public static int AppendWindowsImages(
        IsoImage sourceIso, IsoInfo sourceInfo, string targetWim, Action<string> log)
    {
        string? imagePath = sourceInfo.InstallImagePath;
        if (string.IsNullOrWhiteSpace(imagePath))
            throw new InvalidDataException("第二个 ISO 中未找到 sources\\install.wim 或 install.esd。");
        if (imagePath.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "第二个 ISO 使用的是 install.esd，无法追加到目标 WIM（ESD 不支持 DISM /Export-Image 追加）。" +
                "请改用 install.wim 格式的 Windows 镜像。");

        string tempDir = Path.Combine(Path.GetTempPath(), "WinIsoTool",
            "merge-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(tempDir);
        string guestWim = Path.Combine(tempDir, "install.wim");

        try
        {
            log("正在从第二个 ISO 提取 install.wim …");
            using (var input = sourceIso.Fs.OpenFile(imagePath, FileMode.Open, FileAccess.Read))
            using (var output = new FileStream(guestWim, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                input.CopyTo(output);
            }
            log($"已提取 install.wim（{IsoInspector.FormatSize(new FileInfo(guestWim).Length)}）");

            int sourceCount = GetImageCount(guestWim);
            log($"第二个 ISO 共 {sourceCount} 个映像，开始追加到目标 WIM（需要管理员权限）…");

            for (int index = 1; index <= sourceCount; index++)
            {
                log($"  追加映像 {index}/{sourceCount} …");
                RunDism(new[]
                {
                    "/English",
                    "/Export-Image",
                    "/SourceImageFile:" + guestWim,
                    "/SourceIndex:" + index,
                    "/DestinationImageFile:" + targetWim
                });
            }

            return sourceCount;
        }
        finally
        {
            try { if (File.Exists(guestWim)) File.Delete(guestWim); } catch { }
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    /// <summary>用 DISM 读取 WIM 中的映像数量</summary>
    public static int GetImageCount(string wimPath)
    {
        string output = RunDism(new[] { "/English", "/Get-WimInfo", "/WimFile:" + wimPath });
        var matches = Regex.Matches(output, @"(?m)^\s*Index\s*:\s*(\d+)");
        if (matches.Count == 0)
            throw new InvalidOperationException("无法读取 WIM 映像列表，DISM 输出：\n" + output.Trim());
        return matches.Count;
    }

    private static string RunDism(IEnumerable<string> arguments)
    {
        string dism = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), "Dism.exe");
        if (!File.Exists(dism)) dism = "dism.exe";

        var psi = new ProcessStartInfo(dism)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) psi.ArgumentList.Add(argument);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("无法启动 DISM。");

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            string detail = string.Join(Environment.NewLine,
                new[] { stdout.Trim(), stderr.Trim() }.Where(s => s.Length > 0));
            throw new InvalidOperationException(
                $"DISM 执行失败（退出码 {process.ExitCode}）。请以管理员身份运行，并确认镜像是 install.wim。\n{detail}");
        }

        return stdout;
    }
}
