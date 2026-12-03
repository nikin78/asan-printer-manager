#Requires -Version 5.1
[Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidOverwritingBuiltInCmdlets', '', Scope = 'Function', Target = '*', Justification = 'Test-local mocks prevent the production policy from changing the host.')]
param(
    [string]$BatFile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\Asan_Printer_Manager.bat')
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# 배포 페이로드에서 대상 함수만 로드합니다. 진입점과 OS 변경 명령은 실행하지 않습니다.
$batch = [IO.File]::ReadAllText($BatFile, [Text.Encoding]::UTF8)
$marker = [regex]::Match($batch, '(?m)^##__POWERSHELL_PAYLOAD__\r?$')
if (-not $marker.Success) { throw '배포 파일에서 페이로드를 찾을 수 없습니다.' }
$tokens = $null
$parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseInput($batch.Substring($marker.Index + $marker.Length), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw '배포 페이로드에 구문 오류가 있습니다.' }
$names = @('ConvertTo-UnsignedDword', 'ConvertTo-RegistryDword', 'Disable-PrinterBidiAttribute', 'Start-SpoolerSafe', 'Invoke-AsanStandardPolicyAtomic')
$functions = $ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -in $names
}, $true)
if ($functions.Count -ne $names.Count) { throw '테스트 대상 함수가 누락되었습니다.' }

