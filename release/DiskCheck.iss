[Setup]
AppId=DiskCheck.Sunkist228
AppName=DiskCheck
AppVersion={#MyVersion}
VersionInfoVersion={#NumericVersion}
AppPublisher=Sunkist228
AppPublisherURL=https://github.com/Sunkist228/DiskCheck
AppUpdatesURL=https://github.com/Sunkist228/DiskCheck/releases
DefaultDirName={autopf}\DiskCheck
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile=..\disk.ico
UninstallDisplayIcon={app}\DiskCheck.exe
AppMutex=Global\DiskCheck.Updates.1.9
CloseApplications=no
OutputDir=..\dist
OutputBaseFilename=DiskCheck-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\build\Portable\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\DiskCheck"; Filename: "{app}\DiskCheck.exe"

[UninstallDelete]
Type: files; Name: "{app}\highest.txt"
Type: files; Name: "{app}\previous.txt"
Type: filesandordirs; Name: "{app}\versions"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Current: AnsiString;
begin
  Result := '';
  if LoadStringFromFile(ExpandConstant('{app}\current.txt'), Current) then
    if (Trim(String(Current)) <> '{#MyVersion}') and (Trim(String(Current)) <> '1.9.0') then
      Result := CustomMessage('UseUpdater');
end;

[CustomMessages]
en.UseUpdater=Update from DiskCheck or uninstall the previous copy first. User reports are kept.
ru.UseUpdater=Используйте обновление внутри DiskCheck или сначала удалите другую версию. Отчёты сохранятся.
