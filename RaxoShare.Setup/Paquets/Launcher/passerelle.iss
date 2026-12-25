; Passerelle pour les launchers 0.4 et antérieurs : leur mise à jour télécharge un .exe, qui lance ici le .msi.
; À supprimer, avec la route /download/launcher, quand plus aucun PC n'utilise ces versions.
[Setup]
AppId=RaxoShare.Passerelle
AppName=RaxoShare
AppVersion={#Version}
AppPublisher=RaxoShare
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
OutputDir=..\..\..\releases
OutputBaseFilename=RaxoShare-Setup
SetupIconFile=..\..\..\RaxoShare.LauncherClient\Windows\Assets\raxo.ico
Compression=none
WizardStyle=modern

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Files]
Source: "..\..\..\releases\RaxoShare-Launcher.msi"; DestDir: "{tmp}"

[Run]
Filename: "{sys}\msiexec.exe"; Parameters: "/i ""{tmp}\RaxoShare-Launcher.msi"" /passive RELAUNCH=1"
