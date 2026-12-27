<#
.SYNOPSIS
    Everyday commands for working on OpalShell. Run ".\dev.ps1" for the list.
.EXAMPLE
    .\dev.ps1 run
.EXAMPLE
    .\dev.ps1 test -Filter ProfileTests
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('help', 'doctor', 'build', 'test', 'check', 'run', 'stop', 'log', 'settings', 'publish', 'sign-key', 'sign', 'clean')]
    [string]$Command = 'help',
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    # test: only tests whose name contains this text.
    [string]$Filter,
    # run: use throwaway settings in artifacts\test-data instead of your own.
    # publish: make only an installer with its own name and settings, to try installing.
    [switch]$TestData,
    # sign: the setup file to sign.
    [string]$File,
    # sign-key, sign: where your private key is. Keep it out of this folder.
    [string]$Key = (Join-Path $env:USERPROFILE 'OpalShell-signing-key\opalshell-update.pem')
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$solution = Join-Path $root 'OpalShell.slnx'
$app = Join-Path $root 'src\OpalShell.App\OpalShell.App.csproj'
$artifacts = Join-Path $root 'artifacts'
$exe = Join-Path $root "src\OpalShell.App\bin\$Configuration\net10.0-windows10.0.22621.0\OpalShell.exe"

function Find-Dotnet {
    $found = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    $usual = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' # installed, but this terminal was opened before that
    if (Test-Path $usual) { return $usual }
    throw 'The .NET 10 SDK was not found. Get it from https://dotnet.microsoft.com/download/dotnet/10.0'
}

function Invoke-Dotnet {
    & (Find-Dotnet) @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed (exit code $LASTEXITCODE)." }
}

# The certificate of Inno Setup's makers, on the version in installer\InnoSetup.csproj. The compiler checks its other files itself.
$innoSigner = 'E0AB19C8D38CBF9C44709925122A7A02F8C70CB7'

function Get-InnoSetup {
    $project = Join-Path $root 'installer\InnoSetup.csproj'
    Invoke-Dotnet restore $project --nologo | Out-Null
    $folder = Invoke-Dotnet msbuild $project '-nologo' '-getProperty:InnoFolder'
    foreach ($file in 'ISCC.exe', 'ISCmplr.dll', 'ISPP.dll') {
        $signature = Get-AuthenticodeSignature (Join-Path $folder $file)
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $innoSigner) { throw "$file is not signed by the makers of Inno Setup." }
    }
    return Join-Path $folder 'ISCC.exe'
}

function New-Installer($version, $source, $setup) {
    Add-Type -AssemblyName System.Drawing
    # The largest picture is the last in the icon, and already a PNG file: see logo\make.ps1.
    $icon = [IO.File]::ReadAllBytes((Join-Path $root 'logo\opalshell.ico'))
    $entry = 6 + 16 * ([BitConverter]::ToUInt16($icon, 4) - 1)
    $stream = New-Object IO.MemoryStream $icon, ([BitConverter]::ToInt32($icon, $entry + 12)), ([BitConverter]::ToInt32($icon, $entry + 8))
    $logo = New-Object Drawing.Bitmap $stream
    $page = New-Object Drawing.Bitmap 410, 785 # the side of the last page, at 250%
    $graphics = [Drawing.Graphics]::FromImage($page)
    # What the installer asks to accept: a few words in each of its languages, then Microsoft's terms.
    $terms = "$setup-terms"
    $texts = 'windows-sdk.txt', 'dotnet-library.txt' | ForEach-Object { [IO.File]::ReadAllText((Join-Path $root "licences\$_")) }
    $small = "$setup-small.png"
    $large = "$setup-large.png"
    try {
        $graphics.DrawImage($logo, 77, 264, 256, 256)
        foreach ($language in 'en', 'es', 'fr') {
            $all = @([IO.File]::ReadAllText((Join-Path $root "installer\terms-$language.txt"))) + $texts
            $all = ($all | ForEach-Object { $_.Trim() }) -join "`n`n$('-' * 60)`n`n"
            [IO.File]::WriteAllText("$terms-$language.txt", ($all -replace "`r?`n", "`r`n"), [Text.Encoding]::UTF8)
        }
        $logo.Save($small)
        $page.Save($large)
        $options = "/DVersion=$version", "/DSource=$source", "/DSmall=$small", "/DLarge=$large", "/DTerms=$terms", "/O$(Split-Path $setup)", "/F$([IO.Path]::GetFileNameWithoutExtension($setup))"
        if ($TestData) { $options += '/DTest' }
        & (Get-InnoSetup) /Q $options (Join-Path $root 'installer\opalshell.iss')
        if ($LASTEXITCODE -ne 0) { throw "The installer could not be made (exit code $LASTEXITCODE)." }
    } finally {
        $graphics.Dispose(); $page.Dispose(); $logo.Dispose()
        Remove-Item $small, $large, "$terms-*.txt" -ErrorAction SilentlyContinue
    }
}

