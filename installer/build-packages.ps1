param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Identity = 'Khotyz.RedControlUtility',
    [string]$Publisher = 'CN=Khotyz',
    [string]$PublisherDisplay = 'Khotyz',
    [switch]$Publish,
    [string]$PublishPath = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publishDir = if ($PublishPath) { $PublishPath.TrimEnd('\', '/') } else { Join-Path $root 'publish' }
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

if ($Publish) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = if (Test-Path $vswhere) { & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1 } else { (Get-Command msbuild -ErrorAction SilentlyContinue).Source }
    if (-not $msbuild) { throw 'MSBuild not found. Install Visual Studio with the .NET desktop workload.' }
    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
    & $msbuild (Join-Path $root 'RedControlUtility\RedControlUtility.csproj') /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:RcuBuildInstaller=false "/p:PublishDir=$publishDir/"
    if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
}

if (-not (Test-Path (Join-Path $publishDir 'RedControlUtility.exe'))) { throw "Publish folder not found or empty: $publishDir. Run this script with -Publish, or publish the app to that folder first." }

$tempRoot = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$stage = Join-Path $tempRoot 'rcu-stage'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item -Recurse -Force "$publishDir\*" $stage

$sysDir = if ([Environment]::Is64BitProcess) { Join-Path $env:SystemRoot 'System32' } else { Join-Path $env:SystemRoot 'Sysnative' }
$crtFiles = @('vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll', 'msvcp140_1.dll', 'msvcp140_2.dll', 'msvcp140_atomic_wait.dll', 'msvcp140_codecvt_ids.dll', 'concrt140.dll')
$crtRequired = @('vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll')
foreach ($name in $crtFiles) {
    $target = Join-Path $stage $name
    if (Test-Path $target) { continue }
    $source = Join-Path $sysDir $name
    if (Test-Path $source) { Copy-Item $source $target }
    elseif ($crtRequired -contains $name) { throw "$name not found in $sysDir. Install the Microsoft Visual C++ Redistributable (x64) on this PC and run again." }
}

$esc = { param($t) [System.Security.SecurityElement]::Escape($t) }
$dirs = @{}
$dirXml = New-Object System.Text.StringBuilder
$compXml = New-Object System.Text.StringBuilder
$n = 0
function Get-DirId($rel) {
    if ([string]::IsNullOrEmpty($rel)) { return 'INSTALLFOLDER' }
    if ($dirs.ContainsKey($rel)) { return $dirs[$rel] }
    $parentRel = Split-Path $rel -Parent
    $parentId = Get-DirId $parentRel
    $script:n++
    $id = "Dir$($script:n)"
    $dirs[$rel] = $id
    [void]$dirXml.AppendLine("    <DirectoryRef Id=`"$parentId`"><Directory Id=`"$id`" Name=`"$(& $esc (Split-Path $rel -Leaf))`" /></DirectoryRef>")
    return $id
}
foreach ($f in Get-ChildItem -Path $stage -Recurse -File) {
    $rel = $f.FullName.Substring($stage.Length).TrimStart('\')
    $dirId = Get-DirId (Split-Path $rel -Parent)
    $n++
    [void]$compXml.AppendLine("      <Component Id=`"C$n`" Directory=`"$dirId`" Guid=`"*`"><File Id=`"F$n`" Source=`"$(& $esc $f.FullName)`" /></Component>")
}
$frag = Join-Path $dist 'PublishFiles.wxs'
$wxs = "<Wix xmlns=`"http://wixtoolset.org/schemas/v4/wxs`">`n  <Fragment>`n$($dirXml.ToString())  </Fragment>`n  <Fragment>`n    <ComponentGroup Id=`"PublishFiles`">`n$($compXml.ToString())    </ComponentGroup>`n  </Fragment>`n</Wix>`n"
Set-Content -Path $frag -Value $wxs -Encoding UTF8

dotnet tool install --global wix --version 4.0.5 2>&1 | Out-Host
$env:PATH += ";$env:USERPROFILE\.dotnet\tools"
$icon = Join-Path $root 'RedControlUtility\Assets\AppIcon.ico'
& wix build (Join-Path $root 'installer\msi\Product.wxs') $frag -arch x64 -d "Version=$Version" -d "IconFile=$icon" -d "PublishDir=$stage" -o (Join-Path $dist "RCU-Windows-$Version.msi")
if ($LASTEXITCODE -ne 0) { throw 'wix build failed' }

Add-Type -AssemblyName System.Drawing
$layout = Join-Path $tempRoot 'rcu-msix'
Remove-Item -Recurse -Force $layout -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$layout\Assets" | Out-Null
Copy-Item -Recurse -Force "$stage\*" $layout
Remove-Item (Join-Path $layout 'RedAdlxHelper.dll') -ErrorAction SilentlyContinue
$src = [System.Drawing.Image]::FromFile((Join-Path $root 'RedControlUtility\Assets\AppIcon.png'))
foreach ($item in @(@('StoreLogo', 50), @('Square44x44Logo', 44), @('Square150x150Logo', 150))) {
    $bmp = New-Object System.Drawing.Bitmap $item[1], $item[1]
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.DrawImage($src, 0, 0, $item[1], $item[1])
    $bmp.Save("$layout\Assets\$($item[0]).png", [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose()
    $bmp.Dispose()
}

$manifest = (Get-Content (Join-Path $root 'installer\msix\AppxManifest.xml') -Raw).Replace('__VERSION__', $Version).Replace('__IDENTITY__', $Identity).Replace('__PUBLISHER_DISPLAY__', $PublisherDisplay).Replace('__PUBLISHER__', $Publisher)
Set-Content "$layout\AppxManifest.xml" $manifest -Encoding utf8
$tool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $tool) { throw 'makeappx.exe not found. Install the Windows SDK.' }
& $tool.FullName pack /d $layout /p (Join-Path $dist "RCU-Windows-$Version.msix") /o
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }
