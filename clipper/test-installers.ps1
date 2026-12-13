param(
    [ValidateSet('msi','exe')]
    [Parameter(Mandatory)][string]$Format,
    [ValidateSet('download','previous','install','upgrade','check','remove')]
    [Parameter(Mandatory)][string]$Phase
)
# Only run on disposable CI machines. Never replace a developer's installed app.
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires a GitHub-hosted runner' }
[xml]$project = Get-Content "$PSScriptRoot/clipper.csproj"
$base = Join-Path $PSScriptRoot "artifacts\clipper-$($project.Project.PropertyGroup.Version)-win-x64"
$app = "$env:LOCALAPPDATA/Programs/Clipper"
$model = "$env:LOCALAPPDATA/Clipper/Voice/vosk-model-small-ru-0.22"

function Invoke-InstallerCheck($exe, $arguments) {
    Write-Host "Running $exe $arguments"
    $result = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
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
$style = "$env:LOCALAPPDATA/Clipper/style.json"
$suffix = if ($Format -eq 'msi') { '.msi' } else { '-setup.exe' }
function Get-InstalledVersion {
    (Get-Item "$app/clipper.exe").VersionInfo.FileVersion
}
switch ($Phase) {
    'download' {
        if ((Test-Path $model) -or (Test-Path $app)) { throw 'Expected a clean runner' }
        $file = Get-Item "$base$suffix"
        $sum = Get-Content "$PSScriptRoot/artifacts/SHA256SUMS-*-installers.txt" |
            Where-Object { $_.EndsWith("  $($file.Name)") }
        if (!$sum -or (Get-FileHash $file.FullName).Hash -ne $sum.Split(' ')[0]) { throw 'Package hash mismatch' }
        $url = "https://github.com/toxic8yte/clipper/releases/download/v0.3.0/$previous$suffix"
        curl.exe --fail --silent --show-error --location --retry 2 --retry-max-time 130 --max-time 90 --output "$old$suffix" $url
        if ($LASTEXITCODE -or (Get-FileHash "$old$suffix").Hash -ne $hashes[$suffix]) { throw "Unverified previous $suffix" }
        New-Item -ItemType Directory -Force "$env:LOCALAPPDATA/Clipper" | Out-Null
        '{"Character":"goth","Scale":60}' | Set-Content $style
        "EXPECTED_STYLE=$((Get-FileHash $style).Hash)" | Add-Content $env:GITHUB_ENV
    }
    'previous' {
        Install-Clipper $Format $old
        if ((Get-InstalledVersion) -ne '0.3.0.0') { throw 'Expected 0.3.0' }
    }
    'install' { Install-Clipper $Format $base }
    'upgrade' {
        if ((Get-InstalledVersion) -ne '0.3.0.0') { throw 'Expected 0.3.0' }
        Install-Clipper $Format $base
    }
    'check' {
        $actual = (Get-Item "$app/clipper.exe").VersionInfo.FileVersion
        if ($actual -ne $project.Project.PropertyGroup.FileVersion) { throw "Unexpected installed version $actual" }
        $record = Get-ItemPropertyValue 'HKCU:\Software\toxic8yte\Clipper' -Name Format
        if ($record -ne $format) { throw "Expected $format upgrade channel, got $record" }
        if ((Get-FileHash $style).Hash -ne $env:EXPECTED_STYLE) { throw 'Existing style was overwritten' }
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
    }
    'remove' {
        if ($Format -eq 'msi') { Invoke-InstallerCheck msiexec.exe "/x `"$base.msi`" /qn /norestart" }
        else { Invoke-InstallerCheck "$base-setup.exe" '/uninstall /quiet /norestart' }
        if (Test-Path "$app/clipper.exe") { throw 'Uninstall failed' }
    }
}
