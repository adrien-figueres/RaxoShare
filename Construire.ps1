# Construit les installateurs dans « releases » (launcher .msi, app Android .apk, serveur .exe), puis met à jour le serveur de ce PC :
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

$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$releases = "$PSScriptRoot\releases"

# Affichée 00.000.00, build de 01 à 99. Windows Installer refuse une mineure au-delà de 255.
if ($version -notmatch '^(0|[1-9]\d?)\.(0|[1-9]\d{0,2})\.([1-9]\d?)$' -or [int]$Matches[2] -gt 255)
{
    throw "Version $version refusée dans Directory.Build.props : 99.255.99 au plus, build de 1 à 99, sans zéros devant."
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

Publish-App RaxoShare.LauncherClient\Windows launcher
Build-Msi Launcher launcher RaxoShare-Launcher.msi

$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc)
{
    throw 'Inno Setup 6 est introuvable.'
}

& $iscc /Q "/DVersion=$version" RaxoShare.Setup\Paquets\Launcher\passerelle.iss
Test-Exit 'passerelle'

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

# En dernier : il embarque les deux précédents, que son site propose en téléchargement.
Publish-App RaxoShare.Network\Serveur serveur
Build-Msi Serveur serveur RaxoShare-Serveur.msi

# L'installateur du serveur : la fenêtre maison, avec le .msi à l'intérieur.
if (Test-Path "$releases\installateur")
{
    Remove-Item "$releases\installateur" -Recurse -Force
}

dotnet publish RaxoShare.Setup\Assistant -c Release -p:DebugType=none "-p:Msi=$releases\RaxoShare-Serveur.msi" -o "$releases\installateur"
Test-Exit 'installateur du serveur'
Move-Item "$releases\installateur\RaxoShare-Serveur-Setup.exe" "$releases\RaxoShare-Serveur-Setup.exe" -Force
Remove-Item "$releases\installateur" -Recurse -Force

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
