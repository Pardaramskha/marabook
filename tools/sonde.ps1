# La sonde complète, à plusieurs de front (lot S du chantier Correcteur, 30/12/2026).
#
#   tools\sonde.ps1                       toutes les cibles, une par processus, plusieurs à la fois
#   tools\sonde.ps1 -Cibles correction,relecture
#   tools\sonde.ps1 -Processus 4          le nombre de processus de front (au moins 2, au plus la moitié des cœurs)
#   tools\sonde.ps1 -Seul                 l'ancien mode : UN processus qui joue toutes les cibles à la suite
#   tools\sonde.ps1 -SansCompiler         ne recompile pas l'application
#   tools\sonde.ps1 -Garder               garde le dossier des sorties même sans échec
#   tools\sonde.ps1 -Plafond 900          secondes laissées à une cible avant de l'arrêter (un plafond, pas une attente)
#
# Chaque processus a son fichier de réglages, son dossier temporaire et sa sortie : deux lanceurs peuvent
# tourner en même temps. Le code de retour est le nombre d'échecs. Marche sous Windows PowerShell 5.1 et pwsh 7.
param(
    [int]$Processus = 0,
    [string]$Cibles = "",
    [switch]$Seul,
    [switch]$SansCompiler,
    [switch]$Garder,
    [int]$Plafond = 600
)
$ErrorActionPreference = 'Stop'
$racine = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $racine 'dotnet/Marabook.App/bin/Release/net8.0/Marabook.dll'
$utf8 = New-Object System.Text.UTF8Encoding($false)
# Les processus de sonde écrivent dans l'encodage de la console dont ils héritent : on la met en UTF-8 le temps
# du tour, pour lire leurs sorties sans dépendre de la machine. Les motifs de lecture, eux, évitent les accents.
$encodageAvant = $null
try { $encodageAvant = [Console]::OutputEncoding; [Console]::OutputEncoding = $utf8 } catch { }
$tour = $null
# Toute sortie passe par ici : la console retrouve son encodage, un dossier de tour resté vide s'en va.
function Finir([int]$code) {
    if ($null -ne $encodageAvant) { try { [Console]::OutputEncoding = $encodageAvant } catch { } }
    if ($null -ne $tour -and (Test-Path $tour) -and @(Get-ChildItem -Force $tour).Count -eq 0) { Remove-Item -Force $tour -ErrorAction SilentlyContinue }
    exit $code
}
# Les cibles qui MESURENT une durée (frappe, image du globe) passent seules, après les autres : à huit de front,
# leur marge fondait (frappe de 11 à 19 ms, image de 5 à 19 ms pour 33).
$mesures = 'dette', 'cartes'

if (-not $SansCompiler) {
    Write-Host 'Compilation…'
    & dotnet build (Join-Path $racine 'dotnet/Marabook.App') -c Release --nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Host 'La compilation a échoué.'; Finir 1 }
}
if (-not (Test-Path $dll)) { Write-Host "Introuvable : $dll"; Finir 1 }

$base = Join-Path ([IO.Path]::GetTempPath()) 'marabook-sonde'
$tour = Join-Path $base ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $PID)
New-Item -ItemType Directory -Force $tour | Out-Null
$dureesConnues = Join-Path $base 'durees.txt'

