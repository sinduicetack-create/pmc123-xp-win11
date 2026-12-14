param(
    [Parameter(Mandatory = $true)]
    [string]$TestGameFolder,
    [Parameter(Mandatory = $true)]
    [string]$Zig,
    [ValidateSet(1, 2, 3)]
    [int]$Generation = 3,
    [switch]$GameplayExperiment
)

$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $TestGameFolder).Path
if (!(Test-Path -LiteralPath (Join-Path $target "Start-PM$Generation.exe"))) {
    throw 'Choose the game folder of a separate portable test copy.'
}
$prepareOptions = @()
if ($GameplayExperiment) { $prepareOptions = @('--gameplay-experiment') }
& python "$PSScriptRoot\PrepareInput.py" $target $Zig --generation $Generation @prepareOptions
if ($LASTEXITCODE -ne 0) { throw 'Failed to build input compatibility.' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
if ($Generation -eq 2) {
    $session = Join-Path $target 'Start-PM2-LargeSession.exe'
    & "$framework\csc.exe" /nologo /target:winexe /platform:x86 /optimize+ /define:PM2_LARGE_WINDOW /r:System.Windows.Forms.dll `
        "/out:$session" "$PSScriptRoot\..\..\Launchers\PmcPm2Launcher.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the WineVDM session launcher.' }
}
$suffix = if ($GameplayExperiment) { 'GameplayLab' } else { 'LargeWindow' }
$exe = Join-Path $target "Start-PM$Generation-$suffix.exe"
$extraSources = @()
if ($GameplayExperiment) {
    $extraSources = @('/define:GAMEPLAY_EXPERIMENT', "$PSScriptRoot\GameplayExperiment.cs",
        "$PSScriptRoot\Pm3HomeCheckpoint.cs", "$PSScriptRoot\Pm2Gameplay.cs", "$PSScriptRoot\Pm1HomeCheckpoint.cs")
}
& "$framework\csc.exe" /nologo /target:winexe /main:LargeWindow /platform:x64 /unsafe /optimize+ /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/r:$framework\System.Runtime.dll" "/r:$framework\System.Runtime.WindowsRuntime.dll" `
    "/r:$metadata\Windows.Graphics.winmd" "/r:$metadata\Windows.Foundation.winmd" `
    "/out:$exe" "$PSScriptRoot\LargeWindow.cs" "$PSScriptRoot\WindowCapture.cs" "$PSScriptRoot\FrameFilters.cs" "$PSScriptRoot\..\..\Launchers\PmcPm3Launcher.cs" @extraSources
if ($LASTEXITCODE -ne 0) { throw 'Failed to build the experimental launcher.' }
Write-Output $exe
