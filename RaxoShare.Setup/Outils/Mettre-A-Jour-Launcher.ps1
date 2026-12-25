# Met à jour le launcher installé sur ce PC avec le .msi de « releases ». Appelé à la fin de Construire.ps1.
# Ne fait rien si le launcher n'est pas installé ici, ou si un jeu lancé par RaxoShare est en cours.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$version = ([xml](Get-Content "$root\Directory.Build.props" -Raw)).Project.PropertyGroup.VersionLauncher
$msi = "$root\releases\RaxoShare-Launcher.msi"
$dossier = (Get-ItemProperty 'HKCU:\Software\RaxoShare\Launcher' -Name InstallDir -ErrorAction SilentlyContinue).InstallDir

if (-not $dossier)
{
    $dossier = "$env:LOCALAPPDATA\Programs\RaxoShare"
}

$exe = Join-Path $dossier 'RaxoShare.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

if (-not (Test-Path $exe))
{
    Write-Host 'Launcher non installé sur ce PC : rien à mettre à jour.'
    return
}

$running = @(Get-CimInstance Win32_Process -Filter "Name='RaxoShare.exe'" | Where-Object ExecutablePath -eq $exe)

foreach ($p in $running)
{
    # L'installateur arrête le launcher : en pleine partie, le temps de jeu serait perdu.
    $game = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.ProcessId)" |
        Where-Object { $_.Name -ne 'conhost.exe' -and $_.CreationDate -ge $p.CreationDate } | Select-Object -First 1

    if ($game)
    {
        Write-Warning "Launcher non mis à jour : $($game.Name) est en cours. Relancez RaxoShare.Setup\Outils\Mettre-A-Jour-Launcher.ps1 après la partie."
        return
    }
}

$auto = [int][bool](Get-ItemProperty $runKey -Name RaxoShare -ErrorAction SilentlyContinue)
$log = "$env:TEMP\RaxoShare-maj.log"
$code = (Start-Process msiexec.exe -ArgumentList "/i `"$msi`" /qn /norestart AUTOSTART=$auto /l*v `"$log`"" -Wait -PassThru).ExitCode

if ($code -notin 0, 3010)
{
    throw "Échec : mise à jour du launcher (code $code, journal $log)"
}

if (-not (Test-Path $exe))
{
    throw "Échec : launcher absent après l'installation (journal $log)"
}

$found = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0]

if ($found -ne $version)
{
    throw "Échec : launcher en version $found au lieu de $version (journal $log)"
}

$source = "$root\releases\launcher"
$bad = @(Get-ChildItem $source -Recurse -File | Where-Object {
        $copy = (Split-Path $exe) + $_.FullName.Substring($source.Length)
        -not (Test-Path $copy) -or (Get-FileHash $copy).Hash -ne (Get-FileHash $_.FullName).Hash
    })

if ($bad)
{
    throw "Échec : fichiers absents ou différents après l'installation : $($bad.Name -join ', ') (journal $log)"
}

if ($running)
{
    $started = Start-Process $exe '--minimized' -PassThru

    if ($started.WaitForExit(8000))
    {
        throw "Échec : le launcher s'est fermé au démarrage (voir l'Observateur d'événements)."
    }
}

Write-Host "Launcher de ce PC à jour : $version"
