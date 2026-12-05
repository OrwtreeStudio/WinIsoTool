using System.Text;
using System.Xml.Linq;

namespace WinIsoTool;

public enum PartKind
{
    Efi,
    Msr,
    Primary
}

public sealed record PlannedPartition(
    int Order,
    PartKind Kind,
    long? SizeMb,
    bool Extend,
    string? Format,
    string Label,
    char? Letter,
    bool InstallTo);

public sealed class UnattendOptions
{
    public bool UnlockOobe { get; set; }
    public string Architecture { get; set; } = "amd64";
    public string Language { get; set; } = "zh-CN";
    public int ImageIndex { get; set; } = 1;
    public string? DiskSpec { get; set; }
    public string AccountName { get; set; } = "User";
    public string? AccountPassword { get; set; }
    public string? ComputerName { get; set; }

    // 首次登录运行的附加程序（ISO 内目标路径，例如 C:\WinIsoTool\setup.exe）
    public string? StartRunPath { get; set; }
    public bool StartRunIsBat { get; set; }

    // 品牌信息：winver 显示名 + OEM 信息
    public string? ProductName { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SupportUrl { get; set; }

    // true=禁用 Windows Update，false=恢复默认，null=不修改
    public bool? DisableWindowsUpdate { get; set; }

    // 正版产品密钥（零售 / MAK / KMS 客户端密钥），安装时自动输入
    public string? ProductKey { get; set; }

    // 企业 KMS 服务器（客户自建、持有合法 KMS 主机密钥）
    public string? KmsHost { get; set; }
    public int KmsPort { get; set; } = 1688;

    // 目标系统内部版本号（7601=Win7 SP1，9200=Win8，9600=Win8.1，10240+=Win10/11）
    // 用于按版本裁剪 OOBE 设置，避免 Win7/8 遇到不认识的无应答文件元素
    public int? BuildNumber { get; set; }

    public bool HasBranding =>
        !string.IsNullOrWhiteSpace(ProductName) ||
        !string.IsNullOrWhiteSpace(Manufacturer) ||
        !string.IsNullOrWhiteSpace(Model) ||
        !string.IsNullOrWhiteSpace(SupportUrl);
}

public static class UnattendBuilder
{
    private static readonly XNamespace Ns = "urn:schemas-microsoft-com:unattend";
    private static readonly XNamespace Wcm = "http://schemas.microsoft.com/WMIConfig/2002/State";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public static string Build(UnattendOptions options)
    {
        var root = new XElement(Ns + "unattend",
            new XAttribute(XNamespace.Xmlns + "wcm", Wcm.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi.NamespaceName));

        root.Add(BuildWindowsPePass(options));

        if (options.UnlockOobe || options.HasBranding || options.DisableWindowsUpdate != null
            || !string.IsNullOrWhiteSpace(options.KmsHost))
            root.Add(BuildSpecializePass(options));

        root.Add(BuildOobeSystemPass(options));

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.Append(root);
        return sb.ToString();
    }

    private static XElement BuildWindowsPePass(UnattendOptions options)
    {
        var settings = new XElement(Ns + "settings", new XAttribute("pass", "windowsPE"));

        settings.Add(Component("Microsoft-Windows-International-Core-WinPE", options.Architecture,
            E("SetupUILanguage", E("UILanguage", options.Language)),
            E("InputLocale", options.Language),
            E("SystemLocale", options.Language),
            E("UILanguage", options.Language),
            E("UserLocale", options.Language)));

        var setup = Component("Microsoft-Windows-Setup", options.Architecture);

        if (!string.IsNullOrWhiteSpace(options.DiskSpec))
        {
            var partitions = ParseDiskSpec(options.DiskSpec);
            setup.Add(BuildDiskConfiguration(partitions));
            setup.Add(BuildImageInstall(partitions, options.ImageIndex));
        }

        var userData = E("UserData",
            E("AcceptEula", "true"),
            E("FullName", options.AccountName),
            E("Organization", "WinIsoTool"));

        // 产品密钥放在 windowsPE 的 Setup 中，Win7 到 Win11 都支持；
        // 若密钥与映像版本不匹配，安装界面会提示重新输入
        if (!string.IsNullOrWhiteSpace(options.ProductKey))
        {
            userData.Add(E("ProductKey",
                E("Key", options.ProductKey),
                E("WillShowUI", "OnError")));
        }

        setup.Add(userData);

        settings.Add(setup);
        return settings;
    }

