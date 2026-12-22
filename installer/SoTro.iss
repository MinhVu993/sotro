; Script đóng gói bộ cài đặt thương mại Windows (Inno Setup 6) cho Sổ Trọ (UniStayDesktop)
#ifndef MyAppVersion
  #define MyAppVersion "1.2.0"
#endif

[Setup]
AppId={{8E7B4F9A-3C2D-4A1E-9B6F-7D8E9A0B1C2D}
AppName=Sổ Trọ
AppVersion={#MyAppVersion}
AppVerName=Sổ Trọ v{#MyAppVersion}
AppPublisher=Sổ Trọ
DefaultDirName={autopf}\SoTro
DefaultGroupName=Sổ Trọ
AllowNoIcons=yes
DisableDirPage=no
OutputDir=..\releases
OutputBaseFilename=SoTro-Setup-v{#MyAppVersion}
SetupIconFile=..\Assets\logo.ico
UninstallDisplayIcon={app}\UniStayDesktop.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=yes
PrivilegesRequired=admin

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Tạo biểu tượng trên màn hình chính (Desktop)"; GroupDescription: "Tùy chọn bổ sung:"

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.db,*.db-wal,*.db-shm"

[Icons]
Name: "{group}\Sổ Trọ"; Filename: "{app}\UniStayDesktop.exe"
Name: "{group}\Gỡ cài đặt Sổ Trọ"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Sổ Trọ"; Filename: "{app}\UniStayDesktop.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\UniStayDesktop.exe"; Description: "Mở Sổ Trọ ngay sau khi cài đặt"; Flags: nowait postinstall skipifsilent

