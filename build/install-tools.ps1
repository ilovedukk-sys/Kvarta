# Installs what is needed to build for Windows Phone 8.1 on a clean Windows machine,
# taken from the official Visual Studio 2015 Update 3 image. Takes only the build parts, not the whole IDE.
$ErrorActionPreference = 'Stop'
$url = 'https://go.microsoft.com/fwlink/?LinkId=615448'
$expected = 7617847296
$temp = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { $env:TEMP }
$packages = Join-Path $temp 'wp81-packages'

# The image takes 7.6 GB, the parts needed here about 5% of it. They are kept for the next build.
if (-not (Test-Path $packages)) {
    $iso = Join-Path $temp 'vs2015.3.iso'
    Write-Host 'Downloading the Visual Studio 2015 image from Microsoft...'
    curl.exe --location --fail --silent --show-error --retry 5 --output $iso $url
    if ($LASTEXITCODE -ne 0) { throw 'The download failed' }
    if ((Get-Item $iso).Length -ne $expected) { throw 'The image has an unexpected size' }

    $drive = (Mount-DiskImage $iso -PassThru | Get-Volume).DriveLetter
    foreach ($folder in 'Win81_SDK', 'WindowsPhone81SDK', 'communitycore\Setup', 'PhoneAddon\ProfessionalCore', 'PhoneAddon\ProfessionalCoreRes\enu') {
        New-Item (Split-Path (Join-Path $packages $folder)) -ItemType Directory -Force | Out-Null
        Copy-Item "${drive}:\packages\$folder" (Join-Path $packages $folder) -Recurse
    }
    Dismount-DiskImage $iso | Out-Null
    Remove-Item $iso
}

function Assert-Microsoft([string]$file) {
    $signature = Get-AuthenticodeSignature $file
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
        throw "$file is not signed by Microsoft: $($signature.Status)"
    }
}

function Install-Package([string]$path, [string]$patch) {
    $file = Join-Path $packages $path
    Assert-Microsoft $file
    $extra = ''
    if ($patch) {
        $patchFile = Join-Path $packages $patch
        Assert-Microsoft $patchFile
        $extra = "PATCH=`"$patchFile`""
    }
    $log = Join-Path $temp ((Split-Path $path -Leaf) + '.log')
    $run = Start-Process msiexec.exe -Wait -PassThru -ArgumentList "/i `"$file`" $extra /qn /norestart /l*v `"$log`""
    Write-Host ("{0,6}  {1}" -f $run.ExitCode, $path)
    if ($run.ExitCode -notin 0, 1638, 3010) {
        Select-String -Path $log -Pattern 'Return value 3', 'error \d{4}' -Context 6, 0 | Select-Object -First 3 | Out-Host
        throw "Could not install $path"
    }
}

# Unpacks a package without installing it and takes its MSBuild files.
function Copy-MSBuildFiles([string]$path) {
    $file = Join-Path $packages $path
    Assert-Microsoft $file
    $target = Join-Path $temp ('unpacked-' + [IO.Path]::GetFileNameWithoutExtension($path))
    $run = Start-Process msiexec.exe -Wait -PassThru -ArgumentList "/a `"$file`" /qn TARGETDIR=`"$target`""
    if ($run.ExitCode -ne 0) { throw "Could not unpack $path ($($run.ExitCode))" }
    $source = Get-ChildItem $target -Recurse -Directory -Filter MSBuild | Select-Object -First 1
    Copy-Item (Join-Path $source.FullName '*') "${env:ProgramFiles(x86)}\MSBuild" -Recurse -Force
    Write-Host "copied  $path"
}

# MSBuild 14 has a separate installer: the package inside the image refuses to work without the IDE setup.
$buildTools = Join-Path $temp 'BuildTools_Full.exe'
curl.exe --location --fail --silent --show-error --retry 5 --output $buildTools `
    'https://download.microsoft.com/download/E/E/D/EEDF18A8-4AED-4CE0-BEBE-70A83094FC5A/BuildTools_Full.exe'
Assert-Microsoft $buildTools
$run = Start-Process $buildTools -Wait -PassThru -ArgumentList '/Full /Quiet /NoRestart'
Write-Host ("{0,6}  Build Tools 2015" -f $run.ExitCode)
if ($run.ExitCode -notin 0, 3010) { throw 'Could not install Build Tools 2015' }

# Without the update MakePri does not know the 240% scale of Windows Phone.
$storeSdk = 'Win81_SDK\Windows Software Development Kit for Windows Store Apps-x86_en-us'
Install-Package "$storeSdk.msi" "$storeSdk.msp"
Install-Package 'WindowsPhone81SDK\WindowsPhoneSdk-Desktop.msi'
Install-Package 'WindowsPhone81SDK\WindowsPhoneSdk-x86.msi'
Install-Package 'WindowsPhone81SDK\WindowsPhoneSdk-ARM.msi'
Copy-MSBuildFiles 'communitycore\Setup\vs_communitycore.msi'
Copy-MSBuildFiles 'PhoneAddon\ProfessionalCore\phoneaddon_professionalcore.msi'
Copy-MSBuildFiles 'PhoneAddon\ProfessionalCoreRes\enu\phoneaddon_professionalcoreres.msi'
