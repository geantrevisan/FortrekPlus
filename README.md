# Fortrek Plus

Configurador alternativo, de código aberto, para o mouse sem fio **Fortrek** (vendido pela Loyal / Compx, receptor 2.4G `VID 3554 / PID F5D5`, cabo `PID F511`). Feito em C# com .NET 10 e [Avalonia](https://avaloniaui.net/), roda no **Windows, Linux e macOS** e substitui o programa original com uma interface nova e recursos extras.

> Projeto independente, sem vínculo com a Fortrek, Loyal ou Compx. Use por sua conta e risco.

[![Última versão](https://img.shields.io/github/v/release/geantrevisan/FortrekPlus?label=download&color=00C896)](https://github.com/geantrevisan/FortrekPlus/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/geantrevisan/FortrekPlus/total?color=00C896)](https://github.com/geantrevisan/FortrekPlus/releases)

**[⬇ Baixar a versão mais recente](https://github.com/geantrevisan/FortrekPlus/releases/latest)** · Windows · Linux · macOS

![Visão geral do Fortrek Plus](docs/images/visao-geral.png)

## Recursos

- **Desempenho:** até 7 estágios de DPI com cor por estágio, taxa de atualização (125 a 4000 Hz), LOD, debounce, motion sync, angle snapping e ripple control.
- **Testador de taxa real:** mede os relatórios por segundo que o mouse envia de verdade (Raw Input no Windows, hidraw/IOKit no Linux e macOS).
- **Botões:** função de cada botão, incluindo atalhos de teclado (até 3 teclas), teclas de mídia e macros.
- **Macros:** gravação com tempos reais ou fixos, edição de cada passo, gravadas no próprio mouse.
- **Iluminação:** efeito principal (modo, cor, brilho, velocidade) e indicador de DPI.
- **Energia:** bateria com estimativa de tempo de carga, suspensão e modo de alto desempenho.
- **Perfis por aplicativo:** troca automática de perfil quando um programa fica em primeiro plano.
- **Bandeja do sistema / barra de menus:** menu rápido de DPI e taxa, aviso na tela ao trocar de DPI.
- **Backup:** exportar e importar perfis em JSON.
- **Atualização automática:** avisa quando sai versão nova e se atualiza com um clique.

## Telas

| | |
|---|---|
| ![Desempenho: estágios de DPI e taxa de atualização](docs/images/desempenho.png) | ![Botões: função de cada botão](docs/images/botoes.png) |
| **Desempenho:** estágios de DPI com cor, taxa de atualização e teste de taxa real | **Botões:** cliques, DPI, mídia, atalhos de teclado e macros |
| ![Iluminação: efeito principal e indicador de DPI](docs/images/iluminacao.png) | ![Energia: bateria e suspensão](docs/images/energia.png) |
| **Iluminação:** efeito, brilho, velocidade e indicador de DPI | **Energia:** bateria, alerta de bateria fraca e suspensão |
| ![Perfis por aplicativo](docs/images/perfis.png) | ![Macros](docs/images/macros.png) |
| **Perfis por app:** troca automática conforme o programa ativo | **Macros:** gravação e edição, salvas no próprio mouse |

## Download

Versão atual: **[1.1.4](https://github.com/geantrevisan/FortrekPlus/releases/tag/v1.1.4)**. As próximas aparecem sempre em **[Releases › Latest](https://github.com/geantrevisan/FortrekPlus/releases/latest)**, e o app instalado avisa sozinho.

| Sistema | Download | Como usar |
|---------|----------|-----------|
| **Windows 10/11 — instalador** (recomendado) | [FortrekPlus-Setup-1.1.4.exe](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-Setup-1.1.4.exe) | Abra e siga o assistente: instala sem administrador, com atalho no Menu Iniciar e opção de iniciar com o Windows. Desinstale por *Aplicativos instalados*. |
| Windows 10/11 — portátil | [FortrekPlus-1.1.4-win-x64.exe](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-1.1.4-win-x64.exe) | Executável único: coloque numa pasta sua e abra, sem instalar. |
| Linux (x64) | [FortrekPlus-1.1.4-linux-x64.tar.gz](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-1.1.4-linux-x64.tar.gz) | Extraia e rode `./FortrekPlus/install.sh` (instala o atalho e a regra udev). |
| Linux (ARM64) | [FortrekPlus-1.1.4-linux-arm64.tar.gz](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-1.1.4-linux-arm64.tar.gz) | Igual ao x64. |
| macOS (Apple Silicon) | [FortrekPlus-1.1.4-macos-arm64.zip](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-1.1.4-macos-arm64.zip) | Extraia e arraste o `Fortrek Plus.app` para *Aplicativos*; na primeira vez, clique direito > *Abrir*. |
| macOS (Intel) | [FortrekPlus-1.1.4-macos-x64.zip](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/FortrekPlus-1.1.4-macos-x64.zip) | Igual ao Apple Silicon. |

No Windows, se o SmartScreen avisar (o app não tem assinatura digital paga), clique em *Mais informações* > *Executar assim mesmo*.

Os checksums SHA-256 estão em [SHA256SUMS.txt](https://github.com/geantrevisan/FortrekPlus/releases/download/v1.1.4/SHA256SUMS.txt).

### Atualização automática

Uma vez por dia o app consulta as releases do GitHub. Quando há versão nova, ele avisa (notificação, menu da bandeja e *Ajustes e backup*); com um clique ele baixa, confere o SHA-256 publicado, troca o executável e reabre. Nada é instalado sem confirmação, e a verificação pode ser desligada em *Ajustes e backup*. Cópias numa pasta sem permissão de escrita só recebem o link da release.

## Compilar e instalar do código

Para compilar é preciso o [.NET 10 SDK](https://dotnet.microsoft.com/download). O resultado é um executável único, que não precisa do .NET instalado.

```bash
git clone https://github.com/geantrevisan/FortrekPlus.git
cd FortrekPlus
```

### Windows 10/11

Para gerar o instalador localmente, instale o [Inno Setup 6](https://jrsoftware.org/isinfo.php), publique com `dotnet publish src/Fortrek.App -c Release -r win-x64 -o publish\win-x64` e rode `iscc /DAppVersion=1.2.0 installer\FortrekPlus.iss`. Para instalar direto do código:

```powershell
.\scripts\install.ps1            # instala em %LOCALAPPDATA%\Programs\FortrekPlus
.\scripts\install.ps1 -Startup   # e inicia com o Windows
```

Para desinstalar: `.\scripts\uninstall.ps1`.

### Linux

```bash
scripts/install-linux.sh             # instala em ~/.local/share/FortrekPlus + atalho no menu
scripts/install-linux.sh --startup   # e inicia com a sessão
```

O script instala a regra udev `/etc/udev/rules.d/70-fortrekplus.rules` (pede `sudo` uma vez), que libera o receptor para o usuário logado sem rodar o app como root. Se o receptor já estava conectado, tire e recoloque depois da instalação. Para desinstalar: `scripts/uninstall-linux.sh`.

- **Bandeja:** usa o padrão StatusNotifierItem; no GNOME é preciso a extensão *AppIndicator* (já vem no Ubuntu).
- **Perfis por aplicativo:** detectam o programa ativo via X11/XWayland. Em sessões Wayland, apps nativos de Wayland não informam a janela ativa; jogos (que normalmente rodam via XWayland/Proton) funcionam.
- **Ajustes de ponteiro do sistema** (velocidade, aceleração, clique duplo) são aplicados no GNOME; em outros ambientes ficam ocultos.

### macOS 12+

```bash
scripts/build-macos.sh             # gera publish/Fortrek Plus.app
scripts/build-macos.sh --install   # e copia para ~/Applications
```

O app não é assinado por um desenvolvedor Apple: na primeira vez, abra com clique direito > *Abrir*. O macOS pode pedir permissão de *Monitoramento de Entrada* (teste de taxa real) e de *Automação* (perfis por app).

## Desenvolvimento

```bash
dotnet build FortrekPlus.slnx
dotnet test tests/Fortrek.Core.Tests
dotnet run --project src/Fortrek.App
```

Executável único para outra plataforma: `dotnet publish src/Fortrek.App -c Release -r <win-x64|linux-x64|linux-arm64|osx-arm64|osx-x64>`.

As imagens de `docs/images` são geradas pelo próprio app com um mouse de exemplo (sem hardware):
`dotnet run --project src/Fortrek.App -- --snapshot <pasta> --demo` salva cada tela em PNG (2×) e fecha.

### Publicar uma release

1. Atualize a `<Version>` em `src/Fortrek.App/Fortrek.App.csproj` e escreva as novidades em `CHANGELOG.md` (seção `## x.y.z`).
2. Crie e envie a tag: `git tag v1.2.0 && git push origin v1.2.0`.

O workflow `.github/workflows/release.yml` compila para Windows (instalador e portátil), Linux (x64 e arm64) e macOS (Apple Silicon e Intel), gera o `SHA256SUMS.txt` e publica a release com as notas do CHANGELOG. Os apps já instalados encontram a versão nova sozinhos.

| Pasta | Conteúdo |
|-------|----------|
| `src/Fortrek.Core` | Protocolo HID (hid.dll no Windows, [HidSharp](https://www.zer7.com/software/hidsharp) no Linux/macOS), mapa da flash, modelos e serviços (sem UI) |
| `src/Fortrek.App` | Aplicativo Avalonia (Windows, Linux, macOS) |
| `tests/Fortrek.Core.Tests` | Testes do protocolo e dos serviços |
| `tools/Fortrek.Probe` | Ferramenta de diagnóstico e testes de hardware |
| `docs/PROTOCOL.md` | Documentação do protocolo e do mapa da memória do mouse |

## Limitações conhecidas

- A luz da base de carregamento não é controlável pelo PC (só pelo botão embaixo da base).
- Macros ainda não foram confirmadas no hardware; atalhos de teclado e mídia foram.
- Linux e macOS ainda não foram testados com o mouse real; relatos são bem-vindos.

## Licença

[MIT](LICENSE). Ícones: [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT).
