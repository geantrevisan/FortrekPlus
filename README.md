# Fortrek Plus

Configurador alternativo, de código aberto, para o mouse sem fio **Fortrek** (vendido pela Loyal / Compx, receptor 2.4G `VID 3554 / PID F5D5`, cabo `PID F511`). Feito em C# / WPF com .NET 10, substitui o programa original com uma interface nova e recursos extras.

> Projeto independente, sem vínculo com a Fortrek, Loyal ou Compx. Use por sua conta e risco.

## Recursos

- **Desempenho:** até 7 estágios de DPI com cor por estágio, taxa de atualização (125 a 4000 Hz), LOD, debounce, motion sync, angle snapping e ripple control.
- **Testador de taxa real:** mede os relatórios por segundo que o mouse envia de verdade (Raw Input).
- **Botões:** função de cada botão, incluindo atalhos de teclado (até 3 teclas), teclas de mídia e macros.
- **Macros:** gravação com tempos reais ou fixos, edição de cada passo, gravadas no próprio mouse.
- **Iluminação:** efeito principal (modo, cor, brilho, velocidade) e indicador de DPI.
- **Energia:** bateria com estimativa de tempo de carga, suspensão e modo de alto desempenho.
- **Perfis por aplicativo:** troca automática de perfil quando um programa fica em primeiro plano.
- **Bandeja do sistema:** menu rápido de DPI e taxa, aviso na tela ao trocar de DPI.
- **Backup:** exportar e importar perfis em JSON.

## Instalação

Requer Windows 10/11 e o [.NET 10 SDK](https://dotnet.microsoft.com/download) para compilar.

```powershell
git clone https://github.com/geantrevisan/FortrekPlus.git
cd FortrekPlus
.\scripts\install.ps1            # instala em %LOCALAPPDATA%\Programs\FortrekPlus
.\scripts\install.ps1 -Startup   # e inicia com o Windows
```

Para desinstalar: `.\scripts\uninstall.ps1`.

## Desenvolvimento

```powershell
dotnet build FortrekPlus.slnx
dotnet test tests/Fortrek.Core.Tests
dotnet run --project src/Fortrek.App
```

| Pasta | Conteúdo |
|-------|----------|
| `src/Fortrek.Core` | Protocolo HID, mapa da flash, modelos e serviços (sem UI) |
| `src/Fortrek.App` | Aplicativo WPF |
| `tests/Fortrek.Core.Tests` | Testes do protocolo e dos serviços |
| `tools/Fortrek.Probe` | Ferramenta de diagnóstico e testes de hardware |
| `docs/PROTOCOL.md` | Documentação do protocolo e do mapa da memória do mouse |

## Limitações conhecidas

- A luz da base de carregamento não é controlável pelo PC (só pelo botão embaixo da base).
- Macros ainda não foram confirmadas no hardware; atalhos de teclado e mídia foram.

## Licença

[MIT](LICENSE)
