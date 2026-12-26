<#
.SYNOPSIS
    Makes opalshell.ico from the SVG files beside it. Run it after changing one of them.
.DESCRIPTION
    Microsoft Edge, which comes with Windows 11, draws every size on one page. Nothing is downloaded.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
function Get-Drawing($size) { if ($size -lt 32) { "opalshell-$size" } else { 'opalshell' } }
# The large sizes get the margin that the Dock gives other icons (see ImageFile.cs), in whole pixels so the edge stays sharp.
function Get-Margin($size) { if ($size -lt 64) { 0 } else { [math]::Round($size * 0.0192) } }
$edge = @(${env:ProgramFiles(x86)}, $env:ProgramFiles | ForEach-Object { "$_\Microsoft\Edge\Application\msedge.exe" } | Where-Object { Test-Path $_ })[0]
if (-not $edge) { throw 'Microsoft Edge was not found.' }

$work = Join-Path ([IO.Path]::GetTempPath()) "opalshell-logo-$PID"
New-Item -ItemType Directory $work | Out-Null
try {
    $y = 0
    $images = foreach ($size in $sizes) {
        $svg = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PSScriptRoot\$(Get-Drawing $size).svg"))
        $margin = Get-Margin $size
        $side = $size - 2 * $margin
        "<img src='data:image/svg+xml;base64,$svg' width=$side height=$side style='position:absolute;left:${margin}px;top:$($y + $margin)px'>"
        $y += $size
    }
    "<body style='margin:0;background:transparent'>$images</body>" | Out-File "$work\page.html" -Encoding utf8
    $options = '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000',
        "--user-data-dir=`"$work\profile`"", '--window-size=600,900', "--screenshot=`"$work\page.png`"", "`"file:///$($work.Replace('\', '/'))/page.html`""
    $process = Start-Process $edge $options -PassThru
    if (-not $process.WaitForExit(30000)) { $process.Kill(); throw 'Edge did not finish.' }
    if (-not (Test-Path "$work\page.png")) { throw 'Edge made no picture.' }

    $page = New-Object Drawing.Bitmap "$work\page.png"
    try {
        $y = 0
        $pictures = foreach ($size in $sizes) {
            $part = $page.Clone((New-Object Drawing.Rectangle 0, $y, $size, $size), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $stream = New-Object IO.MemoryStream
            $part.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            $part.Dispose()
            $y += $size
            , $stream.ToArray()
        }
    } finally { $page.Dispose() }

    # An .ico file: a header, one line of 16 bytes for each size, then the pictures.
    $file = New-Object IO.MemoryStream
    $writer = New-Object IO.BinaryWriter $file
    foreach ($n in 0, 1, $sizes.Count) { $writer.Write([uint16]$n) }
    $at = 6 + 16 * $sizes.Count
    $i = 0
    foreach ($size in $sizes) {
        foreach ($n in ($size % 256), ($size % 256), 0, 0) { $writer.Write([byte]$n) } # 0 stands for 256
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$pictures[$i].Length)
        $writer.Write([uint32]$at)
        $at += $pictures[$i++].Length
    }
    foreach ($picture in $pictures) { $writer.Write([byte[]]$picture) }
    [IO.File]::WriteAllBytes("$PSScriptRoot\opalshell.ico", $file.ToArray())
    Write-Host "opalshell.ico: $($sizes.Count) sizes, $([math]::Round($file.Length / 1KB)) KB"
} finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue # a file Edge still holds is left to Windows' own clean-up
}
