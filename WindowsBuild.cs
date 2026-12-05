namespace WinIsoTool;

public sealed record BuildInfo(int? Build, int? Revision, string? Architecture, string? Branch, string? Raw)
{
    public string Display => Build is null
        ? (Raw ?? "未知")
        : Revision is null ? Build.Value.ToString() : $"{Build}.{Revision}";
}

public static class WindowsBuild
{
    public static string MarketingName(int? build, bool server)
    {
        if (build is null) return "未知版本";
        int b = build.Value;

        if (server)
        {
            return b switch
            {
                >= 26100 => "Windows Server 2025",
                >= 20348 => "Windows Server 2022",
                >= 19041 => "Windows Server (2004 及以上)",
                17763 => "Windows Server 2019",
                14393 => "Windows Server 2016",
                9600 => "Windows Server 2012 R2",
                9200 => "Windows Server 2012",
                7601 => "Windows Server 2008 R2 (SP1)",
                7600 => "Windows Server 2008 R2",
                _ => $"Windows Server (Build {b})"
            };
        }

        return b switch
        {
            7600 => "Windows 7 (RTM)",
            7601 => "Windows 7 (SP1)",
            9200 => "Windows 8",
            9600 => "Windows 8.1",
            10240 => "Windows 10 (1507)",
            10586 => "Windows 10 (1511)",
            14393 => "Windows 10 (1607)",
            15063 => "Windows 10 (1703)",
            16299 => "Windows 10 (1709)",
            17134 => "Windows 10 (1803)",
            17763 => "Windows 10 (1809)",
            18362 => "Windows 10 (1903)",
            18363 => "Windows 10 (1909)",
            19041 => "Windows 10 (2004)",
            19042 => "Windows 10 (20H2)",
            19043 => "Windows 10 (21H1)",
            19044 => "Windows 10 (21H2)",
            19045 => "Windows 10 (22H2)",
            22000 => "Windows 11 (21H2)",
            22621 => "Windows 11 (22H2)",
            22631 => "Windows 11 (23H2)",
            26100 => "Windows 11 (24H2)",
            26200 => "Windows 11 (25H2)",
            _ => $"Windows (Build {b})"
        };
    }

    public static BuildInfo ParseBuildLab(string? buildLabEx, string? buildLab, string? buildNumber)
    {
        string? raw = buildLabEx ?? buildLab;
        int? build = null, revision = null;
        string? arch = null, branch = null;

        if (!string.IsNullOrWhiteSpace(raw))
        {
            // 形如 22621.525.amd64fre.ni_release.220506-1250
            var parts = raw.Split('.');
            if (parts.Length > 0 && int.TryParse(parts[0], out int b)) build = b;
            if (parts.Length > 1 && int.TryParse(parts[1], out int r)) revision = r;
            if (parts.Length > 2) arch = parts[2];
            if (parts.Length > 3) branch = parts[3];
        }

        if (build is null && int.TryParse(buildNumber?.Trim(), out int bn))
            build = bn;

        return new BuildInfo(build, revision, arch, branch, raw);
    }

    public static string ArchitectureName(string? arch) => arch switch
    {
        "9" => "x64",
        "12" => "arm64",
        "0" => "x86",
        "5" => "arm",
        "6" => "ia64",
        _ => arch ?? "未知"
    };

    public static string ToUnattendArchitecture(string? wimArch) => wimArch switch
    {
        "12" => "arm64",
        "0" => "x86",
        "5" => "arm",
        _ => "amd64"
    };
}
