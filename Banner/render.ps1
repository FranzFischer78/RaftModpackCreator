$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
$mod = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\RaftModpackCreatorNew'))
$temp = Join-Path $env:TEMP ('banner_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $temp | Out-Null

function New-Screenshot($name, $width, $height) {
    $page = ([Uri](Join-Path $PSScriptRoot "$name.html")).AbsoluteUri
    $png = Join-Path $temp "$name.png"
    Start-Process $edge -Wait -ArgumentList '--headless', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1',
        "--window-size=$width,$height", "--user-data-dir=`"$temp\profile`"", "--screenshot=`"$png`"", $page
    $png
}

function Save-Jpeg($png, $target) {
    $image = [Drawing.Image]::FromFile($png)
    $jpeg = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $options = New-Object Drawing.Imaging.EncoderParameters 1
    $options.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]95)
    $image.Save($target, $jpeg, $options)
    $image.Dispose()
}

Save-Jpeg (New-Screenshot 'banner' 660 200) "$mod\banner.jpg"
Save-Jpeg (New-Screenshot 'modpack_banner' 660 200) "$mod\ModpackTemplate\banner.jpg"
Copy-Item (New-Screenshot 'icon' 512 512) "$mod\icon.png"
Copy-Item (New-Screenshot 'modpack_icon' 512 512) "$mod\ModpackTemplate\icon.png"