    private static XElement BuildSpecializePass(UnattendOptions options)
    {
        var settings = new XElement(Ns + "settings", new XAttribute("pass", "specialize"));

        const string currentVersion = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        const string oemInfo = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation";

        var commands = new List<string>();

        // BypassNRO：让 OOBE 的“网络连接”页面允许跳过（Win11 24H2 之前的常规做法）
        if (options.UnlockOobe)
            commands.Add($"reg add \"HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\OOBE\" " +
                         "/v BypassNRO /t REG_DWORD /d 1 /f");

        // winver 显示名称
        if (!string.IsNullOrWhiteSpace(options.ProductName))
            commands.Add(RegAdd(currentVersion, "ProductName", options.ProductName));

        // OEM 制造商信息（设置 → 系统 → 关于 / msinfo32）
        if (!string.IsNullOrWhiteSpace(options.Manufacturer))
            commands.Add(RegAdd(oemInfo, "Manufacturer", options.Manufacturer));
        if (!string.IsNullOrWhiteSpace(options.Model))
            commands.Add(RegAdd(oemInfo, "Model", options.Model));
        if (!string.IsNullOrWhiteSpace(options.SupportUrl))
            commands.Add(RegAdd(oemInfo, "SupportURL", options.SupportUrl));

        // Windows Update 策略
        const string auKey = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
        if (options.DisableWindowsUpdate == true)
            commands.Add(RegAddDword(auKey, "NoAutoUpdate", 1));
        else if (options.DisableWindowsUpdate == false)
            // 删除整段 AU 策略；加 exit 0 避免键不存在时返回非零退出码中断安装
            commands.Add($"cmd /c reg delete \"{auKey}\" /f & exit 0");

        // 指定企业 KMS 服务器（slmgr /skms 等价写法，写软件保护平台配置）
        if (!string.IsNullOrWhiteSpace(options.KmsHost))
        {
            const string spp = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SoftwareProtectionPlatform";
            commands.Add(RegAdd(spp, "KeyManagementServiceName", options.KmsHost));
            commands.Add(RegAdd(spp, "KeyManagementServicePort", options.KmsPort.ToString()));
        }

        if (commands.Count > 0)
        {
            settings.Add(Component("Microsoft-Windows-Deployment", options.Architecture,
                E("RunSynchronous", commands
                    .Select((cmd, i) => SynchronousCommand(i + 1, cmd))
                    .ToArray())));
        }

        var shell = Component("Microsoft-Windows-Shell-Setup", options.Architecture,
            E("ComputerName", string.IsNullOrWhiteSpace(options.ComputerName) ? "*" : options.ComputerName));

        settings.Add(shell);
        return settings;
    }

    private static XElement SynchronousCommand(int order, string path) =>
        new(Ns + "RunSynchronousCommand",
            new XAttribute(Wcm + "action", "add"),
            E("Order", order.ToString()),
            E("Path", path));

    private static string RegAdd(string key, string name, string value) =>
        $"reg add \"{key}\" /v {name} /t REG_SZ /d \"{value}\" /f";

    private static string RegAddDword(string key, string name, int value) =>
        $"reg add \"{key}\" /v {name} /t REG_DWORD /d {value} /f";

