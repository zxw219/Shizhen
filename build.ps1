[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Benchmark,
    [switch]$Response,
    [switch]$Video,
    [switch]$AudioConfig,
    [switch]$WindowsTest
)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
    if (-not (Test-Path -LiteralPath $msbuild)) { throw 'Use 64-bit Windows 10 or 11 with .NET Framework 4.8.' }
    $checks = $Test -or $Benchmark -or $Response -or $Video -or $AudioConfig -or $WindowsTest
    $target = if ($checks) { 'BuildTests' } else { 'Build' }
    & $msbuild .\Shizhen.proj /nologo /verbosity:minimal "/t:$target"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($checks) {
        if ($Response) {
            & .\build\Smoke.exe --response
            if ($LASTEXITCODE -ne 0) { throw 'Response benchmark failed.' }
            if (-not ($Test -or $Benchmark -or $Video -or $AudioConfig -or $WindowsTest)) { return }
        }
        $flags = @()
        if ($Benchmark) { $flags += '--benchmark' }
        if ($Video) { $flags += '--video' }
        if ($AudioConfig) { $flags += '--audio-config' }
        if ($WindowsTest) { $flags += '--windows-test' }
        & .\build\Smoke.exe @flags
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
}
finally { Pop-Location }
