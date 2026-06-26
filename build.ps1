param(
    [string]$GameRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
)

$ErrorActionPreference = "Stop"

$corePath = Join-Path $GameRoot "BepInEx\core"
$managedPath = Join-Path $GameRoot "EscapeFromTarkov_Data\Managed"
$bepInExDll = Join-Path $corePath "BepInEx.dll"
$harmonyDll = Join-Path $corePath "0Harmony.dll"
$unityEngineDll = Join-Path $managedPath "UnityEngine.dll"
$unityEngineCoreModuleDll = Join-Path $managedPath "UnityEngine.CoreModule.dll"
$netstandardDll = Join-Path $managedPath "netstandard.dll"

if (!(Test-Path -LiteralPath $bepInExDll)) {
    throw "Missing BepInEx.dll at $bepInExDll"
}

if (!(Test-Path -LiteralPath $harmonyDll)) {
    throw "Missing 0Harmony.dll at $harmonyDll"
}

if (!(Test-Path -LiteralPath $unityEngineDll)) {
    throw "Missing UnityEngine.dll at $unityEngineDll"
}

if (!(Test-Path -LiteralPath $unityEngineCoreModuleDll)) {
    throw "Missing UnityEngine.CoreModule.dll at $unityEngineCoreModuleDll"
}

if (!(Test-Path -LiteralPath $netstandardDll)) {
    throw "Missing netstandard.dll at $netstandardDll"
}

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}

if (!(Test-Path -LiteralPath $csc)) {
    throw "Could not find .NET Framework csc.exe"
}

$outDir = Join-Path $PSScriptRoot "dist"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$sourceFile = Join-Path $PSScriptRoot "src\Plugin.cs"
$outputDll = Join-Path $outDir "AlwaysDeagleSpecialDraw.dll"

& $csc `
    /nologo `
    /target:library `
    /optimize+ `
    /debug+ `
    /out:$outputDll `
    /reference:$bepInExDll `
    /reference:$harmonyDll `
    /reference:$unityEngineDll `
    /reference:$unityEngineCoreModuleDll `
    /reference:$netstandardDll `
    $sourceFile

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Write-Host "Built $outputDll"
