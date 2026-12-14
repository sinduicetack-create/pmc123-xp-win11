param([Parameter(Mandatory = $true)][string]$LabLauncher)
$ErrorActionPreference = 'Stop'
$launcher = (Resolve-Path -LiteralPath $LabLauncher).Path
if ((Split-Path -Leaf $launcher) -notmatch '^Start-PM[123]-(GameplayLab|LargeWindow)\.exe$') {
    throw 'Pass a GameplayLab or LargeWindow launcher, not a game executable.'
}
$assembly = [Reflection.Assembly]::LoadFrom($launcher)
$type = $assembly.GetType('GameplayExperiment', $true)
$flags = [Reflection.BindingFlags]'Static, NonPublic'
$write = $type.GetMethod('WriteCheckpoint', $flags)
$read = $type.GetMethod('ReadCheckpointPayload', $flags)
$fixtures = @(
    @{ Generation = 1; Header = 'Pm1CheckpointHeader'; Size = 134 }
    @{ Generation = 2; Header = 'Pm2CheckpointHeader'; Size = 4372 }
    @{ Generation = 3; Header = 'HomeHeader'; Size = 3372 }
)

function Invoke-Read([string]$path, [byte[]]$header, [int]$size) {
    ,([byte[]]$read.Invoke($null, [object[]]@($path.PSObject.BaseObject, $header.PSObject.BaseObject, $size.PSObject.BaseObject)))
}
function Assert-Rejected([string]$path, [byte[]]$header, [int]$size, [string]$exceptionType) {
    try { $null = Invoke-Read $path $header $size }
    catch {
        if ($_.Exception.GetBaseException().GetType().FullName -eq $exceptionType) { return }
        throw
    }
    throw "Unexpectedly accepted an invalid generation, checksum, or length: $path"
}
function Assert-Match([byte[]]$expected, [byte[]]$actual) {
    if ([Convert]::ToBase64String($expected) -cne [Convert]::ToBase64String($actual)) {
        throw 'Restored payload does not match the saved payload.'
    }
}

$dir = Join-Path ([IO.Path]::GetTempPath()) ('PMC123-CheckpointTest-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
try {
    foreach ($fixture in $fixtures) {
        $path = Join-Path $dir "PM$($fixture.Generation).pmc"
        $other = Join-Path $dir "PM$($fixture.Generation)-invalid.pmc"
        $header = [byte[]]$type.GetField($fixture.Header, $flags).GetValue($null)
        $size = [int]$fixture.Size
        $data = New-Object byte[] $size
        Assert-Rejected $path $header $size 'System.InvalidOperationException'
        [void]$write.Invoke($null, [object[]]@($path.PSObject.BaseObject, $data.PSObject.BaseObject, $header.PSObject.BaseObject))
        Assert-Match $data (Invoke-Read $path $header $size)
        $data[0] = 17
        $data[$data.Length - 1] = 224
        [void]$write.Invoke($null, [object[]]@($path.PSObject.BaseObject, $data.PSObject.BaseObject, $header.PSObject.BaseObject))
        Assert-Match $data (Invoke-Read $path $header $size)

        $bytes = [IO.File]::ReadAllBytes($path)
        $bytes[$bytes.Length - 1] = $bytes[$bytes.Length - 1] -bxor 1
        [IO.File]::WriteAllBytes($other, $bytes)
        Assert-Rejected $other $header $size 'System.IO.InvalidDataException'

        $bytes = [IO.File]::ReadAllBytes($path)
        $bytes[$header.Length - 1] = $bytes[$header.Length - 1] -bxor 1
        [IO.File]::WriteAllBytes($other, $bytes)
        Assert-Rejected $other $header $size 'System.IO.InvalidDataException'

        [IO.File]::WriteAllBytes($other, [byte[]]$bytes[0..($bytes.Length - 2)])
        Assert-Rejected $other $header $size 'System.IO.InvalidDataException'
        Assert-Match $data (Invoke-Read $path $header $size)
        Write-Output "PM$($fixture.Generation): create, replace, checksum, version, length, missing file passed"
    }
    if (@(Get-ChildItem -LiteralPath $dir -Filter '*.tmp').Count -ne 0) {
        throw 'Unexpected temporary files left behind.'
    }
}
finally {
    Get-ChildItem -LiteralPath $dir -File | Remove-Item
    Remove-Item -LiteralPath $dir
}
