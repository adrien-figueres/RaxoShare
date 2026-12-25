# Construit, vérifie et publie une version de RaxoShare sur GitHub. Appelé par build.cmd, à la racine.
#
#   build.cmd                 build suivant (0.17.1 devient 0.17.2)
#   build.cmd mineure         mineure suivante (0.17.1 devient 0.18.0)
#   build.cmd majeure         majeure suivante (0.17.1 devient 1.0.0)
#   build.cmd 0.17.1          version précise, au moins égale à l'actuelle et jamais publiée
#   build.cmd reprendre       termine une publication interrompue après le commit (réseau coupé…)
#   build.cmd -Essai          construit et teste la version actuelle, sans rien publier
#
# -Message "…" : texte du commit et de la release. -Oui : ne demande pas de confirmation.
# Ne touche ni au serveur ni au launcher installés sur ce PC : c'est le rôle de Construire.ps1.
param(
    [string]$Cible = 'build',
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

$fichiersVersion = @(
    "$racine\Directory.Build.props",
    "$racine\compose.yaml",
    "$racine\README.md"
)

# RaxoShare-Serveur.msi n'y est pas : l'installateur du serveur le contient déjà.
$fichiersPublies = @(
    "$dossierReleases\RaxoShare-Launcher.msi",
    "$dossierReleases\RaxoShare-Serveur-Setup.exe",
    "$dossierReleases\RaxoShare.apk"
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

    Assert-Path @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    ) 'Inno Setup 6 est introuvable.'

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

function Get-CurrentVersion
{
    $texte = ([xml](Get-Content "$racine\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
    return [version]$texte
}

function Format-Version([version]$version)
{
    return '{0:00}.{1:000}.{2:000}' -f $version.Major, $version.Minor, $version.Build
}

function Get-NextVersion([version]$actuelle, $cible)
{
    $suivante = $null

    switch -Regex ($cible)
    {
        '^build$'
        {
            $suivante = New-Object version($actuelle.Major, $actuelle.Minor, ($actuelle.Build + 1))
        }
        '^mineure$'
        {
            $suivante = New-Object version($actuelle.Major, ($actuelle.Minor + 1), 0)
        }
        '^majeure$'
        {
            $suivante = New-Object version(($actuelle.Major + 1), 0, 0)
        }
        '^\d{1,2}\.\d{1,3}\.\d{1,3}$'
        {
            $suivante = [version]$cible
        }
        default
        {
            throw "« $cible » n'est pas reconnu : build, mineure, majeure, reprendre ou une version comme 0.18.0."
        }
    }

    if ($suivante -lt $actuelle)
    {
        throw "La version $suivante est plus ancienne que l'actuelle ($actuelle)."
    }

    if ($suivante.Major -gt 99 -or $suivante.Minor -gt 255 -or $suivante.Build -gt 999)
    {
        throw "La version $suivante dépasse la limite 99.255.999."
    }

    return $suivante
}

function Test-Tag($etiquette)
{
    $trouvee = git tag --list $etiquette
    return [bool]$trouvee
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

function Set-Version([version]$version)
{
    $affichee = Format-Version $version

    Edit-VersionFile $fichiersVersion[0] '<Version>[\d.]+</Version>' "<Version>$version</Version>"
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

function Test-BuiltFiles([version]$version)
{
    $programme = "$dossierReleases\launcher\RaxoShare.exe"
    $versionConstruite = ''

    foreach ($fichier in $fichiersPublies)
    {
        if (-not (Test-Path $fichier))
        {
            throw "Fichier absent : $fichier"
        }
    }

    $versionConstruite = ((Get-Item $programme).VersionInfo.ProductVersion -split '\+')[0]

    if ($versionConstruite -ne "$version")
    {
        throw "« releases » contient la version $versionConstruite au lieu de $version."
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

function Confirm-Publication($affichee)
{
    $reponse = ''

    Write-Step "Prêt à publier RaxoShare $affichee sur $depot"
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
            gh release create $etiquette @fichiersPublies --repo $depot --verify-tag --title "RaxoShare $affichee" --notes-file $fichierNotes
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
    $version = Get-CurrentVersion
    $affichee = Format-Version $version
    $modifications = git status --porcelain
    $texte = ''

    if ($modifications)
    {
        throw "Rien à reprendre : des fichiers ne sont pas encore dans un commit. Lancez build.cmd sans « reprendre »."
    }

    if ((Test-Tag "v$affichee") -and (git rev-list -n 1 "v$affichee") -ne (git rev-parse HEAD))
    {
        throw "Rien à reprendre : l'étiquette v$affichee désigne un commit plus ancien."
    }

    Test-BuiltFiles $version
    $texte = (git log -1 --format=%B) -join "`n"
    Publish-Version $affichee $texte
    Write-Host "RaxoShare $affichee est publié." -ForegroundColor Green
}

function Start-Publication
{
    $version = Get-NextVersion (Get-CurrentVersion) $Cible
    $affichee = Format-Version $version
    $texte = $Message
    $sauvegardes = @{}
    $commitFait = $false

    if (Test-Tag "v$affichee")
    {
        throw "La version $affichee existe déjà."
    }

    if (-not $texte)
    {
        $texte = "RaxoShare $affichee"
    }

    foreach ($fichier in $fichiersVersion)
    {
        $sauvegardes[$fichier] = [IO.File]::ReadAllBytes($fichier)
    }

    try
    {
        Write-Step "Version $affichee"
        Set-Version $version
        Build-Everything
        Test-BuiltFiles $version
        Add-Changes
        Confirm-Publication $affichee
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
    Test-BuiltFiles (Get-CurrentVersion)
    Write-Host "Essai réussi : version $(Format-Version (Get-CurrentVersion)), rien n'a été publié." -ForegroundColor Green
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
