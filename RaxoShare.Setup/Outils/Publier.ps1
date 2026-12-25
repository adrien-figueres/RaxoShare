# Construit, vérifie et publie une version de RaxoShare sur GitHub. Appelé par build.cmd, à la racine.
#
#   build.cmd                 build suivant (1.000.01 devient 1.000.02, et 1.000.99 devient 1.001.01)
#   build.cmd mineure         mineure suivante (1.000.05 devient 1.001.01)
#   build.cmd majeure         majeure suivante (1.004.05 devient 2.000.01)
#   build.cmd 1.2.1           version précise, au moins égale à l'actuelle et jamais publiée
#   build.cmd reprendre       termine une publication interrompue après le commit (réseau coupé…)
#   build.cmd -Essai          construit et teste la version actuelle, sans rien publier
#
# La première version publiée est 1.000.01, étiquetée v01.000.01 (ancien format). Le build va de 01 à 99.
#
# Ce numéro est celui du backoffice (le serveur) et de la release. Le launcher et l'app Android ont chacun le leur :
# il passe au build suivant seulement si leur code a changé depuis la dernière release. Pour le choisir :
#   -Launcher mineure         build, mineure, majeure ou une version précise
#   -Android 1.2.1            de même pour l'app Android
#
# -Message "…" : texte du commit et de la release. -Oui : ne demande pas de confirmation.
# Ne touche ni au serveur ni au launcher installés sur ce PC : c'est le rôle de Construire.ps1.
param(
    [string]$Cible = 'build',
    [string]$Launcher = 'auto',
    [string]$Android = 'auto',
    [string]$Message = '',
    [switch]$Essai,
    [switch]$Oui
)

$ErrorActionPreference = 'Stop'

$racine = Split-Path (Split-Path $PSScriptRoot)
$branchePrincipale = 'main'
$solution = 'RaxoShare.slnx'
$dossierReleases = "$racine\releases"
$encodage = New-Object System.Text.UTF8Encoding($false)

# Les versions antérieures n'ont jamais été publiées : la première publication passe directement à celle-ci.
$premiereVersion = [version]'1.0.1'
$mineureMaximale = 255
$buildMaximal = 99

$fichiersVersion = @(
    "$racine\Directory.Build.props",
    "$racine\compose.yaml",
    "$racine\README.md"
)

# Code dont dépend chaque programme : un changement ici lui donne une nouvelle version.
$sourcesLauncher = @(
    'RaxoShare.Commun',
    'RaxoShare.Network/Client',
    'RaxoShare.LauncherClient/Windows',
    'RaxoShare.Setup/AssistantLauncher',
    'RaxoShare.Setup/Interface',
    'RaxoShare.Setup/Paquets/Launcher',
    'RaxoShare.Setup/Paquets/Images'
)

$sourcesAndroid = @('RaxoShare.LauncherClient/Android')

# RaxoShare-Serveur.msi sert aux mises à jour automatiques des serveurs (ReleasesGitHub.cs) : ne pas le renommer.
# Chemins relatifs à la racine : gh prend un « # », comme celui de « C# WPF », pour le début d'un libellé.
$fichiersPublies = @(
    'releases\RaxoShare-Launcher-Setup.exe',
    'releases\RaxoShare-Launcher.msi',
    'releases\RaxoShare-Serveur-Setup.exe',
    'releases\RaxoShare-Serveur.msi',
    'releases\RaxoShare.apk'
)

# Git demande l'accès à gh, qui répond avec le compte propriétaire du dépôt (GH_TOKEN).
$accesGit = @('-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential')

Set-Location $racine

function Write-Step($titre)
{
    Write-Host ''
    Write-Host "== $titre" -ForegroundColor Cyan
}

function Assert-Success($action)
{
    if ($LASTEXITCODE -ne 0)
    {
        throw "Échec : $action"
    }
}

function Assert-Command($nom, $conseil)
{
    if (-not (Get-Command $nom -ErrorAction SilentlyContinue))
    {
        throw "$nom est introuvable. $conseil"
    }
}

function Assert-Path($chemins, $conseil)
{
    foreach ($chemin in $chemins)
    {
        if (Test-Path $chemin)
        {
            return
        }
    }

    throw $conseil
}

