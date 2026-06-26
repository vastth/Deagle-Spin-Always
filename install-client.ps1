param(
    [string]$ClientRoot = "C:\Game\EFT 4"
)

$ErrorActionPreference = "Stop"

$dll = Join-Path $PSScriptRoot "dist\AlwaysDeagleSpecialDraw.dll"
if (!(Test-Path -LiteralPath $dll)) {
    throw "Missing built DLL at $dll. Run .\build.ps1 first."
}

if (!(Test-Path -LiteralPath $ClientRoot)) {
    throw "Client root not found: $ClientRoot"
}

$resolvedClientRoot = (Resolve-Path -LiteralPath $ClientRoot).Path.TrimEnd("\")
$resolvedModRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path.TrimEnd("\")

if ([string]::Equals($resolvedClientRoot, $resolvedModRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to install into the current root ($resolvedClientRoot). This workspace is expected to be the Headless host, not the MSI client."
}

$plugins = Join-Path $resolvedClientRoot "BepInEx\plugins"
New-Item -ItemType Directory -Force -Path $plugins | Out-Null

$destination = Join-Path $plugins "AlwaysDeagleSpecialDraw.dll"
Copy-Item -LiteralPath $dll -Destination $destination -Force

Write-Host "Installed $destination"