# Les variables d'un processus de sonde, posées le temps de son lancement puis remises.
$variables = 'MARABOOK_PROBE_ONLY', 'TEMP', 'TMP', 'TMPDIR'
function Lancer([string]$cle, [string]$only) {
    $dossier = Join-Path $tour $cle
    $tmp = Join-Path $dossier 'tmp'
    New-Item -ItemType Directory -Force $tmp | Out-Null
    $avant = @{}
    foreach ($v in $variables) { $avant[$v] = [Environment]::GetEnvironmentVariable($v) }
    try {
        [Environment]::SetEnvironmentVariable('MARABOOK_PROBE_ONLY', $only)
        foreach ($v in 'TEMP', 'TMP', 'TMPDIR') { [Environment]::SetEnvironmentVariable($v, $tmp) }
        $arguments = @("`"$dll`"", '--probe', '--settings', ("`"" + (Join-Path $dossier 'reglages.json') + "`""))
        $p = Start-Process -FilePath 'dotnet' -ArgumentList $arguments -PassThru -NoNewWindow `
            -RedirectStandardOutput (Join-Path $dossier 'sortie.txt') -RedirectStandardError (Join-Path $dossier 'erreurs.txt')
        $null = $p.Handle # sans cette poignée gardée, le code de retour ne se lit plus après la fin
    }
    finally { foreach ($v in $variables) { [Environment]::SetEnvironmentVariable($v, $avant[$v]) } }
    return [pscustomobject]@{ Cle = $cle; Processus = $p; Dossier = $dossier; Depart = [Diagnostics.Stopwatch]::StartNew(); Arrete = $false }
}

function Lire([string]$fichier) {
    if (-not (Test-Path $fichier)) { return @() }
    return [IO.File]::ReadAllLines($fichier, $utf8)
}

$horloge = [Diagnostics.Stopwatch]::StartNew()
$resultats = @()

$plafondReel = if ($Seul) { $Plafond * 6 } else { $Plafond }
if ($Seul) {
    Write-Host 'Sonde complète, un seul processus…'
    $travail = Lancer 'complete' $Cibles
    while (-not $travail.Processus.HasExited) {
        if ($travail.Depart.Elapsed.TotalSeconds -gt $plafondReel) { $travail.Arrete = $true; try { $travail.Processus.Kill() } catch { }; break }
        Start-Sleep -Milliseconds 200
    }
    $resultats += $travail
}
else {
    # La liste des cibles vient de l'application elle-même.
    $liste = Lancer 'liste' '?'
    if (-not $liste.Processus.WaitForExit(120000)) {
        try { $liste.Processus.Kill() } catch { }
        Remove-Item -Recurse -Force $liste.Dossier -ErrorAction SilentlyContinue
        Write-Host "L'application ne rend pas la liste des cibles (arrêtée après 120 s)."; Finir 1
    }
    $toutes = @()
    foreach ($ligne in (Lire (Join-Path $liste.Dossier 'sortie.txt'))) {
        if ($ligne -match '^  ([a-z0-9][a-z0-9-]*)\s{2,}\S') { $toutes += $Matches[1] }
    }
    Remove-Item -Recurse -Force $liste.Dossier -ErrorAction SilentlyContinue
    if ($toutes.Count -eq 0) { Write-Host "L'application n'a pas donné la liste des cibles."; Finir 1 }
    $choisies = $toutes
    if ($Cibles.Trim().Length -gt 0) {
        $choisies = @($Cibles.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_.Length -gt 0 })
        $inconnues = @($choisies | Where-Object { $toutes -notcontains $_ })
        if ($inconnues.Count -gt 0) { Write-Host ('Cible inconnue : ' + ($inconnues -join ', ') + '. Cibles : ' + ($toutes -join ', ')); Finir 1 }
    }
    # Les plus longues d'abord, d'après le dernier tour : la durée totale tend vers celle de la plus longue.
    $durees = @{}
    foreach ($ligne in (Lire $dureesConnues)) { $morceaux = $ligne.Split("`t"); if ($morceaux.Count -eq 2) { $durees[$morceaux[0]] = [double]::Parse($morceaux[1], [Globalization.CultureInfo]::InvariantCulture) } }
    $file = New-Object System.Collections.Queue
    $rang = 0
    $ordre = @($choisies | ForEach-Object { [pscustomobject]@{ Cle = $_; Rang = ($rang++); Poids = $(if ($durees.ContainsKey($_)) { -$durees[$_] } else { -1e9 }) } } | Sort-Object Poids, Rang)
    $apres = New-Object System.Collections.Queue
    foreach ($c in $ordre) { if ($mesures -contains $c.Cle) { $apres.Enqueue($c.Cle) } else { $file.Enqueue($c.Cle) } }

    $coeurs = [Environment]::ProcessorCount
    $front = if ($Processus -gt 0) { $Processus } else { [Math]::Min(8, [int][Math]::Floor($coeurs / 2)) }
    $front = [Math]::Max(2, [Math]::Min($front, [Math]::Max(2, [int][Math]::Floor($coeurs / 2))))
    Write-Host ("Sonde : {0} cibles, {1} processus de front…" -f $choisies.Count, $front)
    $enCours = @()
    while ($file.Count -gt 0 -or $enCours.Count -gt 0 -or $apres.Count -gt 0) {
        while ($file.Count -gt 0 -and $enCours.Count -lt $front) { $c = $file.Dequeue(); $enCours += (Lancer $c $c) }
        if ($file.Count -eq 0 -and $enCours.Count -eq 0 -and $apres.Count -gt 0) { $c = $apres.Dequeue(); $enCours += (Lancer $c $c) }
        Start-Sleep -Milliseconds 100
        $restent = @()
        foreach ($t in $enCours) {
            if ($t.Processus.HasExited) { $t.Depart.Stop(); $resultats += $t; continue }
            if ($t.Depart.Elapsed.TotalSeconds -gt $Plafond) { $t.Arrete = $true; try { $t.Processus.Kill() } catch { }; $t.Depart.Stop(); $resultats += $t; continue }
            $restent += $t
        }
        $enCours = $restent
    }
}
$horloge.Stop()

# Le résumé : un seul, pour tous les processus.
$controles = 0; $echecs = 0; $somme = 0.0
$lignesEchec = @(); $lentes = @()
foreach ($r in $resultats) {
    $sortie = Lire (Join-Path $r.Dossier 'sortie.txt')
    $fin = $sortie | Where-Object { $_ -match '^SONDE OK \((\d+) ' -or $_ -match '^\*\*\* SONDE : (\d+) \S+ sur (\d+) \*\*\*' } | Select-Object -Last 1
    $secondes = $r.Depart.Elapsed.TotalSeconds
    $somme += $secondes
    if ($Seul) {
        foreach ($l in $sortie) { if ($l -match '^-- \S+ : (\S+) : ([0-9.]+) s ') { $lentes += [pscustomobject]@{ Cle = $Matches[1]; Secondes = [double]::Parse($Matches[2], [Globalization.CultureInfo]::InvariantCulture) } } }
    }
    else { $lentes += [pscustomobject]@{ Cle = $r.Cle; Secondes = $secondes } }
    if ($r.Arrete) { $echecs++; $lignesEchec += ("[{0}] arrêtée : plafond de {1} s dépassé" -f $r.Cle, $plafondReel) }
    elseif ($null -eq $fin) { $echecs++; $lignesEchec += ("[{0}] le processus s'est arrêté sans rendre son résumé (voir {1})" -f $r.Cle, $r.Dossier) }
    elseif ($fin -match '^SONDE OK \((\d+)') { $controles += [int]$Matches[1] }
    elseif ($fin -match 'SONDE : (\d+) \S+ sur (\d+)') { $echecs += [int]$Matches[1]; $controles += [int]$Matches[2] }
    # Le résumé dit « OK » mais le processus rend un code d'échec : on le croit, lui.
    $code = 0
    try { $code = $r.Processus.ExitCode } catch { }
    if (-not $r.Arrete -and $null -ne $fin -and $fin -match '^SONDE OK' -and $code -ne 0) { $echecs++; $lignesEchec += ("[{0}] résumé sans échec, mais code de retour {1} (voir {2})" -f $r.Cle, $code, $r.Dossier) }
    foreach ($l in $sortie) { if ($l -match '^  \S{1,2}CHEC  ') { $lignesEchec += ("[{0}] {1}" -f $r.Cle, $l.Trim()) } }
}
if (-not $Seul -and $Cibles.Trim().Length -eq 0) {
    # Deux lanceurs peuvent finir ensemble : ce fichier n'est qu'un conseil d'ordre, sa perte ne coûte rien.
    try { [IO.File]::WriteAllLines($dureesConnues, [string[]]@($lentes | ForEach-Object { $_.Cle + "`t" + $_.Secondes.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture) }), $utf8) } catch { }
}

Write-Host ''
foreach ($l in $lignesEchec) { Write-Host $l }
Write-Host '-- les dix cibles les plus longues :'
foreach ($l in @($lentes | Sort-Object Secondes -Descending | Select-Object -First 10)) { Write-Host ("   {0,-16}{1,6:0.0} s" -f $l.Cle, $l.Secondes) }
$resume = "{0} contrôles, {1} échec(s), {2:0} s d'horloge ({3:0} s de processus cumulés)" -f $controles, $echecs, $horloge.Elapsed.TotalSeconds, $somme
if ($echecs -eq 0) { Write-Host ("SONDE OK : " + $resume) } else { Write-Host ("*** SONDE : " + $resume + " ***") }
if ($echecs -gt 0 -or $Garder) { Write-Host ("Sorties : " + $tour) }
else { Remove-Item -Recurse -Force $tour -ErrorAction SilentlyContinue }
Finir $echecs
