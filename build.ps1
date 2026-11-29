param(
    [switch]$NoRun,
    [string]$Configuration = "Debug"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

Get-ChildItem -Path (Join-Path $root "src") -Recurse -Filter "*.axaml" | ForEach-Object {
    $xml = New-Object System.Xml.XmlDocument
    $xml.Load($_.FullName)
}

Get-Process -Name "StalkerUI" -ErrorAction SilentlyContinue | Stop-Process -Force
$csproj = Join-Path $root "src\StalkerUI.Desktop\StalkerUI.Desktop.csproj"
$buildOutput = & dotnet build $csproj -c $Configuration 2>&1 | Out-String

if ($LASTEXITCODE -ne 0) {
    throw "Build-Fehler:`n$buildOutput"
}

Write-Host "Build erfolgreich ($Configuration)." -ForegroundColor Green

if (-not $NoRun) {
    $outDir = Join-Path $root "src\StalkerUI.Desktop\bin\$Configuration\net10.0"
    $exePath = Join-Path $outDir "StalkerUI.exe"
    Start-Process -FilePath $exePath -WorkingDirectory $outDir
}