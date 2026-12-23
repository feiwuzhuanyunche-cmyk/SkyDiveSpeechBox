# SPDX-License-Identifier: MIT
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    & .\build.cmd
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    $name = 'SkyDiveSpeechBox-v0.1.0-beta'
    $out = (New-Item -ItemType Directory -Path ('bin/review-' + [guid]::NewGuid().ToString('N'))).FullName
    $common = @('LICENSE','DEPENDENCIES.md','QUICKSTART.txt','docs/assistant.md')
    $source = $common + @('.gitattributes','.gitignore','README.md','build.cmd','package.ps1',
        'src/Brand.cs','src/Setup.cs','src/SkyDiveSpeechBox.cs','src/rule.txt',
        'tests/Check.cs','tests/Release.cs','tests/release.cmd','tests/test_preferences.py',
        'tools/preferences.py','docs/window.png')
    $runtime = $common + @('bin/Setup.exe','bin/SkyDiveSpeechBox.exe')
    foreach ($kind in @('source','Windows-x64')) {
        $items = if ($kind -eq 'source') { $source } else { $runtime }
        $zip = [IO.Compression.ZipFile]::Open((Join-Path $out "$name-$kind.zip"),'Create')
        try {
            foreach ($item in $items) {
                $file = Get-Item -LiteralPath $item -Force
                if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $item" }
                $dest = 'SkyDiveSpeechBox/' + ($item -replace '^bin/','')
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$dest)
            }
        } finally { $zip.Dispose() }
    }
    $hashes = foreach ($file in (Get-ChildItem -LiteralPath $out -Filter '*.zip')) {
        (Get-FileHash -LiteralPath $file.FullName).Hash + '  ' + $file.Name
    }
    foreach ($exe in @('Setup.exe','SkyDiveSpeechBox.exe')) {
        $hashes += (Get-FileHash -LiteralPath "bin/$exe").Hash + "  SkyDiveSpeechBox/$exe"
    }
    $hashes | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
    Write-Output $out
} finally { Pop-Location }
