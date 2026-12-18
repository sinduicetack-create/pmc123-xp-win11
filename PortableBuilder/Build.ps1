param(
    [string]$Output = (Join-Path $PSScriptRoot '..\PMC123-PortableBuilder-Beta.exe'),
    [string]$Zig = 'zig',
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
$Output = [IO.Path]::GetFullPath($Output)
$work = Join-Path ([IO.Path]::GetTempPath()) ('pmc123-builder-compile-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$metadata = Join-Path $env:windir 'System32\WinMetadata'
$window = Join-Path $PSScriptRoot 'Experimental\PM3LargeWindow'
try {
    $resources = @()
    foreach ($name in 'files.tsv','guide.txt','DDrawCompat.ini') {
        $resources += '/resource:' + (Join-Path $PSScriptRoot $name) + ',' + $name
    }
    for ($generation = 1; $generation -le 3; $generation++) {
        $file = "Start-PM$generation.exe"
        $compiled = Join-Path $work $file
        $platform = if ($generation -eq 2) { '/platform:x86' } else { '/platform:anycpu' }
        $source = Join-Path $PSScriptRoot ('Launchers\PmcPm' + $generation + 'Launcher.cs')
        & $csc /nologo /target:winexe /optimize+ /reference:System.Windows.Forms.dll $platform "/out:$compiled" $source
        if ($LASTEXITCODE -ne 0) { throw "Launcher $generation compilation failed." }
        $resources += "/resource:$compiled,$file"

        $proxy = Join-Path $work "PM${generation}Map.dll"
        & $Python (Join-Path $window 'BuildReleaseProxy.py') $Zig $generation $proxy
        if ($LASTEXITCODE -ne 0) { throw "Proxy $generation compilation failed." }
        $resources += "/resource:$proxy,PM${generation}Map.dll"
    }
    $session = Join-Path $work 'Start-PM2-LargeSession.exe'
    & $csc /nologo /target:winexe /platform:x86 /optimize+ /define:PM2_LARGE_WINDOW /r:System.Windows.Forms.dll "/out:$session" (Join-Path $PSScriptRoot 'Launchers\PmcPm2Launcher.cs')
    if ($LASTEXITCODE -ne 0) { throw 'WineVDM session launcher compilation failed.' }
    $resources += "/resource:$session,Start-PM2-LargeSession.exe"

    $windowed = Join-Path $work 'Windowed.exe'
    $windowSources = @('LargeWindow.cs','Pm2CaptureRecovery.cs','WindowCapture.cs','FrameFilters.cs','GameplayExperiment.cs',
        'Pm3HomeCheckpoint.cs','Pm2Gameplay.cs','Pm1HomeCheckpoint.cs') | ForEach-Object { Join-Path $window $_ }
    & $csc /nologo /target:winexe /main:LargeWindow /platform:x64 /unsafe /optimize+ /define:GAMEPLAY_EXPERIMENT /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        "/r:$framework\System.Runtime.dll" "/r:$framework\System.Runtime.WindowsRuntime.dll" `
        "/r:$metadata\Windows.Graphics.winmd" "/r:$metadata\Windows.Foundation.winmd" "/out:$windowed" `
        (Join-Path $PSScriptRoot 'Launchers\PmcPm3Launcher.cs') @windowSources
    if ($LASTEXITCODE -ne 0) { throw 'Large-window launcher compilation failed.' }
    for ($generation = 1; $generation -le 3; $generation++) {
        $resources += "/resource:$windowed,Start-PM$generation-LargeWindow.exe"
    }

    $audio = Join-Path $PSScriptRoot 'Audio'
    foreach ($item in 'packages.tsv','render.py') {
        $resources += '/resource:' + (Join-Path $audio $item) + ',' + $item
    }
    foreach ($item in 'PMCAU','PMCGF') {
        $dll = Join-Path $work "$item.dll"
        & $Python (Join-Path $audio 'BuildAudio.py') $Zig $item $dll
        if ($LASTEXITCODE -ne 0) { throw "Failed to build $item" }
        $resources += "/resource:$dll,$item.dll"
    }
    $menu = Join-Path $work 'Start-PM2-Audio.exe'
    & $csc /nologo /target:winexe /optimize+ /r:System.Drawing.dll /r:System.Windows.Forms.dll "/out:$menu" (Join-Path $audio 'Menu.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Audio menu compilation failed.' }
    $resources += "/resource:$menu,Start-PM2-Audio.exe"

    $files = @('Audio\AudioBuild.cs','Program.cs', 'PortableBuild.cs', 'PortableWindowBuild.cs', 'JolietImage.cs', 'DiscSource.cs',
        'Launchers\PmcPm1Launcher.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc /nologo /target:winexe /main:Program /optimize+ /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
        /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll "/out:$Output" @resources @files
    if ($LASTEXITCODE -ne 0) { throw 'Builder compilation failed.' }
    Get-Item -LiteralPath $Output
}
finally {
    foreach ($name in 'Start-PM1.exe','Start-PM2.exe','Start-PM3.exe','Start-PM2-LargeSession.exe',
        'Start-PM2-Audio.exe','PMCAU.dll','PMCGF.dll','PMCAU.lib','PMCGF.lib','Windowed.exe','PM1Map.dll','PM2Map.dll','PM3Map.dll','PM1Map.lib','PM2Map.lib','PM3Map.lib') {
        [IO.File]::Delete((Join-Path $work $name))
    }
    if (@(Get-ChildItem -LiteralPath $work -Force).Count -eq 0) { [IO.Directory]::Delete($work) }
}
