; AC EVO GPS - the Windows installer (Inno Setup 6). Build it with build-installer.ps1, which passes AppVer and MapData.
; Per user: no administrator rights, installed under %LOCALAPPDATA%\Programs.

#ifndef AppVer
  #error Run build-installer.ps1 (it passes /DAppVer=<version>)
#endif
#ifndef MapData
  #error Run build-installer.ps1 (it passes /DMapData=<map data package>)
#endif

[Setup]
AppId={{3C9B7E21-8A4D-4F6B-9E2C-51D7A0B4C863}
AppName=AC EVO GPS
AppVersion={#AppVer}
AppVerName=AC EVO GPS {#AppVer}
AppPublisher=AC EVO GPS
DefaultDirName={localappdata}\Programs\AC EVO GPS
DefaultGroupName=AC EVO GPS
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
CloseApplicationsFilter=AcEvoGps.exe
SetupIconFile=..\src\AcEvoGps.App\Assets\app.ico
UninstallDisplayIcon={app}\AcEvoGps.exe
OutputDir=Output
OutputBaseFilename=AcEvoGpsSetup-{#AppVer}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "Start AC EVO GPS when I log in"; GroupDescription: "Other:"; Flags: unchecked

[Files]
Source: "..\publish\AcEvoGps.exe"; DestDir: "{app}"; Flags: ignoreversion
; the map data package: the app installs it on start when it is newer than the map it has (MapStore.InstallBundledIfNewer)
Source: "{#MapData}"; DestDir: "{app}\mapdata"; Flags: ignoreversion

[InstallDelete]
; only the package bundled with this version stays next to the app
Type: files; Name: "{app}\mapdata\acevo-mapdata-*.zip"

[Icons]
Name: "{group}\AC EVO GPS"; Filename: "{app}\AcEvoGps.exe"
Name: "{group}\Uninstall AC EVO GPS"; Filename: "{uninstallexe}"
Name: "{userdesktop}\AC EVO GPS"; Filename: "{app}\AcEvoGps.exe"; Tasks: desktopicon
Name: "{userstartup}\AC EVO GPS"; Filename: "{app}\AcEvoGps.exe"; Tasks: startup

[Run]
Filename: "{app}\AcEvoGps.exe"; Description: "Start AC EVO GPS now"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\mapdata"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and DirExists(ExpandConstant('{userappdata}\ACEVO-GPS')) then
    if MsgBox('Also delete your saved settings, trips, not-drivable list and map data?' + #13#10 + #13#10 +
              ExpandConstant('{userappdata}\ACEVO-GPS'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{userappdata}\ACEVO-GPS'), True, True, True);
end;
