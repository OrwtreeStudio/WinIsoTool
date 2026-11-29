namespace WinIsoTool;

public sealed class CliOptions
{
    public string? IsoPath { get; set; }
    public string? ExtractDir { get; set; }
    public string? PatchOutput { get; set; }
    public bool UnlockOobe { get; set; }
    public string? DiskSpec { get; set; }
    public int ImageIndex { get; set; } = 1;
    public string AccountName { get; set; } = "User";
    public string? AccountPassword { get; set; }
    public string? ComputerName { get; set; }
    public string? Language { get; set; }
    public string? WorkDir { get; set; }
    public bool KeepWork { get; set; }
    public bool Help { get; set; }

    // 首次登录运行的附加程序（exe / bat，二选一）
    public bool StartRun { get; set; }
    public string? StartRunExe { get; set; }
    public string? StartRunBat { get; set; }

    /// <summary>需要随 ISO 打包并在首次登录运行的文件；未启用则为 null</summary>
    public string? StartRunSourcePath => StartRunExe ?? StartRunBat;

    // 品牌信息：winver 显示名 + OEM 制造商信息
    public string? ProductName { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SupportUrl { get; set; }

    public bool HasBranding =>
        !string.IsNullOrWhiteSpace(ProductName) ||
        !string.IsNullOrWhiteSpace(Manufacturer) ||
        !string.IsNullOrWhiteSpace(Model) ||
        !string.IsNullOrWhiteSpace(SupportUrl);

    // Windows Update：true=禁用，false=启用（默认），null=不修改
    public bool DisableUpdate { get; set; }
    public bool EnableUpdate { get; set; }
    public bool? DisableWindowsUpdate => DisableUpdate ? true : EnableUpdate ? false : null;

    // 正版产品密钥（安装时自动输入并激活）
    public string? ProductKey { get; set; }

    // 企业 KMS 服务器（host[:port]，默认端口 1688）
    public string? KmsHost { get; set; }
    public int KmsPort { get; set; } = 1688;

    // Linux ISO：自定义预装软件包（空格/逗号分隔）与输出目录
    public string? LinuxPackages { get; set; }
    public string? LinuxOut { get; set; }
    public string? LinuxHostname { get; set; }
    public string? LinuxUser { get; set; }
    public string? LinuxPassword { get; set; }

    // 双系统：第二个 ISO；合并成一个安装 ISO；Linux+Windows 时优先配置 Windows
    public string? SecondIsoPath { get; set; }
    public bool Merge { get; set; }
    public bool WindowsFirst { get; set; }

    public static CliOptions Parse(string[] args)
    {
        var o = new CliOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string? inline = null;

            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--", StringComparison.Ordinal) && eq > 0)
            {
                inline = arg[(eq + 1)..];
                arg = arg[..eq];
            }

            string NextValue()
            {
                if (inline != null) return inline;
                if (i + 1 >= args.Length) throw new ArgumentException($"参数 {arg} 缺少值");
                return args[++i];
            }

            switch (arg.ToLowerInvariant())
            {
                case "--help":
                case "-h":
                case "/?":
                    o.Help = true;
                    break;
                case "--unlockoobe":
                    o.UnlockOobe = true;
                    break;
                case "--extract":
                    o.ExtractDir = NextValue();
                    break;
                case "--patch":
                    o.PatchOutput = NextValue();
                    break;
                case "--disk":
                    o.DiskSpec = NextValue();
                    break;
                case "--index":
                    o.ImageIndex = ParseInt(NextValue(), "--index");
                    break;
                case "--account":
                    o.AccountName = NextValue();
                    break;
                case "--password":
                    o.AccountPassword = NextValue();
                    break;
                case "--computer-name":
                    o.ComputerName = NextValue();
                    break;
                case "--lang":
                    o.Language = NextValue();
                    break;
                case "--work":
                    o.WorkDir = NextValue();
                    break;
                case "--keep-work":
                    o.KeepWork = true;
                    break;
                case "--startrun":
                    o.StartRun = true;
                    break;
                case "--exe":
                    o.StartRunExe = NextValue();
                    o.StartRun = true;
                    break;
                case "--bat":
                    o.StartRunBat = NextValue();
                    o.StartRun = true;
                    break;
                case "--productname":
                    o.ProductName = NextValue();
                    break;
                case "--manufacturer":
                    o.Manufacturer = NextValue();
                    break;
                case "--model":
                    o.Model = NextValue();
                    break;
                case "--support-url":
                    o.SupportUrl = NextValue();
                    break;
                case "--disableupdate":
                    o.DisableUpdate = true;
                    break;
                case "--enableupdate":
                    o.EnableUpdate = true;
                    break;
                case "--productkey":
                    o.ProductKey = NormalizeProductKey(NextValue());
                    break;
                case "--kms-server":
                    ParseKmsServer(NextValue(), o);
                    break;
                case "--linux-packages":
                    o.LinuxPackages = NextValue();
                    break;
                case "--linux-out":
                    o.LinuxOut = NextValue();
                    break;
                case "--linux-hostname":
                    o.LinuxHostname = NextValue();
                    break;
                case "--linux-user":
                    o.LinuxUser = NextValue();
                    break;
                case "--linux-password":
                    o.LinuxPassword = NextValue();
                    break;
                case "--second-iso":
                    o.SecondIsoPath = NextValue();
                    break;
                case "--merge":
                    o.Merge = true;
                    break;
                case "--windows-first":
                    o.WindowsFirst = true;
                    break;
                default:
                    if (arg.StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException($"未知参数: {arg}（用 --help 查看用法）");
                    if (o.IsoPath == null)
                        o.IsoPath = arg;
                    else
                        throw new ArgumentException($"多余的参数: {arg}");
                    break;
            }
        }

        if (o.ImageIndex < 1) throw new ArgumentException("--index 必须大于 0");
        if (o.StartRunExe != null && o.StartRunBat != null)
            throw new ArgumentException("--exe 与 --bat 只能指定一个");
        if (o.StartRun && o.StartRunSourcePath == null)
            throw new ArgumentException("--startrun 需要配合 --exe <exe路径> 或 --bat <bat路径> 使用");
        if (o.DisableUpdate && o.EnableUpdate)
            throw new ArgumentException("--disableupdate 与 --enableupdate 不能同时使用");
        if (o.Merge && string.IsNullOrWhiteSpace(o.SecondIsoPath))
            throw new ArgumentException("--merge 需要配合 --second-iso <第二个 ISO> 使用");
        if (o.WindowsFirst && string.IsNullOrWhiteSpace(o.SecondIsoPath))
            throw new ArgumentException("--windows-first 需要配合 --second-iso <第二个 ISO> 使用");
        return o;
    }

    private static int ParseInt(string value, string name)
    {
        if (!int.TryParse(value, out int result))
            throw new ArgumentException($"{name} 需要一个整数，收到: {value}");
        return result;
    }

    // 解析 host[:port]，默认端口 1688
    private static void ParseKmsServer(string value, CliOptions o)
    {
        string host = value.Trim();
        int port = 1688;

        int colon = host.LastIndexOf(':');
        if (colon > 0)
        {
            string portText = host[(colon + 1)..];
            if (!int.TryParse(portText, out port) || port is < 1 or > 65535)
                throw new ArgumentException($"--kms-server 端口无效: {portText}");
            host = host[..colon];
        }

        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("--kms-server 需要主机名或 IP，例如 10.0.0.5:1688");

        o.KmsHost = host;
        o.KmsPort = port;
    }

    // 去掉空格/连字符并统一大写，输出 5x5 标准格式；格式不对直接报错
    private static string NormalizeProductKey(string value)
    {
        string clean = new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (clean.Length != 25)
            throw new ArgumentException($"--productkey 需要 25 位密钥（5 组×5 位），收到: {value}");

        var groups = Enumerable.Range(0, 5).Select(i => clean.Substring(i * 5, 5));
        return string.Join('-', groups);
    }
}