$mockModule = New-Module -ArgumentList (($functions.Extent.Text) -join "`r`n") -ScriptBlock {
    param($functionCode)
    . ([scriptblock]::Create($functionCode))

    function Reset-PolicyMock {
        $script:mock = @{
            Status = 'Running'
            Stops = 0
            Starts = 0
            Waits = 0
            StopMode = 'Success'
            StartFails = $false
            FailScan = $false
            Writes = [Collections.Generic.List[object]]::new()
            Imports = [Collections.Generic.List[string]]::new()
        }
    }

    function Get-Service {
        [CmdletBinding()]
        param([string]$Name)
        if ($Name -ne 'Spooler') { throw "Unexpected service: $Name" }
        $svc = [pscustomobject]@{ Status = $script:mock.Status; StartType = 'Automatic' }
        $svc | Add-Member -MemberType ScriptMethod -Name WaitForStatus -Value {
            param($status, $timeout)
            if ($status -ne 'Stopped' -or $timeout.TotalSeconds -le 0) { throw 'Unexpected service wait' }
            $script:mock.Waits++
            $script:mock.Status = 'Stopped'
        }
        return $svc
    }

    function Stop-SpoolerSafe {
        $script:mock.Stops++
        switch ($script:mock.StopMode) {
            'Timeout' { $script:mock.Status = 'StopPending'; return $false }
            'Throw' { $script:mock.Status = 'Stopped'; throw 'mock stop failed' }
            default { $script:mock.Status = 'Stopped'; return $true }
        }
    }

    function Start-Service {
        [CmdletBinding()]
        param([string]$Name)
        if ($Name -ne 'Spooler' -or $script:mock.Status -ne 'Stopped') { throw 'Unexpected service start' }
        $script:mock.Starts++
        if (-not $script:mock.StartFails) { $script:mock.Status = 'Running' }
    }

    function Set-Service {
        [CmdletBinding()]
        param([string]$Name, [string]$StartupType)
        if ($Name -ne 'Spooler' -or $StartupType -ne 'Automatic') { throw 'Unexpected startup configuration' }
    }

    function Start-Sleep {
        param([int]$Milliseconds)
        if ($Milliseconds -le 0) { throw 'Unexpected sleep' }
    }

    function Get-Date {
        # Start-SpoolerSafe의 대기 루프를 실제 시간 지연 없이 종료합니다.
        $script:mock.Clock = 1 + $script:mock.Clock
        return [datetime]::MinValue.AddSeconds(20 * $script:mock.Clock)
    }

    function Get-LocalPrintersSafe { }

    function Test-Path {
        [CmdletBinding()]
        param([string]$LiteralPath)
        return ($LiteralPath.EndsWith('\Ports') -or $LiteralPath.EndsWith('\Printers'))
    }

    function Get-ChildItem {
        [CmdletBinding()]
        param([string]$LiteralPath)
        if ($LiteralPath.EndsWith('\Ports')) { $keys = @('Faulty port', 'Working port') }
        elseif ($LiteralPath.EndsWith('\Printers')) {
            if ($script:mock.FailScan) { throw 'mock printer scan failed' }
            $keys = @('Kyocera fixture', 'ID card fixture', 'ZD410 fixture', 'Working queue')
        } else { throw 'Unexpected registry path' }
        foreach ($key in $keys) { [pscustomobject]@{ PSChildName = $key; PSPath = $key } }
    }

    function Get-ItemProperty {
        [CmdletBinding()]
        param([string]$LiteralPath)
        if ($LiteralPath -eq 'ID card fixture') { throw 'mock registry read denied' }
        $port = 'TestPort'
        if ($LiteralPath -eq 'ZD410 fixture') { $port = 'USB001' }
        return [pscustomobject]@{ Attributes = [int32]0x80000800; 'Printer Driver' = $LiteralPath; Port = $port }
    }

    function Get-SpecialPrinterProfile {
        param([string]$PrinterName, [string]$DriverName, [string]$PortName)
        return [pscustomobject]@{ IsSpecial = ($PrinterName -eq 'ZD410 fixture' -and $DriverName -eq $PrinterName -and $PortName -eq 'USB001') }
    }

    function Set-ItemProperty {
        [CmdletBinding()]
        param([string]$LiteralPath, [string]$Name, [object]$Value, [string]$Type)
        if ($LiteralPath.EndsWith('\Spooler')) { return }
        if ($script:mock.Status -ne 'Stopped' -or $Type -ne 'DWord') { throw 'Unsafe registry write' }
        if ($LiteralPath -in @('Faulty port', 'Kyocera fixture')) { throw 'mock registry write denied' }
        $script:mock.Writes.Add([pscustomobject]@{ Target = $LiteralPath; Property = $Name; Value = $Value })
    }

    function Import-RewrittenPrinterRegFile {
        param($PrinterName, $OriginalPrinterName, $RegFullPath)
        if ($script:mock.Status -ne 'Stopped' -or -not $OriginalPrinterName -or -not $RegFullPath) { throw 'Unsafe registry import' }
        $script:mock.Imports.Add($PrinterName)
        if ($PrinterName -eq 'Faulty import') { throw 'mock import failed' }
        return $true
    }

    function Write-ProgressSafe {
        param($Percent, $Message)
        if ($Percent -lt 0 -or -not $Message) { throw 'Invalid progress' }
    }

    function Assert-PolicyResult {
        param([string]$Case, [bool]$Pass)
        if (-not $Pass) { throw "FAIL $Case" }
        $script:passed++
        Write-Output "PASS $Case"
    }

    function Get-PolicyError {
        try { Invoke-AsanStandardPolicyAtomic | Out-Null } catch { return $_.Exception.Message }
    }

    function Invoke-PolicyMockTest {
        $script:passed = 0
        $actual = Disable-PrinterBidiAttribute -Attributes ([uint32]0x840)
        Assert-PolicyResult 'UInt32 0x840 -> 0x40' ($actual -is [uint32] -and $actual -eq 0x40)
        $actual = Disable-PrinterBidiAttribute -Attributes ([int32]0x840)
        Assert-PolicyResult 'Int32 0x840 -> 0x40' ($actual -is [uint32] -and $actual -eq 0x40)
        $actual = Disable-PrinterBidiAttribute -Attributes ([int32]0x80000800)
        $signed = ConvertTo-RegistryDword -Value $actual
        Assert-PolicyResult 'Sign bit survives masking and REG_DWORD conversion' (
            $actual -is [uint32] -and $actual -eq 0x80000000L -and $signed -is [int32] -and $signed -eq [int32]::MinValue)
        $allBits = Disable-PrinterBidiAttribute -Attributes ([uint32]::MaxValue)
        Assert-PolicyResult 'All bits and zero convert in both directions' (
            $allBits -eq 0xFFFFF7FFL -and (ConvertTo-RegistryDword -Value $allBits) -eq -2049 -and
            (ConvertTo-UnsignedDword -Value -1) -eq [uint32]::MaxValue -and (Disable-PrinterBidiAttribute -Attributes 0) -eq 0)

        Reset-PolicyMock
        $result = Invoke-AsanStandardPolicyAtomic -PendingRegImports @(
            @{ PrinterName = 'Faulty import'; OriginalPrinterName = 'A'; RegFullPath = 'a.reg' }
            @{ PrinterName = 'Working import'; OriginalPrinterName = 'B'; RegFullPath = 'b.reg' }
        )
        $failures = @($result.SettingFailures | ForEach-Object { "$($_.Target)|$($_.Property)|$($_.Message)" })
        $queueWrite = $script:mock.Writes | Where-Object Target -eq 'Working queue'
        Assert-PolicyResult 'Individual failures are reported and subsequent writes and imports continue' (
            $failures.Count -eq 4 -and $failures -contains 'Faulty port|SNMP Enabled|mock registry write denied' -and
            $failures -contains 'Kyocera fixture|Attributes|mock registry write denied' -and
            $failures -contains 'ID card fixture|Attributes|mock registry read denied' -and
            $failures -contains 'Faulty import|.reg|mock import failed' -and
            ($result.FailedRegImports -join ',') -eq 'Faulty import' -and
            ($script:mock.Imports -join ',') -eq 'Faulty import,Working import' -and
            $script:mock.Writes.Count -eq 2 -and $queueWrite.Value -is [int32] -and $queueWrite.Value -eq [int32]::MinValue)
        Assert-PolicyResult 'Successful stop restores a previously running service' ($script:mock.Starts -eq 1 -and $script:mock.Status -eq 'Running')

        Reset-PolicyMock
        $script:mock.FailScan = $true
        $errorText = Get-PolicyError
        Assert-PolicyResult 'Uncaught application error reaches finally and preserves the original error' (
            $errorText -eq 'mock printer scan failed' -and $script:mock.Starts -eq 1 -and $script:mock.Status -eq 'Running')

        Reset-PolicyMock
        $script:mock.StopMode = 'Throw'
        $errorText = Get-PolicyError
        Assert-PolicyResult 'An exception after the stop request still restores Spooler' (
            $errorText -eq 'mock stop failed' -and $script:mock.Starts -eq 1 -and $script:mock.Writes.Count -eq 0)

        Reset-PolicyMock
        $script:mock.StopMode = 'Timeout'
        $errorText = Get-PolicyError
        Assert-PolicyResult 'Stop timeout blocks all registry writes and recovers a late stop' (
            $errorText -like '*중지를 확인하지 못해*' -and $script:mock.Stops -eq 2 -and $script:mock.Waits -eq 1 -and
            $script:mock.Starts -eq 1 -and $script:mock.Status -eq 'Running' -and $script:mock.Writes.Count -eq 0)

        Reset-PolicyMock
        $script:mock.Status = 'Stopped'
        Invoke-AsanStandardPolicyAtomic | Out-Null
        Assert-PolicyResult 'An initially stopped service stays stopped' (
            $script:mock.Starts -eq 0 -and $script:mock.Status -eq 'Stopped' -and $script:mock.Writes.Count -eq 2)

        Reset-PolicyMock
        $script:mock.StartFails = $true
        $script:mock.FailScan = $true
        $errorText = Get-PolicyError
        Assert-PolicyResult 'Unsuccessful restart is reported with the original error' (
            $script:mock.Starts -eq 2 -and $errorText -like '*실행 상태를 복구하지 못했습니다*' -and $errorText -like '*mock printer scan failed*')

        Write-Output "MOCK POLICY $script:passed/$script:passed PASS"
    }

    Export-ModuleMember -Function Invoke-PolicyMockTest
}

& $mockModule { Invoke-PolicyMockTest }
