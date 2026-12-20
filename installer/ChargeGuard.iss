; Inno Setup script for ChargeGuard. Built by .github/workflows/release.yml:
;   iscc /DAppVersion=0.3.0 /DSourceDir=..\publish /DInpOutDir=..\inpout installer\ChargeGuard.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif

[Setup]
AppId={{6C1F3B9E-6A47-4C1B-9C59-1E0B7C2A8F31}
AppName=ChargeGuard
AppVersion={#AppVersion}
AppVerName=ChargeGuard {#AppVersion}
AppPublisher=carbonell95
AppPublisherURL=https://github.com/carbonell95/charge-guard
AppSupportURL=https://github.com/carbonell95/charge-guard/issues
AppUpdatesURL=https://github.com/carbonell95/charge-guard/releases
DefaultDirName={autopf}\ChargeGuard
DefaultGroupName=ChargeGuard
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\out
OutputBaseFilename=ChargeGuard-Setup
UninstallDisplayIcon={app}\ChargeGuard.exe
UninstallDisplayName=ChargeGuard
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
WizardStyle=modern
SetupIconFile=..\src\ChargeGuard.App\Assets\ChargeGuard.ico
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
MinVersion=10.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Types]
Name: "full"; Description: "Standard installation"
Name: "mac"; Description: "Boot Camp Mac (includes the InpOut port driver)"
Name: "custom"; Description: "Custom"; Flags: iscustom

[Components]
Name: "app"; Description: "ChargeGuard"; Types: full mac custom; Flags: fixed
#ifdef InpOutDir
Name: "inpout"; Description: "InpOut x64 port driver (only needed on Intel Macs running Boot Camp)"; Types: mac
#endif

[Tasks]
Name: "autostart"; Description: "Start ChargeGuard with Windows (as administrator, no prompt) - recommended"; GroupDescription: "Startup:"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\ChargeGuard.exe"; DestDir: "{app}"; Flags: ignoreversion; Components: app
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion; Components: app
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion; Components: app
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion; Components: app
Source: "..\docs\*"; DestDir: "{app}\docs"; Flags: ignoreversion recursesubdirs; Components: app
#ifdef InpOutDir
Source: "{#InpOutDir}\inpoutx64.dll"; DestDir: "{app}"; Flags: ignoreversion; Components: inpout
Source: "{#InpOutDir}\license.txt"; DestDir: "{app}"; DestName: "InpOut-LICENSE.txt"; Flags: ignoreversion; Components: inpout
#endif

[Icons]
Name: "{group}\ChargeGuard"; Filename: "{app}\ChargeGuard.exe"
Name: "{group}\Uninstall ChargeGuard"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ChargeGuard"; Filename: "{app}\ChargeGuard.exe"; Tasks: desktopicon

[Run]
; Autostart: Task Scheduler task with highest privileges, so the app starts elevated at logon.
Filename: "{sys}\schtasks.exe"; Parameters: "/Create /TN ""ChargeGuard"" /TR ""\""{app}\ChargeGuard.exe\"""" /SC ONLOGON /RL HIGHEST /F"; Flags: runhidden; Tasks: autostart
; Start the app after installing (also after a silent update).
Filename: "{app}\ChargeGuard.exe"; Description: "Start ChargeGuard now"; Flags: nowait postinstall runascurrentuser

[UninstallRun]
; Give charging back to the firmware defaults and remove the autostart task.
Filename: "{app}\ChargeGuard.exe"; Parameters: "--restore-defaults"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreDefaults"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""ChargeGuard"" /F"; Flags: runhidden; RunOnceId: "DeleteTask"

[UninstallDelete]
Type: files; Name: "{app}\ChargeGuard.old.exe"
Type: files; Name: "{app}\installed.marker"

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    SaveStringToFile(ExpandConstant('{app}\installed.marker'), '', False);
end;

function InitializeUninstall(): Boolean;
var
  Code: Integer;
begin
  // Close the running tray app so its files can be removed.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM ChargeGuard.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := True;
end;
