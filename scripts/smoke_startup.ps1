#Requires -Version 5.1
param(
    [Parameter(Mandatory)]
    [string]$Executable
)

$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path -LiteralPath $Executable).ProviderPath

function Invoke-StartupSmoke {
    param([string]$Path)

    $eventName = 'AsanStartup-' + [guid]::NewGuid().ToString('N')
    $ready = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::ManualReset, $eventName)
    $process = $null
    $compatibilityLayer = $env:__COMPAT_LAYER
    try {
        # Use the current token for smoke. Normal use still requests elevation via the release manifest.
        $env:__COMPAT_LAYER = 'RunAsInvoker'
        $start = [Diagnostics.ProcessStartInfo]::new($Path, "--smoke-exit $eventName")
        $start.WorkingDirectory = [IO.Path]::GetDirectoryName($Path)
        $start.UseShellExecute = $false
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $process = [Diagnostics.Process]::Start($start)
        if (-not $ready.WaitOne(10000)) {
            throw '첫 화면 표시 신호를 받지 못했습니다.'
        }
        $elapsedMilliseconds = $timer.Elapsed.TotalMilliseconds
        if (-not $process.WaitForExit(5000) -or $process.ExitCode -ne 0) {
            throw 'GUI 스모크 실행 파일이 정상 종료되지 않았습니다.'
        }
        return $elapsedMilliseconds
    } finally {
        $env:__COMPAT_LAYER = $compatibilityLayer
        if ($null -ne $process) {
            if (-not $process.HasExited) {
                $process.Kill()
                $process.WaitForExit()
            }
            $process.Dispose()
        }
        $ready.Dispose()
    }
}

$elapsed = Invoke-StartupSmoke -Path $exePath
Write-Output ('[SMOKE PASS] Release GUI Shown {0:F1} ms' -f $elapsed)

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('Asan Startup (' + [guid]::NewGuid().ToString('N') + ')')
$tempExe = Join-Path $tempDir '아산 프린터 매니저 (테스트).exe'
New-Item -ItemType Directory -Path $tempDir | Out-Null
$watcher = [IO.FileSystemWatcher]::new($tempDir)
$subscriptions = @()
try {
    Copy-Item -LiteralPath $exePath -Destination $tempExe
    $file = Get-Item -LiteralPath $tempExe
    $file.IsReadOnly = $true
    $hash = (Get-FileHash -LiteralPath $tempExe).Hash
    $lastWrite = $file.LastWriteTimeUtc
    $directoryLastWrite = (Get-Item -LiteralPath $tempDir).LastWriteTimeUtc

    $watcher.IncludeSubdirectories = $true
    $watcher.NotifyFilter = [IO.NotifyFilters]'FileName,DirectoryName,Attributes,Size,LastWrite'
    foreach ($eventName in @('Created', 'Changed', 'Deleted', 'Renamed', 'Error')) {
        $id = "AsanStartup-$eventName-" + [guid]::NewGuid().ToString('N')
        Register-ObjectEvent -InputObject $watcher -EventName $eventName -SourceIdentifier $id | Out-Null
        $subscriptions += $id
    }
    $watcher.EnableRaisingEvents = $true
    $elapsed = Invoke-StartupSmoke -Path $tempExe
    Start-Sleep -Milliseconds 200
    $writes = @($subscriptions | ForEach-Object { Get-Event -SourceIdentifier $_ -ErrorAction SilentlyContinue })
    $after = @(Get-ChildItem -LiteralPath $tempDir -Force)
    if ($writes.Count -ne 0 -or $after.Count -ne 1 -or -not $after[0].IsReadOnly -or
        $after[0].LastWriteTimeUtc -ne $lastWrite -or
        (Get-Item -LiteralPath $tempDir).LastWriteTimeUtc -ne $directoryLastWrite -or
        (Get-FileHash -LiteralPath $tempExe).Hash -ne $hash) {
        throw '읽기 전용 실행 폴더에서 쓰기 또는 파일 변경 감지.'
    }
    Write-Output ('[SMOKE PASS] Korean path / read-only GUI Shown {0:F1} ms · directory writes 0 bytes' -f $elapsed)
} finally {
    $watcher.Dispose()
    foreach ($id in $subscriptions) {
        Unregister-Event -SourceIdentifier $id -ErrorAction SilentlyContinue
        Remove-Event -SourceIdentifier $id -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $tempExe) {
        Remove-Item -LiteralPath $tempExe -Force
    }
    Remove-Item -LiteralPath $tempDir -Force
}
