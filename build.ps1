param(
    [string]$Dotnet = 'dotnet',
    [string]$Iscc = (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    [switch]$PatchOnly,
    [switch]$PrivateTest,
    [switch]$IncludeRuntimeInUpdate
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & $Dotnet publish LuxiBrowser.csproj -c Release -r win-x64 --self-contained true -o dist/publish "-p:LuxiPrivateTest=$($PrivateTest.IsPresent)" --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE -ne 0) { throw 'Luxi publish failed.' }
    $keyFile = 'dist/publish/LuxiBrowser.tester'
    if ($PrivateTest) {
        $key = (Get-Content dist/private-0110/test.key -Raw).Trim()
        if ($key -notmatch '^[a-f0-9]{64}$') { throw 'Tester access missing' }
        [IO.File]::WriteAllText((Join-Path $PWD $keyFile),$key)
    } elseif (Test-Path $keyFile) { Remove-Item -LiteralPath $keyFile }
    & ./tools/Build-Companion.ps1

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $publish = (Resolve-Path dist/publish).Path
    $bundle = Join-Path (Resolve-Path dist).Path 'luxi-update-win-x64.zip'
    $files = Get-ChildItem -LiteralPath $publish -Recurse -File | ForEach-Object {
        $relative = $_.FullName.Substring($publish.Length + 1).Replace('\', '/')
        if ($_.Extension -notin '.pdb', '.xml' -and (
            $IncludeRuntimeInUpdate -or $relative -match '^(LuxiBrowser\.|Assets/|Microsoft\.Web\.WebView2.*\.dll$|WebView2Loader\.dll$|runtimes/)')) {
            [pscustomobject] @{ Path = $_.FullName; Relative = $relative }
        }
    }
    $stream = [IO.File]::Create($bundle)
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($file in $files) {
                [void] [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.Path, $file.Relative)
            }
            [void] [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, (Resolve-Path Assets/Luxi.ico).Path, 'Luxi-Taskbar.ico')
        }
        finally { $zip.Dispose() }
    }
    finally { $stream.Dispose() }
    Get-FileHash $bundle -Algorithm SHA256

    if (!$PatchOnly) {
        & $Iscc installer/Luxi.iss
        if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
        Get-FileHash dist/luxibrowsersetup.exe -Algorithm SHA256
    }
}
finally {
    Pop-Location
}
