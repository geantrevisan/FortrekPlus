# Novidades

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
