; ============================================================
;  WinIsoTool 安装脚本（Inno Setup 6）
;
;  编译前先生成发布文件：
;    dotnet publish .\WinIsoTool.csproj -c Release -o .\publish\cli
;    dotnet publish .\gui\WinIsoToolGui.csproj -c Release -o .\publish\gui
;
;  然后编译本脚本：
;    ISCC.exe installer\WinIsoTool.iss
;
;  输出：publish\installer\WinIsoTool-Setup-<版本>.exe
; ============================================================

#define MyAppName "WinIsoTool"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Orwtree Studio"
#define MyAppURL "https://github.com/OrwtreeStudio/WinIsoTool"
#define MyAppExeName "WinIsoToolGui.exe"
#define MyCliExeName "WinIsoTool.exe"

[Setup]
AppId={{B7F3A0C2-5D4E-4F1B-9C7A-2E8D6B3A1F05}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName=C:\Program Files\OrwtreeApps\WinIsoTool
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\publish\installer
OutputBaseFilename=WinIsoTool-Setup-{#MyAppVersion}
SetupIconFile=..\assets\winisotool.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
PrivilegesRequired=admin

[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
CliShortcut=命令行
ReadmeShortcut=使用说明
english.CliShortcut=Command Line
english.ReadmeShortcut=Documentation

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Dirs]
; oscdimg.exe 可以放在这里，重新打包 ISO 时程序会自动查找
Name: "{app}\tools"; Permissions: users-modify

[Files]
Source: "..\publish\gui\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\publish\cli\*"; DestDir: "{app}\cli"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.en.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\winisotool.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\{cm:CliShortcut}"; Filename: "{cmd}"; Parameters: "/k ""{app}\cli\{#MyCliExeName}"" --help"; WorkingDir: "{app}\cli"
Name: "{group}\{cm:ReadmeShortcut}"; Filename: "{app}\README.md"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function HasDotNet8Desktop: Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*'), FindRec) then
  try
    repeat
      if (FindRec.Attributes and $10) <> 0 then
      begin
        Result := True;
        Exit;
      end;
    until not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function RuntimeWarning: String;
begin
  if ActiveLanguage = 'chinesesimp' then
    Result := '未检测到 .NET 8 Desktop Runtime（桌面运行时）。' + #13#10 + #13#10 +
              '图形界面需要它才能启动。' + #13#10 +
              '点击“是”打开下载页面，安装运行时后重新运行本安装程序；' + #13#10 +
              '点击“否”继续安装（仅使用命令行版时可忽略）。'
  else
    Result := 'The .NET 8 Desktop Runtime was not detected.' + #13#10 + #13#10 +
              'The graphical interface requires it to start.' + #13#10 +
              'Click Yes to open the download page, then run this installer again after installing it.' + #13#10 +
              'Click No to continue anyway (safe if you only use the command-line version).';
end;

function InitializeSetup: Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if HasDotNet8Desktop then
    Exit;

  if MsgBox(RuntimeWarning, mbConfirmation, MB_YESNO) = IDYES then
  begin
    ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0', '', '', SW_SHOW, ewNoWait, ErrorCode);
    Result := False;
  end;
end;
