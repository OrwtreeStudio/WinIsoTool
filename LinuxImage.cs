using System.Text;
using System.Text.RegularExpressions;
using DiscUtils;

namespace WinIsoTool;

public enum LinuxFamily
{
    Ubuntu,
    Kali,
    Debian,
    RedHat,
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
        // Ubuntu 用 .disk/info，CentOS / RHEL / Fedora 等用 .discinfo 或 .treeinfo
        string? diskInfo = ReadText(fs, @"\.disk\info");
        string? discInfo = ReadText(fs, @"\.discinfo");
        string? treeInfo = ReadText(fs, @"\.treeinfo");
        string? isolinuxCfg = ReadText(fs, @"\isolinux\isolinux.cfg");
        string? grubCfg = ReadText(fs, @"\EFI\BOOT\grub.cfg")
                          ?? ReadText(fs, @"\boot\grub2\grub.cfg");

        // 只认 Linux 发行版镜像的典型目录/文件，Windows 镜像不会有这些
        bool isLive = fs.DirectoryExists(@"\casper") || fs.DirectoryExists(@"\live")
                      || fs.DirectoryExists(@"\LiveOS");
        bool hasInstaller = fs.DirectoryExists(@"\isolinux") || fs.DirectoryExists(@"\install");
        bool hasPool = fs.DirectoryExists(@"\pool");
        bool hasPackages = fs.DirectoryExists(@"\Packages")
                           || fs.DirectoryExists(@"\BaseOS")
                           || fs.DirectoryExists(@"\AppStream");
        bool hasDiskInfo = fs.DirectoryExists(@"\.disk");
        bool hasRedHatMeta = discInfo != null || treeInfo != null || hasPackages;

        if (!isLive && !hasInstaller && !hasPool && !hasDiskInfo && !hasRedHatMeta)
            return null;

        string meta = string.Join("\n", new[] { diskInfo, discInfo, treeInfo, isolinuxCfg, grubCfg }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        string lower = meta.ToLowerInvariant();

        LinuxFamily family = lower switch
        {
            _ when lower.Contains("ubuntu") => LinuxFamily.Ubuntu,
            _ when lower.Contains("kali") => LinuxFamily.Kali,
            _ when lower.Contains("debian") => LinuxFamily.Debian,
            _ when lower.Contains("centos") || lower.Contains("rocky") || lower.Contains("alma")
                   || lower.Contains("red hat") || lower.Contains("rhel")
                   || lower.Contains("fedora") || lower.Contains("oracle")
                   || lower.Contains("openeuler") || lower.Contains("anolis") => LinuxFamily.RedHat,
            _ => LinuxFamily.Other
        };

        string name = family switch
        {
            LinuxFamily.Ubuntu => "Ubuntu",
            LinuxFamily.Kali => "Kali Linux",
            LinuxFamily.Debian => "Debian",
            LinuxFamily.RedHat => RedHatName(lower, treeInfo, discInfo),
            _ => isLive ? "Linux Live" : "Linux"
        };

        // CentOS / RHEL 的 .discinfo 第一行是产品名，第二行是架构
        string? productLine = FirstLine(discInfo) ?? FirstLine(diskInfo);
        string? version = TreeInfoValue(treeInfo, "version");
        if (string.IsNullOrWhiteSpace(version))
            version = MatchVersion(productLine) ?? MatchVersion(FirstLine(diskInfo));

        var codenameMatch = Regex.Match(diskInfo ?? "", "\"([^\"]+)\"");
        string? arch = NormalizeArch(TreeInfoValue(treeInfo, "arch")) ?? FindArchitecture(meta);

        return new LinuxInfo
        {
            Family = family,
            Name = name,
            Version = string.IsNullOrWhiteSpace(version) ? null : version,
            Codename = codenameMatch.Success ? codenameMatch.Groups[1].Value : null,
            Architecture = arch,
            RawInfo = productLine,
            IsLive = isLive
        };
    }

