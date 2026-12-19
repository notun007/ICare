[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$solutionRoot = Split-Path $PSScriptRoot -Parent
$destination = Join-Path $solutionRoot 'artifacts\ICare-Offline-Source.zip'
$manifest = Join-Path $solutionRoot 'offline\packages-manifest.json'
if (-not (Test-Path -LiteralPath $manifest)) { throw 'Prepare and verify the offline feed before packaging.' }
if (-not (Test-Path -LiteralPath (Join-Path $solutionRoot 'src\ICare.Api\packages.lock.json'))) {
    throw 'Package lock files are missing. Restore and test the offline solution before packaging.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory (Split-Path $destination -Parent) -Force | Out-Null
$files = @(Get-ChildItem -LiteralPath $solutionRoot -Recurse -File -Force | Where-Object {
    $relative = $_.FullName.Substring($solutionRoot.Length + 1)
    $relative -notmatch '(^|[\\/])(bin|obj|artifacts|node_modules|\.packages|\.angular|\.vs|\.git)([\\/]|$)' -and
    $_.Name -notmatch '(\.user|\.suo|\.pfx|\.secrets\.json)$' -and $_.Name -notmatch '^\.env($|\.)'
})
$stream = [IO.File]::Open($destination, [IO.FileMode]::Create)
$zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $false)
try {
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($solutionRoot.Length + 1).Replace([char]92, [char]47)
        $level = if ($file.Extension -eq '.nupkg') { [IO.Compression.CompressionLevel]::NoCompression } else { [IO.Compression.CompressionLevel]::Optimal }
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, ('ICare/' + $relative), $level)
    }
}
finally { $zip.Dispose(); $stream.Dispose() }
Write-Host "Created $destination"
Write-Host "Included $($files.Count) files; excluded build caches, binaries and local user settings."

