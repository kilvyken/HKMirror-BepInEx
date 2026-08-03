[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$GameRoot,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string[]]$Type
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Managed = Join-Path $GameRoot 'hollow_knight_Data\Managed'
$BepInExCore = Join-Path $GameRoot 'BepInEx\core'
$Generated = Join-Path $Root 'HKMirror\Generated'
$GeneratorProject = Join-Path $Root 'HKMirror.Generator\HKMirror.Generator.csproj'
$MainProject = Join-Path $Root 'HKMirror\HKMirror.csproj'
$Dist = Join-Path $Root 'dist\BepInEx\plugins\HKMirror'

if (-not (Test-Path (Join-Path $Managed 'Assembly-CSharp.dll'))) {
    throw "Assembly-CSharp.dll not found under $Managed"
}
if (-not (Test-Path (Join-Path $BepInExCore 'BepInEx.dll'))) {
    throw "BepInEx.dll not found under $BepInExCore"
}

Write-Host 'Building source generator...'
dotnet build $GeneratorProject -c $Configuration -p:Platform=AnyCPU
if ($LASTEXITCODE -ne 0) { throw "Generator build failed with code $LASTEXITCODE" }
$GeneratorExe = Join-Path $Root "HKMirror.Generator\bin\$Configuration\net472\HKMirror.Generator.exe"
if (-not (Test-Path $GeneratorExe)) {
    throw "Generator executable not found: $GeneratorExe"
}

$GeneratorArgs = @('--managed', $Managed, '--bepinex-core', $BepInExCore, '--output', $Generated)
foreach ($Filter in $Type) {
    $GeneratorArgs += @('--type', $Filter)
}

Write-Host 'Generating game-version-specific API...'
& $GeneratorExe @GeneratorArgs
if ($LASTEXITCODE -ne 0) { throw "Generator exited with code $LASTEXITCODE" }

Write-Host 'Building HKMirror...'
dotnet build $MainProject -c $Configuration -p:Platform=AnyCPU "-p:GameRoot=$GameRoot"
if ($LASTEXITCODE -ne 0) { throw "HKMirror build failed with code $LASTEXITCODE" }

$BuildDir = Join-Path $Root "HKMirror\bin\$Configuration\net472"
New-Item -ItemType Directory -Force -Path $Dist | Out-Null
Copy-Item (Join-Path $BuildDir 'HKMirror.dll') $Dist -Force
if (Test-Path (Join-Path $BuildDir 'HKMirror.xml')) { Copy-Item (Join-Path $BuildDir 'HKMirror.xml') $Dist -Force }
if (Test-Path (Join-Path $BuildDir 'HKMirror.pdb')) { Copy-Item (Join-Path $BuildDir 'HKMirror.pdb') $Dist -Force }

Write-Host "Done. Deployable files are under $Dist"
# HKMirror.csproj 的 CopyPluginToGame target 会在构建时自动部署到游戏插件目录（与 SFCore 行为一致）
$GamePlugins = Join-Path $GameRoot 'BepInEx\plugins\HKMirror'
if (Test-Path $GamePlugins) {
    Write-Host "Auto-deployed to $GamePlugins"
}
