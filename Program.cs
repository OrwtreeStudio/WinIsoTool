using System.Diagnostics;
using System.Text;

namespace WinIsoTool;

public static class Program
{
    // Microsoft Learn 上的 Windows ADK 下载页（会按浏览器语言自动跳转）
    private const string AdkDownloadUrl = "https://learn.microsoft.com/windows-hardware/get-started/adk-install";

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        // 首次启动时打开 ADK 下载页，便于用户安装 oscdimg.exe（部署工具）
        TryOpenAdkDownloadOnFirstRun();

        try
        {
            var options = CliOptions.Parse(args);
            if (options.Help)
            {
                PrintUsage();
                return 0;
            }

            if (args.Length == 0)
            {
                PrintUsage();
                return 1;
            }

            Run(options);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine("错误: " + ex.Message);
            return 1;
        }
    }

    private static void Run(CliOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.IsoPath))
            throw new ArgumentException("请指定 ISO 文件路径。用 --help 查看用法。");

        string isoPath = Path.GetFullPath(options.IsoPath);
        if (!File.Exists(isoPath)) throw new FileNotFoundException($"找不到 ISO 文件: {isoPath}");

        if (string.IsNullOrWhiteSpace(options.SecondIsoPath))
        {
            RunSingle(options, isoPath);
            return;
        }

        RunDual(options, isoPath);
    }

    // 双系统：规划顺序后依次处理（合并模式只处理第一个 ISO）
    private static void RunDual(CliOptions options, string firstIso)
    {
        string secondIso = Path.GetFullPath(options.SecondIsoPath!);
        if (!File.Exists(secondIso))
            throw new FileNotFoundException($"找不到第二个 ISO 文件: {secondIso}");
        if (string.Equals(firstIso, secondIso, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("两个 ISO 不能是同一个文件。");

        var plan = DualIso.Plan(firstIso, secondIso, options.Merge, options.WindowsFirst);

        if (options.Merge && !plan.Merged)
            Console.WriteLine("注意: --merge 只对两个 Windows ISO 生效，本次改为分别配置。");

        Console.WriteLine();
        Console.WriteLine("============================================================");
        Console.WriteLine(plan.Merged ? " 双系统：合并两个 Windows 镜像为一个安装 ISO" : " 双系统：分别配置并输出");
        Console.WriteLine("============================================================");
        foreach (var step in plan.Steps)
        {
            string kind = step.IsLinux ? "Linux" : step.MergeSecond ? "Windows（追加合并）" : "Windows";
            Console.WriteLine($"  · {kind}: {step.IsoPath}");
        }
        Console.WriteLine("============================================================");

        foreach (var step in plan.Steps)
        {
            string? output = step.MergeSecond
                ? DualIso.SuggestMergedOutput(step.IsoPath)
                : step.IsLinux ? null : DualIso.SuggestWindowsOutput(step.IsoPath);

            RunSingle(options, step.IsoPath, output,
                step.IsLinux, step.MergeSecond ? plan.MergeSourceIso : null);
        }

        Console.WriteLine();
        Console.WriteLine(DualIso.BootGuide);
    }

    private static void RunSingle(CliOptions options, string isoPath,
        string? windowsOutput = null, bool forceLinuxGenerate = false, string? mergeSecondIso = null)
    {
        using var iso = IsoImage.Open(isoPath);

        // 先判断是否 Linux 镜像，走 Linux 分支
        var linux = LinuxDetector.Detect(iso.Fs);
        if (linux != null)
        {
            RunLinux(iso, linux, options, forceLinuxGenerate);
            return;
        }

        var info = IsoInspector.Inspect(iso, options.Language);
        IsoInspector.Print(info);

        // 合并时索引按合并后的映像列表校验，这里先跳过
        if (mergeSecondIso == null
            && info.Wim is { Images.Count: > 0 } && options.ImageIndex > info.Wim.Images.Count)
            throw new ArgumentException(
                $"映像索引 {options.ImageIndex} 不存在，可选范围 1..{info.Wim.Images.Count}");

        bool needPatch = options.UnlockOobe || options.DiskSpec != null
                         || options.PatchOutput != null || options.StartRun
                         || options.HasBranding || options.DisableWindowsUpdate != null
                         || !string.IsNullOrWhiteSpace(options.ProductKey)
                         || !string.IsNullOrWhiteSpace(options.KmsHost)
                         // 双系统模式下始终生成 ISO
                         || windowsOutput != null || mergeSecondIso != null;

        if (options.ExtractDir != null)
            ExtractTo(iso, options.ExtractDir);

        if (needPatch)
            Patch(options, iso, info, isoPath, windowsOutput, mergeSecondIso);
        else if (options.ExtractDir == null)
            Console.WriteLine("\n只读取了版本信息。加上 --unlockoobe、--disk 或 --patch 后会生成新的 ISO。");
    }

    // Linux 镜像：读取信息、可选解压、生成预装软件包的自动安装配置
    private static void RunLinux(IsoImage iso, LinuxInfo linux, CliOptions options,
        bool forceGenerate = false)
    {
        LinuxDetector.Print(linux);

        if (options.ExtractDir != null)
            ExtractTo(iso, options.ExtractDir);

        var packages = LinuxAutoInstall.ParsePackages(options.LinuxPackages);
        bool customize = forceGenerate || packages.Count > 0
            || options.LinuxHostname != null || options.LinuxUser != null || options.LinuxPassword != null;

        if (!customize)
        {
            Console.WriteLine("\n这是 Linux 镜像。可用 --linux-packages \"vim htop curl\" 生成自动安装配置，");
            Console.WriteLine("并可用 --linux-hostname / --linux-user / --linux-password 自定义主机名、账户和密码。");
            return;
        }

        var result = LinuxAutoInstall.Generate(
            iso.Path, linux, packages, options.LinuxOut,
            options.LinuxHostname, options.LinuxUser, options.LinuxPassword);

        Console.WriteLine();
        Console.WriteLine($"已生成自动安装配置（预装 {packages.Count} 个软件包）");
        Console.WriteLine($"  主机名: {result.Hostname}");
        Console.WriteLine($"  用户名: {result.Username}");
        Console.WriteLine($"  密码  : {(result.PasswordIsDefault ? $"未指定，使用 {result.Password}" : "已自定义")}");
        foreach (var file in result.Files)
            Console.WriteLine("  " + file);
        Console.WriteLine();
        Console.WriteLine("使用方法：" + LinuxAutoInstall.Instruction(linux));
        if (linux.Family == LinuxFamily.RedHat)
            Console.WriteLine("注意：Kickstart 使用 autopart 整盘自动分区，安装会清空目标磁盘。");
        else if (linux.Family != LinuxFamily.Ubuntu)
            Console.WriteLine("注意：preseed 采用整盘自动分区，安装会清空目标磁盘。");
    }

    private static void ExtractTo(IsoImage iso, string destination)
    {
        string dest = Path.GetFullPath(destination);
        Console.WriteLine($"\n开始解压到: {dest}");

        var stopwatch = Stopwatch.StartNew();
        IsoTools.Extract(iso.Fs, dest,
            (done, total, bytes) =>
                Console.Write($"\r  已解压 {done}/{total} 个文件，{IsoInspector.FormatSize(bytes)}      "));
        Console.WriteLine();
        Console.WriteLine($"解压完成，用时 {stopwatch.Elapsed.TotalSeconds:F1} 秒");
    }

    private static void Patch(CliOptions options, IsoImage iso, IsoInfo info, string isoPath,
        string? outputOverride = null, string? mergeSecondIso = null)
    {
        string output = outputOverride != null
            ? Path.GetFullPath(outputOverride)
            : options.PatchOutput != null
                ? Path.GetFullPath(options.PatchOutput)
                : Path.Combine(Path.GetDirectoryName(isoPath)!,
                    Path.GetFileNameWithoutExtension(isoPath) + "-custom.iso");

        if (string.Equals(output, isoPath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("输出 ISO 不能与源 ISO 相同");

        var partitions = options.DiskSpec != null
            ? UnattendBuilder.ParseDiskSpec(options.DiskSpec)
            : null;

        // 校验首次登录运行程序存在
        string? startRunSource = options.StartRunSourcePath;
        if (startRunSource != null)
        {
            startRunSource = Path.GetFullPath(startRunSource);
            if (!File.Exists(startRunSource))
                throw new FileNotFoundException($"找不到首次登录运行的程序: {startRunSource}");
        }

        string architecture = WindowsBuild.ToUnattendArchitecture(
            info.Wim?.Images.FirstOrDefault()?.Architecture);
        string language = options.Language ?? info.Language ?? "zh-CN";
        var image = info.ImageAt(options.ImageIndex);

        Console.WriteLine();
        Console.WriteLine("将要执行的操作:");
        if (options.UnlockOobe)
            Console.WriteLine("  · 解锁 OOBE：跳过联网/微软账户页面，写入 BypassNRO，自动创建本地管理员账户");
        if (partitions != null)
            Console.WriteLine($"  · 自定义分区：{UnattendBuilder.DescribeDisk(partitions)}（安装时会清空整块磁盘）");
        if (image != null)
            Console.WriteLine($"  · 安装映像：索引 {options.ImageIndex} - {image.Name}");
        if (startRunSource != null)
            Console.WriteLine($"  · 首次登录运行：{Path.GetFileName(startRunSource)}");
        if (!string.IsNullOrWhiteSpace(options.ProductName))
            Console.WriteLine($"  · winver 名称：{options.ProductName}");
        if (!string.IsNullOrWhiteSpace(options.Manufacturer) || !string.IsNullOrWhiteSpace(options.Model))
            Console.WriteLine($"  · 制造商信息：{options.Manufacturer ?? "(未改)"} / {options.Model ?? "(未改)"}"
                              + (string.IsNullOrWhiteSpace(options.SupportUrl) ? "" : $" / {options.SupportUrl}"));
        if (options.DisableWindowsUpdate == true)
            Console.WriteLine("  · Windows Update：禁用自动更新（写入 NoAutoUpdate=1 策略）");
        else if (options.DisableWindowsUpdate == false)
            Console.WriteLine("  · Windows Update：恢复自动更新（删除 AU 策略）");
        if (!string.IsNullOrWhiteSpace(options.ProductKey))
            Console.WriteLine($"  · 自动激活：安装时输入产品密钥 {MaskKey(options.ProductKey)}");
        if (!string.IsNullOrWhiteSpace(options.KmsHost))
            Console.WriteLine($"  · KMS 服务器：{options.KmsHost}:{options.KmsPort}（首次登录时自动 /ato）");
        if (!options.UnlockOobe && partitions == null && startRunSource == null
            && !options.HasBranding && options.DisableWindowsUpdate == null
            && string.IsNullOrWhiteSpace(options.ProductKey)
            && string.IsNullOrWhiteSpace(options.KmsHost))
            Console.WriteLine("  · 仅写入自动安装应答文件（autounattend.xml）");
        Console.WriteLine($"  · 输出 ISO：{output}");

        if (IsoTools.FindOscdimg() == null)
            throw new InvalidOperationException(
                "未找到 oscdimg.exe，无法重新打包 ISO。请安装 Windows ADK 的“部署工具”，" +
                "或把 oscdimg.exe 放到本程序目录 / tools 子目录下。");

        string workDir = options.WorkDir != null
            ? Path.GetFullPath(options.WorkDir)
            : Path.Combine(Path.GetTempPath(), "WinIsoTool", DateTime.Now.ToString("yyyyMMdd-HHmmss"));

        try
        {
            Console.WriteLine($"\n工作目录: {workDir}");
            Console.WriteLine("正在解压 ISO（视磁盘速度可能需要数分钟）...");

            var stopwatch = Stopwatch.StartNew();
            IsoTools.Extract(iso.Fs, workDir,
                (done, total, bytes) =>
                    Console.Write($"\r  已解压 {done}/{total} 个文件，{IsoInspector.FormatSize(bytes)}      "));
            Console.WriteLine();
            Console.WriteLine($"解压完成，用时 {stopwatch.Elapsed.TotalSeconds:F1} 秒");

            string sourcesDir = Path.Combine(workDir, "sources");

            // 双系统合并：把第二个 ISO 的 install.wim 全部映像追加到第一个 ISO 的 install.wim
            if (mergeSecondIso != null)
            {
                string hostWimName = Path.GetFileName(info.InstallImagePath ?? "install.wim");
                string hostWim = Path.Combine(sourcesDir, hostWimName);

                if (hostWimName.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "第一个 ISO 使用 install.esd，无法作为合并目标。请使用 install.wim 格式的镜像。");
                if (!File.Exists(hostWim))
                    throw new InvalidOperationException("第一个 ISO 中没有 install.wim，无法合并第二个 ISO。");

                Console.WriteLine();
                Console.WriteLine("开始合并第二个 ISO 的安装映像（DISM /Export-Image）...");

                using var secondIso = IsoImage.Open(mergeSecondIso);
                var secondInfo = IsoInspector.Inspect(secondIso, options.Language);
                IsoInspector.Print(secondInfo);

                if (secondInfo.PrimaryBuild != null && info.PrimaryBuild != null
                    && secondInfo.PrimaryBuild != info.PrimaryBuild)
                    Console.WriteLine("警告: 两个 ISO 的 Windows 版本不同，合并后引导以第一个 ISO 为准，可能需要额外测试。");

                int added = DualIso.AppendWindowsImages(secondIso, secondInfo, hostWim,
                    message => Console.WriteLine("  " + message));
                int total = DualIso.GetImageCount(hostWim);

                Console.WriteLine($"合并完成：追加 {added} 个映像，合并后共 {total} 个映像（索引 1..{total}）。");
                Console.WriteLine("安装时请在映像列表中选择要安装的系统。");

                if (options.ImageIndex > total)
                    throw new ArgumentException($"映像索引 {options.ImageIndex} 超出合并后的范围 1..{total}");
            }

            // 把附加程序放进 sources\$OEM$\$1\WinIsoTool，安装时会被复制到系统盘 C:\WinIsoTool
            string? startRunTarget = null;
            if (startRunSource != null)
            {
                string fileName = Path.GetFileName(startRunSource);
                string oemDir = Path.Combine(sourcesDir, "$OEM$", "$1", "WinIsoTool");
                Directory.CreateDirectory(oemDir);
                File.Copy(startRunSource, Path.Combine(oemDir, fileName), overwrite: true);
                startRunTarget = @"C:\WinIsoTool\" + fileName;
                Console.WriteLine($"已加入首次登录运行程序: {fileName} → {startRunTarget}");
            }

            string unattend = UnattendBuilder.Build(new UnattendOptions
            {
                UnlockOobe = options.UnlockOobe,
                Architecture = architecture,
                Language = language,
                ImageIndex = options.ImageIndex,
                DiskSpec = options.DiskSpec,
                AccountName = options.AccountName,
                AccountPassword = options.AccountPassword,
                ComputerName = options.ComputerName,
                StartRunPath = startRunTarget,
                StartRunIsBat = options.StartRunBat != null,
                ProductName = options.ProductName,
                Manufacturer = options.Manufacturer,
                Model = options.Model,
                SupportUrl = options.SupportUrl,
                DisableWindowsUpdate = options.DisableWindowsUpdate,
                ProductKey = options.ProductKey,
                KmsHost = options.KmsHost,
                KmsPort = options.KmsPort,
                BuildNumber = info.PrimaryBuild
            });

            var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(Path.Combine(workDir, "autounattend.xml"), unattend, utf8Bom);

            if (Directory.Exists(sourcesDir))
                File.WriteAllText(Path.Combine(sourcesDir, "autounattend.xml"), unattend, utf8Bom);

            Console.WriteLine("已写入 autounattend.xml");

            IsoTools.BuildIso(workDir, output);

            if (File.Exists(output))
                Console.WriteLine($"\n完成: {output}  ({IsoInspector.FormatSize(new FileInfo(output).Length)})");
        }
        finally
        {
            if (options.KeepWork)
            {
                Console.WriteLine($"工作目录已保留: {workDir}");
            }
            else
            {
                try
                {
                    if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"清理工作目录失败: {ex.Message}");
                }
            }
        }
    }

    // 检测是否首次运行：若标记文件不存在，则打开 ADK 下载页并写入标记
    private static void TryOpenAdkDownloadOnFirstRun()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinIsoTool");
            Directory.CreateDirectory(dir);

            // 标记文件：存在即表示已在首次启动时打开过下载页
            string marker = Path.Combine(dir, ".adk-download-opened");
            if (File.Exists(marker)) return;

            Console.WriteLine("首次启动：正在浏览器中打开 Windows ADK 下载页...");
            Console.WriteLine($"  {AdkDownloadUrl}");
            Console.WriteLine("  请下载并安装“部署工具”（包含 oscdimg.exe），完成后重新运行本程序。");
            Console.WriteLine();

            OpenInBrowser(AdkDownloadUrl);

            // 成功拉起浏览器后写入标记，避免下次再弹
            File.WriteAllText(marker, DateTimeOffset.Now.ToString("O"));
        }
        catch (Exception ex)
        {
            // 打开浏览器失败不影响主流程，给出手动地址提示
            Console.WriteLine("提示：无法自动打开浏览器，请手动访问以下地址下载 Windows ADK：");
            Console.WriteLine($"  {AdkDownloadUrl}");
            Console.WriteLine($"  原因: {ex.Message}");
            Console.WriteLine();
        }
    }

    // 用系统默认浏览器打开指定 URL
    private static void OpenInBrowser(string url)
    {
        var psi = new ProcessStartInfo(url) { UseShellExecute = true };
        Process.Start(psi);
    }

    // 只显示密钥首尾各 5 位，避免日志/截图泄露完整密钥
    private static string MaskKey(string key) =>
        key.Length <= 10 ? key : $"{key[..5]}-*****-*****-*****-{key[^5..]}";

    private static void PrintUsage()
    {
        Console.WriteLine("WinIsoTool - Windows ISO 处理工具");
        Console.WriteLine("支持 Windows 7 / 8 / 8.1 / 10 / 11 安装镜像（Win7 / 8 需 install.wim）。");
        Console.WriteLine();
        Console.WriteLine("用法:");
        Console.WriteLine("  WinIsoTool.exe <ISO 文件> [选项]");
        Console.WriteLine();
        Console.WriteLine("选项:");
        Console.WriteLine("  --unlockoobe             解锁 OOBE：跳过联网/微软账户，自动创建本地管理员账户");
        Console.WriteLine("  --disk <布局>            自定义分区，例如 \"EFI:300,MSR:16,WIN:rest\"");
        Console.WriteLine("                           类型: EFI / MSR / WIN / DATA；大小单位 MB，rest 表示剩余空间");
        Console.WriteLine("  --patch <输出.iso>       指定输出 ISO 路径（默认 <原文件名>-custom.iso）");
        Console.WriteLine("  --extract <目录>         解压 ISO 内容到指定目录");
        Console.WriteLine("  --index <N>              选择安装映像索引（默认 1，见上方列表）");
        Console.WriteLine("  --account <用户名>       自动创建的本地账户名（默认 User）");
        Console.WriteLine("  --password <密码>        本地账户密码（默认空密码）");
        Console.WriteLine("  --computer-name <名称>   计算机名（默认随机）");
        Console.WriteLine("  --lang <语言>            系统语言（默认从 ISO 读取，例如 zh-CN）");
        Console.WriteLine("  --work <目录>            指定临时工作目录");
        Console.WriteLine("  --keep-work              保留临时工作目录，便于检查");
        Console.WriteLine("  --startrun               启用“首次登录运行程序”（需配合 --exe 或 --bat）");
        Console.WriteLine("  --exe <exe路径>          首次登录时运行的 exe（会打包进 ISO，复制到 C:\\WinIsoTool）");
        Console.WriteLine("  --bat <bat路径>          首次登录时运行的 bat（会打包进 ISO，复制到 C:\\WinIsoTool）");
        Console.WriteLine("  --productname <名称>     自定义 winver 显示的系统名称，例如 \"Windows 11 Pro\"");
        Console.WriteLine("  --manufacturer <制造商>  自定义 OEM 制造商（设置 → 系统 → 关于）");
        Console.WriteLine("  --model <型号>           自定义 OEM 型号");
        Console.WriteLine("  --support-url <URL>      自定义 OEM 支持网址");
        Console.WriteLine("  --disableupdate          禁用 Windows 自动更新（写入 NoAutoUpdate 策略）");
        Console.WriteLine("  --enableupdate           恢复 Windows 自动更新（删除 AU 策略）");
        Console.WriteLine("  --productkey <密钥>      安装时自动输入正版产品密钥（零售/MAK/KMS 客户端密钥）");
        Console.WriteLine("  --kms-server <host:端口> 指定企业 KMS 服务器，首次登录时自动激活（默认端口 1688）");
        Console.WriteLine("  --linux-packages <列表>  Linux 镜像：生成自动安装配置并预装软件包（空格/逗号分隔）");
        Console.WriteLine("  --linux-out <目录>       Linux 自动安装配置的输出目录（默认 <ISO名>-linux）");
        Console.WriteLine("  --linux-hostname <名>    Linux 安装后的主机名");
        Console.WriteLine("  --linux-user <用户名>    Linux 普通账户名（root 密码同时设为该密码）");
        Console.WriteLine("  --linux-password <密码>  Linux 账户密码（不填则默认与用户名相同）");
        Console.WriteLine("  --second-iso <ISO>       双系统：第二个 ISO 文件");
        Console.WriteLine("  --merge                  两个 Windows ISO 合并为一个安装 ISO（把第二个的映像追加到第一个）");
        Console.WriteLine("  --windows-first          Linux + Windows 双系统时优先配置 Windows（默认先配置 Linux）");
        Console.WriteLine("  -h, --help               显示本帮助");
        Console.WriteLine();
        Console.WriteLine("示例:");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --unlockoobe");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --unlockoobe --disk \"EFI:300,MSR:16,WIN:153600,DATA:rest\"");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --startrun --exe D:\\tools\\setup.exe");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --startrun --bat D:\\tools\\init.bat");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --productname \"Windows 11 Pro\" --manufacturer \"MyPC\" --model \"X1\"");
        Console.WriteLine("  WinIsoTool.exe D:\\Win11.iso --second-iso D:\\Win10.iso --merge --unlockoobe");
        Console.WriteLine("  WinIsoTool.exe D:\\ubuntu.iso --second-iso D:\\Win11.iso --linux-hostname pc --unlockoobe");
    }
}