function Get-Dock { Get-Process OpalShell -ErrorAction SilentlyContinue }

# Asks the Dock to close, the same way as "Quit OpalShell". It is never forced.
function Stop-Dock {
    $dock = Get-Dock
    if (-not $dock) { return $false }
    foreach ($p in $dock) {
        # Asked again until it closes: a Dock that is still starting can't hear the first request.
        for ($try = 0; $try -lt 15 -and -not $p.HasExited; $try++) {
            & $p.Path --quit | Out-Null
            $p.WaitForExit(1000) | Out-Null
        }
        if (-not $p.HasExited) { throw "OpalShell (process $($p.Id)) did not close." }
    }
    return $true
}

# A running Dock locks its own files, so one started from this build is closed first and started again afterwards.
function Invoke-Build {
    $running = [bool](Get-Dock | Where-Object { $_.Path -eq $exe })
    if ($running) { Write-Host 'Closing the Dock while it is rebuilt.'; Stop-Dock | Out-Null }
    try { Invoke-Dotnet build $solution -c $Configuration --nologo }
    finally { if ($running -and (Test-Path $exe)) { Start-Process $exe } }
}

function Invoke-Test {
    $more = @()
    if ($Filter) { $more = '--filter', "FullyQualifiedName~$Filter" }
    Invoke-Dotnet test $solution -c $Configuration --nologo @more
}

