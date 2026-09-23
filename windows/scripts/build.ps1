<#
.SYNOPSIS
    Compile VoxLocal et produit l'installeur.

.EXAMPLE
    .\scripts\build.ps1
    .\scripts\build.ps1 -SkipInstaller
    .\scripts\build.ps1 -DeployModel
#>

[CmdletBinding()]
param(
    [switch]$SkipInstaller,   # ne produit que l'exécutable
    [switch]$DeployModel,     # copie le modèle vers %LOCALAPPDATA% pour tester
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$Root       = Split-Path -Parent $PSScriptRoot
$PublishDir = Join-Path $Root "bin\$Configuration\net8.0-windows\win-x64\publish"
$PayloadDir = Join-Path $Root "installer\payload\models"
$IssFile    = Join-Path $Root "installer\VoxLocal.iss"

function Write-Step($msg) {
    Write-Host ""
    Write-Host "==> $msg" -ForegroundColor Cyan
}

function Write-Ok($msg) {
    Write-Host "    $msg" -ForegroundColor Green
}

function Write-Warn($msg) {
    Write-Host "    $msg" -ForegroundColor Yellow
}

# --- Vérification du SDK .NET ---------------------------------------------

Write-Step "Vérification des prérequis"

$dotnet = $null
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnetCmd) {
    $dotnet = $dotnetCmd.Source
} elseif (Test-Path "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe") {
    # Installation locale utilisateur (dotnet-install.ps1), hors PATH
    $dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
}
if (-not $dotnet) {
    throw "SDK .NET introuvable. Installe-le depuis https://dotnet.microsoft.com/download/dotnet/8.0 puis rouvre PowerShell."
}

$sdkVersion = (& $dotnet --version)
Write-Ok "SDK .NET $sdkVersion ($dotnet)"

# --- Vérification du modèle (optionnel) ------------------------------------
# §3.2 : le modèle n'est plus embarqué dans l'installeur (téléchargé au premier
# lancement). Le payload ne sert plus qu'au test local via -DeployModel.

if ($DeployModel) {
    if (Test-Path $PayloadDir) {
        $onnxCount = @(Get-ChildItem $PayloadDir -Recurse -Filter *.onnx -ErrorAction SilentlyContinue).Count
        if ($onnxCount -eq 0) {
            Write-Warn "Aucun fichier .onnx dans installer\payload\models — voir BUILD.md section 2."
        } else {
            Write-Ok "$onnxCount fichier(s) .onnx trouvé(s) dans le payload (test local)"
        }
    } else {
        Write-Warn "Dossier installer\payload\models absent — nécessaire pour -DeployModel (BUILD.md section 2)."
    }
}

# --- Compilation -----------------------------------------------------------

Write-Step "Restauration des paquets NuGet"
Push-Location $Root
try {
    & $dotnet restore
    if ($LASTEXITCODE -ne 0) { throw "Échec de dotnet restore" }

    Write-Step "Compilation ($Configuration)"
    & $dotnet publish -c $Configuration -r win-x64 --self-contained true
    if ($LASTEXITCODE -ne 0) { throw "Échec de dotnet publish" }
}
finally {
    Pop-Location
}

$exePath = Join-Path $PublishDir "VoxLocal.exe"
if (-not (Test-Path $exePath)) {
    throw "VoxLocal.exe introuvable dans $PublishDir"
}

$sizeMb = [math]::Round((Get-Item $exePath).Length / 1MB, 1)
Write-Ok "VoxLocal.exe produit ($sizeMb Mo)"
Write-Ok $exePath

# --- Déploiement du modèle pour test ---------------------------------------

if ($DeployModel) {
    Write-Step "Déploiement du modèle vers %LOCALAPPDATA%"

    if (-not (Test-Path $PayloadDir)) {
        Write-Warn "Payload absent, déploiement ignoré."
    } else {
        $dest = Join-Path $env:LOCALAPPDATA "VoxLocal\models"
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        Copy-Item -Recurse -Force (Join-Path $PayloadDir "*") $dest
        Write-Ok "Modèle copié vers $dest"
    }
}

# --- Installeur ------------------------------------------------------------

if ($SkipInstaller) {
    Write-Step "Installeur ignoré (-SkipInstaller)"
    Write-Host ""
    Write-Host "Terminé. Lance directement :" -ForegroundColor Green
    Write-Host "  $exePath"
    Write-Host ""
    exit 0
}

Write-Step "Recherche d'Inno Setup"

$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"   # installation par utilisateur
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    Write-Warn "Inno Setup introuvable — installeur non généré."
    Write-Warn "Télécharge-le sur https://jrsoftware.org/isdl.php"
    Write-Host ""
    Write-Host "L'exécutable reste utilisable :" -ForegroundColor Green
    Write-Host "  $exePath"
    exit 0
}

Write-Ok "ISCC : $iscc"

if (-not (Test-Path $IssFile)) {
    throw "Script Inno Setup introuvable : $IssFile"
}

Write-Step "Génération de l'installeur (plusieurs minutes)"
& $iscc $IssFile
if ($LASTEXITCODE -ne 0) { throw "Échec de la compilation Inno Setup" }

$setup = Get-ChildItem (Join-Path $Root "installer\Output") -Filter *.exe -ErrorAction SilentlyContinue |
         Sort-Object LastWriteTime -Descending |
         Select-Object -First 1

Write-Host ""
if ($setup) {
    $setupMb = [math]::Round($setup.Length / 1MB, 0)
    Write-Host "Terminé. Installeur prêt ($setupMb Mo) :" -ForegroundColor Green
    Write-Host "  $($setup.FullName)"
} else {
    Write-Host "Terminé, mais l'installeur n'a pas été localisé." -ForegroundColor Yellow
}
Write-Host ""
