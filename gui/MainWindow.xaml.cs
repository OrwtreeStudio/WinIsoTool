using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace WinIsoTool.Gui;

public partial class MainWindow : Window
{
    private const string AdkUrl = "https://learn.microsoft.com/windows-hardware/get-started/adk-install";

    private bool _running;
    private bool _isLinux;

    public MainWindow()
    {
        InitializeComponent();
        Log("WinIsoTool GUI 已就绪。选择 ISO 后点“读取信息”，再设置选项并生成。");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TryEnableDarkTitleBar();
    }

    // 让系统标题栏跟随深色主题；旧版 Windows 不支持时保持默认
    private void TryEnableDarkTitleBar()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int enabled = 1;
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        }
        catch
        {
            // 忽略：不影响界面功能
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

    private void Log(string message)
    {
        LogBox.AppendText(message + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private void SetBusy(bool busy)
    {
        _running = busy;
        Progress.IsIndeterminate = busy;
        UpdateStartButton();
        BtnInspect.IsEnabled = !busy;
        BtnBrowseIso.IsEnabled = !busy;
        BtnOutput.IsEnabled = !busy && !_isLinux;
        BtnBrowseStartRun.IsEnabled = !busy && !_isLinux;
        BtnLinuxGenerate.IsEnabled = !busy;
        SecondIsoBox.IsEnabled = !busy;
        BtnBrowseSecondIso.IsEnabled = !busy;
        DualModeCombo.IsEnabled = !busy;
        DualOrderCombo.IsEnabled = !busy;
    }

    // 按镜像类型切换：Linux 只显示 Linux 区域，Windows 显示全部 Windows 选项
    private void SetLinuxMode(bool linux)
    {
        _isLinux = linux;
        var windowsVisibility = linux ? Visibility.Collapsed : Visibility.Visible;

        BasicGroup.Visibility = windowsVisibility;
        DiskGroup.Visibility = windowsVisibility;
        StartRunGroup.Visibility = windowsVisibility;
        BrandGroup.Visibility = windowsVisibility;
        UpdateGroup.Visibility = windowsVisibility;
        LinuxGroup.Visibility = linux ? Visibility.Visible : Visibility.Collapsed;

        UpdateStartButton();
        BtnOutput.IsEnabled = !linux && !_running;
        BtnBrowseStartRun.IsEnabled = !linux && !_running;
        BtnLinuxGenerate.IsEnabled = linux && !_running;
    }

    // Linux 镜像本身只看配置；但只要填了第二个 ISO（双系统），仍然允许“开始生成”
    private void UpdateStartButton()
    {
        bool dual = !string.IsNullOrWhiteSpace(SecondIsoBox.Text);
        BtnStart.IsEnabled = !_running && (!_isLinux || dual);
    }

    private void OnSecondIsoChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateStartButton();
    }

    private void OnBrowseIso(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 Windows ISO",
            Filter = "ISO 镜像 (*.iso)|*.iso|所有文件 (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true) return;

        IsoPathBox.Text = dialog.FileName;
        SetLinuxMode(false); // 未读取信息前先按 Windows 视图显示
        if (string.IsNullOrWhiteSpace(OutputBox.Text))
            OutputBox.Text = SuggestOutput(dialog.FileName);
    }

    private void OnBrowseSecondIso(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择第二个 ISO",
            Filter = "ISO 镜像 (*.iso)|*.iso|所有文件 (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
            SecondIsoBox.Text = dialog.FileName;
    }

    private void OnBrowseOutput(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "选择输出 ISO",
            Filter = "ISO 镜像 (*.iso)|*.iso",
            FileName = string.IsNullOrWhiteSpace(OutputBox.Text)
                ? "Win11-custom.iso"
                : Path.GetFileName(OutputBox.Text)
        };

        if (dialog.ShowDialog(this) == true)
            OutputBox.Text = dialog.FileName;
    }

    private void OnBrowseStartRun(object sender, RoutedEventArgs e)
    {
        bool isBat = StartRunCombo.SelectedIndex == 2;
        var dialog = new OpenFileDialog
        {
            Title = isBat ? "选择要运行的 bat 脚本" : "选择要运行的 exe 程序",
            Filter = isBat ? "批处理 (*.bat;*.cmd)|*.bat;*.cmd|所有文件 (*.*)|*.*"
                          : "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
            StartRunPathBox.Text = dialog.FileName;
    }

    private async void OnInspect(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        string path = IsoPathBox.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show(this, "请先选择一个存在的 ISO 文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SetBusy(true);
        try
        {
            var result = await Task.Run(() =>
            {
                using var iso = IsoImage.Open(path);
                var linux = LinuxDetector.Detect(iso.Fs);
                return (linux, WindowsInfo: linux == null ? IsoInspector.Inspect(iso, null) : null);
            });

            if (result.linux != null)
            {
                SetLinuxMode(true);
                InfoBox.Text = BuildLinuxInfoText(result.linux);
                Log($"已识别 Linux 镜像：{result.linux.Display}");
                return;
            }

            SetLinuxMode(false);
            var info = result.WindowsInfo!;
            InfoBox.Text = BuildInfoText(info);
            if (string.IsNullOrWhiteSpace(LangBox.Text) && info.Language != null)
                LangBox.Text = info.Language;
            if (string.IsNullOrWhiteSpace(OutputBox.Text))
                OutputBox.Text = SuggestOutput(path);

            Log($"已读取信息：{info.MarketingName}（{info.Build.Display}）");
        }
        catch (Exception ex)
        {
            InfoBox.Text = "读取失败：" + ex.Message;
            Log("读取失败：" + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        string isoPath = IsoPathBox.Text.Trim();
        if (!File.Exists(isoPath))
        {
            MessageBox.Show(this, "请先选择一个存在的 ISO 文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string? secondIso = NullIfBlank(SecondIsoBox.Text);
        if (secondIso != null)
        {
            secondIso = Path.GetFullPath(secondIso);
            if (!File.Exists(secondIso))
            {
                MessageBox.Show(this, "第二 ISO 文件不存在，请重新选择。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (string.Equals(secondIso, Path.GetFullPath(isoPath), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "两个 ISO 不能是同一个文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        string output = OutputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(output) && secondIso == null)
        {
            MessageBox.Show(this, "请指定输出 ISO 路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!int.TryParse(IndexBox.Text.Trim(), out int index) || index < 1)
        {
            MessageBox.Show(this, "映像索引必须是大于 0 的整数。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int startRunMode = StartRunCombo.SelectedIndex;
        string? startRunPath = null;
        if (startRunMode > 0)
        {
            startRunPath = StartRunPathBox.Text.Trim();
            if (!File.Exists(startRunPath))
            {
                MessageBox.Show(this, "首次登录运行的程序不存在，请重新选择。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        string? productKey = null;
        if (!string.IsNullOrWhiteSpace(ProductKeyBox.Text))
        {
            if (!TryNormalizeKey(ProductKeyBox.Text, out productKey, out string keyError))
            {
                MessageBox.Show(this, keyError, "产品密钥", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        string? kmsHost = null;
        int kmsPort = 1688;
        if (!string.IsNullOrWhiteSpace(KmsServerBox.Text) &&
            !TryParseKms(KmsServerBox.Text, out kmsHost, out kmsPort, out string kmsError))
        {
            MessageBox.Show(this, kmsError, "KMS 服务器", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (IsoTools.FindOscdimg() == null)
        {
            var result = MessageBox.Show(this,
                "未找到 oscdimg.exe（Windows ADK 部署工具），无法重新打包 ISO。\n\n是否打开 Microsoft Learn 的 ADK 下载页？",
                "缺少 ADK", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(AdkUrl) { UseShellExecute = true });
            return;
        }

        var request = new PatchRequest(
            isoPath, output, ChkUnlockOobe.IsChecked == true, index,
            NullIfBlank(LangBox.Text), NullIfBlank(AccountBox.Text) ?? "User",
            PwdBox.Password, NullIfBlank(ComputerBox.Text), NullIfBlank(DiskBox.Text),
            ChkKeepWork.IsChecked == true,
            startRunPath, startRunMode == 2,
            NullIfBlank(ProductNameBox.Text), NullIfBlank(ManufacturerBox.Text),
            NullIfBlank(ModelBox.Text), NullIfBlank(SupportUrlBox.Text),
            UpdateCombo.SelectedIndex switch { 1 => (bool?)true, 2 => false, _ => null },
            productKey, kmsHost, kmsPort);

        if (secondIso != null)
        {
            await RunDualAsync(secondIso, request);
            return;
        }

        SetBusy(true);
        var progress = new Progress<string>(Log);
        try
        {
            await Task.Run(() => RunPatch(request, progress));
            Log("全部完成：" + request.Output);
            MessageBox.Show(this, "已生成：\n" + request.Output, "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Log("失败：" + ex.Message);
            MessageBox.Show(this, "处理失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnGenerateLinux(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        string isoPath = IsoPathBox.Text.Trim();
        if (!File.Exists(isoPath))
        {
            MessageBox.Show(this, "请先选择一个存在的 ISO 文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var packages = LinuxAutoInstall.ParsePackages(LinuxPackagesBox.Text);
        string? hostname = NullIfBlank(LinuxHostBox.Text);
        string? username = NullIfBlank(LinuxUserBox.Text);
        string? password = string.IsNullOrEmpty(LinuxPasswordBox.Password) ? null : LinuxPasswordBox.Password;

        SetBusy(true);
        try
        {
            var result = await Task.Run<(LinuxInfo? Linux, LinuxCustomizationResult? Custom)>(() =>
            {
                using var iso = IsoImage.Open(isoPath);
                var linux = LinuxDetector.Detect(iso.Fs);
                if (linux == null) return (null, null);

                var custom = LinuxAutoInstall.Generate(
                    isoPath, linux, packages, null, hostname, username, password);
                return (linux, custom);
            });

            if (result.Linux == null || result.Custom == null)
            {
                MessageBox.Show(this, "这个 ISO 不是 Linux 镜像，无法生成 Linux 自动安装配置。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var custom = result.Custom;
            string fileList = string.Join(Environment.NewLine, custom.Files);
            string passwordText = custom.PasswordIsDefault ? $"未指定，默认 {custom.Password}" : "已自定义";

            Log($"已生成 {result.Linux.Name} 全自动安装配置：主机名 {custom.Hostname}，用户 {custom.Username}");
            foreach (var file in custom.Files)
                Log("  " + file);

            string extra = result.Linux.Family switch
            {
                LinuxFamily.Ubuntu => "",
                LinuxFamily.RedHat => "\n\n注意：Kickstart 使用 autopart 整盘自动分区，安装会清空目标磁盘。",
                _ => "\n\n注意：preseed 采用整盘自动分区，安装会清空目标磁盘。"
            };
            MessageBox.Show(this,
                $"已生成自动安装配置：\n{fileList}\n\n主机名：{custom.Hostname}\n用户名：{custom.Username}\n密码：{passwordText}\n\n使用方法：\n{LinuxAutoInstall.Instruction(result.Linux)}{extra}",
                "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Log("生成 Linux 配置失败：" + ex.Message);
            MessageBox.Show(this, "生成失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    // 双系统：按计划依次处理（合并模式只有一步）
    private async Task RunDualAsync(string secondIso, PatchRequest template)
    {
        bool merge = DualModeCombo.SelectedIndex == 1;
        bool windowsFirst = DualOrderCombo.SelectedIndex == 1;

        var packages = LinuxAutoInstall.ParsePackages(LinuxPackagesBox.Text);
        string? hostname = NullIfBlank(LinuxHostBox.Text);
        string? username = NullIfBlank(LinuxUserBox.Text);
        string? password = string.IsNullOrEmpty(LinuxPasswordBox.Password) ? null : LinuxPasswordBox.Password;

        SetBusy(true);
        var progress = new Progress<string>(Log);
        try
        {
            var plan = await Task.Run(() => DualIso.Plan(template.IsoPath, secondIso, merge, windowsFirst));

            if (merge && !plan.Merged)
                Log("注意：合并只对两个 Windows ISO 生效，本次改为分别配置。");
            Log(plan.Merged ? "双系统处理方式：合并为一个安装 ISO" : "双系统处理方式：分别配置并输出");
            foreach (var step in plan.Steps)
                Log($"  · {(step.IsLinux ? "Linux" : "Windows")}：{step.IsoPath}");

            var outputs = new List<string>();
            foreach (var step in plan.Steps)
            {
                if (step.IsLinux)
                {
                    var (linux, custom) = await Task.Run(() =>
                        GenerateLinux(step.IsoPath, packages, hostname, username, password));

                    if (linux == null || custom == null)
                        throw new InvalidOperationException("未识别到 Linux 镜像：" + step.IsoPath);

                    Log($"已生成 {linux.Name} 自动安装配置：主机名 {custom.Hostname}，用户 {custom.Username}");
                    foreach (var file in custom.Files) Log("  " + file);
                    outputs.AddRange(custom.Files);
                    continue;
                }

                string output = step.MergeSecond
                    ? DualIso.SuggestMergedOutput(step.IsoPath)
                    : DualIso.SuggestWindowsOutput(step.IsoPath);

                var req = template with
                {
                    IsoPath = step.IsoPath,
                    Output = output,
                    MergeIsoPath = step.MergeSecond ? plan.MergeSourceIso : null
                };

                await Task.Run(() => RunPatch(req, progress));
                outputs.Add(output);
            }

            Log("双系统处理完成。");
            Log(DualIso.BootGuide);

            MessageBox.Show(this,
                "双系统处理完成：\n" + string.Join(Environment.NewLine, outputs) +
                Environment.NewLine + Environment.NewLine + DualIso.BootGuide,
                "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Log("双系统处理失败：" + ex.Message);
            MessageBox.Show(this, "处理失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static (LinuxInfo? Linux, LinuxCustomizationResult? Custom) GenerateLinux(
        string isoPath, List<string> packages, string? hostname, string? username, string? password)
    {
        using var iso = IsoImage.Open(isoPath);
        var linux = LinuxDetector.Detect(iso.Fs);
        if (linux == null) return (null, null);

        var custom = LinuxAutoInstall.Generate(
            isoPath, linux, packages, null, hostname, username, password);
        return (linux, custom);
    }

    private static void RunPatch(PatchRequest req, IProgress<string> log)
    {
        string output = Path.GetFullPath(req.Output);
        if (string.Equals(output, req.IsoPath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("输出 ISO 不能与源 ISO 相同");

        using var iso = IsoImage.Open(req.IsoPath);
        var info = IsoInspector.Inspect(iso, req.Lang);

        if (req.MergeIsoPath == null
            && info.Wim is { Images.Count: > 0 } && req.Index > info.Wim.Images.Count)
            throw new ArgumentException($"映像索引 {req.Index} 不存在，可选范围 1..{info.Wim.Images.Count}");

        if (req.Disk != null)
            UnattendBuilder.ParseDiskSpec(req.Disk); // 提前校验分区写法

        string workDir = Path.Combine(Path.GetTempPath(), "WinIsoTool", DateTime.Now.ToString("yyyyMMdd-HHmmss"));

        try
        {
            log.Report($"工作目录：{workDir}");
            log.Report("开始解压 ISO…");

            var stopwatch = Stopwatch.StartNew();
            int lastReported = 0;
            IsoTools.Extract(iso.Fs, workDir, (done, total, bytes) =>
            {
                if (done == total || done - lastReported >= 500)
                {
                    lastReported = done;
                    log.Report($"  已解压 {done}/{total}，{IsoInspector.FormatSize(bytes)}");
                }
            });
            log.Report($"解压完成，用时 {stopwatch.Elapsed.TotalSeconds:F1} 秒");

            string sourcesDir = Path.Combine(workDir, "sources");

            // 双系统合并：把第二个 ISO 的 install.wim 全部映像追加到第一个 ISO
            if (req.MergeIsoPath != null)
            {
                string hostWimName = Path.GetFileName(info.InstallImagePath ?? "install.wim");
                string hostWim = Path.Combine(sourcesDir, hostWimName);

                if (hostWimName.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "第一个 ISO 使用 install.esd，无法作为合并目标。请使用 install.wim 格式的镜像。");
                if (!File.Exists(hostWim))
                    throw new InvalidOperationException("第一个 ISO 中没有 install.wim，无法合并第二个 ISO。");

                log.Report("开始合并第二个 ISO 的安装映像…");
                using var secondIso = IsoImage.Open(req.MergeIsoPath);
                var secondInfo = IsoInspector.Inspect(secondIso, req.Lang);
                int added = DualIso.AppendWindowsImages(secondIso, secondInfo, hostWim, log.Report);
                int total = DualIso.GetImageCount(hostWim);

                log.Report($"合并完成：追加 {added} 个映像，共 {total} 个映像（索引 1..{total}）");
                if (req.Index > total)
                    throw new ArgumentException($"映像索引 {req.Index} 超出合并后的范围 1..{total}");
            }

            string? startRunTarget = null;
            if (req.StartRunPath != null)
            {
                string fileName = Path.GetFileName(req.StartRunPath);
                string oemDir = Path.Combine(sourcesDir, "$OEM$", "$1", "WinIsoTool");
                Directory.CreateDirectory(oemDir);
                File.Copy(req.StartRunPath, Path.Combine(oemDir, fileName), overwrite: true);
                startRunTarget = @"C:\WinIsoTool\" + fileName;
                log.Report("已加入首次登录运行程序：" + fileName);
            }

            string architecture = WindowsBuild.ToUnattendArchitecture(
                info.Wim?.Images.FirstOrDefault()?.Architecture);
            string language = req.Lang ?? info.Language ?? "zh-CN";

            string unattend = UnattendBuilder.Build(new UnattendOptions
            {
                UnlockOobe = req.UnlockOobe,
                Architecture = architecture,
                Language = language,
                ImageIndex = req.Index,
                DiskSpec = req.Disk,
                AccountName = req.Account,
                AccountPassword = req.Password,
                ComputerName = req.ComputerName,
                StartRunPath = startRunTarget,
                StartRunIsBat = req.StartRunIsBat,
                ProductName = req.ProductName,
                Manufacturer = req.Manufacturer,
                Model = req.Model,
                SupportUrl = req.SupportUrl,
                DisableWindowsUpdate = req.DisableUpdate,
                ProductKey = req.ProductKey,
                KmsHost = req.KmsHost,
                KmsPort = req.KmsPort
            });

            var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(Path.Combine(workDir, "autounattend.xml"), unattend, utf8Bom);
            if (Directory.Exists(sourcesDir))
                File.WriteAllText(Path.Combine(sourcesDir, "autounattend.xml"), unattend, utf8Bom);

            log.Report("已写入 autounattend.xml");
            IsoTools.BuildIso(workDir, output);

            if (File.Exists(output))
                log.Report($"生成成功：{output}（{IsoInspector.FormatSize(new FileInfo(output).Length)}）");
        }
        finally
        {
            if (req.KeepWork)
            {
                log.Report("工作目录已保留：" + workDir);
            }
            else
            {
                try
                {
                    if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
                }
                catch (Exception ex)
                {
                    log.Report("清理工作目录失败：" + ex.Message);
                }
            }
        }
    }

    private static string BuildLinuxInfoText(LinuxInfo linux)
    {
        var sb = new StringBuilder();
        sb.AppendLine("类型    : Linux 镜像");
        sb.AppendLine($"发行版  : {linux.Name}");
        sb.AppendLine($"版本    : {linux.Version ?? "未知"}");
        sb.AppendLine($"代号    : {linux.Codename ?? "未知"}");
        sb.AppendLine($"架构    : {linux.Architecture ?? "未知"}");
        sb.AppendLine($"形式    : {(linux.IsLive ? "Live 镜像" : "安装镜像")}");
        if (linux.RawInfo != null)
            sb.AppendLine($"标识    : {linux.RawInfo}");
        sb.AppendLine();
        sb.AppendLine("可在“Linux 预装软件包”里填写软件包，然后点“生成自动安装配置”。");
        return sb.ToString();
    }

    private static string BuildInfoText(IsoInfo info)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"文件    : {info.Path}");
        sb.AppendLine($"大小    : {IsoInspector.FormatSize(info.Size)}");
        sb.AppendLine($"产品版本: {info.MarketingName}（{info.Build.Display}）");
        sb.AppendLine($"系统架构: {info.Architecture}");
        sb.AppendLine($"默认语言: {info.Language ?? "未知"}");

        if (info.Wim is { Images.Count: > 0 } wim)
        {
            sb.AppendLine();
            sb.AppendLine("映像列表:");
            sb.AppendLine("  索引  名称                              EditionID              Build    大小");
            foreach (var image in wim.Images)
            {
                string size = image.TotalBytes > 0 ? IsoInspector.FormatSize(image.TotalBytes) : "-";
                sb.AppendLine($"  {image.Index,-5} {Truncate(image.Name, 32),-33} {Truncate(image.EditionId ?? "-", 20),-23} {(image.Build?.ToString() ?? "-"),-8} {size}");
            }
        }
        else
        {
            sb.AppendLine();
            sb.AppendLine("未解析到 sources\\install.wim 或 install.esd 的映像列表。");
        }

        return sb.ToString();
    }

    private static string Truncate(string text, int max)
    {
        if (text.Length <= max) return text;
        return text[..Math.Max(0, max - 1)] + "…";
    }

    private static string SuggestOutput(string isoPath)
    {
        string? dir = Path.GetDirectoryName(isoPath);
        return Path.Combine(dir ?? "", Path.GetFileNameWithoutExtension(isoPath) + "-custom.iso");
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryNormalizeKey(string value, out string? key, out string error)
    {
        string clean = new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (clean.Length != 25)
        {
            key = null;
            error = "产品密钥需要 25 位（5 组 × 5 位）。";
            return false;
        }

        key = string.Join('-', Enumerable.Range(0, 5).Select(i => clean.Substring(i * 5, 5)));
        error = "";
        return true;
    }

    private static bool TryParseKms(string value, out string? host, out int port, out string error)
    {
        host = value.Trim();
        port = 1688;

        int colon = host.LastIndexOf(':');
        if (colon > 0)
        {
            string portText = host[(colon + 1)..];
            if (!int.TryParse(portText, out port) || port is < 1 or > 65535)
            {
                host = null;
                error = "KMS 端口无效：" + portText;
                return false;
            }
            host = host[..colon];
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            host = null;
            error = "KMS 服务器需要主机名或 IP，例如 kms.contoso.com:1688";
            return false;
        }

        error = "";
        return true;
    }

    private sealed record PatchRequest(
        string IsoPath,
        string Output,
        bool UnlockOobe,
        int Index,
        string? Lang,
        string Account,
        string? Password,
        string? ComputerName,
        string? Disk,
        bool KeepWork,
        string? StartRunPath,
        bool StartRunIsBat,
        string? ProductName,
        string? Manufacturer,
        string? Model,
        string? SupportUrl,
        bool? DisableUpdate,
        string? ProductKey,
        string? KmsHost,
        int KmsPort,
        string? MergeIsoPath = null);
}
