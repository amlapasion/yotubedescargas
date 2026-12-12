[CmdletBinding()]
param([Parameter(Mandatory)][string]$Mensaje)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if ((git branch --show-current) -ne 'main') { throw 'Publica desde main.' }
git add -u
if ($LASTEXITCODE) { throw 'No se pudieron preparar los cambios.' }
git diff --cached --quiet
if ($LASTEXITCODE -eq 1) {
    git commit -m $Mensaje
    if ($LASTEXITCODE) { throw 'No se pudo crear el commit.' }
}
git push origin main
if ($LASTEXITCODE) { throw 'No se pudo subir la versión a GitHub.' }
