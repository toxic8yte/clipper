param([string]$Archive)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot 'artifacts'
if (!$Archive) {
    [xml]$project = Get-Content "$PSScriptRoot/clipper.csproj"
    $Archive = "$root/clipper-$($project.Project.PropertyGroup.Version)-win-x64.zip"
}
$zip = Get-Item $Archive
if ($zip.Name -notmatch '^clipper-(\d+\.\d+\.\d+)-win-x64\.zip$') { throw 'Unexpected archive name' }
$version = $Matches[1]
$expected = (Get-Content "$($zip.DirectoryName)/SHA256SUMS-$version.txt" -First 1).Split(' ')[0]
if ((Get-FileHash $zip.FullName).Hash -ne $expected) { throw 'Invalid ZIP checksum' }
$tools = "$root/tools/wix"
$work = "$root/setup-$version-$([guid]::NewGuid())"
New-Item -ItemType Directory -Force $tools,$work | Out-Null
if (!(Test-Path "$tools/wix.exe")) {
    dotnet tool install wix --version 5.0.2 --tool-path $tools
    if ($LASTEXITCODE) { throw 'WiX installation failed' }
}
Push-Location $tools
try {
    $bal = '.wix/extensions/WixToolset.Bal.wixext/5.0.2/wixext5/WixToolset.BootstrapperApplications.wixext.dll'
    if (!(Test-Path $bal)) { ./wix.exe extension add WixToolset.Bal.wixext/5.0.2 }
    $bal = (Resolve-Path $bal).Path
} finally { Pop-Location }

$model = 'vosk-model-small-ru-0.22'
if (!(Test-Path "$root/$model.zip")) {
    Invoke-WebRequest "https://alphacephei.com/vosk/models/$model.zip" -OutFile "$root/$model.zip"
}
if ((Get-FileHash "$root/$model.zip").Hash -ne '961D5FF98A17F4AA6DE69864D0AA71FA5BAC682301D2B5D17A3F24C5C99A46D4') { throw 'Invalid model checksum' }
[IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName,"$work/app")
[IO.Compression.ZipFile]::ExtractToDirectory("$root/$model.zip","$work/voice")
Copy-Item "$PSScriptRoot/Apache-2.0.txt" "$work/app/Vosk-LICENSE.txt"
"Vosk and $model (unmodified) - Alpha Cephei - Apache 2.0 - https://alphacephei.com/vosk/models" | Set-Content "$work/app/NOTICE.txt"
$base = "clipper-$version-win-x64"
Push-Location $work
try {
    @"
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
  <Package Name="Clipper" Manufacturer="toxic8yte" Version="$version" Scope="perUser"
           UpgradeCode="7E820679-4D70-47E0-9EB5-E738AE361E11">
    <MajorUpgrade DowngradeErrorMessage="A newer version of Clipper is already installed."/>
    <MediaTemplate EmbedCab="yes" CompressionLevel="medium"/>
    <Icon Id="Clipper.ico" SourceFile="app/Assets/original/clippy.ico"/>
    <Property Id="CLIPPERFORMAT" Value="msi"/>
    <Property Id="ARPPRODUCTICON" Value="Clipper.ico"/>
    <Property Id="ARPURLINFOABOUT" Value="https://toxic8yte.github.io/clipper/"/>
    <StandardDirectory Id="LocalAppDataFolder">
      <Directory Id="Programs" Name="Programs"><Directory Id="INSTALLDIR" Name="Clipper"/></Directory>
      <Directory Id="ClipperData" Name="Clipper"><Directory Id="VOICE" Name="Voice"/></Directory>
    </StandardDirectory>
    <StandardDirectory Id="ProgramMenuFolder">
      <Component Id="StartMenu" Guid="81B81F32-2B2C-47C4-8BFD-E9433A3C63D5">
        <Shortcut Id="Launch" Name="Clipper" Target="[INSTALLDIR]clipper.exe" WorkingDirectory="INSTALLDIR" Icon="Clipper.ico"/>
        <RegistryValue Root="HKCU" Key="Software\toxic8yte\Clipper" Name="Format" Type="string" Value="[CLIPPERFORMAT]"/>
        <RegistryValue Root="HKCU" Key="Software\toxic8yte\Clipper" Name="Installed" Type="integer" Value="1" KeyPath="yes"/>
      </Component>
    </StandardDirectory>
    <Feature Id="Main">
      <ComponentRef Id="StartMenu"/>
      <Files Directory="INSTALLDIR" Include="app\**"/>
      <Files Directory="VOICE" Include="voice\**"/>
    </Feature>
  </Package>
</Wix>
"@ | Set-Content app.wxs
    & "$tools/wix.exe" build app.wxs -arch x64 -o "$base.msi"
    if ($LASTEXITCODE) { throw 'MSI build failed' }
    @"
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs" xmlns:bal="http://wixtoolset.org/schemas/v4/wxs/bal">
  <Bundle Name="Clipper" Manufacturer="toxic8yte" Version="$version" IconSourceFile="app/Assets/original/clippy.ico"
          UpgradeCode="8DBF8EBF-975E-4AB0-9D30-4759366C8F6A" Compressed="yes">
    <BootstrapperApplication>
      <bal:WixStandardBootstrapperApplication Theme="hyperlinkLicense" LicenseUrl="" SuppressOptionsUI="yes"/>
    </BootstrapperApplication>
    <Chain>
      <MsiPackage SourceFile="$base.msi">
        <MsiProperty Name="CLIPPERFORMAT" Value="exe"/>
      </MsiPackage>
    </Chain>
  </Bundle>
</Wix>
"@ | Set-Content bundle.wxs
    & "$tools/wix.exe" build bundle.wxs -arch x64 -ext $bal -o "$base-setup.exe"
    if ($LASTEXITCODE) { throw 'EXE build failed' }
    $files = @("$base.msi","$base-setup.exe")
    Copy-Item $files -Destination $root
    $files | ForEach-Object { "$((Get-FileHash $_).Hash.ToLowerInvariant())  $_" } |
        Set-Content "$root/SHA256SUMS-$version-installers.txt" -Encoding ascii
} finally { Pop-Location }
