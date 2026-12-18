[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Game,
    [Parameter(Mandatory=$true)][string]$OpenMpt,
    [Parameter(Mandatory=$true)][string]$Output
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$gamePath=(Resolve-Path -LiteralPath $Game).Path
$mpt=(Resolve-Path -LiteralPath $OpenMpt).Path
if ([IO.Path]::GetFileName($mpt) -ine 'openmpt123.exe') { throw 'Select the official openmpt123.exe.' }
$dist=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $dist) { throw 'Choose a new output folder.' }
$template=Join-Path $PSScriptRoot 'PM2-Audio-Compare.html'
function Confirm-Header([string]$file,[string]$form) {
    $handle=[IO.File]::OpenRead($file)
    try {
        $bytes=New-Object byte[] 12
        if ($handle.Read($bytes,0,12) -ne 12) { throw "File is incomplete: $file" }
        if ($form -eq 'MP3') {
            if ([Text.Encoding]::ASCII.GetString($bytes,0,3) -ne 'ID3') { throw "Expected builder MP3: $file" }
        } elseif ([Text.Encoding]::ASCII.GetString($bytes,0,4) -ne 'RIFF' -or [Text.Encoding]::ASCII.GetString($bytes,8,4) -ne $form) {
            throw "Unexpected file type ($form): $file"
        }
    } finally { $handle.Dispose() }
}
$tracks=@(
    @{Key='opening'; Number='01'; Module='32'},
    @{Key='spring'; Number='04'; Module='35'}
)
foreach($track in $tracks) {
    $track.Pcm=Join-Path $gamePath ('Bgm\G'+$track.Number+'.wav')
    $track.Dsm=Join-Path $gamePath ('Bgm\G'+$track.Module+'.wav')
    $track.Mp3=Join-Path $gamePath ('BgmProfiles\A\G'+$track.Number+'.mp3')
    Confirm-Header $track.Pcm WAVE
    Confirm-Header $track.Dsm DSMF
    Confirm-Header $track.Mp3 MP3
}
$stage=$dist+'.partial-'+[guid]::NewGuid().ToString('N')
[void][IO.Directory]::CreateDirectory($stage)
foreach($track in $tracks) {
    $pcm=Join-Path $stage ($track.Key+'-pcm.wav')
    $a=Join-Path $stage ($track.Key+'-a.mp3')
    $dsm=Join-Path $stage ($track.Key+'-dsm.wav')
    Copy-Item -LiteralPath $track.Pcm -Destination $pcm
    Copy-Item -LiteralPath $track.Mp3 -Destination $a
    & $mpt --batch --quiet --no-float --samplerate 44100 --repeat 0 --output $dsm $track.Dsm
    if($LASTEXITCODE -ne 0) { throw "DSM render failed for $($track.Key); inspect $stage" }
    Confirm-Header $dsm WAVE
}
Copy-Item -LiteralPath $template -Destination (Join-Path $stage 'Listen.html')
[IO.Directory]::Move($stage,$dist)
Write-Output (Join-Path $dist 'Listen.html')
