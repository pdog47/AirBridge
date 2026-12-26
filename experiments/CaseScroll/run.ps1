$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$venvPy = Join-Path $PSScriptRoot ".venv\Scripts\python.exe"
if (-not (Test-Path -LiteralPath $venvPy)) {
    Write-Error "No local venv. Run setup.ps1 first."
}
& $venvPy -m casescroll @args
exit $LASTEXITCODE
