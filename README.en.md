# WinIsoTool

[简体中文](README.md) | English

A customization tool for Windows and Linux installation images, available as both a **console application** and a **WPF desktop app**.

It writes a standard `autounattend.xml`, generates unattended Linux installation configs, and uses DISM / oscdimg to turn an original ISO into a ready-to-deploy custom image.

- Supports Windows 7 / 8 / 8.1 / 10 / 11 installation images (Windows 7 / 8 use `install.wim`; newer versions also support `install.esd`)
- Generates unattended install configs for Ubuntu, Kali / Debian, CentOS / RHEL / Rocky / AlmaLinux / Fedora, and more
- Merges two Windows images into one installer ISO, or configures Linux + Windows dual boot separately
- Runs entirely offline

**Version compatibility**

- Windows 7 / 8 / 8.1: `install.wim` only; the answer file trims OOBE settings to what each version supports
- Older images that contain only BIOS boot files (`boot\etfsboot.com`) produce a BIOS-bootable ISO; UEFI boot requires `efi\microsoft\boot\efisys.bin` in the source ISO
- Windows 7 has no Microsoft account OOBE screens, so `--unlockoobe` applies only the supported skips

## Features

| Feature | Description |
| --- | --- |
| Unlock OOBE | Skips network and Microsoft account screens, creates a local administrator automatically |
| Custom partitioning | EFI / MSR / WIN / DATA layout, sizes in MB or `rest` |
| Image selection | Reads WIM / ESD files and lists all images; choose the default by index |
| First-logon program | Bundles an exe / bat into the ISO, copies it to `C:\WinIsoTool`, runs it at first logon |
| Branding | Customizes the winver name, OEM manufacturer, model, and support URL |
| Updates & activation | Disables / restores Windows Update, enters a product key, configures an enterprise KMS server |
| Linux unattended install | Generates Ubuntu `autoinstall`, CentOS / RHEL Kickstart, or Kali / Debian `preseed`, with extra packages |
| Dual boot | Merges two Windows images into one ISO, or configures Linux + Windows in a chosen order |

## Requirements

- Windows 10 / 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download) when building from source
- Windows ADK "Deployment Tools" for `oscdimg.exe`. The app opens the ADK download page on first launch; you can also place `oscdimg.exe` in the program folder or a `tools` subfolder
- **Administrator privileges** to merge two Windows images (DISM)
- Free disk space of roughly 2–3× the ISO size for extraction and repackaging

## Quick Start

### Inspect an image

```powershell
WinIsoTool.exe D:\Win11.iso
```

### Skip OOBE and customize partitions

```powershell
WinIsoTool.exe D:\Win11.iso --unlockoobe --disk "EFI:300,MSR:16,WIN:153600,DATA:rest"
```

Output defaults to the source ISO directory as `<original-name>-custom.iso`.

### Extract only

```powershell
WinIsoTool.exe D:\Win11.iso --extract D:\Win11-files
```

### Desktop app

```powershell
dotnet run --project .\gui\WinIsoToolGui.csproj
```

Or run the published `publish\gui\WinIsoToolGui.exe`.

## Command-Line Options

Both `--option value` and `--option=value` are accepted.

### General

| Option | Description |
| --- | --- |
| `--help`, `-h` | Show help |
| `--extract <dir>` | Extract ISO contents to a folder |
| `--patch <output.iso>` | Set the output ISO path |
| `--work <dir>` | Set the temporary working directory |
| `--keep-work` | Keep the working directory for inspection |
| `--index <N>` | Select the install image index (default 1) |
| `--lang <language>` | System language (default: read from the ISO) |

### Windows

| Option | Description |
| --- | --- |
| `--unlockoobe` | Skip network / Microsoft account screens, create a local administrator |
| `--disk <layout>` | Custom partitions, e.g. `EFI:300,MSR:16,WIN:rest` |
| `--account <name>` | Local account name (default `User`) |
| `--password <password>` | Local account password (default: empty) |
| `--computer-name <name>` | Computer name (default: random) |
| `--startrun` | Enable the first-logon program; requires `--exe` or `--bat` |
| `--exe <path>` | Executable to run at first logon |
| `--bat <path>` | Batch file to run at first logon |
| `--productname <name>` | Name shown by winver |
| `--manufacturer <name>` | OEM manufacturer |
| `--model <model>` | OEM model |
| `--support-url <url>` | OEM support URL |
| `--disableupdate` | Disable Windows Update |
| `--enableupdate` | Restore Windows Update |
| `--productkey <key>` | Enter a valid 25-character product key during setup |
| `--kms-server <host:port>` | Enterprise KMS server (default port 1688) |

### Linux

| Option | Description |
| --- | --- |
| `--linux-packages <list>` | Extra packages, space- or comma-separated |
| `--linux-out <dir>` | Output folder (default `<ISO-name>-linux`) |
| `--linux-hostname <name>` | Hostname after installation |
| `--linux-user <name>` | Regular user name (the root password is set to the same value) |
| `--linux-password <password>` | Account password (default: same as user name) |

### Dual Boot

| Option | Description |
| --- | --- |
| `--second-iso <ISO>` | Path to the second ISO |
| `--merge` | Merge two Windows ISOs into one installer ISO |
| `--windows-first` | Configure Windows before Linux (default: Linux first) |

## Partition Layout

`--disk` takes a comma-separated list of `type:size` entries:

