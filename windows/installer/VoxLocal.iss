; VoxLocal — script d'installation Inno Setup 6
; Compilation : ISCC.exe VoxLocal.iss
; Prérequis : dotnet publish effectué. Le modèle N'EST PLUS embarqué (§3.2) :
; téléchargé au premier lancement de l'application (installeur léger, ~77 Mo).

#define AppName        "VoxLocal"
#define AppVersion     "1.3.2"
#define AppPublisher   "VoxLocal"
#define AppExeName     "VoxLocal.exe"
#define PublishDir     "..\bin\Release\net8.0-windows\win-x64\publish"

[Setup]
AppId={{7E3A9C41-5B82-4D16-A9F7-2C8E4B1D6F03}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}
; §11.3 : icône du Setup lui-même (celle de l'exe vient du csproj)
SetupIconFile=..\Assets\Vox2AI.ico
OutputDir=Output
OutputBaseFilename={#AppName}-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
WizardStyle=modern
MinVersion=10.0.17763

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; Flags: unchecked
Name: "startup";     Description: "Lancer {#AppName} au démarrage de Windows"

[Files]
Source: "{#PublishDir}\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion

; §3.2 : le modèle n'est plus embarqué — téléchargé au premier lancement
; (installeur léger). Le nettoyage à la désinstallation reste géré ci-dessous.

[Icons]
Name: "{group}\{#AppName}";                Filename: "{app}\{#AppExeName}"
Name: "{group}\Désinstaller {#AppName}";   Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}";          Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#AppName}"; \
    ValueData: """{app}\{#AppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Lancer {#AppName}"; \
    Flags: nowait postinstall skipifsilent

[Code]

{ --- Vérification du Visual C++ Redistributable --- }

function VCRedistInstalled: Boolean;
var
  Version: String;
begin
  Result :=
    RegQueryStringValue(HKLM,
      'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Version', Version)
    or
    RegQueryStringValue(HKLM,
      'SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Version', Version);
end;

function InitializeSetup: Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;

  if not VCRedistInstalled then
  begin
    if MsgBox('Le composant Microsoft Visual C++ Redistributable (x64) est requis'
            + ' et ne semble pas installé sur cette machine.' + #13#10#13#10
            + 'Voulez-vous ouvrir la page de téléchargement maintenant ?' + #13#10
            + 'Relancez ensuite cette installation.',
            mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open', 'https://aka.ms/vs/17/release/vc_redist.x64.exe',
                '', '', SW_SHOW, ewNoWait, ErrorCode);
      Result := False;
    end;
  end;
end;

{ --- Confirmation avant suppression du modèle --- }

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ModelDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    ModelDir := ExpandConstant('{localappdata}\{#AppName}');
    if DirExists(ModelDir) then
    begin
      if MsgBox('Supprimer également le modèle de reconnaissance vocale'
              + ' et vos paramètres ?' + #13#10#13#10
              + 'Le modèle pèse environ 650 Mo et devra être retéléchargé'
              + ' en cas de réinstallation.',
              mbConfirmation, MB_YESNO) = IDYES then
        DelTree(ModelDir, True, True, True);
    end;
  end;
end;