switch ($Command) {
    'help' {
        Write-Host @'
OpalShell development commands

  .\dev.ps1 doctor     Check that this PC can build OpalShell
  .\dev.ps1 build      Build everything
  .\dev.ps1 test       Build and run the tests           [-Filter <name>]
  .\dev.ps1 check      Build and test, as GitHub does. Run it before a pull request
  .\dev.ps1 run        Build and start the Dock          [-TestData]
  .\dev.ps1 stop       Close the Dock
  .\dev.ps1 log        Show the end of the log
  .\dev.ps1 settings   Open the settings folder
  .\dev.ps1 publish    Make an unsigned installer and zip in artifacts\, with their SHA-256  [-TestData]
  .\dev.ps1 sign-key   Make the key that signs updates. Only once, by the maintainer
  .\dev.ps1 sign       Sign a setup file, so that OpalShell installs it as an update  -File <setup>
  .\dev.ps1 clean      Delete build output: bin, obj and artifacts

Options
  -Configuration Debug   Build for debugging (the default is Release)
  -Filter <name>         test: only tests whose name contains this
  -TestData              run: throwaway settings, so your own Dock setup is not touched
                         publish: only an installer for 'OpalShell Test', to try installing
  -Key <file>            sign-key, sign: your private key, if it isn't in the usual place
'@
    }
    'doctor' {
        $ok = $true
        $build = [Environment]::OSVersion.Version.Build
        if ($build -ge 22000) { Write-Host "[ok] Windows 11, build $build" } else { Write-Host "[!!] Windows 11 is needed; this is build $build"; $ok = $false }
        try {
            $dotnet = Find-Dotnet
            $sdks = @(& $dotnet --list-sdks | Where-Object { $_ -like '10.*' })
            if ($sdks) { Write-Host "[ok] .NET SDK $(($sdks[-1] -split ' ')[0])" } else { Write-Host '[!!] The .NET 10 SDK is missing'; $ok = $false }
            if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Write-Host '[--] dotnet is not on PATH here. This script works anyway; reopen the terminal to use it directly' }
        } catch { Write-Host "[!!] $($_.Exception.Message)"; $ok = $false }
        if (Get-Command git -ErrorAction SilentlyContinue) { Write-Host '[ok] Git' } else { Write-Host '[--] Git is not installed; you need it to contribute' }
        $dock = Get-Dock
        if ($dock) { Write-Host "[ok] The Dock is running from $($dock[0].Path)" } else { Write-Host '[--] The Dock is not running' }
        if (-not $ok) { throw 'Fix the lines marked [!!] first.' }
    }
    'build' { Invoke-Build }
    'test' { Invoke-Test }
    'check' { Invoke-Build; $Filter = ''; Invoke-Test; Write-Host 'Everything passed.' }
    'run' {
        Stop-Dock | Out-Null
        Invoke-Dotnet build $app -c $Configuration --nologo
        if ($TestData) {
            $data = Join-Path $artifacts 'test-data'
            Start-Process $exe -ArgumentList '--data', "`"$data`""
            Write-Host "The Dock is running with test settings from $data"
        } else {
            Start-Process $exe
            Write-Host 'The Dock is running.'
        }
    }
    'stop' { if (Stop-Dock) { Write-Host 'The Dock is closed.' } else { Write-Host 'The Dock was not running.' } }
    'log' {
        $log = Join-Path $env:LOCALAPPDATA 'OpalShell\opalshell.log'
        if (Test-Path $log) { Get-Content $log -Tail 40; Write-Host "`n$log" } else { Write-Host 'There is no log yet.' }
    }
    'settings' {
        $folder = Join-Path $env:APPDATA 'OpalShell'
        if (Test-Path $folder) { Start-Process $folder } else { Write-Host 'There are no settings yet. Start the Dock once first.' }
    }
    'publish' {
        [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
        $version = "$($props.Project.PropertyGroup.Version)".Trim()
        $folder = Join-Path $artifacts "OpalShell-$version-win-x64"
        $zip = "$folder.zip"
        $setup = Join-Path $artifacts "OpalShell-$version-setup.exe"
        foreach ($old in $folder, $zip, "$zip.sha256", $setup, "$setup.sha256") { if (Test-Path $old) { Remove-Item $old -Recurse } }
        Invoke-Dotnet publish $app -c Release -r win-x64 --self-contained -o $folder --nologo # includes .NET, so users need not install it
        Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md'), (Join-Path $root 'README.md') $folder
        if ($TestData) {
            $setup = Join-Path $artifacts "OpalShell-$version-test-setup.exe"
            New-Installer $version $folder $setup
            Write-Host "$setup installs 'OpalShell Test', with its own settings. Don't publish it."
            return
        }
        New-Installer $version $folder $setup
        Compress-Archive $folder $zip
        foreach ($file in $setup, $zip) {
            $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
            "$hash  $(Split-Path $file -Leaf)" | Out-File "$file.sha256" -Encoding ascii
            Write-Host ("{0} ({1:0} MB, unsigned)`nSHA-256 {2}" -f $file, ((Get-Item $file).Length / 1MB), $hash)
        }
    }
    'sign-key' {
        $Key = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Key)
        if ($Key -like "$root\*") { throw 'Keep the key out of this folder, or it could end up on GitHub.' }
        Invoke-Dotnet run (Join-Path $root 'tools\sign.cs') -- key $Key (Join-Path $root 'src\OpalShell.Core\UpdateKey.cs')
    }
    'sign' {
        if (-not $File) { throw 'Say which setup file: .\dev.ps1 sign -File <setup>' }
        Invoke-Dotnet run (Join-Path $root 'tools\sign.cs') -- sign (Resolve-Path $Key).ProviderPath (Resolve-Path $File).ProviderPath
    }
    'clean' {
        if (Get-Dock | Where-Object { $_.Path -like "$root\*" }) { throw 'The Dock is running from this folder. Run ".\dev.ps1 stop" first.' }
        $folders = @(Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'tests') -Directory | ForEach-Object { Join-Path $_.FullName 'bin'; Join-Path $_.FullName 'obj' }) + $artifacts
        foreach ($folder in $folders) { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force; Write-Host "Deleted $folder" } }
    }
}
