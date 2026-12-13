# Only run on disposable CI machines. Never replace a developer's installed app.
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Requires a GitHub-hosted runner' }
[xml]$project = Get-Content "$PSScriptRoot/clipper.csproj"
$base = Join-Path $PSScriptRoot "artifacts\clipper-$($project.Project.PropertyGroup.Version)-win-x64"
$app = "$env:LOCALAPPDATA/Programs/Clipper"
$model = "$env:LOCALAPPDATA/Clipper/Voice/vosk-model-small-ru-0.22"
if ((Test-Path $app) -or (Test-Path $model)) { throw 'Expected a clean runner' }

function Invoke-InstallerCheck($exe, $arguments) {
    $result = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Installer returned $($result.ExitCode)" }
}

foreach ($format in 'msi','exe') {
    Write-Host "Testing $format from $base"
    if (!(Test-Path "$base.msi")) { throw "Missing $base.msi" }
    if ($format -eq 'msi') { Invoke-InstallerCheck msiexec.exe "/i `"$base.msi`" /qn /norestart" }
    else { Invoke-InstallerCheck "$base-setup.exe" '/install /quiet /norestart' }
    try {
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
            if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        }
    } finally {
        if ($format -eq 'msi') { Invoke-InstallerCheck msiexec.exe "/x `"$base.msi`" /qn /norestart" }
        else { Invoke-InstallerCheck "$base-setup.exe" '/uninstall /quiet /norestart' }
    }
    if (Test-Path "$app/clipper.exe") { throw 'Uninstall failed' }
    Write-Host "Verified $format install and uninstall"
}
