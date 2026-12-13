# Filmo — player de listas IPTV para Windows 10 e 11 (64 bits)

## Usar
1. Extraia `dist\Filmo-win-x64.zip` e abra `Filmo.exe`.
2. Em **Gerenciar perfis e listas**, informe uma data de nascimento de maior de 18 anos.
3. Em **Listas IPTV**, adicione uma URL M3U, um arquivo M3U, uma conta Xtream Codes, **pastas de vídeos** ou **arquivos de vídeo**.

## Pastas e arquivos de vídeo
Vale qualquer unidade: HD, pendrive e as pastas do OneDrive ou do Google Drive para computador.
- Pastas `Temporada 1`, `Temporada 2` ou nomes como `Série S01E02` viram séries.
- Pastas com `Infantil` ou `Desenhos` no nome são infantis; com `Adultos` ou `+18`, são 18 anos.
- Capa opcional: `folder.jpg`, `poster.jpg` ou uma imagem com o mesmo nome do vídeo.
- Na lista, dá para fixar a classificação de todo o conteúdo.
- Vídeos novos aparecem ao reabrir o app ou clicar em ⟳.

## Cada perfil tem o seu
As listas são as mesmas para todos (respeitando a idade). Continuar assistindo, próximos a assistir,
favoritos, canais recentes e já assistidos são separados por perfil, em **Minha Lista**.
Clique com o botão direito em um título para favoritar, pôr em "Próximos" ou tirar do histórico.

Use somente listas e conteúdo que você tem direito de acessar. O app não inclui nenhum canal.

## Perfis e idade
- A verificação de idade é a data de nascimento informada pela própria pessoa. Coloque um **PIN** no perfil Adulto
  (ele também protege as configurações).
- A classificação é deduzida do nome e da categoria (`adulto`, `XXX`, `+18`, `[14]`, `infantil`, `kids`...).
  Se a lista não indicar nada, o item é tratado como livre; no perfil Infantil só aparece o que é marcado como infantil.

## Atalhos no player
Espaço pausa · F tela cheia · Esc volta · ← → 10 s · ↑ ↓ volume · M mudo · PageUp/PageDown canal ou episódio.

## Desenvolvimento (.NET 10 SDK)
```powershell
dotnet run --project src\Filmo
```
```powershell
dotnet run --project tests\Filmo.Tests -- samples\exemplo.m3u
```
```powershell
.\publicar.ps1
```

Dados do usuário ficam em `%APPDATA%\Filmo` (endereços e senhas criptografados pelo Windows).
