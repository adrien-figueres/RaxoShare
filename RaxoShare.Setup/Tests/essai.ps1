# Exécuté dans Windows Sandbox (voir essai.wsb) : installe, met à niveau et retire les .msi, et note les résultats.
$ErrorActionPreference = 'Continue'
$in = 'C:\releases'
$out = 'C:\sortie'
$log = "$out\resultats.txt"
Remove-Item $log, "$out\fini.txt" -ErrorAction SilentlyContinue

function Say($t)
{
    "$t" | Out-File $log -Append -Encoding utf8
}

function Check($name, $ok)
{
    $etat = 'ECHEC'

    if ($ok)
    {
        $etat = 'OK   '
    }

    Say ("{0}  {1}" -f $etat, $name)
}

function Msi([string[]]$a)
{
    (Start-Process msiexec -ArgumentList $a -Wait -PassThru).ExitCode
}

function Get-Info($port)
{
    & curl.exe -sk --max-time 60 "https://localhost:$port/api/info"
}

Add-Type -AssemblyName System.Windows.Forms, System.Drawing

function Shot($name)
{
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    [System.Drawing.Graphics]::FromImage($i).CopyFromScreen(0, 0, 0, 0, $i.Size)
    $i.Save("$out\$name.png")
}

$lib = 'C:\Jeux de test'
New-Item -ItemType Directory "$lib\Launchbox\Data\Platforms", "C:\Mes emulateurs" -Force | Out-Null
'<LaunchBox/>' | Set-Content "$lib\Launchbox\Data\Emulators.xml"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$app = "$env:LOCALAPPDATA\Programs\RaxoShare\RaxoShare.exe"

# Smart App Control bloque les programmes non signés. On le coupe dans cette machine jetable seulement, pour tester les .msi eux-mêmes.
Set-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy VerifiedAndReputablePolicyState 0 -Type DWord
CiTool.exe --refresh -json | Out-Null

# ---------- pilotage des fenêtres des installateurs ----------
$fenetre = 'Installation du serveur RaxoShare'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ae = [System.Windows.Automation.AutomationElement]
$scope = [System.Windows.Automation.TreeScope]

function Find-Control($name, $seconds = 20, $type = $null)
{
    # Un champ et son libellé portent le même nom : le type les distingue.
    $what = New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $name)

    if ($type)
    {
        $what = New-Object System.Windows.Automation.AndCondition($what, (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $type)))
    }

    for ($i = 0; $i -lt $seconds * 2; $i++)
    {
        $w = $ae::RootElement.FindFirst($scope::Children, (New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $fenetre)))

        if ($w)
        {
            $e = $w.FindFirst($scope::Descendants, $what)

            if ($e)
            {
                return $e
            }
        }

        Start-Sleep -Milliseconds 500
    }

    return $null
}

function Click-Control($name, $seconds = 20)
{
    $e = Find-Control $name $seconds ([System.Windows.Automation.ControlType]::Button)

    if ($e)
    {
        $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep 1
    }
    else
    {
        Say "ABSENT : $name"
    }
}

function Set-Control($name, $value)
{
    $e = Find-Control $name 20 ([System.Windows.Automation.ControlType]::Edit)

    if ($e)
    {
        $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
        Start-Sleep -Milliseconds 400
    }
    else
    {
        Say "ABSENT : $name"
    }
}

function Test-Enabled($name)
{
    (Find-Control $name 20 ([System.Windows.Automation.ControlType]::Button)).Current.IsEnabled
}

$setup = "$in\RaxoShare-Serveur-Setup.exe"
# Tiré au hasard à chaque lancement : aucun mot de passe n'est écrit dans le dépôt.
$password = [guid]::NewGuid().ToString('N')

function Get-Session($port)
{
    & curl.exe -sk -c "$out\cookies.txt" -X POST -H 'Content-Type: application/json' -d "@$out\login.json" "https://localhost:$port/api/login" -o NUL -w '%{http_code}'
}