| Type | Default size | Format | Purpose |
| --- | --- | --- | --- |
| `EFI` | 300 MB | FAT32 | System boot partition |
| `MSR` | 16 MB | — | Microsoft reserved partition |
| `WIN` | Remaining space | NTFS | Installation target (C:) |
| `DATA` | Remaining space | NTFS | Extra data partition (D: and later) |

Sizes are in MB; `rest` consumes the remaining space. Custom partitioning uses `WillWipeDisk=true`, so **the target disk will be erased during setup**. Back up your data first.

## Dual Boot

Adding `--second-iso` enables the dual-boot workflow. The tool inspects both ISOs first:

- **Two Windows + `--merge`**: extracts the first ISO, appends every image from the second ISO's `install.wim` via `DISM /Export-Image`, and outputs `<first-ISO-name>-merged.iso`. Pick a system from the image list during setup.
- **Two Windows without merging**: processes them in order and outputs `<ISO-name>-windows.iso` for each.
- **Linux + Windows**: configures Linux first, then Windows by default; add `--windows-first` to swap. Linux outputs its unattended config, Windows outputs `<ISO-name>-windows.iso`.
- **Two Linux ISOs**: not supported.

No third-party bootloader (rEFInd / GRUB) is installed:

1. Press `F12` (or your motherboard's boot-menu key) at startup.
2. Choose Windows Boot Manager or the Linux entry in the UEFI boot menu.
3. Change the default system order in BIOS / UEFI if needed.

### Merge limitations

- Both images must use `install.wim`; `install.esd` cannot be appended.
- Merging requires administrator privileges.
- If the two Windows versions differ, the boot files come from the first ISO — test before deploying.
- Merged image indexes are ordered "first ISO, then second ISO".

Example:

```powershell
WinIsoTool.exe D:\Win11.iso --second-iso D:\Win10.iso --merge --unlockoobe
```

## Linux Unattended Install

| Distribution | Output | Location | Boot parameter |
| --- | --- | --- | --- |
| Ubuntu | `autoinstall/user-data`, `meta-data` | ISO root `autoinstall/` | `autoinstall ds=nocloud;s=/cdrom/autoinstall/` |
| CentOS / RHEL / Rocky / AlmaLinux / Fedora | `ks.cfg` | ISO root | `inst.ks=cdrom:/ks.cfg inst.noninteractive` |
| Kali / Debian | `preseed.cfg` | ISO root | `auto=true priority=critical preseed/file=/cdrom/preseed.cfg` |

CentOS / RHEL family detection reads the distribution name, version, and architecture from `.discinfo` and `.treeinfo`.

```powershell
WinIsoTool.exe D:\ubuntu.iso --linux-packages "vim htop curl git" --linux-hostname devbox --linux-user dev --linux-password 123456
```

Kickstart and preseed both use automatic whole-disk partitioning, which erases the target disk.

## Build & Publish

```powershell
# Build
dotnet build .\WinIsoTool.csproj
dotnet build .\gui\WinIsoToolGui.csproj

# Publish (framework-dependent)
dotnet publish .\WinIsoTool.csproj -c Release -o .\publish\cli
dotnet publish .\gui\WinIsoToolGui.csproj -c Release -o .\publish\gui
```

Published builds require the .NET 8 Runtime on the target machine; the desktop app requires the .NET 8 Desktop Runtime.

## Project Layout

```
WinIsoTool/
├─ Program.cs              CLI entry point and workflow
├─ CliOptions.cs           Command-line parsing
├─ IsoImage.cs             ISO mounting and reading
├─ IsoInspector.cs         Image info and image list
├─ IsoTools.cs             Extraction and oscdimg packaging
├─ WimReader.cs            WIM metadata reader
├─ WindowsBuild.cs         Architecture and version helpers
├─ UnattendBuilder.cs      autounattend.xml generation
├─ LinuxImage.cs           Linux detection and unattended configs
├─ DualIso.cs              Dual-boot planning and DISM image merging
├─ WinIsoTool.csproj
├─ gui/                    WPF desktop app (shares core sources)
└─ html/                   Static product website
```

## Website

`html/` contains a static site with a landing page, documentation, examples, and downloads.

```powershell
cd html
python -m http.server 8080
```

The download page reads `download.json` from the same folder:

```json
{
  "lasted": "https://example.com/download/WinIsoTool-latest.zip",
  "old": "https://example.com/download/WinIsoTool-1.0.zip"
}
```

`lasted` is the latest build URL and `old` is the previous build URL; empty values disable the corresponding button. Opening the HTML directly via `file://` blocks local JSON requests, so use a local server or deploy the site.

## FAQ

**"oscdimg.exe not found"**

Install the Windows ADK "Deployment Tools", or place `oscdimg.exe` in the program folder / `tools` subfolder.

**DISM error while merging**

Run as administrator and make sure both ISOs use `install.wim`. The raw DISM output is printed to help diagnose the issue.

**The new ISO does not boot**

Verify the source ISO is intact and contains `boot\etfsboot.com` and `efi\microsoft\boot\efisys.bin`.

**Where is the output?**

Next to the source ISO by default: `-custom.iso` for a single image, `-windows.iso` for separate dual-boot configuration, and `-merged.iso` for merge mode.

## Disclaimer

- Use this tool only for lawful system deployment and personalization, and comply with Microsoft and Linux distribution licenses.
- Only use product keys and enterprise KMS servers you are legally entitled to.
- Windows is a trademark of Microsoft Corporation.
- This repository does not currently include an open-source license.
