param(
    [Parameter(Mandatory)] [string] $Bundle,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Fa-f0-9]{64}$')] [string] $Sha256,
    [Parameter(Mandatory)] [version] $Version,
    [Parameter(Mandatory)] [string] $InstallDirectory,
    [switch] $NoRestart
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$prefix = $root + '\'
$browser = Join-Path $root 'LuxiBrowser.exe'
$work = Join-Path $root ('.luxi-update-' + [guid]::NewGuid().ToString('N'))
$incoming = Join-Path $work 'incoming'
$backup = Join-Path $work 'backup'
$changes = New-Object 'System.Collections.Generic.List[object]'
$paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$lock = $null
$lockCreated = $false
$browserCanStart = $false
$keepBackup = $false
$failure = $null

function Assert-LocalPath([string] $Path) {
    $resolved = [IO.Path]::GetFullPath($Path)
    if (!$resolved.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The patch contains a path outside the Luxi installation.'
    }
    for ($part = $resolved; $part.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase); $part = [IO.Path]::GetDirectoryName($part)) {
        if ((Test-Path -LiteralPath $part) -and
            ([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'The Luxi installation has a linked file or directory.'
        }
    }
}

function Get-StreamSha256([IO.Stream] $Stream) {
    $hasher = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($hasher.ComputeHash($Stream)).Replace('-', '') }
    finally { $hasher.Dispose() }
}

function Get-LuxiFileSha256([string] $Path) {
    $file = [IO.File]::OpenRead($Path)
    try { Get-StreamSha256 $file }
    finally { $file.Dispose() }
}

function Wait-ForLuxiToClose {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (Get-Process -Name 'LuxiBrowser' -ErrorAction SilentlyContinue |
        Where-Object {
            $path = $_.Path
            $path -and [string]::Equals([IO.Path]::GetFullPath($path), $browser, [StringComparison]::OrdinalIgnoreCase)
        }) {
        if ($clock.Elapsed.TotalSeconds -ge 60) {
            throw 'Close the other Luxi windows and try the update again.'
        }
        Start-Sleep -Milliseconds 200
    }
}

