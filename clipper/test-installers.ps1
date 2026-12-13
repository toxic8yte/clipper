param(
    [ValidateSet('download','msi','exe')]
    [Parameter(Mandatory)][string]$Format,
    [switch]$Upgrade
)
# Only run on disposable CI machines. Never replace a developer's installed app.
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires a GitHub-hosted runner' }
[xml]$project = Get-Content "$PSScriptRoot/clipper.csproj"
$base = Join-Path $PSScriptRoot "artifacts\clipper-$($project.Project.PropertyGroup.Version)-win-x64"
$app = "$env:LOCALAPPDATA/Programs/Clipper"
$model = "$env:LOCALAPPDATA/Clipper/Voice/vosk-model-small-ru-0.22"
if (Test-Path "$app/clipper.exe") { throw 'Expected a clean runner' }

function Invoke-InstallerCheck($exe, $arguments) {
    Write-Host "Running $exe $arguments"
    $result = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (!$result.WaitForExit(120000)) { throw "Installer timed out" }
    if ($result.ExitCode -ne 0) { throw "Installer returned $($result.ExitCode)" }
}

function Install-Clipper($format, $prefix) {
    if ($format -eq 'msi') { Invoke-InstallerCheck msiexec.exe "/i `"$prefix.msi`" /qn /norestart" }
    else { Invoke-InstallerCheck "$prefix-setup.exe" '/install /quiet /norestart' }
}

$previous = 'clipper-0.3.0-win-x64'
$old = Join-Path $env:RUNNER_TEMP $previous
$hashes = @{
    '.msi' = '7e2f457e7d89ca65ab5ef0df01547389f83737a89232af842f3c10fd912a99d3'
    '-setup.exe' = 'efc731b1e07a40992a231d2638a4376675445b4cc30c5bd6810540973c24f398'
}
if ($Format -eq 'download') {
    if (Test-Path $model) { throw 'Expected a clean runner' }
    foreach ($suffix in $hashes.Keys) {
        $url = "https://github.com/toxic8yte/clipper/releases/download/v0.3.0/$previous$suffix"
        curl.exe --fail --silent --show-error --location --retry 2 --retry-max-time 130 --max-time 90 --output "$old$suffix" $url
        if ($LASTEXITCODE -or (Get-FileHash "$old$suffix").Hash -ne $hashes[$suffix]) { throw "Unverified previous $suffix" }
    }
    return
}
$style = "$env:LOCALAPPDATA/Clipper/style.json"
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA/Clipper" | Out-Null
'{"Character":"goth","Scale":60}' | Set-Content $style
$original = (Get-FileHash $style).Hash
Write-Host "Testing $format from $base"
if (!(Test-Path "$base.msi")) { throw "Missing $base.msi" }
if ($upgrade) {
    Install-Clipper $format $old
    if ((Get-Item "$app/clipper.exe").VersionInfo.FileVersion -ne '0.3.0.0') { throw 'Expected 0.3.0' }
}
Install-Clipper $format $base
try {
    $actual = (Get-Item "$app/clipper.exe").VersionInfo.FileVersion
    if ($actual -ne $project.Project.PropertyGroup.FileVersion) { throw "Unexpected installed version $actual" }
    $record = Get-ItemPropertyValue 'HKCU:\Software\toxic8yte\Clipper' -Name Format
    if ($record -ne $format) { throw "Expected $format upgrade channel, got $record" }
    if ((Get-FileHash $style).Hash -ne $original) { throw 'Existing style was overwritten' }
    foreach ($file in "$app/clipper.exe","$app/Assets/original/clippy.ico","$model/am/final.mdl","$model/graph/HCLr.fst","$env:APPDATA/Microsoft/Windows/Start Menu/Programs/Clipper.lnk") {
        if (!(Test-Path -LiteralPath $file)) { throw "Missing $file" }
    }
    if ((Get-ChildItem "$app/Archetypes/*.json").Count -ne 12) { throw 'Missing characters' }
    $catalog = Get-Content "$app/Data/Reactions/ru.json" -Raw | ConvertFrom-Json
    if ($catalog.AppReactions.Count -lt 48) { throw 'Missing reaction rules' }
    $process = Start-Process -FilePath "$app/clipper.exe" -WindowStyle Hidden -PassThru
    try {
        if (!$process.WaitForInputIdle(15000) -or $process.WaitForExit(2500)) {
            throw 'Installed Clipper did not start'
        }
    } finally {
        # The close button minimizes to tray. This test owns the fresh runner's process.
        if (!$process.HasExited) { $process.Kill(); if (!$process.WaitForExit(15000)) { throw 'Process did not exit' } }
    }
} finally {
    if ($format -eq 'msi') { Invoke-InstallerCheck msiexec.exe "/x `"$base.msi`" /qn /norestart" }
    else { Invoke-InstallerCheck "$base-setup.exe" '/uninstall /quiet /norestart' }
}
if (Test-Path "$app/clipper.exe") { throw 'Uninstall failed' }
Write-Host "Verified $format install, start and uninstall (upgrade from 0.3.0 = $upgrade)"
