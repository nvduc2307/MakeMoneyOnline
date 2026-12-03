#define AppName "ManageLogin"
; Phiên bản lấy từ ISCC /DAppVersion=... (scripts/release.ps1 truyền vào từ csproj); mặc định khi build tay.
#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif
#define AppExe "ManageLogin.exe"

[Setup]
AppId={{B7D4C1E2-5A3F-4E8B-9C61-2F0A7D9E4B15}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=output
OutputBaseFilename=ManageLogin-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
SetupIconFile=..\app.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Chỉ shortcut trong Start Menu, không tạo shortcut desktop
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
