param(
    [string]$Message = "Update"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

try {
    # 1. Version in src\Directory.Build.props hochzählen
    $propsPath = Join-Path $root "src\Directory.Build.props"
    $props = Get-Content $propsPath -Raw -Encoding UTF8
    $m = [regex]::Match($props, '<Version>0\.(\d+)\.0\.0</Version>')
    if ($m.Success) {
        $nextVer = ([int]$m.Groups[1].Value) + 1
        $props = $props -replace '<Version>0\.\d+\.0\.0</Version>', "<Version>0.$nextVer.0.0</Version>"
        $props = $props -replace '<AndroidVersionCode>\d+</AndroidVersionCode>', "<AndroidVersionCode>$nextVer</AndroidVersionCode>"
        $props = $props -replace "`r?`n", "`r`n"
        [System.IO.File]::WriteAllText($propsPath, $props, (New-Object System.Text.UTF8Encoding($false)))
        $verLabel = "0.$nextVer.0.0"
    } else {
        $verLabel = "update"
    }

    # 2. Alle .axaml-Dateien auf gültiges XML prüfen
    Get-ChildItem -Path (Join-Path $root "src") -Recurse -Filter "*.axaml" | ForEach-Object {
        $xml = New-Object System.Xml.XmlDocument
        $xml.Load($_.FullName)
    }

    # 3. Laufende Instanz beenden & Desktop-Build ausführen
    Get-Process -Name "StalkerUI" -ErrorAction SilentlyContinue | Stop-Process -Force
    $csproj = Join-Path $root "src\StalkerUI.Desktop\StalkerUI.Desktop.csproj"
    $buildOutput = & dotnet build $csproj -c Debug 2>&1 | Out-String

    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Set-Clipboard
        git checkout -- .
        Write-Host "Build-Fehler! Ausgabe wurde in die Zwischenablage kopiert." -ForegroundColor Red
        Write-Output $buildOutput
        exit 1
    }

    # 4. working.txt automatisch auf neue Version & letzte Änderung aktualisieren
    $workingPath = Join-Path $root "working.txt"
    $ts = Get-Date -Format "yyyy-MM-dd HH:mm"
    $entryLine = "- [$ts] v$verLabel`: $Message"
    if (Test-Path $workingPath) {
        $wContent = (Get-Content $workingPath -Raw -Encoding UTF8) -replace "`r`n", "`n"
        $wContent = $wContent -replace 'Stand: Version [^\r\n|]+', "Stand: Version $verLabel"
        if ($wContent -match '3\. LETZTE BUILDS \(AUTOMATISCH\)') {
            $wContent = $wContent -replace '(3\. LETZTE BUILDS \(AUTOMATISCH\)\n)', "`$1$entryLine`n"
        } else {
            $wContent = $wContent.TrimEnd() + "`n`n3. LETZTE BUILDS (AUTOMATISCH)`n$entryLine`n"
        }
    } else {
        $wContent = "=== STALKERUI – AKTUELLER PROJEKTSTAND (WORKING) ===`nStand: Version $verLabel`n`n3. LETZTE BUILDS (AUTOMATISCH)`n$entryLine`n"
    }
    [System.IO.File]::WriteAllText($workingPath, ($wContent -replace "`r?`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))

    # 5. sync_src.txt automatisch aktualisieren
    $srcDir = Join-Path $root "src"
    $syncPath = Join-Path $root "sync_src.txt"
    $sb = New-Object System.Text.StringBuilder
    $files = Get-ChildItem -Path $srcDir -Recurse -File | Where-Object {
        $_.FullName -notmatch '\\(bin|obj)\\' -and
        $_.Extension -in @('.cs', '.axaml', '.json', '.csproj', '.props')
    } | Sort-Object FullName

    foreach ($f in $files) {
        $rel = $f.FullName.Substring($srcDir.Length + 1)
        [void]$sb.AppendLine("=== $rel ===")
        [void]$sb.AppendLine((Get-Content $f.FullName -Raw -Encoding UTF8).TrimEnd())
        [void]$sb.AppendLine("")
    }
    [System.IO.File]::WriteAllText($syncPath, ($sb.ToString() -replace "`r?`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))

    # 6. Commit & Push auf GitHub + App im eigenen Ordner starten
    git add .
    $hasChanges = git status --porcelain
    if ($hasChanges) {
        git commit -m "v$verLabel`: $Message"
        git push origin main
    }

    $outDir = Join-Path $root "src\StalkerUI.Desktop\bin\Debug\net10.0"
    $exePath = Join-Path $outDir "StalkerUI.exe"
    Write-Host "Build, working.txt, sync_src.txt & GitHub-Push erfolgreich ($verLabel). Starte $exePath ..." -ForegroundColor Green
    Start-Process -FilePath $exePath -WorkingDirectory $outDir
}
catch {
    $errText = $_ | Out-String
    $errText | Set-Clipboard
    Write-Host "Fehler aufgetreten! Details wurden in die Zwischenablage kopiert." -ForegroundColor Red
    Write-Output $errText
    exit 1
}