    private static XElement BuildOobeSystemPass(UnattendOptions options)
    {
        var settings = new XElement(Ns + "settings", new XAttribute("pass", "oobeSystem"));

        settings.Add(Component("Microsoft-Windows-International-Core", options.Architecture,
            E("InputLocale", options.Language),
            E("SystemLocale", options.Language),
            E("UILanguage", options.Language),
            E("UserLocale", options.Language)));

        var shell = Component("Microsoft-Windows-Shell-Setup", options.Architecture,
            E("TimeZone", "China Standard Time"),
            E("RegisteredOwner", options.AccountName));

        if (options.UnlockOobe)
        {
            var oobe = E("OOBE",
                E("HideEULAPage", "true"),
                E("HideOEMRegistrationScreen", "true"));

            // Win7 不支持这两个元素；Win8.1 起才支持隐藏微软账户页面
            int? build = options.BuildNumber;
            if (build is null || build >= 9600)
                oobe.Add(E("HideOnlineAccountScreens", "true"));
            if (build is null || build >= 9200)
                oobe.Add(E("HideWirelessSetupInOOBE", "true"));

            oobe.Add(
                E("NetworkLocation", "Work"),
                E("ProtectYourPC", "3"));

            shell.Add(oobe);

            var account = new XElement(Ns + "LocalAccount",
                new XAttribute(Wcm + "action", "add"),
                E("Name", options.AccountName),
                E("DisplayName", options.AccountName),
                E("Group", "Administrators"));

            if (!string.IsNullOrEmpty(options.AccountPassword))
            {
                account.Add(E("Password",
                    E("Value", options.AccountPassword),
                    E("PlainText", "true")));
            }

            shell.Add(E("UserAccounts",
                E("LocalAccounts", account)));
        }

        var firstLogon = new List<(string Description, string Command)>();

        if (!string.IsNullOrWhiteSpace(options.StartRunPath))
        {
            // .bat 需要经 cmd 解释；.exe 直接调用
            string command = options.StartRunIsBat
                ? $"cmd /c \"{options.StartRunPath}\""
                : $"\"{options.StartRunPath}\"";
            firstLogon.Add(("WinIsoTool: 首次登录运行附加程序", command));
        }

        if (!string.IsNullOrWhiteSpace(options.KmsHost))
        {
            // 首次登录时联网激活；& exit 0 保证激活失败也不阻断登录
            firstLogon.Add(("WinIsoTool: 连接 KMS 服务器激活",
                @"cmd /c cscript //nologo %windir%\system32\slmgr.vbs /ato & exit 0"));
        }

        if (firstLogon.Count > 0)
        {
            shell.Add(E("FirstLogonCommands", firstLogon
                .Select((item, i) => new XElement(Ns + "SynchronousCommand",
                    new XAttribute(Wcm + "action", "add"),
                    E("Order", (i + 1).ToString()),
                    E("Description", item.Description),
                    E("CommandLine", item.Command),
                    E("RequiresUserInput", "false")))
                .ToArray()));
        }

        settings.Add(shell);
        return settings;
    }

    private static XElement BuildDiskConfiguration(IReadOnlyList<PlannedPartition> partitions)
    {
        var disk = new XElement(Ns + "Disk",
            new XAttribute(Wcm + "action", "add"),
            E("DiskID", "0"),
            E("WillWipeDisk", "true"));

        var create = new XElement(Ns + "CreatePartitions");
        foreach (var p in partitions)
        {
            var item = new XElement(Ns + "CreatePartition",
                new XAttribute(Wcm + "action", "add"),
                E("Order", p.Order.ToString()),
                E("Type", p.Kind switch
                {
                    PartKind.Efi => "EFI",
                    PartKind.Msr => "MSR",
                    _ => "Primary"
                }));

            if (p.Extend)
                item.Add(E("Extend", "true"));
            else if (p.SizeMb is > 0)
                item.Add(E("Size", p.SizeMb.Value.ToString()));

            create.Add(item);
        }
        disk.Add(create);

        var modify = new XElement(Ns + "ModifyPartitions");
        int modifyOrder = 0;
        foreach (var p in partitions.Where(x => x.Format != null))
        {
            var item = new XElement(Ns + "ModifyPartition",
                new XAttribute(Wcm + "action", "add"),
                E("Order", (++modifyOrder).ToString()),
                E("PartitionID", p.Order.ToString()),
                E("Format", p.Format!),
                E("Label", p.Label));

            if (p.Letter != null)
                item.Add(E("Letter", p.Letter.Value.ToString()));

            modify.Add(item);
        }
        disk.Add(modify);

        return E("DiskConfiguration",
            E("WillShowUI", "OnError"),
            disk);
    }

    private static XElement BuildImageInstall(IReadOnlyList<PlannedPartition> partitions, int imageIndex)
    {
        var installTo = partitions.FirstOrDefault(p => p.InstallTo)
            ?? throw new ArgumentException("分区配置里缺少安装目标分区（请加入 WIN / PRIMARY）");

        return E("ImageInstall",
            E("OSImage",
                E("InstallFrom",
                    new XElement(Ns + "MetaData",
                        new XAttribute(Wcm + "action", "add"),
                        E("Key", "/IMAGE/INDEX"),
                        E("Value", imageIndex.ToString()))),
                E("InstallTo",
                    E("DiskID", "0"),
                    E("PartitionID", installTo.Order.ToString()))));
    }

    public static List<PlannedPartition> ParseDiskSpec(string spec)
    {
        var tokens = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) throw new ArgumentException("--disk 不能为空");

