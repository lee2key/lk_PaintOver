#ifndef AppVersion
  #error AppVersion is required
#endif
#ifndef AppExe
  #error AppExe is required
#endif

[Setup]
AppId={{21D81095-58AD-4211-87D2-C44F96A79247}
AppName=lk_PaintOver
AppVersion={#AppVersion}
AppPublisher=lee2key
DefaultDirName={localappdata}\Programs\lk_PaintOver
DefaultGroupName=lk_PaintOver
PrivilegesRequired=lowest
MinVersion=10.0
OutputBaseFilename=lk_PaintOver-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
AppMutex=Local\PaintOver.Desktop
SetupIconFile=PaintOver.ico
UninstallDisplayIcon={app}\lk_PaintOver.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\lk_PaintOver"; Filename: "{app}\lk_PaintOver.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\lk_PaintOver"; Filename: "{app}\lk_PaintOver.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\lk_PaintOver.exe"; Description: "Launch lk_PaintOver"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
procedure RemoveInstalledAutostart(const ValueName: String);
var
  Command: String;
  ExePath: String;
begin
  ExePath := ExpandConstant('{app}\lk_PaintOver.exe');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', ValueName, Command) then
    if CompareText(Command, '"' + ExePath + '" --startup') = 0 then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', ValueName);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RemoveInstalledAutostart('lk_PaintOver');
    RemoveInstalledAutostart('PaintOver');
  end;
end;
