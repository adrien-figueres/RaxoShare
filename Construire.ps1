# Construit les installateurs dans « releases » (launcher et serveur : .exe et .msi, app Android : .apk), puis met à jour le serveur de ce PC :
# le service Windows s'il est installé (une demande d'autorisation s'affiche), sinon le conteneur Docker.
# Termine par le launcher installé sur ce PC (%LOCALAPPDATA%\Programs\RaxoShare).
# -SansServeur ne touche pas au serveur en service. -SansLauncher ne touche pas au launcher installé (construction d'essai).
# -SansAndroid garde l'app Android déjà présente dans « releases ».
param([Alias('SansDocker')][switch]$SansServeur, [switch]$SansAndroid, [switch]$SansLauncher)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Test-Exit($what)
{
    if ($LASTEXITCODE -ne 0)
    {
        throw "Échec : $what"
    }
}

$proprietes = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup
$releases = "$PSScriptRoot\releases"

# Affichée 0.000.00, build de 01 à 99. Windows Installer refuse une mineure au-delà de 255.
foreach ($nom in 'VersionBackoffice', 'VersionLauncher', 'VersionAndroid')
{
    $version = $proprietes.$nom

    if ($version -notmatch '^(\d)\.(0|[1-9]\d{0,2})\.([1-9]\d?)$' -or [int]$Matches[2] -gt 255)
    {
        throw "$nom $version refusée dans Directory.Build.props : 9.255.99 au plus, build de 1 à 99, sans zéros devant."
    }
}

function Publish-App($project, $name)
{
    if (Test-Path "$releases\$name")
    {
        Remove-Item "$releases\$name" -Recurse -Force
    }

    dotnet publish $project -c Release -r win-x64 --self-contained -p:DebugType=none -o "$releases\$name"
    Test-Exit $name
}

function Build-Msi($folder, $name, $file)
{
    # Reconstruction complète : la liste des fichiers publiés peut avoir changé.
    dotnet build "RaxoShare.Setup\Paquets\$folder" -c Release --no-incremental "-p:Publie=$releases\$name" "-p:Releases=$releases"
    Test-Exit "$file"
    $built = Get-ChildItem "RaxoShare.Setup\Paquets\$folder\bin" -Recurse -Filter $file | Select-Object -First 1
    Copy-Item $built.FullName "$releases\$file" -Force
}

# La fenêtre maison, avec le .msi à l'intérieur.
function Build-Setup($project, $msi, $file)
{
    if (Test-Path "$releases\installateur")
    {
        Remove-Item "$releases\installateur" -Recurse -Force
    }

    dotnet publish $project -c Release -p:DebugType=none "-p:Msi=$releases\$msi" -o "$releases\installateur"
    Test-Exit $file
    Move-Item "$releases\installateur\$file" "$releases\$file" -Force
    Remove-Item "$releases\installateur" -Recurse -Force
}

Publish-App RaxoShare.LauncherClient\Windows launcher
Build-Msi Launcher launcher RaxoShare-Launcher.msi
Build-Setup RaxoShare.Setup\AssistantLauncher RaxoShare-Launcher.msi RaxoShare-Launcher-Setup.exe

if (-not $SansAndroid)
{
    if (-not (Test-Path signature\raxoshare.p12))
    {
        throw "La clé de signature Android est absente (signature\raxoshare.p12). Restaurez votre copie : avec une autre clé, les téléphones refuseraient la mise à jour."
    }

    # Gradle 8 ne fonctionne pas avec Java 25.
    $jdk = Get-ChildItem "$env:ProgramFiles\Eclipse Adoptium" -Filter 'jdk-21*' -ErrorAction SilentlyContinue | Select-Object -Last 1

    if ($jdk)
    {
        $env:JAVA_HOME = $jdk.FullName
    }

    if (-not $env:ANDROID_HOME)
    {
        $env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
    }

    & RaxoShare.LauncherClient\Android\gradlew.bat -q -p RaxoShare.LauncherClient\Android assembleRelease
    Test-Exit 'app Android'
    Copy-Item RaxoShare.LauncherClient\Android\app\build\outputs\apk\release\app-release.apk "$releases\RaxoShare.apk" -Force
}

# En dernier : il embarque les précédents, que son site propose en téléchargement.
Publish-App RaxoShare.Network\Serveur serveur
Build-Msi Serveur serveur RaxoShare-Serveur.msi
Build-Setup RaxoShare.Setup\Assistant RaxoShare-Serveur.msi RaxoShare-Serveur-Setup.exe

if (-not $SansServeur)
{
    if (Get-Service RaxoShareServer -ErrorAction SilentlyContinue)
    {
        $code = (Start-Process msiexec.exe -ArgumentList "/i `"$releases\RaxoShare-Serveur.msi`" /qn /norestart" -Verb RunAs -Wait -PassThru).ExitCode

        if ($code -notin 0, 3010)
        {
            throw "Échec : mise à jour du service (code $code)"
        }
    }
    else
    {
        docker compose up -d --build
        Test-Exit 'Docker'
    }
}

# Après le serveur : un launcher récent a besoin d'un serveur au moins aussi récent.
if (-not $SansLauncher)
{
    & "$PSScriptRoot\RaxoShare.Setup\Outils\Mettre-A-Jour-Launcher.ps1"
}
