param(
    [string]$Dotnet = 'dotnet',
    [string]$Iscc = (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & $Dotnet publish LuxiBrowser.csproj -c Release -r win-x64 --self-contained true -o dist/publish --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE -ne 0) { throw 'Luxi publish failed.' }

    & $Iscc installer/Luxi.iss
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
    Get-FileHash dist/luxisetup.exe -Algorithm SHA256
}
finally {
    Pop-Location
}
