# build_installer.ps1
# Automates publishing LocalPrivateAIChat and building the Inno Setup wizard installer with Llama 3.2 3B Instruct model download.

$ErrorActionPreference = "Stop"

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "       Anzee Private AI Setup Wizard Builder              " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

$projectDir = $PSScriptRoot
$publishDir = Join-Path $projectDir "bin\Release\net8.0\win-x64\publish"
$outputDir = Join-Path $projectDir "Output"
$setupIss = Join-Path $projectDir "setup.iss"

# 1. Publish self-contained .NET 8 application
Write-Host "`n[1/3] Publishing self-contained application for Windows x64..." -ForegroundColor Yellow
dotnet publish "$projectDir\LocalPrivateAIChat.csproj" -c Release -r win-x64 --self-contained true -o "$publishDir"

if ($LASTEXITCODE -ne 0) {
    Write-Error "dotnet publish failed!"
    exit 1
}

# 2. Ensure portable engine-settings.json, app icon, and VC++ runtime DLLs are in publish folder
Copy-Item "$projectDir\engine-settings.json" -Destination "$publishDir\engine-settings.json" -Force
if (Test-Path "$projectDir\appsettings.json") {
    Copy-Item "$projectDir\appsettings.json" -Destination "$publishDir\appsettings.json" -Force
}
if (Test-Path "$projectDir\app_logo.ico") {
    Copy-Item "$projectDir\app_logo.ico" -Destination "$publishDir\app_logo.ico" -Force
}

# 3. Ensure Microsoft Visual C++ Redistributable is in redist folder
$redistDir = Join-Path $projectDir "redist"
$vcRedistExe = Join-Path $redistDir "VC_redist.x64.exe"
if (-not (Test-Path $vcRedistExe)) {
    Write-Host "`nDownloading Microsoft Visual C++ 2015-2022 Redistributable (x64)..." -ForegroundColor Yellow
    if (-not (Test-Path $redistDir)) { New-Item -ItemType Directory -Path $redistDir -Force | Out-Null }
    curl.exe -L "https://aka.ms/vs/17/release/vc_redist.x64.exe" -o "$vcRedistExe"
}

# 4. Locate Inno Setup Compiler (ISCC.exe)
Write-Host "`n[2/3] Locating Inno Setup Compiler..." -ForegroundColor Yellow
$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Users\$env:USERNAME\AppData\Local\Programs\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Antigravity IDE\resources\app\node_modules\innosetup\bin\ISCC.exe",
    "C:\Users\$env:USERNAME\AppData\Local\Programs\Antigravity IDE\resources\app\node_modules\innosetup\bin\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)

$isccPath = $null
foreach ($path in $isccCandidates) {
    if (Test-Path $path) {
        $isccPath = $path
        break
    }
}

if (-not $isccPath) {
    $whereIscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue)
    if ($whereIscc) {
        $isccPath = $whereIscc.Source
    }
}

if (-not $isccPath) {
    Write-Error "Inno Setup Compiler (ISCC.exe) was not found. Please install Inno Setup 6."
    exit 1
}

Write-Host "Found ISCC at: $isccPath" -ForegroundColor Green

# 4. Clean previous bin/exe in Output folder
if (Test-Path $outputDir) {
    Get-ChildItem -Path $outputDir -Filter "*.bin" | Remove-Item -Force -ErrorAction SilentlyContinue
}

# 5. Compile setup.iss
Write-Host "`n[3/3] Compiling Setup Wizard (lightweight setup, engines downloaded on demand)..." -ForegroundColor Yellow
& "$isccPath" "$setupIss"

if ($LASTEXITCODE -ne 0) {
    Write-Error "Inno Setup compilation failed!"
    exit 1
}

# 6. Optional Code Signing (avoids Windows Defender SmartScreen "Unknown Publisher")
$certPath = if ($env:CODE_SIGN_CERT_PATH) { $env:CODE_SIGN_CERT_PATH } elseif (Test-Path "$projectDir\certificate.pfx") { "$projectDir\certificate.pfx" } else { $null }
$setupExe = Join-Path $outputDir "AnzeePrivateAI_Setup.exe"

if ($certPath -and (Test-Path $certPath) -and (Test-Path $setupExe)) {
    Write-Host "`n[4/4] Signing installer with digital certificate..." -ForegroundColor Yellow
    try {
        $certPass = if ($env:CODE_SIGN_CERT_PASSWORD) { ConvertTo-SecureString $env:CODE_SIGN_CERT_PASSWORD -AsPlainText -Force } else { $null }
        $cert = if ($certPass) { New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($certPath, $certPass) } else { Get-PfxCertificate -FilePath $certPath }
        Set-AuthenticodeSignature -FilePath $setupExe -Certificate $cert -TimestampServer "http://timestamp.digicert.com" | Out-Null
        Write-Host "Installer digitally signed successfully!" -ForegroundColor Green
    } catch {
        Write-Warning "Could not digitally sign installer: $_"
    }
}

# Ensure local files are unblocked and V205 is synchronized
if (Test-Path $setupExe) {
    Copy-Item $setupExe -Destination (Join-Path $outputDir "AnzeePrivateAI_SetupV205.exe") -Force
}
Get-ChildItem -Path $outputDir -Filter "*.exe" | ForEach-Object {
    Unblock-File -Path $_.FullName -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "==========================================================" -ForegroundColor Green
Write-Host " Setup Wizard compiled successfully!" -ForegroundColor Green
Write-Host " Output Directory: $outputDir" -ForegroundColor Green
Get-ChildItem -Path $outputDir | Select-Object Name, @{Name="Size (MB)";Expression={[math]::Round($_.Length/1MB, 2)}} | Format-Table -AutoSize
Write-Host "==========================================================" -ForegroundColor Green
