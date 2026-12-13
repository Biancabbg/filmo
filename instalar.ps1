# Instala o Filmo para o usuário atual (sem administrador) e cria os atalhos.
$ErrorActionPreference = 'Stop'
$origem = Join-Path $PSScriptRoot 'dist\Filmo'
$destino = Join-Path $env:LOCALAPPDATA 'Programs\Filmo'
if (-not (Test-Path "$origem\Filmo.exe")) { throw 'Rode publicar.ps1 antes.' }

if (Get-Process -Name Filmo -ErrorAction SilentlyContinue) { throw 'Feche o Filmo antes de instalar.' }

New-Item -ItemType Directory -Force $destino | Out-Null
Copy-Item "$origem\*" $destino -Recurse -Force

$shell = New-Object -ComObject WScript.Shell
foreach ($pasta in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
    $atalho = $shell.CreateShortcut((Join-Path $pasta 'Filmo.lnk'))
    $atalho.TargetPath = "$destino\Filmo.exe"
    $atalho.WorkingDirectory = $destino
    $atalho.IconLocation = "$destino\Filmo.exe,0"
    $atalho.Description = 'Player de listas IPTV'
    $atalho.Save()
    Write-Host "Atalho criado: $(Join-Path $pasta 'Filmo.lnk')"
}
Write-Host "Instalado em $destino"
