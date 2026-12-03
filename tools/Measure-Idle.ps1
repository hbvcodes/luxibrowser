param(
    [Parameter(Mandatory)] [string]$Luxi,
    [string]$Opera,
    [string]$Edge,
    [int]$Runs = 3
)

$ErrorActionPreference = 'Stop'
$root = Join-Path $env:TEMP ('LuxiBench-' + [guid]::NewGuid().ToString('N'))
$previousData = $env:LUXI_DATA_DIR
$pages = @('https://example.com/', 'https://example.org/', 'https://example.net/',
    'https://example.com/?tab=4', 'https://example.org/?tab=5', 'https://example.net/?tab=6')

function Read-Tree([int]$RootPid) {
    $snapshot = Get-CimInstance Win32_Process
    $ids = [Collections.Generic.HashSet[int]]::new()
    $queue = [Collections.Generic.Queue[int]]::new()
    $queue.Enqueue($RootPid)
    while ($queue.Count) {
        $parent = $queue.Dequeue()
        if (!$ids.Add($parent)) { continue }
        foreach ($child in $snapshot.Where({ $_.ParentProcessId -eq $parent })) {
            $queue.Enqueue([int]$child.ProcessId)
        }
    }
    $result = @{}
    foreach ($idInTree in $ids) {
        $process = Get-Process -Id $idInTree -ErrorAction SilentlyContinue
        if ($process) {
            $result[$idInTree] = @{ Cpu = $process.CPU; Bytes = $process.WorkingSet64 }
        }
    }
    return $result
}

function Median($Values) {
    $ordered = @($Values | Sort-Object)
    $mid = [int][Math]::Floor($ordered.Count / 2)
    if ($ordered.Count % 2) { return $ordered[$mid] }
    return ($ordered[$mid - 1] + $ordered[$mid]) / 2
}

New-Item -ItemType Directory $root | Out-Null
try {
    $browsers = [ordered]@{ Luxi = $Luxi; Opera = $Opera; Edge = $Edge }
    foreach ($name in $browsers.Keys) {
        if (!$browsers[$name]) { continue }
        foreach ($count in 1, 6) {
            $samples = foreach ($run in 1..$Runs) {
                $profile = Join-Path $root "$name-$count-$run"
                New-Item -ItemType Directory $profile | Out-Null
                $urls = $pages[0..($count - 1)]
                $launchArguments = @()
                if ($name -eq 'Luxi') {
                    $env:LUXI_DATA_DIR = $profile
                    @{
                        Workspace = 'Main'; Selected = 0; Workspaces = @('Main')
                        Tabs = @($urls | ForEach-Object { @{ Url = $_; Title = $_; Workspace = 'Main' } })
                    } | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $profile 'session.json')
                }
                else {
                    $launchArguments = @("--user-data-dir=`"$profile`"", '--no-first-run', '--no-default-browser-check') + $urls
                }
                $exe = (Resolve-Path -LiteralPath $browsers[$name]).Path
                $clock = [Diagnostics.Stopwatch]::StartNew()
                $browser = Start-Process -FilePath $exe -ArgumentList $launchArguments -WindowStyle Hidden -PassThru
                try {
                    do {
                        Start-Sleep -Milliseconds 100
                        $browser.Refresh()
                    } until ($browser.HasExited -or $browser.MainWindowHandle -ne 0 -or $clock.Elapsed.TotalSeconds -ge 15)
                    if ($browser.HasExited -or $browser.MainWindowHandle -eq 0) {
                        throw "$name did not expose a main window for its isolated benchmark run."
                    }
                    $startup = $clock.Elapsed.TotalMilliseconds
                    Start-Sleep -Seconds 6
                    if ($name -eq 'Luxi') {
                        $library = Get-Content (Join-Path $profile 'library.json') -Raw | ConvertFrom-Json
                        if ($library.History.Url -notcontains $urls[0]) { throw "Luxi did not successfully navigate to $($urls[0])." }
                    }
                    $start = Read-Tree $browser.Id
                    $at = $clock.Elapsed.TotalSeconds
                    Start-Sleep -Seconds 3
                    $end = Read-Tree $browser.Id
                    $elapsed = $clock.Elapsed.TotalSeconds - $at
                    $cpu = 0
                    $bytes = 0
                    foreach ($processId in $end.Keys) {
                        $bytes += $end[$processId].Bytes
                        if ($start.ContainsKey($processId)) {
                            $cpu += [Math]::Max(0, $end[$processId].Cpu - $start[$processId].Cpu)
                        }
                    }
                    [pscustomobject]@{
                        StartupMs = $startup
                        MiB = $bytes / 1MB
                        CpuPercent = 100 * $cpu / $elapsed / [Environment]::ProcessorCount
                    }
                }
                finally {
                    if (!$browser.HasExited) {
                        [void]$browser.CloseMainWindow()
                        if (!$browser.WaitForExit(4000)) {
                            $browser.Kill($true)
                            [void]$browser.WaitForExit(4000)
                        }
                    }
                }
            }
            [pscustomobject]@{
                Browser = $name
                TabRecords = $count
                Runs = $Runs
                WindowMs = [Math]::Round((Median $samples.StartupMs))
                WorkingSetMiB = [Math]::Round((Median $samples.MiB), 1)
                CpuPercent = [Math]::Round((Median $samples.CpuPercent), 3)
            }
        }
    }
}
finally {
    $env:LUXI_DATA_DIR = $previousData
    $resolvedRoot = [IO.Path]::GetFullPath($root)
    $tempPrefix = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\LuxiBench-'
    if ($resolvedRoot.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
