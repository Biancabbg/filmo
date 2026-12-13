# Gera a versão distribuível (não precisa de .NET instalado no computador de destino).
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$saida = Join-Path $raiz 'dist\Filmo'

if (Test-Path $saida) { Remove-Item $saida -Recurse -Force }
dotnet publish "$raiz\src\Filmo\Filmo.csproj" -c Release -r win-x64 --self-contained true -o $saida
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar.' }

Compress-Archive -Path $saida -DestinationPath "$raiz\dist\Filmo-win-x64.zip" -Force
Write-Host "Pronto: $raiz\dist\Filmo-win-x64.zip"