function Test-Tools
{
    $dossierAndroid = $env:ANDROID_HOME

    if (-not $dossierAndroid)
    {
        $dossierAndroid = "$env:LOCALAPPDATA\Android\Sdk"
    }

    Assert-Command 'git' 'Installez Git pour Windows.'
    Assert-Command 'dotnet' 'Installez le SDK .NET 10.'

    # Échoue si le SDK demandé par global.json est absent.
    dotnet --version | Out-Null
    Assert-Success 'le SDK .NET demandé par global.json est absent'

    Assert-Path @("$env:ProgramFiles\Eclipse Adoptium\jdk-21*") 'Le JDK 21 (Eclipse Adoptium) est introuvable.'
    Assert-Path @($dossierAndroid) 'Le SDK Android est introuvable.'
    Assert-Path @("$racine\signature\raxoshare.p12") 'La clé de signature Android est absente (signature\raxoshare.p12).'
}

function Test-Packages
{
    $rapport = $null
    $paquetsVulnerables = @()

    dotnet restore $solution
    Assert-Success 'restauration des paquets NuGet'

    $rapport = dotnet list $solution package --vulnerable --include-transitive --format json
    Assert-Success 'contrôle des paquets NuGet'

    $paquetsVulnerables = @($rapport | Select-String '"advisoryurl"')

    if ($paquetsVulnerables.Count -gt 0)
    {
        Write-Warning 'Des paquets NuGet ont une faille connue :'
        dotnet list $solution package --vulnerable --include-transitive
    }
    else
    {
        Write-Host 'Aucun paquet NuGet avec une faille connue.'
    }
}

function Connect-GitHub
{
    $adresse = git config --get remote.origin.url
    $jeton = $null

    if ($adresse -notmatch 'github\.com[:/]([^/]+)/(.+?)(\.git)?$')
    {
        throw "Le dépôt distant « origin » n'est pas sur GitHub."
    }

    $script:depot = "$($Matches[1])/$($Matches[2])"
    $proprietaire = $Matches[1]

    # Plusieurs comptes peuvent être connectés : celui du dépôt est utilisé, sans changer le compte actif de gh.
    $jeton = gh auth token --hostname github.com --user $proprietaire

    if ($LASTEXITCODE -ne 0 -or -not $jeton)
    {
        throw "Le compte GitHub $proprietaire n'est pas connecté : lancez « gh auth login »."
    }

    $env:GH_TOKEN = $jeton
}

function Test-Repository
{
    $branche = git rev-parse --abbrev-ref HEAD
    $retard = 0

    if ($branche -ne $branchePrincipale)
    {
        throw "La publication se fait depuis la branche $branchePrincipale (branche actuelle : $branche)."
    }

    git @accesGit fetch --quiet --tags origin $branchePrincipale
    Assert-Success 'lecture du dépôt GitHub'

    $retard = [int](git rev-list --count "HEAD..origin/$branchePrincipale")

    if ($retard -gt 0)
    {
        throw "GitHub a $retard commit(s) de plus que ce PC : lancez « git pull » d'abord."
    }
}

function Get-CurrentVersion($nom)
{
    $texte = ([xml](Get-Content "$racine\Directory.Build.props" -Raw)).Project.PropertyGroup.$nom
    return [version]$texte
}

function Get-CurrentVersions
{
    return @{
        Backoffice = Get-CurrentVersion 'VersionBackoffice'
        Launcher = Get-CurrentVersion 'VersionLauncher'
        Android = Get-CurrentVersion 'VersionAndroid'
    }
}

function Format-Version([version]$version)
{
    return '{0}.{1:000}.{2:00}' -f $version.Major, $version.Minor, $version.Build
}

function Get-NextMajor([version]$actuelle)
{
    return New-Object version(($actuelle.Major + 1), 0, 1)
}

function Get-NextMinor([version]$actuelle)
{
    if ($actuelle.Minor -ge $mineureMaximale)
    {
        return Get-NextMajor $actuelle
    }

    return New-Object version($actuelle.Major, ($actuelle.Minor + 1), 1)
}

function Get-NextBuild([version]$actuelle)
{
    if ($actuelle.Build -ge $buildMaximal)
    {
        return Get-NextMinor $actuelle
    }

    return New-Object version($actuelle.Major, $actuelle.Minor, ($actuelle.Build + 1))
}

