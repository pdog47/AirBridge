# Local venv only. Does not install packages into the system Python.
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$venvPy = Join-Path $PSScriptRoot ".venv\Scripts\python.exe"
if (-not (Test-Path -LiteralPath $venvPy)) {
    py -3 -m venv (Join-Path $PSScriptRoot ".venv")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
& $venvPy -m pip install -r (Join-Path $PSScriptRoot "requirements.txt")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $venvPy -m casescroll.setup_local
exit $LASTEXITCODE
