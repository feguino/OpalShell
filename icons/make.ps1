<#
.SYNOPSIS
    Makes a pack's PNG images from the SVG files in its "drawings" folder. Run it after changing one of them.
.DESCRIPTION
    Microsoft Edge, which comes with Windows 11, draws them all on one page. Nothing is downloaded.
.EXAMPLE
    .\icons\make.ps1
#>
param([string]$Pack = "$PSScriptRoot\opalshell", [int]$Size = 512)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$Pack = (Resolve-Path $Pack).Path
$drawings = @(Get-ChildItem "$Pack\drawings\*.svg" | Sort-Object Name)
if (-not $drawings) { throw "There are no SVG files in $Pack\drawings." }
$edge = @(${env:ProgramFiles(x86)}, $env:ProgramFiles | ForEach-Object { "$_\Microsoft\Edge\Application\msedge.exe" } | Where-Object { Test-Path $_ })[0]
if (-not $edge) { throw 'Microsoft Edge was not found.' }

$columns = 4
$rows = [math]::Ceiling($drawings.Count / $columns)
$work = Join-Path ([IO.Path]::GetTempPath()) "opalshell-icons-$PID"
New-Item -ItemType Directory $work | Out-Null
try {
    $i = 0
    $images = foreach ($file in $drawings) {
        $svg = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
        "<img src='data:image/svg+xml;base64,$svg' width=$Size height=$Size style='position:absolute;left:$($i % $columns * $Size)px;top:$([math]::Floor($i / $columns) * $Size)px'>"
        $i++
    }
    "<body style='margin:0;background:transparent'>$images</body>" | Out-File "$work\page.html" -Encoding utf8
    $options = '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000',
        "--user-data-dir=`"$work\profile`"", "--window-size=$($columns * $Size),$($rows * $Size + 200)", "--screenshot=`"$work\page.png`"", "`"file:///$($work.Replace('\', '/'))/page.html`""
    $process = Start-Process $edge $options -PassThru
    if (-not $process.WaitForExit(60000)) { $process.Kill(); throw 'Edge did not finish.' }
    if (-not (Test-Path "$work\page.png")) { throw 'Edge made no picture.' }

    $page = New-Object Drawing.Bitmap "$work\page.png"
    try {
        $i = 0
        foreach ($file in $drawings) {
            $part = $page.Clone((New-Object Drawing.Rectangle ($i % $columns * $Size), ([math]::Floor($i / $columns) * $Size), $Size, $Size), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $part.Save("$Pack\$($file.BaseName).png", [Drawing.Imaging.ImageFormat]::Png)
            $part.Dispose()
            $i++
        }
    } finally { $page.Dispose() }
    Write-Host "$($drawings.Count) images of $Size pixels in $Pack"
} finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue # a file Edge still holds is left to Windows' own clean-up
}
