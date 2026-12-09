#Requires -Version 5.1
param(
    [string]$Version = '',
    [switch]$SkipTests,
    [switch]$ForceCsc
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$projDir  = Join-Path $repoRoot 'src\AsanPrinterManager'
$testDir  = Join-Path $repoRoot 'tests\AsanPrinterManager.Tests'
$distDir  = Join-Path $repoRoot 'dist'
$objDir   = Join-Path $repoRoot 'obj\csharp_build'

$releaseVersion = (Get-Content -LiteralPath (Join-Path $repoRoot 'VERSION') -Raw).Trim()
$projectPath = Join-Path $projDir 'AsanPrinterManager.csproj'
[xml]$project = Get-Content -LiteralPath $projectPath -Raw
if (-not $Version) {
    $Version = $releaseVersion
}
if ($Version -notmatch '^\d+\.\d+\.\d+$' -or $Version -ne $releaseVersion -or
    $Version -ne $project.Project.PropertyGroup.Version) {
    throw 'VERSION 및 C# 프로젝트 버전이 일치하는 정식 버전이어야 합니다.'
}

if (-not (Test-Path -LiteralPath $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}
if (-not (Test-Path -LiteralPath $objDir)) {
    New-Item -ItemType Directory -Path $objDir -Force | Out-Null
}

$outExeName = "AsanPrinterManager_v$Version.exe"
$outExePath = Join-Path $distDir $outExeName
$sumsPath = Join-Path $distDir 'SHA256SUMS.txt'
$appName = 'AsanPrinterManager.exe'
$appBuildDir = Join-Path $objDir 'release'
$builtApp = Join-Path $appBuildDir $appName
New-Item -ItemType Directory -Path $appBuildDir -Force | Out-Null

foreach ($path in @($outExePath, $sumsPath, $builtApp)) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Force
    }
}