"{`"user`":`"patron`",`"password`":`"$password`"}" | Set-Content "$out\login.json" -Encoding ascii

Say '--- Serveur, installation par la fenêtre'
$p = Start-Process $setup -PassThru
Check 'fenêtre ouverte' ([bool](Find-Control 'Commencer' 60))
Shot 'serveur-1'
Click-Control 'Commencer'
Set-Control 'Dossier de LaunchBox' 'C:\Windows'
Check 'mauvais dossier refusé' (-not (Test-Enabled 'Continuer'))
Set-Control 'Dossier de LaunchBox' "$lib\Launchbox"
Set-Control 'Dossier des émulateurs et des jeux' "C:\Mes emulateurs"
Shot 'serveur-2'
Click-Control 'Continuer'
Set-Control 'Dossier des sauvegardes' 'C:\Mes sauvegardes'
Shot 'serveur-3'
Click-Control 'Continuer'
Set-Control 'Port' '9443'
Shot 'serveur-4'
Click-Control 'Continuer'
Click-Control 'Nom de domaine'
Check 'domaine à remplir' (-not (Test-Enabled 'Continuer'))
Shot 'serveur-acces'
Click-Control 'Réseau local seulement'
Click-Control 'Continuer'
Shot 'serveur-securite'
(Find-Control 'Chiffrer les sauvegardes').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep 1
Set-Control 'Mot de passe des sauvegardes' $password
Set-Control 'Confirmez le mot de passe des sauvegardes' $password
Click-Control 'Continuer'
Check 'administrateur obligatoire' (-not (Test-Enabled 'Continuer'))
Set-Control 'Identifiant' 'patron'
Set-Control 'Mot de passe' $password
Set-Control 'Confirmez le mot de passe' 'autre chose'
Check 'mots de passe différents refusés' (-not (Test-Enabled 'Continuer'))
Set-Control 'Confirmez le mot de passe' $password
Shot 'serveur-5'
Click-Control 'Continuer'
Shot 'serveur-6'
Click-Control 'Installer'
Start-Sleep 6
Shot 'serveur-7'
$end = Find-Control 'Ouvrir le backoffice' 240
Shot 'serveur-8'
Check 'installation terminée' ([bool]$end)

if (-not $end)
{
    Copy-Item "$env:windir\Temp\RaxoShare-Serveur.log" $out -ErrorAction SilentlyContinue
    Get-WinEvent -FilterHashtable @{ LogName = 'Application', 'System'; Level = 1, 2, 3 } -MaxEvents 15 -ErrorAction SilentlyContinue | ForEach-Object { Say "$($_.TimeCreated) $($_.ProviderName) : $($_.Message)" }
}

Click-Control 'Fermer'
$s = Get-CimInstance Win32_Service -Filter "Name='RaxoShareServer'"
Check "service démarré, automatique, compte restreint ($($s.State), $($s.StartMode), $($s.StartName))" ($s.State -eq 'Running' -and $s.StartMode -eq 'Auto' -and $s.StartName -like '*LocalService*')
$info = Get-Info 9443
Say $info
Check 'répond en HTTPS, propose le launcher, administrateur créé' ($info -match '"hasInstaller":true' -and $info -match '"needsSetup":false')
Check 'connexion de l''administrateur' ((Get-Session 9443) -eq '200')
$places = & curl.exe -sk -b "$out\cookies.txt" https://localhost:9443/api/admin/places
Say $places
Check 'emplacements choisis pris en compte, lisibles par le service' ($places -match 'C:\\\\Mes emulateurs' -and $places -match 'C:\\\\Mes sauvegardes' -and $places -notmatch '"id":"(launchbox|emulators|backups)"[^}]*"problem":"')
& curl.exe -sk -b "$out\cookies.txt" -X POST -H 'X-Raxo: 1' https://localhost:9443/api/admin/backups
Start-Sleep 4
Check 'sauvegarde faite dans le dossier choisi' (@(Get-ChildItem 'C:\Mes sauvegardes\*.raxo').Count -eq 1)
Say ((icacls 'C:\Mes sauvegardes') -join "`n")
Say ((icacls "$env:ProgramData\RaxoShare\data") -join "`n")
Say ((Get-NetFirewallRule -DisplayName 'Serveur RaxoShare*' | ForEach-Object { "$($_.DisplayName) $($_.Profile) $($_.Action) $($_.Enabled)" }) -join "`n")
Check 'raccourci du menu Démarrer' (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Serveur RaxoShare.lnk")

Check 'service de mise à jour installé, arrêté' ((Get-Service RaxoShareMiseAJour -ErrorAction SilentlyContinue).Status -eq 'Stopped')
Check 'le backoffice peut installer les mises à jour' ((& curl.exe -sk -b "$out\cookies.txt" https://localhost:9443/api/admin/updates) -match '"canInstall":true')

Say '--- Serveur, changement de port et redémarrage depuis le backoffice'
& curl.exe -sk -b "$out\cookies.txt" -X PUT -H 'X-Raxo: 1' -H 'Content-Type: application/json' -d '{\"port\":9555,\"tls12\":false}' https://localhost:9443/api/admin/network
& curl.exe -sk -b "$out\cookies.txt" -X POST -H 'X-Raxo: 1' https://localhost:9443/api/admin/restart
Start-Sleep 20
Check 'relancé par Windows sur le nouveau port' ((Get-Info 9555) -match '"needsSetup":false')

Say '--- Serveur, mise à jour par la fenêtre'
Start-Process $setup
Click-Control 'Commencer' 60
Set-Control 'Port' '9600'
Click-Control 'Continuer'
Click-Control 'Continuer'
Click-Control 'Continuer'
Shot 'serveur-maj'
Click-Control 'Mettre à jour'
Check 'mise à jour terminée' ([bool](Find-Control 'Ouvrir le backoffice' 240))
Shot 'serveur-maj-fin'
Click-Control 'Fermer'
Check 'port de l''installateur prioritaire, compte conservé' ((Get-Session 9600) -eq '200')

Say '--- Serveur, port occupé'
Stop-Service RaxoShareServer
$l = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::IPv6Any, 9600)
$l.Server.DualMode = $true
$l.Start()
Start-Service RaxoShareServer -ErrorAction SilentlyContinue
Start-Sleep 6
Check "la page explique l'erreur" ((Get-Content "$env:ProgramData\RaxoShare\Connexion.html" -Raw -Encoding UTF8) -match 'Le serveur est arrêté')
$l.Stop()

Say '--- Serveur, désinstallation'
Check 'désinstallation' ((Msi '/x', "$in\RaxoShare-Serveur.msi", '/qn', '/l*v', "$out\serveur-x.log") -eq 0)
Check 'service, programme et pare-feu retirés, données gardées' (-not (Get-Service RaxoShareServer, RaxoShareMiseAJour -ErrorAction SilentlyContinue) -and -not (Test-Path "$env:ProgramFiles\RaxoShare\Serveur") -and -not (Get-NetFirewallRule -DisplayName 'Serveur RaxoShare*' -ErrorAction SilentlyContinue) -and (Test-Path "$env:ProgramData\RaxoShare\data\raxoshare.json"))
Remove-Item "$out\cookies.txt", "$out\login.json"

Say '--- Launcher, passage de la 0.4 (.exe) à la 0.5 (.msi)'
Start-Process C:\entree\ancien.exe '/VERYSILENT' -Wait
Start-Process $app
Start-Sleep 8
Check 'ancienne version installée et ouverte' ([bool](Get-Process RaxoShare -ErrorAction SilentlyContinue))
$old = (Get-Process RaxoShare).Id
Check 'installation du .msi' ((Msi '/i', "$in\RaxoShare-Launcher.msi", '/passive', 'RELAUNCH=1') -eq 0)
Start-Sleep 10
Check 'ancien programme retiré de la liste' (-not (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6B1B5C0E-7A52-4A5D-9A0C-52C1D6E0F3A7}_is1'))
Check 'launcher présent' (Test-Path $app)
$new = (Get-Process RaxoShare -ErrorAction SilentlyContinue).Id
Check "launcher rouvert tout seul ($old puis $new)" ($new -and $new -ne $old)
Check 'démarrage avec Windows' ((Get-ItemProperty $run).RaxoShare -like '*RaxoShare.exe" --minimized')
Check 'raccourci du menu Démarrer' (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\RaxoShare.lnk")
Shot 'launcher'

Say '--- Launcher, mise à jour par .msi pendant qu''il tourne, sans démarrage automatique'
Check 'mise à jour' ((Msi '/i', "$in\RaxoShare-Launcher.msi", '/passive', 'REINSTALL=ALL', 'REINSTALLMODE=vomus', 'AUTOSTART=0', 'RELAUNCH=1', '/l*v', "$out\launcher.log") -eq 0)
Start-Sleep 8
Check 'choix respecté' (-not (Get-ItemProperty $run).RaxoShare)
Check 'launcher rouvert' ([bool](Get-Process RaxoShare -ErrorAction SilentlyContinue))
Check 'mise à jour sans option' ((Msi '/i', "$in\RaxoShare-Launcher.msi", '/qn', 'REINSTALL=ALL', 'REINSTALLMODE=vomus') -eq 0)
Check 'choix retenu' (-not (Get-ItemProperty $run).RaxoShare)
Check 'désinstallation' ((Msi '/x', "$in\RaxoShare-Launcher.msi", '/qn') -eq 0)
Check 'programme retiré' (-not (Test-Path $app))

Say '--- Launcher, installation par la fenêtre'
$fenetre = 'Installation du launcher RaxoShare'
Start-Process "$in\RaxoShare-Launcher-Setup.exe"
Check 'fenêtre ouverte' ([bool](Find-Control 'Commencer' 60))
Shot 'launcher-1'
Click-Control 'Commencer'
(Find-Control 'Créer un raccourci sur le bureau').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep 1
Shot 'launcher-2'
Click-Control 'Continuer'
Shot 'launcher-3'
Click-Control 'Installer'
Check 'installation terminée' ([bool](Find-Control 'Ouvrir RaxoShare' 120))
Shot 'launcher-4'
Check 'launcher présent' (Test-Path $app)
Check 'raccourci sur le bureau' (Test-Path "$env:USERPROFILE\Desktop\RaxoShare.lnk")
Click-Control 'Ouvrir RaxoShare'
Start-Sleep 8
Check 'launcher ouvert' ([bool](Get-Process RaxoShare -ErrorAction SilentlyContinue))

Say 'FIN'
'fini' | Out-File "$out\fini.txt"
