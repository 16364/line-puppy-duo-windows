# Stops the app so the build can replace its DLLs, then builds.
# The overlay runs on its own threads, so a leftover process keeps the
# output files locked and the build fails with MSB3027.
param(
    [string[]]$Projects = @('LinePuppyDuo.sln'),
    [switch]$RunTests
)

$ErrorActionPreference = 'Stop'
$dotnet = "$env:USERPROFILE\.dotnet\dotnet.exe"

Get-Process LinePuppyDuo, OverlaySmoke -ErrorAction SilentlyContinue |
    ForEach-Object {
        try { $_.Kill(); $_.WaitForExit(3000) } catch { }
    }

Start-Sleep -Milliseconds 500

Set-Location $PSScriptRoot\..
& $dotnet build @Projects -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($RunTests) {
    # The dotnet test output is localized, and this script file is UTF-8
    # without a BOM - which Windows PowerShell reads as ANSI, so a literal
    # Chinese pattern would be mangled. Unicode escapes sidestep that.
    $passedPattern = '[\u901A\u8FC7]:\s*(\d+)'
    $failedPattern = '[\u5931\u8D25]:\s*(\d+)'

    $total = 0
    foreach ($name in @('Interaction', 'Animation', 'Net', 'Settings', 'Chat')) {
        $output = & $dotnet test "tests\LinePuppyDuo.Tests.$name" -v q --nologo 2>&1 | Out-String
        $pass = [regex]::Match($output, $passedPattern)
        $fail = [regex]::Match($output, $failedPattern)
        if ($pass.Success) {
            $total += [int]$pass.Groups[1].Value
            '{0,-12} pass={1,4} fail={2}' -f $name, $pass.Groups[1].Value, $fail.Groups[1].Value
        }
        else {
            '{0,-12} ERROR' -f $name
            $total = -1
        }
    }

    if ($total -lt 0) { exit 1 }
    "TOTAL PASSED: $total"
}