        var parsed = new List<(PartKind Kind, string KindToken, long? SizeMb, bool Extend)>();

        foreach (var token in tokens)
        {
            var parts = token.Split(':', 2, StringSplitOptions.TrimEntries);
            string kindToken = parts[0].ToUpperInvariant();

            PartKind kind = kindToken switch
            {
                "EFI" or "ESP" or "SYSTEM" => PartKind.Efi,
                "MSR" => PartKind.Msr,
                "WIN" or "WINDOWS" or "OS" or "PRIMARY" or "DATA" => PartKind.Primary,
                _ => throw new ArgumentException($"无法识别的分区类型: {parts[0]}（可用 EFI / MSR / WIN / DATA）")
            };

            long? sizeMb = kind switch
            {
                PartKind.Efi => 300,
                PartKind.Msr => 16,
                _ => null
            };
            bool extend = kind == PartKind.Primary;

            string? sizeToken = parts.Length > 1 ? parts[1] : null;
            if (!string.IsNullOrWhiteSpace(sizeToken))
            {
                if (sizeToken.Equals("rest", StringComparison.OrdinalIgnoreCase))
                {
                    extend = true;
                    sizeMb = null;
                }
                else if (long.TryParse(sizeToken, out long value) && value > 0)
                {
                    extend = false;
                    sizeMb = value;
                }
                else
                {
                    throw new ArgumentException($"无法识别的分区大小: {sizeToken}（使用 MB 数字或 rest）");
                }
            }

            parsed.Add((kind, kindToken, sizeMb, extend));
        }

        if (parsed.Count(p => p.Extend) > 1)
            throw new ArgumentException("只能有一个分区使用剩余空间（rest）");
        if (parsed[^1].Extend == false && parsed.Any(p => p.Extend))
            throw new ArgumentException("使用 rest 的分区必须是最后一个");

        if (!parsed.Any(p => p.Kind == PartKind.Primary))
            throw new ArgumentException("分区配置里至少需要一个 Primary 分区（WIN 或 DATA）");

        int installIndex = parsed.FindIndex(p =>
            p.Kind == PartKind.Primary &&
            p.KindToken is "WIN" or "WINDOWS" or "OS");
        if (installIndex < 0)
            installIndex = parsed.FindIndex(p => p.Kind == PartKind.Primary);

        var result = new List<PlannedPartition>(parsed.Count);
        char nextLetter = 'D';

        for (int i = 0; i < parsed.Count; i++)
        {
            var (kind, kindToken, sizeMb, extend) = parsed[i];
            bool installTo = i == installIndex;

            string? format = kind switch
            {
                PartKind.Efi => "FAT32",
                PartKind.Msr => null,
                _ => "NTFS"
            };

            string label = kind switch
            {
                PartKind.Efi => "System",
                PartKind.Msr => "MSR",
                _ when installTo => "Windows",
                _ when kindToken == "DATA" => "DATA",
                _ => $"Part{i + 1}"
            };

            char? letter = null;
            if (kind == PartKind.Primary)
            {
                if (installTo) letter = 'C';
                else
                {
                    letter = nextLetter;
                    nextLetter = nextLetter == 'Z' ? 'Z' : (char)(nextLetter + 1);
                }
            }

            result.Add(new PlannedPartition(i + 1, kind, sizeMb, extend, format, label, letter, installTo));
        }

        return result;
    }

    public static string DescribeDisk(IReadOnlyList<PlannedPartition> partitions)
    {
        var parts = partitions.Select(p =>
        {
            string name = p.Kind switch
            {
                PartKind.Efi => "EFI",
                PartKind.Msr => "MSR",
                _ => p.Label
            };
            string size = p.Extend ? "剩余空间" : $"{p.SizeMb} MB";
            string letter = p.Letter != null ? $" ({p.Letter}:)" : "";
            return $"{name} {size}{letter}";
        });

        return string.Join(" / ", parts);
    }

    private static XElement Component(string name, string architecture, params object[] content) =>
        new(Ns + "component",
            new XAttribute("name", name),
            new XAttribute("processorArchitecture", architecture),
            new XAttribute("publicKeyToken", "31bf3856ad364e35"),
            new XAttribute("language", "neutral"),
            new XAttribute("versionScope", "nonSxS"),
            content);

    private static XElement E(string name, object? content) =>
        new(Ns + name, content ?? string.Empty);

    private static XElement E(string name, params object[] content) =>
        new(Ns + name, content);
}
