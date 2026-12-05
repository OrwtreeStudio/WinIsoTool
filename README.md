# WinIsoTool

简体中文 | [English](README.en.md)

Windows / Linux 安装镜像定制工具，提供**控制台**与 **WPF 图形界面**两种入口。

通过写入标准的 `autounattend.xml`、生成 Linux 自动安装配置，以及调用 DISM / oscdimg，把原始 ISO 变成可直接部署的定制镜像。

- 支持 Windows 7 / 8 / 8.1 / 10 / 11 安装镜像（Win7 / 8 使用 `install.wim`，较新版本也支持 `install.esd`）
- 支持 Ubuntu、Kali / Debian、CentOS / RHEL / Rocky / AlmaLinux / Fedora 等 Linux 镜像的自动安装配置
- 支持两个 Windows 合并为一个安装 ISO，或 Linux + Windows 双系统分别配置
- 全部在本地运行，不需要联网

**版本兼容性**

- Windows 7 / 8 / 8.1：仅支持 `install.wim`，应答文件会按系统版本裁剪 OOBE 设置
- 只有 BIOS 引导文件（`boot\etfsboot.com`）的旧镜像会生成 BIOS 启动 ISO；需要 UEFI 启动时，源 ISO 必须包含 `efi\microsoft\boot\efisys.bin`
- Windows 7 本身没有微软账户 OOBE 页面，`--unlockoobe` 只会应用适用于它的跳过项

## 功能

| 功能 | 说明 |
| --- | --- |
| 解锁 OOBE | 跳过联网与微软账户页面，自动创建本地管理员账户 |
| 自定义分区 | 按 EFI / MSR / WIN / DATA 规划磁盘，大小可写 MB 或 `rest` |
| 映像选择 | 读取 WIM / ESD 并列出全部映像，按索引选择默认安装版本 |
| 首次登录运行 | 把 exe / bat 打包进 ISO，复制到 `C:\WinIsoTool`，首次登录自动执行 |
| 品牌信息 | 修改 winver 显示名称、OEM 制造商、型号与支持网址 |
| 更新与激活 | 禁用 / 恢复 Windows Update，自动输入产品密钥，连接企业 KMS |
| Linux 自动安装 | 生成 Ubuntu `autoinstall`、CentOS / RHEL 系 `Kickstart` 或 Kali / Debian `preseed`，预装指定软件包 |
| 双系统 | 两个 Windows 合并为单 ISO；Linux + Windows 按指定顺序分别配置 |

## 环境要求