function Get-NextVersion([version]$actuelle, $cible)
{
    $suivante = $null

    switch -Regex ($cible)
    {
        '^build$'
        {
            $suivante = Get-NextBuild $actuelle
        }
        '^mineure$'
        {
            $suivante = Get-NextMinor $actuelle
        }
        '^majeure$'
        {
            $suivante = Get-NextMajor $actuelle
        }
        '^\d\.\d{1,3}\.\d{1,2}$'
        {
            $suivante = [version]$cible
        }
        default
        {
            throw "« $cible » n'est pas reconnu : build, mineure, majeure, reprendre ou une version comme 1.2.1."
        }
    }

    if ($actuelle -lt $premiereVersion -and $cible -match '^(build|mineure|majeure)$')
    {
        $suivante = $premiereVersion
    }

    if ($suivante -lt $actuelle)
    {
        throw "La version $suivante est plus ancienne que l'actuelle ($actuelle)."
    }

    if ($suivante.Major -gt 9 -or $suivante.Minor -gt $mineureMaximale -or $suivante.Build -lt 1 -or $suivante.Build -gt $buildMaximal)
    {
        throw "Version $suivante refusée : 9.255.99 au plus, avec un build de 1 à 99."
    }

    return $suivante
}

# Vrai si ces dossiers ont changé depuis la dernière release, fichiers pas encore dans un commit compris.
function Test-Changed($sources)
{
    $etiquette = git tag --list 'v*' --sort=-version:refname | Select-Object -First 1
    $modifies = @()
    $nouveaux = @()

    if (-not $etiquette)
    {
        return $false
    }

    $modifies = @(git diff --name-only $etiquette -- $sources)
    Assert-Success "comparaison avec $etiquette"

    $nouveaux = @(git ls-files --others --exclude-standard -- $sources)
    Assert-Success 'recherche des nouveaux fichiers'

    return ($modifies.Count + $nouveaux.Count) -gt 0
}

function Get-ProgramVersion([version]$actuelle, $choix, $sources)
{
    if ($choix -ne 'auto')
    {
        return Get-NextVersion $actuelle $choix
    }

    if (Test-Changed $sources)
    {
        return Get-NextBuild $actuelle
    }

    return $actuelle
}

function Format-Versions($versions)
{
    return "backoffice $(Format-Version $versions.Backoffice), launcher $(Format-Version $versions.Launcher), app Android $(Format-Version $versions.Android)"
}

function Test-Tag($etiquette)
{
    $trouvee = git tag --list $etiquette
    return [bool]$trouvee
}

# La première release est étiquetée à l'ancien format, avec un zéro de plus : v01.000.01.
function Test-OldTag($affichee)
{
    return Test-Tag "v0$affichee"
}

function Edit-VersionFile($fichier, $motif, $remplacement)
{
    $contenu = [IO.File]::ReadAllText($fichier)

    if ($contenu -notmatch $motif)
    {
        throw "Version introuvable dans $fichier."
    }

    $contenu = $contenu -replace $motif, $remplacement
    [IO.File]::WriteAllText($fichier, $contenu, $encodage)
}

