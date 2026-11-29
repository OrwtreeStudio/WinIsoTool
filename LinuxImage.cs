using System.Text;
using System.Text.RegularExpressions;
using DiscUtils;

namespace WinIsoTool;

public enum LinuxFamily
{
    Ubuntu,
    Kali,
    Debian,
    Other
}

public sealed class LinuxInfo
{
    public required LinuxFamily Family { get; init; }
    public required string Name { get; init; }
    public string? Version { get; init; }
    public string? Codename { get; init; }
    public string? Architecture { get; init; }
    public string? RawInfo { get; init; }
    public bool IsLive { get; init; }

    public string Display => string.Join(' ', new[]
    {
        Name,
        Version,
        string.IsNullOrWhiteSpace(Codename) ? null : $"({Codename})",
        Architecture
    }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public static class LinuxDetector
{
    public static LinuxInfo? Detect(DiscFileSystem fs)
    {
        // 只认 Linux 发行版镜像的典型目录，Windows 镜像不会有这些
        bool isLive = fs.DirectoryExists(@"\casper") || fs.DirectoryExists(@"\live");
        bool hasInstaller = fs.DirectoryExists(@"\isolinux") || fs.DirectoryExists(@"\install");
        bool hasPool = fs.DirectoryExists(@"\pool");
        bool hasDiskInfo = fs.DirectoryExists(@"\.disk");

        if (!isLive && !hasInstaller && !hasPool && !hasDiskInfo)
            return null;

        string raw = ReadText(fs, @"\.disk\info") ?? "";
        string lower = raw.ToLowerInvariant();

        LinuxFamily family = lower switch
        {
            _ when lower.Contains("ubuntu") => LinuxFamily.Ubuntu,
            _ when lower.Contains("kali") => LinuxFamily.Kali,
            _ when lower.Contains("debian") => LinuxFamily.Debian,
            _ => LinuxFamily.Other
        };

        string name = family switch
        {
            LinuxFamily.Ubuntu => "Ubuntu",
            LinuxFamily.Kali => "Kali Linux",
            LinuxFamily.Debian => "Debian",
            _ => isLive ? "Linux Live" : "Linux"
        };

        var versionMatch = Regex.Match(raw, @"(\d+(?:\.\d+){1,2})");
        var codenameMatch = Regex.Match(raw, "\"([^\"]+)\"");

        string? arch = null;
        foreach (var candidate in new[] { "amd64", "x86_64", "arm64", "i386", "armhf" })
        {
            if (lower.Contains(candidate))
            {
                arch = candidate == "x86_64" ? "amd64" : candidate;
                break;
            }
        }

        return new LinuxInfo
        {
            Family = family,
            Name = name,
            Version = versionMatch.Success ? versionMatch.Groups[1].Value : null,
            Codename = codenameMatch.Success ? codenameMatch.Groups[1].Value : null,
            Architecture = arch,
            RawInfo = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim(),
            IsLive = isLive
        };
    }

    public static void Print(LinuxInfo info)
    {
        Console.WriteLine();
        Console.WriteLine("============================================================");
        Console.WriteLine(" Linux ISO 信息");
        Console.WriteLine("============================================================");
        Console.WriteLine($" 发行版    : {info.Name}");
        Console.WriteLine($" 版本      : {info.Version ?? "未知"}");
        Console.WriteLine($" 代号      : {info.Codename ?? "未知"}");
        Console.WriteLine($" 架构      : {info.Architecture ?? "未知"}");
        Console.WriteLine($" 类型      : {(info.IsLive ? "Live 镜像" : "安装镜像")}");
        if (info.RawInfo != null)
            Console.WriteLine($" 标识      : {info.RawInfo}");
        Console.WriteLine("============================================================");
    }

    private static string? ReadText(DiscFileSystem fs, string path)
    {
        try
        {
            if (!fs.FileExists(path)) return null;
            using var stream = fs.OpenFile(path, FileMode.Open, FileAccess.Read);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }
}

public sealed record LinuxCustomizationResult(
    string Hostname, string Username, string Password, bool PasswordIsDefault, IReadOnlyList<string> Files);

public static class LinuxAutoInstall
{
    // "ubuntu" 的 SHA-512 crypt 值；实际密码由 late-commands 用 chpasswd 覆盖
    private const string DefaultUbuntuPasswordHash =
        "$6$exDY1mhS4KUYCE/2$zmn9ToZwTKLhCw.b4/b.ZRTIZM30JZ4QrOQ2aOXJ8yk96xpcCof0kxKwuX1kqMXBhx3XZRuL1GkA2nMoFCRM0";

    /// <summary>生成自动安装配置（主机名/账户/密码/软件包），返回结果与生成的文件</summary>
    public static LinuxCustomizationResult Generate(
        string isoPath, LinuxInfo info, IReadOnlyList<string> packages, string? outputDir,
        string? hostname = null, string? username = null, string? password = null)
    {
        string host = SanitizeHost(hostname) ?? DefaultHost(info);
        string user = SanitizeUser(username) ?? host;
        bool passwordIsDefault = string.IsNullOrEmpty(password);
        string pwd = passwordIsDefault ? user : password!;

        string dir = outputDir != null
            ? Path.GetFullPath(outputDir)
            : Path.Combine(Path.GetDirectoryName(isoPath) ?? "",
                Path.GetFileNameWithoutExtension(isoPath) + "-linux");

        Directory.CreateDirectory(dir);
        var utf8 = new UTF8Encoding(false);
        var files = new List<string>();

        if (info.Family == LinuxFamily.Ubuntu)
        {
            string autoinstallDir = Path.Combine(dir, "autoinstall");
            Directory.CreateDirectory(autoinstallDir);

            string userData = Path.Combine(autoinstallDir, "user-data");
            File.WriteAllText(userData, BuildUbuntuUserData(packages, host, user, pwd), utf8);
            files.Add(userData);

            string metaData = Path.Combine(autoinstallDir, "meta-data");
            File.WriteAllText(metaData, BuildUbuntuMetaData(host), utf8);
            files.Add(metaData);
        }
        else
        {
            string preseed = Path.Combine(dir, "preseed.cfg");
            File.WriteAllText(preseed, BuildPreseed(packages, host, user, pwd), utf8);
            files.Add(preseed);
        }

        return new LinuxCustomizationResult(host, user, pwd, passwordIsDefault, files);
    }

    /// <summary>启动时需要附加的内核参数说明</summary>
    public static string Instruction(LinuxInfo info) => info.Family == LinuxFamily.Ubuntu
        ? "把 autoinstall 文件夹放到 ISO 根目录后，启动参数追加：autoinstall ds=nocloud;s=/cdrom/autoinstall/"
        : "把 preseed.cfg 放到 ISO 根目录后，启动参数追加：auto=true priority=critical preseed/file=/cdrom/preseed.cfg";

    private static string BuildUbuntuUserData(
        IReadOnlyList<string> packages, string host, string user, string password)
    {
        var sb = new StringBuilder();
        sb.AppendLine("#cloud-config");
        sb.AppendLine("autoinstall:");
        sb.AppendLine("  version: 1");
        sb.AppendLine("  locale: zh_CN.UTF-8");
        sb.AppendLine("  keyboard:");
        sb.AppendLine("    layout: us");
        sb.AppendLine("  identity:");
        sb.AppendLine($"    hostname: {host}");
        sb.AppendLine($"    username: {user}");
        sb.AppendLine($"    password: \"{DefaultUbuntuPasswordHash}\"");
        sb.AppendLine("  ssh:");
        sb.AppendLine("    install-server: true");

        if (packages.Count == 0)
        {
            sb.AppendLine("  packages: []");
        }
        else
        {
            sb.AppendLine("  packages:");
            foreach (var package in packages)
                sb.AppendLine("    - " + package);
        }

        // 用 base64 传账户密码，避免引号/特殊字符破坏 YAML 与 shell
        string credential = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));
        sb.AppendLine("  late-commands:");
        sb.AppendLine(
            $"    - curtin in-target --target=/target -- bash -c \"echo {credential} | base64 -d | chpasswd\"");
        sb.AppendLine("  shutdown: reboot");
        return sb.ToString();
    }

    private static string BuildUbuntuMetaData(string host) =>
        "instance-id: winisotool-autoinstall" + Environment.NewLine +
        $"local-hostname: {host}" + Environment.NewLine;

    private static string BuildPreseed(
        IReadOnlyList<string> packages, string host, string user, string password)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Kali / Debian preseed —— 由 WinIsoTool 生成");
        sb.AppendLine("# 全自动安装：语言、账户、分区、时区、引导均已预置，无需人工交互");
        sb.AppendLine("d-i debian-installer/locale string en_US.UTF-8");
        sb.AppendLine("d-i keyboard-configuration/xkb-keymap select us");
        sb.AppendLine("d-i netcfg/choose_interface select auto");
        sb.AppendLine($"d-i netcfg/get_hostname string {host}");
        sb.AppendLine($"d-i netcfg/hostname string {host}");
        sb.AppendLine("d-i netcfg/get_domain string localdomain");
        sb.AppendLine("d-i hw-detect/load_firmware boolean true");
        sb.AppendLine();
        sb.AppendLine("# 账户：root 与普通用户使用同一个自定义密码");
        sb.AppendLine("d-i passwd/root-login boolean true");
        sb.AppendLine($"d-i passwd/root-password password {password}");
        sb.AppendLine($"d-i passwd/root-password-again password {password}");
        sb.AppendLine($"d-i passwd/user-fullname string {user}");
        sb.AppendLine($"d-i passwd/username string {user}");
        sb.AppendLine($"d-i passwd/user-password password {password}");
        sb.AppendLine($"d-i passwd/user-password-again password {password}");
        sb.AppendLine();
        sb.AppendLine("# 时钟");
        sb.AppendLine("d-i clock-setup/utc boolean true");
        sb.AppendLine("d-i time/zone string Asia/Shanghai");
        sb.AppendLine("d-i clock-setup/ntp boolean true");
        sb.AppendLine();
        sb.AppendLine("# 分区：整盘自动分区（会清空目标磁盘）");
        sb.AppendLine("d-i partman-auto/method string regular");
        sb.AppendLine("d-i partman-auto/choose_recipe select atomic");
        sb.AppendLine("d-i partman-partitioning/confirm_write_new_label boolean true");
        sb.AppendLine("d-i partman/choose_partition select finish");
        sb.AppendLine("d-i partman/confirm boolean true");
        sb.AppendLine("d-i partman/confirm_nooverwrite boolean true");
        sb.AppendLine();
        sb.AppendLine("# 引导");
        sb.AppendLine("d-i grub-installer/only_debian boolean true");
        sb.AppendLine("d-i grub-installer/bootdev string default");
        sb.AppendLine();
        sb.AppendLine("# 软件包");
        sb.AppendLine("tasksel tasksel/first multiselect standard");
        sb.AppendLine("d-i pkgsel/include string " + string.Join(' ', packages));
        sb.AppendLine("d-i pkgsel/upgrade select none");
        sb.AppendLine("d-i pkgsel/update-policy select none");
        sb.AppendLine("d-i finish-install/reboot_in_progress note");
        return sb.ToString();
    }

    private static string DefaultHost(LinuxInfo info) => info.Family switch
    {
        LinuxFamily.Ubuntu => "ubuntu",
        LinuxFamily.Kali => "kali",
        LinuxFamily.Debian => "debian",
        _ => "linux"
    };

    private static string? SanitizeHost(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string cleaned = new string(value.Trim().ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '.').ToArray()).Trim('-', '.');
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string? SanitizeUser(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string cleaned = new string(value.Trim().ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray()).Trim('-', '_');
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>把逗号/空格/分号分隔的软件包串拆成列表，只保留合法字符</summary>
    public static List<string> ParsePackages(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<string>();

        return raw
            .Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => new string(p.Where(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '+' or '-').ToArray()))
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
