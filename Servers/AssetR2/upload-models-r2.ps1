[CmdletBinding()]
param(
    [switch]$DryRun,
    [string]$Manifest
)

$ErrorActionPreference = 'Stop'
$pythonArgs = @(Join-Path $PSScriptRoot 'upload_models_r2.py')
if ($DryRun) { $pythonArgs += '--dry-run' }
if ($Manifest) { $pythonArgs += @('--manifest', $Manifest) }

# The Python entry point reads .env next to the script and honors environment overrides.
if (Get-Command py -ErrorAction SilentlyContinue) {
    & py -3 @pythonArgs
} else {
    & python @pythonArgs
}
exit $LASTEXITCODE
