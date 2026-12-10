#define AppVersion "1.0.0"

[Setup]
AppId={{1F03601A-38B0-41BA-B8DD-C8D8D34936B1}
AppName=Aero Dock
AppVersion={#AppVersion}
AppPublisher=R1XIT
AppPublisherURL=https://t.me/rixitDev
AppSupportURL=https://github.com/R1XIT/Aero-Dock/issues
DefaultDirName={localappdata}\Programs\Aero Dock
DefaultGroupName=Aero Dock
PrivilegesRequired=lowest
MinVersion=10.0
OutputDir=..\bin\release
OutputBaseFilename=AeroDock-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\AeroDock.exe
CloseApplications=yes
CloseApplicationsFilter=AeroDock.exe,AeroDock.Settings.exe
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\bin\release-app\AeroDock.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\release-app\AeroDock.Settings.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Aero Dock"; Filename: "{app}\AeroDock.exe"
Name: "{group}\Настройки Aero Dock"; Filename: "{app}\AeroDock.Settings.exe"
Name: "{autodesktop}\Aero Dock"; Filename: "{app}\AeroDock.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Run]
Filename: "{app}\AeroDock.exe"; Description: "Запустить Aero Dock"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then begin
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'AeroDock', Value) then
      if CompareText(Value, '"' + ExpandConstant('{app}\AeroDock.exe') + '"') = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'AeroDock');
  end;
end;
