; JavonixPOS — Windows installer (Inno Setup 6, https://jrsoftware.org/isinfo.php)
; Build:  .\Build-Release.ps1 -Version 1.0.1 ...   (publishes, signs, runs ISCC on this file, writes the update feed)
; Build-Release.ps1 passes /DAppVersion=x.y.z and, when signing, /DSign plus /Sjxpsign=... for the signing command.

#define AppName "JavonixPOS"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppPublisher "Jitdesigns LLC"
#define AppExe "JavonixPOS.exe"

[Setup]
AppId={{6C1F5E2A-7B0D-4C8E-9A51-3D2F8B6E4A10}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://pos.javonixone.com
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=JavonixPOS-Setup-{#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
SetupIconFile=..\src\JavonixPOS.App\Assets\javonixpos.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
; admin: firewall rules for the register-to-register link, and a shared data folder
PrivilegesRequired=admin
CloseApplications=yes
#ifdef Sign
; Signs the setup and the uninstaller with your code-signing certificate (same certificate as Citadel)
SignTool=jxpsign
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "autostart"; Description: "Start JavonixPOS when Windows starts (dedicated registers)"; GroupDescription: "Register:"; Flags: unchecked

[Dirs]
; the local SQLite database, license, backups and logs live here, writable by every Windows user on the register
Name: "{commonappdata}\JavonixPOS"; Permissions: users-modify

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{commonstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: autostart

[Run]
; create the local database now
Filename: "{app}\{#AppExe}"; Parameters: "--init-db"; Flags: runhidden waituntilterminated; StatusMsg: "Creating the local database…"
; let registers on the same network find and talk to each other (private/domain networks only)
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JavonixPOS register link"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JavonixPOS register discovery"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""JavonixPOS register link"" dir=in action=allow protocol=TCP localport=47821 profile=private,domain program=""{app}\{#AppExe}"""; Flags: runhidden waituntilterminated; StatusMsg: "Allowing registers to connect…"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""JavonixPOS register discovery"" dir=in action=allow protocol=UDP localport=47820 profile=private,domain program=""{app}\{#AppExe}"""; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "Open JavonixPOS"; Flags: nowait postinstall skipifsilent
; automatic update (the app runs this installer with /VERYSILENT /AUTOUPDATE): reopen JavonixPOS for the signed-in Windows user
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: IsAutoUpdate

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JavonixPOS register link"""; Flags: runhidden; RunOnceId: "fw1"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JavonixPOS register discovery"""; Flags: runhidden; RunOnceId: "fw2"

; The data folder (database, backups) is intentionally left behind on uninstall so a reinstall keeps every sale.

[Code]
function IsAutoUpdate: Boolean;
begin
  Result := Pos('/AUTOUPDATE', Uppercase(GetCmdTail)) > 0;
end;
