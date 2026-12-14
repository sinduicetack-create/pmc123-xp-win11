param(
    [Parameter(Mandatory = $true)]
    [string]$Launcher
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Launcher).Path)
$canvas = $assembly.GetType('LargeWindow+Canvas', $true)
$flags = [Reflection.BindingFlags]'NonPublic, Static'
$fit = $canvas.GetMethod('Fit', $flags)
$widthForHeight = $canvas.GetMethod('WidthForHeight', $flags)

function Assert-Equal($Actual, $Expected, [string]$Label) {
    if ($Actual -ne $Expected) {
        throw "${Label}: expected $Expected, got $Actual"
    }
}

# Game coordinates use the same integer division and half-open rectangle as SendMouse.
function Get-SourcePoint($Frame, $Source, [int]$X, [int]$Y) {
    if (!$Frame.Contains($X, $Y)) { return $null }
    [Drawing.Point]::new(
        [Math]::Floor(($X - $Frame.Left) * $Source.Width / $Frame.Width),
        [Math]::Floor(($Y - $Frame.Top) * $Source.Height / $Frame.Height))
}

$cases = @(
    @{ Work = [Drawing.Rectangle]::new(0, 0, 3840, 2088); Chrome = [Drawing.Size]::new(22, 109); MaxHeight = 1080; Height720 = 720 },
    @{ Work = [Drawing.Rectangle]::new(0, 0, 1920, 1008); Chrome = [Drawing.Size]::new(22, 109); MaxHeight = 899; Height720 = 720 },
    @{ Work = [Drawing.Rectangle]::new(-1366, 60, 1366, 728); Chrome = [Drawing.Size]::new(18, 85); MaxHeight = 643; Height720 = 643 }
)

foreach ($case in $cases) {
    $work = $case.Work
    $chrome = $case.Chrome
    foreach ($source in @([Drawing.Size]::new(640, 480), [Drawing.Size]::new(636, 475))) {
        foreach ($height in @($source.Height, 720, 1080, 1440)) {
            $idealWidth = $widthForHeight.Invoke($null, @($source, $height))
            $available = [Drawing.Size]::new(
                [Math]::Min($idealWidth, $work.Width - $chrome.Width),
                [Math]::Min($height, $work.Height - $chrome.Height))
            $size = $fit.Invoke($null, @($available, $source))
            $expectedHeight = if ($height -eq 720) {
                $case.Height720
            } elseif ($height -eq 1440 -and $work.Width -eq 3840) {
                1440
            } else {
                [Math]::Min($height, $case.MaxHeight)
            }
            Assert-Equal $size.Height $expectedHeight 'Content height'
            $expectedWidth = $widthForHeight.Invoke($null, @($source, $expectedHeight))
            Assert-Equal $size.Width $expectedWidth 'Aspect ratio'

            $outerWidth = $size.Width + $chrome.Width
            $outerHeight = $size.Height + $chrome.Height
            $x = [Math]::Max($work.Left, [Math]::Min($work.Right + 50, $work.Right - $outerWidth))
            $y = [Math]::Max($work.Top, [Math]::Min($work.Top - 50, $work.Bottom - $outerHeight))
            Assert-Equal ($work.Contains([Drawing.Rectangle]::new($x, $y, $outerWidth, $outerHeight))) $true 'Work area'

            $frame = [Drawing.Rectangle]::new(9, 11, $size.Width, $size.Height)
            Assert-Equal (Get-SourcePoint $frame $source $frame.Left $frame.Top) ([Drawing.Point]::Empty) 'Top left'
            Assert-Equal (Get-SourcePoint $frame $source ($frame.Right - 1) ($frame.Bottom - 1)) `
                ([Drawing.Point]::new(($source.Width - 1), ($source.Height - 1))) 'Bottom right'
            Assert-Equal (Get-SourcePoint $frame $source ($frame.Left - 1) $frame.Top) $null 'Horizontal letterbox'
            Assert-Equal (Get-SourcePoint $frame $source $frame.Left ($frame.Top - 1)) $null 'Vertical letterbox'
            Assert-Equal (Get-SourcePoint $frame $source $frame.Right $frame.Top) $null 'Right edge outside'
            Assert-Equal (Get-SourcePoint $frame $source $frame.Left $frame.Bottom) $null 'Bottom edge outside'
            "{0}x{1} work area, {2}x{3} source, request {4} -> {5}x{6}" -f `
                $work.Width, $work.Height, $source.Width, $source.Height, $height, $size.Width, $size.Height
        }
    }
}
