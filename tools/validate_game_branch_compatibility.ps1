param(
    [Parameter(Mandatory = $true)]
    [string]$BetaAssemblyDir,
    [string]$StableAssemblyDir
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $projectRoot 'NightMustStay.csproj'
if ([string]::IsNullOrWhiteSpace($StableAssemblyDir)) {
    $StableAssemblyDir = Join-Path $projectRoot 'sts2dll'
}

if (-not (Test-Path -LiteralPath (Join-Path $StableAssemblyDir 'sts2.dll'))) {
    throw "Stable sts2.dll was not found in: $StableAssemblyDir"
}
if (-not (Test-Path -LiteralPath (Join-Path $BetaAssemblyDir 'sts2.dll'))) {
    throw "Beta sts2.dll was not found in: $BetaAssemblyDir"
}

if ((Get-FileHash (Join-Path $StableAssemblyDir 'sts2.dll')).Hash -eq
    (Get-FileHash (Join-Path $BetaAssemblyDir 'sts2.dll')).Hash) {
    Write-Warning 'Both branches supplied identical game assemblies.'
}

function Build-Branch([string]$Name, [string]$AssemblyDir) {
    $obj = ".godot\mono\temp\obj\Compatibility$Name\"
    $out = "build\bin\Compatibility$Name\"
    & dotnet build $project -c Release -p:NuGetAudit=false `
        "-p:Sts2AssemblyDir=$AssemblyDir" `
        "-p:IntermediateOutputPath=$obj" `
        "-p:OutputPath=$out" `
        -v:minimal
    if ($LASTEXITCODE -ne 0) {
        throw "$Name compatibility build failed."
    }
}

Build-Branch 'Stable' $StableAssemblyDir
Build-Branch 'PublicBeta' $BetaAssemblyDir

# Compilation alone misses return-type changes in referenced game methods.
# JIT the same Production DLL against both runtimes, especially the shared
# Duchess OnPlay async body (an invalid call here prevents every card play).
$apiInspector = Join-Path $projectRoot 'tools\inspect_sts2_api\inspect_sts2_api.csproj'
$stableMod = Join-Path $projectRoot 'build\bin\CompatibilityStable\NightMustStay.dll'
& dotnet build $apiInspector -p:NuGetAudit=false -v:q
if ($LASTEXITCODE -ne 0) { throw "Could not build API inspector." }
$inspectorDll = Join-Path $projectRoot 'tools\inspect_sts2_api\bin\Debug\net9.0\inspect_sts2_api.dll'
$modelProject = Join-Path $projectRoot 'tools\duchess_model_tests\duchess_model_tests.csproj'
foreach ($branch in 'Stable','PublicBeta') {
    $runtimeDir = if ($branch -eq 'Stable') { $StableAssemblyDir } else { $BetaAssemblyDir }
    $oldTiering = $env:DOTNET_TieredCompilation
    try {
        # Keep JIT tier changes from replacing Harmony detours in the full patch probe.
        $env:DOTNET_TieredCompilation = '0'
        foreach ($probe in 'prepare-duchess','prepare-fortify','patch-all') {
            & dotnet $inspectorDll (Join-Path $runtimeDir 'sts2.dll') unused $probe $BetaAssemblyDir $stableMod
            if ($LASTEXITCODE -ne 0) { throw "$probe failed against $runtimeDir" }
        }
    } finally {
        $env:DOTNET_TieredCompilation = $oldTiering
    }

    # Test actual virtual dispatch and interleaved previews, not just successful patch installation.
    $outDir = Join-Path $projectRoot "build\bin\ModelTests$branch"
    & dotnet build $modelProject -o $outDir -p:NuGetAudit=false -v:q `
        "-p:Sts2AssemblyDir=$runtimeDir" "-p:Sts2RuntimeAssemblyDir=$BetaAssemblyDir" `
        "-p:NightMustStayAssemblyDir=$(Split-Path -Parent $stableMod)"
    if ($LASTEXITCODE -ne 0) { throw "Model tests failed to build for $branch" }
    foreach ($case in 'architect','revenant-routing','hunt','team-potion-moment','strangle-damage-preview','wylder-multiplayer-batch') {
        Push-Location $projectRoot
        try {
            & dotnet (Join-Path $outDir 'duchess_model_tests.dll') "--$case-only"
        } finally {
            Pop-Location
        }
        if ($LASTEXITCODE -ne 0) { throw "$case failed on $branch" }
    }
}

function Assert-NoModelIdCollisions(
    [string]$Name,
    [string]$AssemblyDir,
    [string]$ModAssemblyPath,
    [string]$DependencyDirectory) {
    $validatorProject = Join-Path $projectRoot `
        'tools\ModelIdCollisionValidator\ModelIdCollisionValidator.csproj'
    dotnet run --project $validatorProject -p:NuGetAudit=false --configuration Release -- `
        (Join-Path $AssemblyDir 'sts2.dll') $ModAssemblyPath $DependencyDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "$Name model ID collision scan failed with exit code $LASTEXITCODE"
    }
}

Assert-NoModelIdCollisions `
    'Stable' `
    $StableAssemblyDir `
    (Join-Path $projectRoot 'build\bin\CompatibilityStable\NightMustStay.dll') `
    $BetaAssemblyDir
Assert-NoModelIdCollisions `
    'Public Beta' `
    $BetaAssemblyDir `
    (Join-Path $projectRoot 'build\bin\CompatibilityPublicBeta\NightMustStay.dll') `
    $BetaAssemblyDir
Write-Host 'Night Must Stay compiled successfully against Stable and Public Beta.'
