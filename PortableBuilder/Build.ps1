param([string]$Output = (Join-Path $PSScriptRoot '..\PMC123-PortableBuilder-Beta.exe'))
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ('pmc123-builder-compile-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$csc = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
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
    }
    $files = @('Program.cs', 'PortableBuild.cs', 'JolietImage.cs', 'DiscSource.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc /nologo /target:winexe /optimize+ /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll "/out:$Output" @resources @files
    if ($LASTEXITCODE -ne 0) { throw 'Builder compilation failed.' }
    Get-Item -LiteralPath $Output
}
finally {
    foreach ($name in 'Start-PM1.exe','Start-PM2.exe','Start-PM3.exe') {
        [IO.File]::Delete((Join-Path $work $name))
    }
    [IO.Directory]::Delete($work)
}
