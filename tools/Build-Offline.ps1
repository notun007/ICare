[CmdletBinding()]
param(
    [switch]$RunTests,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$PackagesPath,
    [string]$ArtifactsPath
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$solutionRoot = Split-Path $PSScriptRoot -Parent
$manifestPath = Join-Path $solutionRoot 'offline\packages-manifest.json'
Push-Location $solutionRoot
try {
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw 'The offline package manifest is missing. Copy the complete offline transfer folder.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $sdk = (& dotnet --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.') {
        throw "Install the .NET 10 SDK before building. This bundle was prepared with SDK $($manifest.sdkVersion). A runtime alone cannot build source."
    }
    foreach ($package in $manifest.packages) {
        if ([IO.Path]::GetFileName($package.file) -ne $package.file) { throw 'Invalid package filename in manifest.' }
        $archive = Join-Path (Join-Path $solutionRoot 'offline\nuget') $package.file
        if (-not (Test-Path -LiteralPath $archive)) { throw "Offline package is missing: $($package.file)" }
        $actual = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
        if ($actual -ne $package.sha256) { throw "Offline package checksum failed: $($package.file)" }
    }
    Write-Host "Verified $($manifest.packageCount) package archives. Restoring from the local feed only."
    $restoreArguments = @('restore', 'iCare.sln', '--configfile', (Join-Path $solutionRoot 'NuGet.Config'), '--locked-mode', '--disable-parallel', ('-p:Configuration=' + $Configuration))
    $buildArguments = @('-c', $Configuration, '--no-restore', '--disable-build-servers', '-m:1', '-p:BuildProjectReferences=true')
    $testArguments = @('test', 'iCare.sln', '-c', $Configuration, '--no-build', '--no-restore')
    if ($PackagesPath) { $restoreArguments += @('--packages', [IO.Path]::GetFullPath($PackagesPath)) }
    if ($ArtifactsPath) {
        $artifactsProperty = '-p:ArtifactsPath=' + [IO.Path]::GetFullPath($ArtifactsPath)
        $restoreArguments += $artifactsProperty
        $buildArguments += $artifactsProperty
        $testArguments += $artifactsProperty
    }
    & dotnet @restoreArguments
    if ($LASTEXITCODE -ne 0) { throw 'Offline restore failed. Check the missing package/SDK message above.' }
    $orderedProjects = @(
        'src/ICare.Domain/ICare.Domain.csproj',
        'src/ICare.Application/ICare.Application.csproj',
        'src/ICare.Infrastructure/ICare.Infrastructure.csproj',
        'src/ICare.Api/ICare.Api.csproj',
        'tests/ICare.Tests/ICare.Tests.csproj'
    )
    foreach ($project in $orderedProjects) {
        Write-Host ('Building ' + $project)
        & dotnet build $project @buildArguments
        if ($LASTEXITCODE -ne 0) { throw ('Build failed in ' + $project + '. Fix its first error before building the API. Stop the API/debugger if an output file is locked.') }
    }
    if ($RunTests) {
        & dotnet @testArguments
        if ($LASTEXITCODE -ne 0) { throw 'Offline tests failed.' }
    }
    Write-Host ($Configuration + ' offline restore and build completed successfully.')
}
finally { Pop-Location }


