# Remplace le conteneur Docker « raxoshare » de ce PC par le service Windows, en gardant comptes, profils, captures et certificat.
# Les launchers déjà connectés n'ont rien à refaire. En cas d'abandon, le conteneur est relancé.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$setup = "$root\releases\RaxoShare-Serveur-Setup.exe"
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $admin)
{
    Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile', '-NoExit', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`""
    return
}

if (-not (Test-Path $setup))
{
    throw "Installateur absent : lancez d'abord Construire.ps1."
}

if (Get-Service RaxoShareServer -ErrorAction SilentlyContinue)
{
    throw 'Le service Windows est déjà installé.'
}

$data = "$env:ProgramData\RaxoShare\data"

if (Test-Path "$data\raxoshare.json")
{
    throw "Des données existent déjà dans $data. Déplacez-les, puis recommencez."
}

docker stop raxoshare | Out-Null

if ($LASTEXITCODE -ne 0)
{
    throw "Le conteneur raxoshare ne s'arrête pas. Docker est-il démarré ?"
}

$done = $false

try
{
    # Mêmes droits que ceux posés par l'installateur : comptes et clé privée lisibles par le service et les administrateurs seulement.
    New-Item -ItemType Directory -Force $data | Out-Null
    $acl = New-Object System.Security.AccessControl.DirectorySecurity
    $acl.SetSecurityDescriptorSddlForm('O:BAG:BAD:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1301bf;;;LS)')
    Set-Acl $data $acl
    docker cp raxoshare:/data/. $data

    if ($LASTEXITCODE -ne 0 -or -not (Test-Path "$data\raxoshare.json"))
    {
        throw 'Copie des données impossible.'
    }

    # Les emplacements réglés dans le conteneur (/library/...) n'existent pas sous Windows : l'installateur redemande les vrais.
    if (Test-Path "$data\reglages.json")
    {
        $s = Get-Content "$data\reglages.json" -Raw -Encoding UTF8 | ConvertFrom-Json
        $s.Places = New-Object psobject
        # Les répertoires créés par le serveur suivent : leur dossier est donné au service, qui les y retrouve par leur nom.
        $store = "$root\stockage"

        if ((Test-Path $store) -and (Get-ChildItem $store -Force))
        {
            icacls $store /grant '*S-1-5-19:(OI)(CI)M' /T /C /Q | Out-Null
            $s.Places | Add-Member storage $store
        }

        [IO.File]::WriteAllText("$data\reglages.json", ($s | ConvertTo-Json -Depth 10))
    }

    Write-Host 'Données reprises. Terminez dans la fenêtre d''installation.'
    Start-Process $setup -Wait
    $done = [bool](Get-Service RaxoShareServer -ErrorAction SilentlyContinue)
}
finally
{
    if ($done)
    {
        docker update --restart=no raxoshare | Out-Null
        Write-Host "Le service Windows a pris le relais. Le conteneur est arrêté ; ses données restent dans Docker par sécurité."
    }
    else
    {
        Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
        docker start raxoshare | Out-Null
        Write-Warning 'Installation abandonnée : le conteneur Docker est relancé.'
    }
}
