; Installatore di Essenza Clip (Inno Setup 6). Lo prepara e lo compila installer\crea.ps1.
#ifndef Versione
  #define Versione "1.0.0"
#endif

[Setup]
AppId={{B3C6F0B4-52A7-4D0E-8B1C-7E9A41D2C5F8}
AppName=Essenza Clip Base
AppVersion={#Versione}
AppVerName=Essenza Clip Base {#Versione}
AppPublisher=Fabio Zanchetta
DefaultDirName={autopf}\Essenza Clip Base
DisableProgramGroupPage=yes
OutputDir=uscita
OutputBaseFilename=EssenzaClipBase-Setup-{#Versione}
SetupIconFile=stage\icona.ico
UninstallDisplayIcon={app}\EssenzaClip.exe
LicenseFile=stage\LICENSE.txt
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; Solo per chi installa: non serve l'amministratore.
PrivilegesRequired=lowest
WizardStyle=modern
Compression=lzma2/normal
SolidCompression=yes
LZMANumBlockThreads=4
CloseApplications=yes

[Languages]
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"

[Tasks]
Name: "desktopicon"; Description: "Icona sul desktop"
Name: "claude";      Description: "Collega a Claude Desktop (solo se è già installato)"; Flags: unchecked

[Files]
Source: "stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Essenza Clip Base";                          Filename: "{app}\EssenzaClip.exe"
Name: "{group}\Manuale di Essenza Clip"; Filename: "{app}\manuali\Manuale di Essenza Clip.pdf"
Name: "{group}\Collega Essenza Clip a Claude Desktop"; Filename: "{app}\ai\collega-claude.cmd"; WorkingDir: "{app}\ai"
Name: "{group}\Disinstalla Essenza Clip Base";              Filename: "{uninstallexe}"
Name: "{autodesktop}\Essenza Clip Base";                    Filename: "{app}\EssenzaClip.exe"; Tasks: desktopicon

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\ai\configura-claude.ps1"""; Flags: runhidden; Tasks: claude; StatusMsg: "Collego Essenza Clip a Claude Desktop..."
Filename: "{app}\EssenzaClip.exe"; Description: "Avvia Essenza Clip Base"; Flags: postinstall nowait skipifsilent
