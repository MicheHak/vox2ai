<#
.SYNOPSIS
    Produit une release Velopack (§12.5, Phase 2) : Setup.exe + paquets full/delta
    + index de versions, dans un dossier. N'INSTALLE RIEN.

    Remplacera progressivement Inno Setup (docs/PLAN-AUTOUPDATE.md, Phase 2).
    Publie l'app EN DOSSIER (pas single-file) pour que les mises a jour delta
    soient legeres (un seul gros .exe compresse changerait a chaque version).

.EXAMPLE
    .\scripts\build-velopack.ps1 -Version 1.0.0
    .\scripts\build-velopack.ps1 -Version 1.0.1 -OutputDir C:\tmp\vox-releases
#>
[CmdletBinding()]
param(
    [string]$Version = "1.3.0",
    [string]$Configuration = "Release",
    [string]$OutputDir = "",     # defaut : installer\velopack-releases
    [string]$SignParams = ""     # parametres signtool transmis a vpk ; vide = non signe
)

$ErrorActionPreference = "Stop"

$Root   = Split-Path -Parent $PSScriptRoot
$PubDir = Join-Path $Root "bin\$Configuration\net8.0-windows\win-x64\velopack-publish"
if (-not $OutputDir) { $OutputDir = Join-Path $Root "installer\velopack-releases" }

function Write-Step($m) { Write-Host ""; Write-Host "==> $m" -ForegroundColor Cyan }
function Write-Ok($m)   { Write-Host "    $m" -ForegroundColor Green }

# --- Outils ----------------------------------------------------------------
$dotnet = $null
$dotnetCandidates = @(
    Get-Command dotnet -All -ErrorAction SilentlyContinue | ForEach-Object Source
    "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique
foreach ($candidate in $dotnetCandidates) {
    Push-Location $Root
    try {
        $sdkVersion = $null
        $candidateExitCode = -1
        try {
            $sdkVersion = & $candidate --version 2>$null
            $candidateExitCode = $LASTEXITCODE
        }
        catch {
            $sdkVersion = $null
        }
        if ($candidateExitCode -eq 0 -and $sdkVersion) {
            $dotnet = $candidate
            break
        }
    }
    finally { Pop-Location }
}
if (-not $dotnet) { throw "SDK .NET introuvable." }

$vpk = $null
$vpkCmd = Get-Command vpk -ErrorAction SilentlyContinue
if ($vpkCmd) { $vpk = $vpkCmd.Source }
elseif (Test-Path "$env:USERPROFILE\.dotnet\tools\vpk.exe") { $vpk = "$env:USERPROFILE\.dotnet\tools\vpk.exe" }
# H2 (audit 29/07) : ce « 1.2.0 » est la version de l'OUTIL vpk, PAS celle du produit.
# Trois homonymes cohabitent dans le dépôt et n'ont aucune raison d'évoluer ensemble :
#   1. le PRODUIT      — <Version> du csproj, et le défaut de $Version ligne 16 ci-dessus ;
#   2. le PAQUET NuGet — <PackageReference Include="Velopack"> (commenté dans le csproj) ;
#   3. l'OUTIL vpk    — ici. Monter la version du produit ne doit RIEN changer à cette ligne.
if (-not $vpk) { throw "Outil 'vpk' introuvable. Installe-le : dotnet tool install -g vpk --version 1.2.0" }

Write-Ok "dotnet : $dotnet"
Write-Ok "vpk    : $vpk"

# vpk.exe est un outil .NET framework-dependent : il lui faut le runtime .NET sur
# le PATH. Le SDK etant installe hors PATH (%LOCALAPPDATA%), on l'expose ici.
$dotnetDir = Split-Path $dotnet -Parent
$env:DOTNET_ROOT = $dotnetDir
if ($env:PATH -notlike "*$dotnetDir*") { $env:PATH = "$dotnetDir;$env:PATH" }

# L'app tient des verrous (instance unique + fichiers) : l'arreter avant.
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue

# --- 1. Publier EN DOSSIER (pas single-file) -------------------------------
Write-Step "Publication en dossier ($Configuration, single-file OFF)"
if (Test-Path $PubDir) { Remove-Item -Recurse -Force $PubDir }
Push-Location $Root
try {
    & $dotnet publish VoxLocal.csproj -c $Configuration -r win-x64 --self-contained true `
        -p:PublishSingleFile=false -p:EnableCompressionInSingleFile=false -o $PubDir
    if ($LASTEXITCODE -ne 0) { throw "Echec du dotnet publish" }
}
finally { Pop-Location }

$exe = Join-Path $PubDir "VoxLocal.exe"
if (-not (Test-Path $exe)) { throw "VoxLocal.exe introuvable dans $PubDir" }
Write-Ok "Publie : $PubDir"

# --- 2. vpk pack -----------------------------------------------------------
Write-Step "vpk pack $Version -> $OutputDir"
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$packArgs = @(
    "pack",
    "--packId", "VoxLocal",
    "--packTitle", "VoxLocal",
    "--packVersion", $Version,
    "--packDir", $PubDir,
    "--mainExe", "VoxLocal.exe",
    "--icon", (Join-Path $Root "Assets\Vox2AI.ico"),   # §11.3 : icône du Setup.exe
    "--outputDir", $OutputDir
)
if ($SignParams) { $packArgs += @("--signParams", $SignParams) }

& $vpk @packArgs
if ($LASTEXITCODE -ne 0) { throw "Echec de vpk pack" }

Write-Host ""
Write-Host "Release Velopack $Version prete dans :" -ForegroundColor Green
Write-Host "  $OutputDir"
Get-ChildItem $OutputDir | Select-Object Name, @{n='Mo';e={[math]::Round($_.Length/1MB,1)}} | Format-Table -AutoSize