function Set-Versions($versions)
{
    $affichee = Format-Version $versions.Backoffice

    Edit-VersionFile $fichiersVersion[0] '<VersionBackoffice>[\d.]+</VersionBackoffice>' "<VersionBackoffice>$($versions.Backoffice)</VersionBackoffice>"
    Edit-VersionFile $fichiersVersion[0] '<VersionLauncher>[\d.]+</VersionLauncher>' "<VersionLauncher>$($versions.Launcher)</VersionLauncher>"
    Edit-VersionFile $fichiersVersion[0] '<VersionAndroid>[\d.]+</VersionAndroid>' "<VersionAndroid>$($versions.Android)</VersionAndroid>"
    Edit-VersionFile $fichiersVersion[1] 'image: raxoshare:[\d.]+' "image: raxoshare:$affichee"
    Edit-VersionFile $fichiersVersion[2] 'badge/version-[\d.]+-' "badge/version-$affichee-"
    Edit-VersionFile $fichiersVersion[2] 'alt="Version [\d.]+"' "alt=`"Version $affichee`""
}

function Build-Everything
{
    Write-Step 'Compilation de la solution'
    dotnet build $solution -c Release --no-restore --nologo -v minimal
    Assert-Success 'compilation'

    Write-Step 'Tests'
    dotnet test RaxoShare.Network\Tests -c Release --no-build --nologo
    Assert-Success 'tests'

    Write-Step 'Installateurs'
    & "$racine\Construire.ps1" -SansServeur -SansLauncher
}

function Assert-ProgramVersion($programme, [version]$version)
{
    $versionConstruite = ((Get-Item $programme).VersionInfo.ProductVersion -split '\+')[0]

    if ($versionConstruite -ne "$version")
    {
        throw "$programme est en version $versionConstruite au lieu de $version."
    }
}

function Test-BuiltFiles($versions)
{
    $descriptionAndroid = "$racine\RaxoShare.LauncherClient\Android\app\build\outputs\apk\release\output-metadata.json"
    $versionAndroid = ''

    foreach ($fichier in $fichiersPublies)
    {
        if (-not (Test-Path $fichier))
        {
            throw "Fichier absent : $fichier"
        }
    }

    Assert-ProgramVersion "$dossierReleases\serveur\RaxoShare.Network.Serveur.exe" $versions.Backoffice
    Assert-ProgramVersion "$dossierReleases\launcher\RaxoShare.exe" $versions.Launcher
    Assert-ProgramVersion "$dossierReleases\RaxoShare-Launcher-Setup.exe" $versions.Launcher

    $versionAndroid = (Get-Content $descriptionAndroid -Raw | ConvertFrom-Json).elements[0].versionName

    if ($versionAndroid -ne (Format-Version $versions.Android))
    {
        throw "L'app Android est en version $versionAndroid au lieu de $(Format-Version $versions.Android)."
    }
}

function Add-Changes
{
    $fichiers = @()
    $secrets = @()

    git add --all
    Assert-Success 'préparation du commit'

    $fichiers = @(git -c core.quotepath=off diff --cached --name-only --diff-filter=d)
    $secrets = @($fichiers | Where-Object { $_ -match '(^|/)(\.env[^/]*|android\.properties|[^/]+\.(p12|pfx|pem|key|jks|keystore))$' })

    if ($secrets.Count -gt 0)
    {
        throw "Fichiers secrets à ajouter dans .gitignore : $($secrets -join ', ')"
    }
}

function Confirm-Publication($versions)
{
    $reponse = ''

    Write-Step "Prêt à publier RaxoShare $(Format-Version $versions.Backoffice) sur $depot"
    Write-Host "Versions : $(Format-Versions $versions)"
    git -c core.quotepath=off diff --cached --stat
    Write-Host ''

    foreach ($fichier in $fichiersPublies)
    {
        Write-Host "Joint à la release : $(Split-Path $fichier -Leaf)"
    }

    if ($Oui)
    {
        return
    }

    $reponse = Read-Host 'Publier le code et la release ? (o/n)'

    if ($reponse -notmatch '^(o|oui)$')
    {
        throw 'Publication annulée.'
    }
}

function New-Commit($texte)
{
    # Par un fichier : PowerShell 5.1 abîme les guillemets dans les arguments des programmes.
    $fichierMessage = [IO.Path]::GetTempFileName()

    try
    {
        [IO.File]::WriteAllText($fichierMessage, $texte, $encodage)
        git diff --cached --quiet

        # Rien à enregistrer quand la version actuelle, déjà dans le dernier commit, est publiée telle quelle.
        if ($LASTEXITCODE -ne 0)
        {
            git commit --quiet --file $fichierMessage
            Assert-Success 'commit'
        }
    }
    finally
    {
        Remove-Item $fichierMessage
    }
}

# Chaque étape déjà faite est sautée : « reprendre » peut la relancer sans risque.
function Publish-Version($affichee, $texte)
{
    $etiquette = "v$affichee"
    $fichierNotes = [IO.Path]::GetTempFileName()
    $releasesExistantes = @()

    try
    {
        [IO.File]::WriteAllText($fichierNotes, $texte, $encodage)

        if (-not (Test-Tag $etiquette))
        {
            git tag $etiquette
            Assert-Success "étiquette $etiquette"
        }

        Write-Step 'Envoi sur GitHub'
        git @accesGit push --atomic origin $branchePrincipale "refs/tags/$etiquette"
        Assert-Success 'envoi du code'

        $releasesExistantes = @(gh release list --repo $depot --limit 1000 --json tagName --jq '.[].tagName')
        Assert-Success 'lecture des releases'

        if ($releasesExistantes -contains $etiquette)
        {
            Write-Step 'Fichiers de la release'
            gh release upload $etiquette @fichiersPublies --repo $depot --clobber
        }
        else
        {
            Write-Step 'Release'
            gh release create $etiquette @fichiersPublies --repo $depot --verify-tag --title "RaxoShare" --notes-file $fichierNotes
        }

        Assert-Success 'création de la release'
    }
    finally
    {
        Remove-Item $fichierNotes
    }
}

function Resume-Publication
{
    $versions = Get-CurrentVersions
    $affichee = Format-Version $versions.Backoffice
    $modifications = git status --porcelain
    $texte = ''

    if ($modifications)
    {
        throw "Rien à reprendre : des fichiers ne sont pas encore dans un commit. Lancez build.cmd sans « reprendre »."
    }

    if (Test-OldTag $affichee)
    {
        throw "Rien à reprendre : la version $affichee est déjà publiée (v0$affichee)."
    }

    if ((Test-Tag "v$affichee") -and (git rev-list -n 1 "v$affichee") -ne (git rev-parse HEAD))
    {
        throw "Rien à reprendre : l'étiquette v$affichee désigne un commit plus ancien."
    }

    Test-BuiltFiles $versions
    $texte = (git log -1 --format=%B) -join "`n"
    Publish-Version $affichee $texte
    Write-Host "RaxoShare $affichee est publié." -ForegroundColor Green
}

