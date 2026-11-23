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

Os nomes vêm de `FunctionSet::Set*` (exe, com o `Loyal.pdb`) e da rotina de atualização do `HIDUsb.dll`.

| endereço | conteúdo | origem |
|----------|----------|--------|
| 0x00 | taxa: 1=1000, 2=500, 4=250, 8=125, 0x10=2000, 0x20=4000, 0x40=8000 Hz | SetReportRate |
| 0x02 | número de estágios de DPI | SetMaxDPI |
| 0x04 | estágio ativo (o botão de DPI do mouse altera) | SetCurrentDPI |
| 0x06, 0x08 | X/Y spindown (sem tela no app original; preservados) | SetX/YSpindown |
| 0x0A | LOD: 1=1 mm, 2=2 mm, 3=0,7 mm | SetSilenceHeight |
| 0x0C+4i | DPI i: `[raw, raw, flags, chk]` (ver `DpiCodec`) | |
| 0x2C+4i | cor do estágio i: `[R, G, B, chk]` | |
| 0x4C | indicador de DPI: efeito 1 estável, 2 respirando | SetDPIEffect |
| 0x4E | indicador de DPI: brilho (passos 16,30,60,90,128,150,180,210,230,255) | SetDPIBrightness |
| 0x50 | indicador de DPI: velocidade 1–5 | SetDPIBreathSpeed |
| 0x52 | indicador de DPI ligado (0/1) | SetDPIEffect |
| 0x54–0x5F | não usados pelo app/DLL (preservados) | — |
| 0x60+4i | 16 funções de botão `[tipo, p1, p2, chk]` | SetKeyFunction |
| 0xA0 | luz principal: `[modo 1–6, R, G, B, velocidade 0–9, brilho 0–9, chk]` | SetLightMode/Color/Speed/Brightness |
| 0xA7 | luz principal ligada (0/1) | SetLightMode |
| 0xA9 | debounce (ms) | SetDebounceTime |
| 0xAB | motion sync | SetMotionSync |
| 0xAD | suspensão / apagar luz parado, unidades de 10 s | SetLightOffTime |
| 0xAF | angle snapping | SetAngleSnapping |
| 0xB1 | ripple control | SetRipple |
| 0xB3 | apagar luz ao mover | SetMoveOffLed |
| 0xB5 | modo alto desempenho ligado | SetSensorSleepSwitch |
| 0xB7 | duração do alto desempenho, unidades de 10 s | SetSensorSleepTime |
| 0xB9 | modo do sensor (0–2, preservado) | SetSensorMode |
| 0xBB | não usado (preservado) | — |

### Tipos de botão (`SetKeyFunction`)

| tipo | função | parâmetros |
|------|--------|-----------|
| 0x00 | desativado | |
| 0x01 | botão do mouse | p1: 1 esq, 2 dir, 4 meio, 8 voltar, 0x10 avançar |
| 0x02 | DPI | p1: 1 ciclo, 2 +, 3 − (ordem inferida) |
| 0x03 | rolagem horizontal | p1: 1 esquerda, 2 direita |
| 0x05 | atalho de teclado / mídia | entrada da tabela de atalhos com o mesmo índice |
| 0x06 | macro | p1 = índice do registro, p2 = repetições 1–250 (0xFD–0xFF = modos especiais, não mapeados) |
| 0x07 | trocar taxa de atualização | |
| 0x08 | liga/desliga luz | p1: 0 tudo, 1 indicador DPI, 3 logo, 4 faixa |
| 0x09 | trocar perfil | |
| 0x0A | travar DPI | p1 = código do sensor (não usado pelo Fortrek Plus) |
| 0x0B | rolagem vertical | p1: 1 cima, 2 baixo |

## Atalhos de teclado (0x100 + 0x20·i)

`[n, (flag|tipo, códigoLo, códigoHi) × n, chk]` com `n = 2 × teclas` (máx. 3 teclas) e `chk = 0x55 − soma(n..último evento)`.
Flag 0x80 = pressionar, 0x40 = soltar; teclas são pressionadas em ordem e soltas na ordem inversa.
Tipo 0 = modificador (bit HID: 1 Ctrl, 2 Shift, 4 Alt, 8 Win), 1 = tecla (uso HID), 2 = consumer (mídia).
Exemplo Ctrl+C: `04 80 01 00 81 06 00 41 06 00 40 01 00 chk`.

## Macros (0x300 + 0x180·i)

`[tamanhoNome, nome[30], N, (flag|tipo, códigoLo, códigoHi, atrasoHi, atrasoLo) × N, chk]`, até 70 eventos.
O checksum cobre `N` e os eventos (não o nome). Atraso em ms (big-endian) = espera depois do evento.
Tipo 0 = modificador (1/2/4/8 esquerdo, 0x10/0x20/0x40/0x80 direito), 1 = tecla HID, 4 = botão do mouse.

## Como validar campos desconhecidos

1. `dotnet run --project tools/Fortrek.Probe` → gera `flash_dump.bin`.
2. Mude **uma** opção no app original e gere outro dump.
3. Compare os dois; `Fortrek.Probe decode <arquivo>` mostra a interpretação atual.
