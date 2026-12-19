[CmdletBinding()]
param([switch]$RestoreFromOnline)

$ErrorActionPreference = 'Stop'
$solutionRoot = Split-Path $PSScriptRoot -Parent
$feed = Join-Path $solutionRoot 'offline\nuget'
$manifestPath = Join-Path $solutionRoot 'offline\packages-manifest.json'
Push-Location $solutionRoot
try {
    if ($RestoreFromOnline) {
        & dotnet restore iCare.sln --configfile (Join-Path $PSScriptRoot 'NuGet.Online.Config') --use-lock-file
        if ($LASTEXITCODE -ne 0) { throw 'Online restore failed; the offline feed was not updated.' }
    }
    $projects = @(Get-ChildItem (Join-Path $solutionRoot 'src'),(Join-Path $solutionRoot 'tests') -Recurse -Filter '*.csproj' -File)
    $packages = @{}
    foreach ($project in $projects) {
        $assetPath = Join-Path $project.Directory.FullName 'obj\project.assets.json'
        if (-not (Test-Path -LiteralPath $assetPath)) {
            throw "Resolved dependencies are missing for $($project.BaseName). On a connected machine run this script with -RestoreFromOnline."
        }
        $assets = Get-Content -LiteralPath $assetPath -Raw | ConvertFrom-Json
        foreach ($library in $assets.libraries.PSObject.Properties) {
            if ($library.Value.type -ne 'package') { continue }
            $parts = $library.Name.Split('/')
            $id = $parts[0]; $version = $parts[1]
            $fileName = ($id + '.' + $version + '.nupkg').ToLowerInvariant()
            if ($packages.ContainsKey($fileName)) { continue }
            $archive = $null
            foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
                $candidate = Join-Path (Join-Path $folder $library.Value.path) $fileName
                if (Test-Path -LiteralPath $candidate) { $archive = $candidate; break }
            }
            $existingFeedCopy = Join-Path $feed $fileName
            if (-not $archive -and (Test-Path -LiteralPath $existingFeedCopy)) { $archive = $existingFeedCopy }
            if (-not $archive) { throw "Missing archive $fileName. Restore this solution on the connected machine first." }
            $packages[$fileName] = [pscustomobject]@{ Id=$id; Version=$version; File=$fileName; Archive=$archive }
        }
    }
    New-Item -ItemType Directory $feed -Force | Out-Null
    $entries = foreach ($package in ($packages.Values | Sort-Object Id,Version)) {
        $destination = Join-Path $feed $package.File
        if ([IO.Path]::GetFullPath($package.Archive) -ne [IO.Path]::GetFullPath($destination)) {
            Copy-Item -LiteralPath $package.Archive -Destination $destination -Force
        }
        [pscustomobject]@{ id=$package.Id; version=$package.Version; file=$package.File;
            sha256=(Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant();
            bytes=(Get-Item -LiteralPath $destination).Length }
    }
    $sdk = (& dotnet --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Unable to determine the selected SDK.' }
    [pscustomobject]@{ sdkVersion=$sdk; solution='iCare.sln'; packageCount=@($entries).Count; packages=@($entries) } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding utf8
    Write-Host "Prepared $(@($entries).Count) package archives in $feed"
    Write-Host 'Next run tools\Build-Offline.ps1 -RunTests, then tools\New-OfflineTransfer.ps1.'
}
finally { Pop-Location }
