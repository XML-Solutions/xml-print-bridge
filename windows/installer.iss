#define Name "XML Print Bridge"
#define Exe "XmlPrintBridge.exe"

[Setup]
AppId={{6F0B7C1E-3C55-4B0B-9B67-5E0E5D3B6A41}
AppName={#Name}
AppVersion={#Version}
AppPublisher=XML Studio
AppPublisherURL=https://xmls.app
DefaultDirName={localappdata}\Programs\{#Name}
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dark
ShowLanguageDialog=auto
CloseApplications=no
SetupIconFile={#Stage}\icon.ico
UninstallDisplayIcon={app}\{#Exe}
OutputDir={#Out}
OutputBaseFilename=XML-Print-Bridge-Setup-{#Version}

[Languages]
Name: en; MessagesFile: "compiler:Default.isl"
Name: es; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.CloseFailed={#Name} could not be closed. Quit it from the icon next to the clock and try again.
es.CloseFailed=No se pudo cerrar {#Name}. Ciérralo desde el icono junto al reloj y vuelve a intentarlo.

[InstallDelete]
Type: filesandordirs; Name: "{app}\bridge"
Type: filesandordirs; Name: "{app}\preview"

[Files]
Source: "{#Stage}\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\{#Name}"; Filename: "{app}\{#Exe}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#Name}"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#Exe}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#Exe}"; Parameters: "--quit"; RunOnceId: "Quit"

[UninstallDelete]
Type: files; Name: "{app}\sumatra\SumatraPDF-settings.txt"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Current: String;
begin
  Result := '';
  Current := ExpandConstant('{app}\{#Exe}');
  if FileExists(Current) then
    if (not Exec(Current, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code)) or (Code <> 0) then
      Result := CustomMessage('CloseFailed');
end;