- Windows 10 / 11（x64）
- [.NET 8 SDK](https://dotnet.microsoft.com/download)（自行构建时需要）
- Windows ADK 的“部署工具”，用于提供 `oscdimg.exe`。首次启动程序会自动打开 ADK 下载页，也可以把 `oscdimg.exe` 放到程序目录或 `tools` 子目录
- 合并两个 Windows 镜像时需要**管理员权限**（DISM）
- 重新打包 ISO 需要约 ISO 体积 2–3 倍的临时磁盘空间

## 快速开始

### 只查看镜像信息

```powershell
WinIsoTool.exe D:\Win11.iso
```

### 跳过 OOBE 并自定义分区

```powershell
WinIsoTool.exe D:\Win11.iso --unlockoobe --disk "EFI:300,MSR:16,WIN:153600,DATA:rest"
```

输出默认与源 ISO 同目录，命名为 `<原文件名>-custom.iso`。

### 只解压 ISO

```powershell
WinIsoTool.exe D:\Win11.iso --extract D:\Win11-files
```

### 图形界面

```powershell
dotnet run --project .\gui\WinIsoToolGui.csproj
```

或直接运行发布产物 `publish\gui\WinIsoToolGui.exe`。

## 命令行参数

参数支持 `--参数 值` 与 `--参数=值` 两种写法。

### 通用

| 参数 | 说明 |
| --- | --- |
| `--help`, `-h` | 显示帮助 |
| `--extract <目录>` | 解压 ISO 内容到指定目录 |
| `--patch <输出.iso>` | 指定输出 ISO 路径 |
| `--work <目录>` | 指定临时工作目录 |
| `--keep-work` | 保留临时工作目录，便于检查 |
| `--index <N>` | 选择安装映像索引（默认 1） |
| `--lang <语言>` | 系统语言（默认从 ISO 读取） |

### Windows 定制

| 参数 | 说明 |
| --- | --- |
| `--unlockoobe` | 跳过联网 / 微软账户，自动创建本地管理员账户 |
| `--disk <布局>` | 自定义分区，例如 `EFI:300,MSR:16,WIN:rest` |
| `--account <用户名>` | 本地账户名（默认 `User`） |
| `--password <密码>` | 本地账户密码（默认空密码） |
| `--computer-name <名称>` | 计算机名（默认随机） |
| `--startrun` | 启用首次登录运行程序，需配合 `--exe` 或 `--bat` |
| `--exe <路径>` | 首次登录运行的 exe |
| `--bat <路径>` | 首次登录运行的 bat |
| `--productname <名称>` | winver 显示的系统名称 |
| `--manufacturer <制造商>` | OEM 制造商 |
| `--model <型号>` | OEM 型号 |
| `--support-url <URL>` | OEM 支持网址 |
| `--disableupdate` | 禁用 Windows 自动更新 |
| `--enableupdate` | 恢复 Windows 自动更新 |
| `--productkey <密钥>` | 安装时自动输入 25 位正版密钥 |
| `--kms-server <host:端口>` | 企业 KMS 服务器（默认端口 1688） |

### Linux

| 参数 | 说明 |
| --- | --- |
| `--linux-packages <列表>` | 预装软件包，空格或逗号分隔 |
| `--linux-out <目录>` | 配置输出目录（默认 `<ISO名>-linux`） |
| `--linux-hostname <名称>` | 安装后的主机名 |
| `--linux-user <用户名>` | 普通账户名（root 密码同时设为该密码） |
| `--linux-password <密码>` | 账户密码（默认与用户名相同） |

### 双系统

| 参数 | 说明 |
| --- | --- |
| `--second-iso <ISO>` | 第二个 ISO 文件 |
| `--merge` | 两个 Windows 合并为一个安装 ISO |
| `--windows-first` | Linux + Windows 时优先配置 Windows（默认先 Linux） |

## 分区写法

`--disk` 使用逗号分隔的分区列表，每项格式为 `类型:大小`：

| 类型 | 默认大小 | 格式 | 说明 |
| --- | --- | --- | --- |
| `EFI` | 300 MB | FAT32 | 系统引导分区 |
| `MSR` | 16 MB | — | Microsoft 保留分区 |
| `WIN` | 剩余空间 | NTFS | 安装目标分区（C:） |
| `DATA` | 剩余空间 | NTFS | 额外数据分区（D: 起） |

大小单位为 MB，`rest` 表示占用剩余空间。自定义分区使用 `WillWipeDisk=true`，**安装时会清空目标磁盘**，请提前备份。

## 双系统

加上 `--second-iso` 后进入双系统流程，工具会先识别两个 ISO 的类型：

- **两个 Windows + `--merge`**：解压第一个 ISO，用 `DISM /Export-Image` 把第二个 ISO 的 `install.wim` 全部映像追加进去，重新打包为 `<第一个ISO名>-merged.iso`。安装时在映像列表中按合并后的索引选择版本。
- **两个 Windows（不合并）**：依次处理，分别输出 `<ISO名>-windows.iso`。
- **Linux + Windows**：默认先配置 Linux，再配置 Windows；加 `--windows-first` 交换顺序。Linux 输出自动安装配置，Windows 输出 `<ISO名>-windows.iso`。
- **两个 Linux**：暂不支持。

安装完成后不安装 rEFInd / GRUB 等第三方引导：

1. 开机按 `F12`（或主板对应的启动菜单键）；
2. 在 UEFI 启动菜单中选择 Windows Boot Manager 或 Linux 引导项；
3. 需要修改默认系统时，进入 BIOS / UEFI 调整启动顺序。

### 合并限制

- 两个镜像都必须是 `install.wim` 格式，`install.esd` 不支持追加；
- 合并需要管理员权限；
- 两个 ISO 的 Windows 版本不同时，引导以第一个 ISO 为准，建议先测试；
- 合并后的映像索引顺序为“先第一个 ISO、后第二个 ISO”。

示例：

```powershell
WinIsoTool.exe D:\Win11.iso --second-iso D:\Win10.iso --merge --unlockoobe
```

## Linux 自动安装

工具会识别发行版并生成对应配置：

| 发行版 | 输出 | 放置位置 | 启动参数 |
| --- | --- | --- | --- |
| Ubuntu | `autoinstall/user-data`、`meta-data` | ISO 根目录 `autoinstall/` | `autoinstall ds=nocloud;s=/cdrom/autoinstall/` |
| CentOS / RHEL / Rocky / AlmaLinux / Fedora | `ks.cfg` | ISO 根目录 | `inst.ks=cdrom:/ks.cfg inst.noninteractive` |
| Kali / Debian | `preseed.cfg` | ISO 根目录 | `auto=true priority=critical preseed/file=/cdrom/preseed.cfg` |

CentOS / RHEL 系通过 `.discinfo`、`.treeinfo` 读取发行版名称、版本和架构。

```powershell
WinIsoTool.exe D:\ubuntu.iso --linux-packages "vim htop curl git" --linux-hostname devbox --linux-user dev --linux-password 123456
```

Kickstart 与 preseed 都使用整盘自动分区，安装会清空目标磁盘。

## 构建与发布

```powershell
# 构建
dotnet build .\WinIsoTool.csproj
dotnet build .\gui\WinIsoToolGui.csproj

# 发布（框架依赖）
dotnet publish .\WinIsoTool.csproj -c Release -o .\publish\cli
dotnet publish .\gui\WinIsoToolGui.csproj -c Release -o .\publish\gui
```

发布产物需要目标机器安装 .NET 8 运行时；图形界面需要 .NET 8 Desktop Runtime。

## 项目结构

```
WinIsoTool/
├─ Program.cs              CLI 入口、流程编排
├─ CliOptions.cs           命令行参数解析
├─ IsoImage.cs             ISO 挂载与读取
├─ IsoInspector.cs         镜像信息、映像列表
├─ IsoTools.cs             解压、oscdimg 打包
├─ WimReader.cs            WIM 元数据读取
├─ WindowsBuild.cs         架构与版本辅助
├─ UnattendBuilder.cs      autounattend.xml 生成
├─ LinuxImage.cs           Linux 检测与自动安装配置
├─ DualIso.cs              双系统规划与 DISM 映像合并
├─ WinIsoTool.csproj
├─ gui/                    WPF 图形界面（复用根目录核心源码）
└─ html/                   产品介绍网站（纯静态）
```

## 产品网站

`html/` 下是可直接部署的静态网站，包含首页、使用文档、场景示例与下载页。

```powershell
cd html
python -m http.server 8080
```

下载页会读取同目录的 `download.json`：

```json
{
  "lasted": "https://example.com/download/WinIsoTool-latest.zip",
  "old": "https://example.com/download/WinIsoTool-1.0.zip"
}
```

`lasted` 为最新版本地址，`old` 为旧版本地址，留空则按钮置灰。直接双击 HTML 时浏览器会拦截本地 JSON 请求，请使用本地服务器或部署后访问。

## 常见问题

**提示找不到 oscdimg.exe**

安装 Windows ADK 的“部署工具”，或把 `oscdimg.exe` 放到程序目录 / `tools` 子目录。

**合并时报 DISM 错误**

确认以管理员身份运行，且两个 ISO 都使用 `install.wim`；DISM 的原始输出会一并打印。

**生成 ISO 后无法引导**

确认源 ISO 完整，且包含 `boot\etfsboot.com` 与 `efi\microsoft\boot\efisys.bin`。

**输出文件在哪里**

默认与源 ISO 同目录：单系统 `-custom.iso`，双系统分别配置 `-windows.iso`，合并模式 `-merged.iso`。

## 声明

- 本工具仅用于合法的系统部署与个性化配置，请遵守 Microsoft 及对应 Linux 发行版的许可协议。
- 请只使用你合法持有的产品密钥与企业 KMS 服务器。
- Windows 是 Microsoft Corporation 的商标。
- 本仓库暂未附带开源许可证。
