[CmdletBinding()]
param([switch]$PrepareOnly, [string]$DDrawArchive, [switch]$Intro, [switch]$SkipIntro)

$ErrorActionPreference = 'Stop'
if ($Intro -and $SkipIntro) { throw '不能同時指定 -Intro 和 -SkipIntro。' }
$playIntro = !$SkipIntro
$game = Join-Path $PSScriptRoot 'PM3WIN.EXE'
$midi = Join-Path $PSScriptRoot 'PMMIDI.DLL'
$compat = Join-Path $PSScriptRoot '.pm3-compat'
$introGame = Join-Path $compat 'PM3WIN-4K.exe'
$compatibleGame = Join-Path $compat 'PM3WIN-Quick.exe'
$launchTarget = if ($playIntro) { $introGame } else { $compatibleGame }
$ddraw = Join-Path $compat 'ddraw.dll'
$dllHash = '94895CF6EDE8FD0F74EE1447FDC08B7044A9C65A1A25A49A4DF893A0370975A3'

function Assert-FileHash($Path, $Expected) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf) -or
        (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Expected) {
        throw "Unexpected file or version: $Path"
    }
}

function Set-Bytes([byte[]]$Buffer, [int]$Offset, [byte[]]$Value) {
    [Array]::Copy($Value, 0, $Buffer, $Offset, $Value.Length)
}

function Set-Label([byte[]]$Buffer, [int]$Offset, [string]$Label) {
    $end = $Offset
    while ($Buffer[$end] -ne 0 -or $Buffer[$end + 1] -ne 0) { $end += 2 }
    $length = ($end - $Offset) / 2
    if ($Label.Length -gt $length) { throw 'The replacement label is too long.' }
    Set-Bytes $Buffer $Offset ([Text.Encoding]::Unicode.GetBytes($Label.PadRight($length)))
}

if (Get-Process -Name 'Pm3win','Pm3win-4K','Pm3win-Quick' -ErrorAction SilentlyContinue | Where-Object { !$_.HasExited }) {
    throw 'Close the running PM3 window before using this launcher.'
}
Assert-FileHash $game '9CBFD241AA81CCBCF9501B1FAB47AA06326A02748279EE59B6FF0E4BB6BAFC1F'
Assert-FileHash $midi 'E54F1F0286EB27475A8716566E7C466D52E5EFB6E89F46A3E73AF898937A760E'

if (!$PrepareOnly) {
    $requiredFiles = @(
        'ID_PM3JP.DAT', 'PM3SYS0.FPA', 'PM3DAT1.FPA', 'PM3DAT2.FPA',
        'PM3TAK1.FPA', 'PM3TAK2.FPA'
    )
    if ($playIntro) { $requiredFiles += 'MOVIE\PM3OP.AVI' }
    $requiredFiles += 0..33 | ForEach-Object { 'MIDI\M{0:D3}.MID' -f $_ }
    foreach ($relativePath in $requiredFiles) {
        if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $relativePath) -PathType Leaf)) {
            throw "完整安裝缺少原版檔案：$relativePath"
        }
    }
}

New-Item -ItemType Directory -Path $compat -Force | Out-Null
if (!(Test-Path -LiteralPath $ddraw)) {
    $stage = Join-Path ([IO.Path]::GetTempPath()) ('pmc123-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        if (!$DDrawArchive) {
            $DDrawArchive = Join-Path $stage 'DDrawCompat-v0.7.2.zip'
            $uri = 'https://github.com/narzoul/DDrawCompat/releases/download/v0.7.2/DDrawCompat-v0.7.2.zip'
            Invoke-WebRequest -Uri $uri -OutFile $DDrawArchive -UseBasicParsing
        }
        Assert-FileHash $DDrawArchive 'A932A4DCB2100552B6918FD4A3CC7DE138BB97448BBCA2A7051954993A397B39'
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $DDrawArchive).Path)
        try {
            $entry = $archive.GetEntry('ddraw.dll')
            if (!$entry) { throw 'DDrawCompat archive is missing ddraw.dll.' }
            $output = Join-Path $stage 'ddraw.dll'
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $output)
            Assert-FileHash $output $dllHash
            [IO.File]::Copy($output, $ddraw)
        }
        finally { $archive.Dispose() }
    }
    finally {
        foreach ($name in 'ddraw.dll','DDrawCompat-v0.7.2.zip') {
            [IO.File]::Delete((Join-Path $stage $name))
        }
        [IO.Directory]::Delete($stage)
    }
}
Assert-FileHash $ddraw $dllHash

