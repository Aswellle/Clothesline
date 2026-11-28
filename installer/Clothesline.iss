; Clothesline installer (Inno Setup 6).
;
; Build with installer/build-installer.ps1, which publishes the app to
; artifacts/installer/payload first, optionally signs the executable, then
; invokes this script and signs the resulting setup.
;
; The directory page stays enabled so the user can pick any install location;
; the default is "%ProgramFiles%\Clothesline" for an all-users install (or
; "%LocalAppData%\Programs\Clothesline" when the user chooses a per-user
; install via the privilege dialog).

#define MyAppName "Clothesline"
; The build script passes the real version (read from Directory.Build.props)
; as /DMyAppVersion=...; the fallback keeps a bare ISCC compile working.
#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif
#define MyAppPublisher "Clothesline contributors"
#define MyAppExeName "Clothesline.App.exe"
#define MyAppId "{{A8BD941C-D35E-4C69-BBAE-7B50448C8A9D}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} setup
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
DefaultDirName={autopf}\Clothesline
DefaultGroupName=Clothesline
; The user may choose any install directory.
DisableDirPage=no
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
; All-users install by default; a standard user can switch to a per-user
; install, which lands under %LocalAppData%\Programs.
PrivilegesRequired=admin
; /ALLUSERS and /CURRENTUSER stay available for scripted per-user installs.
PrivilegesRequiredOverridesAllowed=commandline dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename=Clothesline-{#MyAppVersion}-setup
SetupIconFile=..\src\Clothesline.App\Assets\Clothesline.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
AppMutex=Clothesline.SingleInstance.9f3a

[Messages]
; The payload's bulk is the bundled OCR engine; spell that out on the
; directory page instead of a bare disk-space figure.
DiskSpaceMBLabel=至少需要有 [mb] MB 的可用磁盘空间。其中约 350 MB 来自内置的 PaddleOCR 本地图片文字识别（OCR）推理引擎与模型：离线识别图片中的文字供搜索使用，仅在本机运行、默认关闭、不联网上传。

[Languages]
; Vendored from the official Inno Setup translation repository (same license
; as Inno Setup itself); keeps the installer UI in Chinese like the app.
Name: "chinesesimplified"; MessagesFile: "languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\artifacts\installer\payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

; User data lives in %LocalAppData%\ClotheslineDev and is intentionally kept
; on uninstall (history, pinned cards and settings survive reinstall).