$cscPath = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fwDir   = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
$hasDotnetSdk = $false
if ($dotnetCmd -and (-not $ForceCsc)) {
    $hasDotnetSdk = @(& $dotnetCmd.Source --list-sdks).Count -gt 0
}
$builtWith = ''
$compilerOptions = @('/nologo', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output', '/warn:4', '/warnaserror+')

if ($hasDotnetSdk) {
    Write-Output '[BUILD] .NET SDK · Release'
    & $dotnetCmd.Source build $projectPath -c Release -o $appBuildDir /nologo /warnaserror
    if ($LASTEXITCODE -ne 0) {
        throw "SDK 컴파일 실패 (ExitCode=$LASTEXITCODE)"
    }
    $builtWith = 'dotnet-sdk'
}

if ([string]::IsNullOrEmpty($builtWith)) {
    if (-not (Test-Path -LiteralPath $cscPath)) {
        throw "Windows 내장 C# 컴파일러를 찾을 수 없습니다: $cscPath"
    }

    Write-Output '[BUILD] Framework64 csc.exe · Release'
    $manifestPath = Join-Path $projDir 'app.manifest'
    $srcFiles = @(Get-ChildItem -LiteralPath $projDir -Filter '*.cs' -File -Recurse |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Sort-Object FullName |
        ForEach-Object { $_.FullName })

    if ($srcFiles.Count -eq 0) {
        throw "컴파일할 C# 소스 파일이 없습니다: $projDir"
    }

    $cscArgs = $compilerOptions + @(
        '/target:winexe',
        '/define:FRAMEWORK_CSC',
        "/win32manifest:$manifestPath",
        "/out:$builtApp",
        "/r:$(Join-Path $fwDir 'System.dll')",
        "/r:$(Join-Path $fwDir 'System.Core.dll')",
        "/r:$(Join-Path $fwDir 'System.Drawing.dll')",
        "/r:$(Join-Path $fwDir 'System.IO.Compression.dll')",
        "/r:$(Join-Path $fwDir 'System.IO.Compression.FileSystem.dll')",
        "/r:$(Join-Path $fwDir 'System.Runtime.Serialization.dll')",
        "/r:$(Join-Path $fwDir 'System.ServiceProcess.dll')",
        "/r:$(Join-Path $fwDir 'System.Web.Extensions.dll')",
        "/r:$(Join-Path $fwDir 'System.Windows.Forms.dll')",
        "/r:$(Join-Path $fwDir 'System.Xml.dll')"
    ) + $srcFiles

    & $cscPath @cscArgs
    if ($LASTEXITCODE -ne 0) {
        throw "csc.exe WinExe 컴파일 실패 (ExitCode=$LASTEXITCODE)"
    }
    $builtWith = 'Framework64-csc.exe'
}

if (-not (Test-Path -LiteralPath $builtApp)) {
    throw "출력 실행 파일이 생성되지 않았습니다 ($builtApp)."
}

$dllCount = @(Get-ChildItem -LiteralPath $distDir -Filter '*.dll' -File -ErrorAction SilentlyContinue).Count
if ($dllCount -ne 0) {
    throw "단일 실행 파일 위반: dist 폴더에 외부 DLL $dllCount 개가 감지되었습니다."
}

# Verify PE Header Subsystem == 2 (IMAGE_SUBSYSTEM_WINDOWS_GUI = WinExe, no console window) & Manifest presence
$peBytes = [IO.File]::ReadAllBytes($builtApp)
$peOffset = [BitConverter]::ToInt32($peBytes, 0x3C)
$optionalHeader = $peOffset + 24
if ([BitConverter]::ToUInt16($peBytes, 0) -ne 0x5A4D -or
    [BitConverter]::ToUInt32($peBytes, $peOffset) -ne 0x4550 -or
    [BitConverter]::ToUInt16($peBytes, $optionalHeader) -notin @(0x10B, 0x20B) -or
    [BitConverter]::ToUInt16($peBytes, $optionalHeader + 68) -ne 2) {
    throw 'PE 서브시스템 검증 실패 (Windows GUI = 2).'
}
$asciiText = [Text.Encoding]::UTF8.GetString($peBytes)
if ($asciiText -notmatch 'requireAdministrator' -or $asciiText -notmatch 'PerMonitorV2') {
    throw "내장 Win32 매니페스트 검증 실패: requireAdministrator 또는 PerMonitorV2 선언이 누락되었습니다."
}

$assembly = [Reflection.Assembly]::ReflectionOnlyLoadFrom($builtApp)
$fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($builtApp)
if ($assembly.GetName().Version.ToString() -ne "$Version.0" -or
    $fileVersion.FileVersion -ne "$Version.0" -or $fileVersion.ProductVersion -ne $Version) {
    throw '실행 파일 버전과 VERSION이 일치하지 않습니다.'
}
$frameworkAssemblies = @(
    'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.IO.Compression',
    'System.IO.Compression.FileSystem', 'System.Runtime.Serialization',
    'System.ServiceProcess', 'System.Web.Extensions', 'System.Windows.Forms', 'System.Xml'
)
foreach ($reference in $assembly.GetReferencedAssemblies()) {
    if ($reference.Name -notin $frameworkAssemblies -or
        -not (Test-Path -LiteralPath (Join-Path $fwDir "$($reference.Name).dll"))) {
        throw "외부 어셈블리 의존성 감지 ($($reference.Name))."
    }
}
Copy-Item -LiteralPath $builtApp -Destination $outExePath
Write-Output ("[BUILD PASS] {0} ({1} bytes, Toolchain={2}, ExternalDLLs=0, PE Subsystem=2)" -f
    $outExeName, $peBytes.Length, $builtWith)

if (-not $SkipTests) {
    Write-Output '[TEST] C# 단위 테스트 및 비파괴 WinForms 테스트'
    $testBuildDir = Join-Path $objDir 'test_runner'
    if (-not (Test-Path -LiteralPath $testBuildDir)) {
        New-Item -ItemType Directory -Path $testBuildDir -Force | Out-Null
    }
    $refAppPath = Join-Path $testBuildDir $appName
    $testExePath = Join-Path $testBuildDir 'AsanPrinterManager.Tests.exe'
    Copy-Item -LiteralPath $outExePath -Destination $refAppPath -Force

    $testFiles = @(Get-ChildItem -LiteralPath $testDir -Filter '*.cs' -File -Recurse |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Sort-Object FullName |
        ForEach-Object { $_.FullName })

    $testCscArgs = $compilerOptions + @(
        '/target:exe',
        "/out:$testExePath",
        "/r:$refAppPath",
        "/r:$(Join-Path $fwDir 'System.dll')",
        "/r:$(Join-Path $fwDir 'System.Core.dll')",
        "/r:$(Join-Path $fwDir 'System.Drawing.dll')",
        "/r:$(Join-Path $fwDir 'System.IO.Compression.dll')",
        "/r:$(Join-Path $fwDir 'System.IO.Compression.FileSystem.dll')",
        "/r:$(Join-Path $fwDir 'System.Web.Extensions.dll')",
        "/r:$(Join-Path $fwDir 'System.Windows.Forms.dll')"
    ) + $testFiles

    & $cscPath @testCscArgs
    if ($LASTEXITCODE -ne 0) {
        throw "단위 테스트 컴파일 실패 (ExitCode=$LASTEXITCODE)"
    }

    $scratchDir = Join-Path $objDir 'test_scratch'
    & $testExePath '--scratch-dir' $scratchDir
    if ($LASTEXITCODE -ne 0) {
        throw "단위 테스트 실패 (ExitCode=$LASTEXITCODE)"
    }
    & (Join-Path $PSScriptRoot 'smoke_startup.ps1') -Executable $outExePath
}

$hash = (Get-FileHash -LiteralPath $outExePath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath $sumsPath -Value "$hash  $outExeName" -Encoding Ascii
Write-Output "[SHA256] $hash"