$bytes = [IO.File]::ReadAllBytes($game)
# Give the game's resource initializer the verified installation path
# for both base directories, replacing the optical-drive lookup.
Set-Bytes $bytes 0x23DD0 (0x8B,0x45,0xFC,0x89,0x45,0xF4,0xEB,0x58)

# Keep the desktop mode when the game calls ChangeDisplaySettingsA directly.
foreach ($offset in 0x7653,0x772D,0x782F,0x78F9,0x792C,0x79B6) {
    Set-Bytes $bytes $offset (0x83,0xC4,0x08,0x31,0xC0,0x90)
}
# Let Windows reclaim the process's MIDI resources at exit.
Set-Bytes $bytes 0x1B6BE (0x90,0x90,0x90,0x90,0x90,0x90)

# Hide the CDDA, DirectSound and software-mixing controls. Keep the dialog IDs.
foreach ($style in 0x4BCF8,0x4BDA8,0x4C018) {
    $value = [BitConverter]::ToUInt32($bytes, $style) -band 0xEFFEFFFFL
    Set-Bytes $bytes $style ([BitConverter]::GetBytes([uint32]$value))
}
Set-Label $bytes 0x4BCDE '背景音樂：開 (&M)'
Set-Label $bytes 0x4BD3E '關閉 (&B)'
Set-Label $bytes 0x4BD8E '音效：開 (&P)'
Set-Label $bytes 0x4BE06 '關閉 (&E)'
$bytes[0x4BD32] = 0x21
$bytes[0x4BDFA] = 0x63
[IO.File]::WriteAllBytes($introGame, $bytes)
# Jump to the game's own skip state for the timed publisher logos.
Set-Bytes $bytes 0x1C0B7 (0xEB,0x06)
# Take the built-in transition to the title without opening the AVI through MCI.
Set-Bytes $bytes 0x26704 (0x83,0xC4,0x08,0xEB,0x1C)
[IO.File]::WriteAllBytes($compatibleGame, $bytes)

$midiBytes = [IO.File]::ReadAllBytes($midi)
# Use the DLL's existing function callback so the main window need not pump MIDI messages.
$midiBytes[0x1BEC] = 0xEB
[IO.File]::WriteAllBytes((Join-Path $compat 'PMMIDI.DLL'), $midiBytes)

@"
DesktopColorDepth = 16
DisplayResolution = desktop
FullscreenMode = borderless
SupportedResolutions = 640x480, 3840x2160
SupportedRefreshRates = desktop
"@ | Set-Content -LiteralPath (Join-Path $compat 'DDrawCompat.ini') -Encoding ascii

if ($PrepareOnly) {
    Write-Output $launchTarget
    return
}

$key = 'HKCU:\Software\NINELIVES\Princess Maker3JP\1.0'
$audioDefaults = Join-Path $compat 'audio-defaults'
if (!(Test-Path -LiteralPath $key)) { New-Item -Path $key -Force | Out-Null }
foreach ($name in 'BGM','Sound') {
    $value = Get-ItemPropertyValue -LiteralPath $key -Name $name -ErrorAction SilentlyContinue
    if (!(Test-Path -LiteralPath $audioDefaults) -or $null -eq $value -or $value -notin 0,1) {
        New-ItemProperty -LiteralPath $key -Name $name -Value 1 -PropertyType DWord -Force | Out-Null
    }
}
if (!(Test-Path -LiteralPath $audioDefaults)) {
    New-Item -ItemType File -Path $audioDefaults | Out-Null
}

$previousLayer = [Environment]::GetEnvironmentVariable('__COMPAT_LAYER', 'Process')
try {
    [Environment]::SetEnvironmentVariable('__COMPAT_LAYER', '16BITCOLOR', 'Process')
    Start-Process -FilePath $launchTarget -WorkingDirectory $PSScriptRoot
}
finally {
    [Environment]::SetEnvironmentVariable('__COMPAT_LAYER', $previousLayer, 'Process')
}