    private static string? FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var line in text.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length > 0) return trimmed;
        }
        return null;
    }

    // 读取 .treeinfo 这类 INI 文件的某个键（不区分大小写）
    private static string? TreeInfoValue(string? treeInfo, string key)
    {
        if (string.IsNullOrWhiteSpace(treeInfo)) return null;
        foreach (var rawLine in treeInfo.Split('\n'))
        {
            string line = rawLine.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            if (line[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                return line[(eq + 1)..].Trim();
        }
        return null;
    }

    private static string RedHatName(string lower, string? treeInfo, string? discInfo)
    {
        if (lower.Contains("alma")) return "AlmaLinux";
        if (lower.Contains("rocky")) return "Rocky Linux";
        if (lower.Contains("openeuler")) return "openEuler";
        if (lower.Contains("anolis")) return "Anolis OS";
        if (lower.Contains("oracle")) return "Oracle Linux";
        if (lower.Contains("centos")) return lower.Contains("stream") ? "CentOS Stream" : "CentOS Linux";
        if (lower.Contains("fedora")) return "Fedora";
        if (lower.Contains("red hat") || lower.Contains("rhel")) return "Red Hat Enterprise Linux";

        string? treeName = TreeInfoValue(treeInfo, "name");
        if (!string.IsNullOrWhiteSpace(treeName))
            return StripVersion(treeName);

        string? first = FirstLine(discInfo);
        return string.IsNullOrWhiteSpace(first) ? "Linux (RHEL 系)" : StripVersion(first);
    }

    private static string StripVersion(string value) =>
        Regex.Replace(value, @"\s+\d+(?:\.\d+)*.*$", "").Trim();

    private static string? MatchVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var dotted = Regex.Match(text, @"\b(\d+(?:\.\d+)+)\b");
        if (dotted.Success) return dotted.Groups[1].Value;

        // CentOS Stream 9、Fedora 39 这类没有小数点的版本号
        var bare = Regex.Match(text, @"\b(?:Linux|Stream|Fedora|Server|release)\s+(\d+)\b",
            RegexOptions.IgnoreCase);
        return bare.Success ? bare.Groups[1].Value : null;
    }

    private static string? FindArchitecture(string text)
    {
        foreach (var token in new[]
                 {
                     "x86_64", "amd64", "aarch64", "arm64",
                     "i686", "i386", "armhf", "ppc64le", "s390x"
                 })
        {
            if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
                return NormalizeArch(token);
        }
        return null;
    }

    private static string? NormalizeArch(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "x86_64" or "amd64" => "amd64",
            "aarch64" or "arm64" => "arm64",
            "i386" or "i486" or "i586" or "i686" or "x86" => "i386",
            "armhf" or "armv7hl" => "armhf",
            "ppc64le" => "ppc64le",
            "s390x" => "s390x",
            _ => null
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
        Console.WriteLine($" 安装方式  : {info.Family switch
        {
            LinuxFamily.Ubuntu => "Autoinstall（cloud-init）",
            LinuxFamily.RedHat => "Kickstart",
            LinuxFamily.Kali or LinuxFamily.Debian => "Preseed",
            _ => "未知"
        }}");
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
        else if (info.Family == LinuxFamily.RedHat)
        {
            // CentOS / RHEL / Rocky / AlmaLinux / Fedora 使用 Kickstart
            string kickstart = Path.Combine(dir, "ks.cfg");
            File.WriteAllText(kickstart, BuildKickstart(packages, host, user, pwd), utf8);
            files.Add(kickstart);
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
    public static string Instruction(LinuxInfo info) => info.Family switch
    {
        LinuxFamily.Ubuntu =>
            "把 autoinstall 文件夹放到 ISO 根目录后，启动参数追加：autoinstall ds=nocloud;s=/cdrom/autoinstall/",
        LinuxFamily.RedHat =>
            "把 ks.cfg 放到 ISO 根目录后，启动参数追加：inst.ks=cdrom:/ks.cfg inst.noninteractive",
        _ =>
            "把 preseed.cfg 放到 ISO 根目录后，启动参数追加：auto=true priority=critical preseed/file=/cdrom/preseed.cfg"
    };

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

    private static string BuildKickstart(
        IReadOnlyList<string> packages, string host, string user, string password)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# CentOS / RHEL / Rocky / AlmaLinux / Fedora Kickstart —— 由 WinIsoTool 生成");
        sb.AppendLine("# 整盘自动分区，安装会清空目标磁盘");
        sb.AppendLine("lang en_US.UTF-8");
        sb.AppendLine("keyboard us");
        sb.AppendLine("timezone Asia/Shanghai --utc");
        sb.AppendLine($"network --bootproto=dhcp --hostname={host} --activate");
        sb.AppendLine("firewall --enabled --service=ssh");
        sb.AppendLine("selinux --enforcing");
        sb.AppendLine("services --enabled=sshd");
        sb.AppendLine("firstboot --disable");
        sb.AppendLine("zerombr");
        sb.AppendLine("clearpart --all --initlabel");
        sb.AppendLine("autopart --type=lvm");
        sb.AppendLine("reboot");
        sb.AppendLine();
        // 先用安全占位密码，避免 anaconda 因 root 未设置而停下来；真实密码在 %post 中设置
        sb.AppendLine("rootpw --plaintext WinIsoToolTemp");

        if (packages.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("%packages --ignoremissing");
            foreach (var package in packages)
                sb.AppendLine(package);
            sb.AppendLine("%end");
        }

        // 用 base64 传账户密码，避免引号/特殊字符破坏 Kickstart 与 shell
        string rootCredential = Convert.ToBase64String(Encoding.UTF8.GetBytes($"root:{password}"));

        sb.AppendLine();
        sb.AppendLine("%post");
        sb.AppendLine($"echo {rootCredential} | base64 -d | chpasswd");

        if (user != "root")
        {
            string userCredential = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));
            sb.AppendLine($"useradd -m -G wheel {user}");
            sb.AppendLine($"echo {userCredential} | base64 -d | chpasswd");
        }

        sb.AppendLine("%end");
        return sb.ToString();
    }

    private static string DefaultHost(LinuxInfo info) => info.Family switch
    {
        LinuxFamily.Ubuntu => "ubuntu",
        LinuxFamily.Kali => "kali",
        LinuxFamily.Debian => "debian",
        LinuxFamily.RedHat => info.Name switch
        {
            "CentOS Stream" or "CentOS Linux" => "centos",
            "Rocky Linux" => "rocky",
            "AlmaLinux" => "alma",
            "Fedora" => "fedora",
            "Red Hat Enterprise Linux" => "rhel",
            "Oracle Linux" => "oracle",
            "openEuler" => "openeuler",
            "Anolis OS" => "anolis",
            _ => "linux"
        },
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
