# Novidades

## 1.1.5

- **O ícone da bandeja voltou a aparecer** (Windows, Linux e macOS). Ele nunca era criado de fato, então fechar ou minimizar escondia a janela e o app ficava rodando sem ícone, sem jeito de reabrir — por isso versões antigas pareciam "continuar abertas" escondidas.
- Se o sistema não tiver área de notificação, o app não se esconde mais: minimizar fica na barra de tarefas e fechar encerra.

## 1.1.4

- **Corrige a 1.1.3 abrindo a janela da 1.1.2:** no Windows, a versão nova confundia o instalador (que também se chama "Fortrek Plus") com uma cópia do app já atualizada e desistia de fechar a antiga. Agora ela reconhece só o executável do app e fecha a versão antiga na hora, sem mostrar a janela dela antes.
- **Minimizar também vai para a bandeja**, como fechar: a janela some da barra de tarefas e o app continua rodando. Na primeira vez aparece um aviso explicando que ele está na bandeja e como encerrar (botão direito no ícone → Sair).

## 1.1.3

- **Corrige "continua na 1.1.0" depois de atualizar:** o Fortrek Plus fica na bandeja, e abrir a versão nova só mostrava a janela da antiga que ainda estava rodando. Agora, ao abrir uma versão mais nova, a antiga é fechada e a nova assume.
- A versão portátil se atualiza sozinha com qualquer nome de arquivo (antes só funcionava se o `.exe` se chamasse `FortrekPlus.exe`, e o arquivo baixado da release tem a versão no nome).
- Troca do executável mais robusta no Windows (renomeia o antigo antes de copiar e desfaz se algo falhar); se a atualização falhar, o motivo aparece na próxima vez que o app abrir.

## 1.1.2

- **Instalador para Windows:** `FortrekPlus-Setup-1.1.2.exe` instala sem pedir administrador (ou para todos os usuários, se preferir), cria o atalho no Menu Iniciar e, opcionalmente, na área de trabalho e na inicialização do Windows. Aparece em *Aplicativos instalados* para desinstalar.
- Cópias instaladas se atualizam pelo instalador, em modo silencioso; a versão portátil (`.exe` avulso) continua se atualizando sozinha.

## 1.1.1

- Primeira atualização entregue pela atualização automática: quem está na 1.1.0 recebe o aviso e atualiza com um clique.
- Modo de demonstração para gerar as capturas de tela do README (`--snapshot <pasta> --demo`); as capturas agora saem em alta resolução.
- README com links de download e fotos das telas.

## 1.1.0

- **Windows, Linux e macOS:** o app foi refeito em Avalonia e agora roda nos três sistemas, com a mesma interface.
- **Atualização automática:** o Fortrek Plus verifica as releases do GitHub uma vez por dia e se atualiza sozinho com um clique (menu da bandeja ou *Ajustes e backup*). Dá para desligar a verificação.
- Linux: comunicação com o receptor via hidraw, com regra udev instalada pelo `install.sh`; perfis por app via X11/XWayland; ajustes de ponteiro do GNOME.
- macOS: comunicação via IOKit, app em `Fortrek Plus.app`, ícone na barra de menus.

## 1.0.0

- Primeira versão: DPI (até 7 estágios com cor), taxa de atualização até 4000 Hz, testador de taxa real, botões com atalhos de teclado, mídia e macros, iluminação, energia e bateria, perfis por aplicativo, bandeja e backup.