function Start-Publication
{
    $actuelles = Get-CurrentVersions
    $versions = @{
        Backoffice = Get-NextVersion $actuelles.Backoffice $Cible
        Launcher = Get-ProgramVersion $actuelles.Launcher $Launcher $sourcesLauncher
        Android = Get-ProgramVersion $actuelles.Android $Android $sourcesAndroid
    }
    $affichee = Format-Version $versions.Backoffice
    $texte = $Message
    $sauvegardes = @{}
    $commitFait = $false

    if ((Test-Tag "v$affichee") -or (Test-OldTag $affichee))
    {
        throw "La version $affichee existe déjà."
    }

    if (-not $texte)
    {
        $texte = "RaxoShare"
    }

    foreach ($fichier in $fichiersVersion)
    {
        $sauvegardes[$fichier] = [IO.File]::ReadAllBytes($fichier)
    }

    try
    {
        Write-Step "Version $affichee"
        Write-Host "Versions : $(Format-Versions $versions)"
        Set-Versions $versions
        Build-Everything
        Test-BuiltFiles $versions
        Add-Changes
        Confirm-Publication $versions
        New-Commit $texte
        $commitFait = $true
        Publish-Version $affichee $texte
    }
    catch
    {
        if ($commitFait)
        {
            Write-Warning 'Le commit est fait sur ce PC. Une fois le problème réglé : build.cmd reprendre'
        }
        else
        {
            # Le numéro n'est consommé que si la version est vraiment publiée.
            foreach ($fichier in $fichiersVersion)
            {
                [IO.File]::WriteAllBytes($fichier, $sauvegardes[$fichier])
            }

            git reset --quiet
            Write-Warning 'Rien n''a été publié. Le numéro de version précédent est rétabli.'
        }

        throw
    }

    Write-Host "RaxoShare $affichee est publié : https://github.com/$depot/releases/tag/v$affichee" -ForegroundColor Green
}

Write-Step 'Outils'
Test-Tools
Write-Host 'Tous les outils sont présents.'

if ($Essai)
{
    Write-Step 'Paquets NuGet'
    Test-Packages
    Build-Everything
    Test-BuiltFiles (Get-CurrentVersions)
    Write-Host "Essai réussi : $(Format-Versions (Get-CurrentVersions)), rien n'a été publié." -ForegroundColor Green
    return
}

Assert-Command 'gh' 'Installez GitHub CLI (https://cli.github.com).'

$jetonPrecedent = $env:GH_TOKEN

try
{
    Write-Step 'Dépôt GitHub'
    Connect-GitHub
    Test-Repository
    Write-Host "Dépôt $depot à jour."

    if ($Cible -eq 'reprendre')
    {
        Resume-Publication
    }
    else
    {
        Write-Step 'Paquets NuGet'
        Test-Packages
        Start-Publication
    }
}
finally
{
    $env:GH_TOKEN = $jetonPrecedent
}
