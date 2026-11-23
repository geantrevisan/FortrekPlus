# Protocolo Compx (Fortrek 3554:F5D5 / F511)

Reconstruído a partir do `HIDUsb.dll` / `Loyal Fortrek.exe` originais e validado com dumps reais.

## Transporte

- Interface HID vendor: usage page `0xFF02`, relatórios de entrada/saída de 17 bytes (`mi_01`).
- `F5D5` = receptor 2.4G, `F511` = cabo USB.
- Pacote: `[0x08, cmd, 0x00, addrHi, addrLo, len, data[10], chk]`, `chk = 0x55 - soma(bytes 0..15)`.
- A resposta repete `cmd` (e o endereço, para leitura/escrita de flash).

| cmd | função | observação |
|-----|--------|------------|
| 0x02 | SetPCDriverStatus(arg) | |
| 0x03 | ReadOnline | `data[0]=1` mouse acordado; 0 = dormindo/desligado |
| 0x04 | ReadBattery | `data[0]=%`, `data[1]=carregando?`, `data[2..3]=mV (BE)` |
| 0x07 | WriteFlash | até 10 bytes por pacote |
| 0x08 | ReadFlash | até 10 bytes por pacote |
| 0x09 | ClearSetting | padrão de fábrica |
| 0x0E | ReadConfig | |
| 0x0F | SetCurrentConfig(arg) | |
| 0x12 | ReadVersion | `data[0..1]` |

## Flash de configuração (0x00–0xBF)

Valores simples são pares `(v, 0x55-v)`; grupos terminam com `0x55 - soma(grupo)`.

| endereço | conteúdo | confiança |
|----------|----------|-----------|
| 0x00 | taxa: 1=1000, 2=500, 4=250, 8=125, 0x10=2000, 0x20=4000, 0x40=8000 Hz | alta |
| 0x02 | número de estágios de DPI | alta |
| 0x04 | estágio ativo (o botão de DPI do mouse altera) | alta |
| 0x06, 0x08 | desconhecido (preservado) | — |
| 0x0A | LOD: 1=1 mm, 2=2 mm, 3=0,7 mm | média |
| 0x0C+4i | DPI i: `[raw, raw, flags, chk]` (ver `DpiCodec`) | alta |
| 0x2C+4i | cor do estágio i: `[R, G, B, chk]` | alta |
| 0x4C/4E/50 | modo de luz (0–6), brilho (0–255), velocidade | alta/média |
| 0x52 | desconhecido (preservado na prática) | — |
| 0x54 | cor da luz `[R,G,B,chk]` (modo “respiração de cor única”) | média |
| 0x58–0x5F | desconhecido — nunca gravado | — |
| 0x60+4i | 16 funções de botão `[tipo, p1, p2, chk]` | alta (tipos 1, 2), média (demais) |
| 0xA0 | indicador de DPI: `[modo, R, G, B, a, b, chk]` | média |
| 0xA7 | flag (1) | baixa |
| 0xA9 | debounce (ms) | alta |
| 0xAB / 0xAF / 0xB1 | motion sync / angle snap / ripple | média (ordem das labels do app original) |
| 0xAD | suspensão em unidades de 10 s | alta |
| 0xB7 | apagar luz em repouso, unidades de 10 s | alta |
| 0xB3, 0xB5, 0xB9, 0xBB | desconhecidos (preservados) | — |

Atalhos de teclado em `0x100 + 0x20*i`, macros em `0x300 + 0x180*i` (formato ainda não validado).

### Tipos de botão

`1` botão do mouse (`p1`: 1 esq, 2 dir, 4 meio, 8 voltar, 0x10 avançar) ·
`2` DPI (`p1`: 1 ciclo, 2 +, 3 −) · `3` travar DPI · `4` tecla de disparo · `5` combinação de teclas ·
`7` desativar · `8` rolagem · `9` luz liga/desliga · `0x0A` multimídia (`p1` = usage consumer) · `0x0B` taxa/perfil.
Os tipos 3, 4, 5, 8 e 0x0B ainda precisam ser confirmados comparando dumps.

## Como validar campos desconhecidos

1. `dotnet run --project tools/Fortrek.Probe` → gera `flash_dump.bin`.
2. Mude **uma** opção no app original e gere outro dump.
3. Compare os dois; `Fortrek.Probe decode <arquivo>` mostra a interpretação atual.