try {
    if (![IO.File]::Exists($browser) -or ![IO.File]::Exists((Join-Path $root 'LuxiBrowser.dll')) -or
        ([IO.File]::GetAttributes($root) -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'The target folder is not a local Luxi installation.'
    }
    Assert-LocalPath $browser
    $lock = [Threading.Mutex]::new($false, 'LuxiBrowser.Updating.E076C3AC', [ref] $lockCreated)
    if (!$lockCreated) { throw 'Another Luxi update is already running.' }
    Wait-ForLuxiToClose

    $oldVersion = [version] [Diagnostics.FileVersionInfo]::GetVersionInfo($browser).FileVersion
    $targetVersion = [version]::new($Version.Major, $Version.Minor, $Version.Build, 0)
    if ($targetVersion -le $oldVersion) { throw 'The patch is not newer than this Luxi installation.' }
    $browserCanStart = $true
    Assert-LocalPath $work
    [void] [IO.Directory]::CreateDirectory($incoming)
    [void] [IO.Directory]::CreateDirectory($backup)

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [IO.File]::OpenRead([IO.Path]::GetFullPath($Bundle))
    try {
        $actual = Get-StreamSha256 $stream
        if ($actual -ne $Sha256) { throw 'The patch SHA-256 checksum did not match GitHub.' }
        $stream.Position = 0
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            if ($archive.Entries.Count -gt 4096) { throw 'Too many files in the Luxi patch.' }
            [long] $expanded = 0
            foreach ($entry in $archive.Entries) {
                $relative = $entry.FullName
                if ($relative -notmatch '^[a-zA-Z0-9_-][a-zA-Z0-9_. -]*(/[a-zA-Z0-9_-][a-zA-Z0-9_. -]*)*$' -or
                    $relative -match '[. ](/|$)' -or $relative -match '(^|/)(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])([./]|$)' -or
                    $relative -match '^unins[0-9]' -or !$paths.Add($relative)) {
                    throw 'The patch contains an invalid or duplicate file path.'
                }
                $expanded += $entry.Length
                if ($expanded -gt 600MB) { throw 'The Luxi patch exceeds the extraction limit.' }
                $file = Join-Path $incoming $relative
                Assert-LocalPath $file
                [void] [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file)
            }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }

    foreach ($required in 'LuxiBrowser.exe', 'LuxiBrowser.dll', 'LuxiBrowser.deps.json', 'LuxiBrowser.runtimeconfig.json') {
        if (!$paths.Contains($required)) { throw "The patch does not contain $required." }
    }
    $patchedVersion = [version] [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $incoming 'LuxiBrowser.exe')).FileVersion
    if ($patchedVersion -ne $targetVersion) { throw 'The version inside the patch differs from the GitHub release.' }
    $runtimeFile = 'LuxiBrowser.runtimeconfig.json'
    if (!$paths.Contains('coreclr.dll') -and
        (Get-LuxiFileSha256 (Join-Path $incoming $runtimeFile)) -ne
        (Get-LuxiFileSha256 (Join-Path $root $runtimeFile))) {
        throw 'The installed .NET runtime differs from the patch. A runtime-inclusive Luxi patch is required.'
    }

    foreach ($relative in ($paths | Sort-Object { $_ -eq 'LuxiBrowser.exe' }, { $_ })) {
        $source = Join-Path $incoming $relative
        $target = Join-Path $root $relative
        Assert-LocalPath $target
        [void] [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        if ([IO.File]::Exists($target)) {
            if ((Get-LuxiFileSha256 $source) -eq (Get-LuxiFileSha256 $target)) { continue }
            $saved = Join-Path $backup ($changes.Count.ToString() + '.bak')
            [IO.File]::Replace($source, $target, $saved)
        }
        else {
            $saved = $null
            [IO.File]::Move($source, $target)
        }
        $changes.Add([pscustomobject] @{ Target = $target; Backup = $saved })
    }

    $registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{E076C3AC-93E2-4DE7-8DA3-8FE16E9009FA}_is1'
    $registered = Get-ItemProperty -LiteralPath $registration -ErrorAction SilentlyContinue
    if ($registered -and [string]::Equals(([string] $registered.InstallLocation).TrimEnd('\'), $root, [StringComparison]::OrdinalIgnoreCase)) {
        $display = [Diagnostics.FileVersionInfo]::GetVersionInfo($browser).ProductVersion.Split('+')[0]
        Set-ItemProperty -LiteralPath $registration -Name DisplayVersion -Value $display -ErrorAction SilentlyContinue
    }
    Write-Output "Updated Luxi in place to $($Version.ToString(3))."
}
catch {
    $failure = $_.Exception.Message
    for ($i = $changes.Count - 1; $i -ge 0; $i--) {
        $change = $changes[$i]
        try {
            if ($change.Backup) { [IO.File]::Replace($change.Backup, $change.Target, [NullString]::Value) }
            else { [IO.File]::Delete($change.Target) }
        }
        catch {
            $keepBackup = $true
            $browserCanStart = $false
            $failure += " Rollback could not restore $($change.Target). Backups: $backup."
        }
    }
}
finally {
    if (!$keepBackup -and (Test-Path -LiteralPath $work)) {
        Assert-LocalPath $work
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($null -ne $lock) { $lock.Dispose() }
}

if ($failure) {
    if (!$NoRestart) {
        Add-Type -AssemblyName System.Windows.Forms
        [void] [Windows.Forms.MessageBox]::Show($failure, 'Luxi could not apply the update')
    }
    if (!$NoRestart -and $browserCanStart) { Start-Process -FilePath $browser -WorkingDirectory $root }
    throw $failure
}
if (!$NoRestart) { Start-Process -FilePath $browser -WorkingDirectory $root }
