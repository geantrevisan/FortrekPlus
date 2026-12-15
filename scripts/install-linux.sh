#!/usr/bin/env bash
# Fortrek Plus: instala para o usuário atual no Linux.
# Roda de dentro do pacote da release (FortrekPlus-x.y.z-linux-*.tar.gz, executável ao lado deste script)
# ou do repositório clonado (compila antes, precisa do .NET 10 SDK).
#   - executável único em ~/.local/share/FortrekPlus
#   - atalho no menu de aplicativos (~/.local/share/applications)
#   - regra udev para acessar o receptor sem root (pede sudo uma vez; pule com --no-udev)
#   - opcional: iniciar com a sessão (--startup)
#
# Uso: scripts/install-linux.sh [--startup] [--no-build] [--no-udev]
set -euo pipefail

startup=0; build=1; udev=1
for arg in "$@"; do
    case "$arg" in
        --startup) startup=1 ;;
        --no-build) build=0 ;;
        --no-udev) udev=0 ;;
        *) echo "Opção desconhecida: $arg" >&2; exit 2 ;;
    esac
done

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
publish="$root/publish/linux"
icon="$root/src/Fortrek.App/Assets/app.png"
if [ -x "$here/FortrekPlus" ] && [ ! -d "$root/src/Fortrek.App" ]; then
    # pacote da release: nada a compilar
    publish="$here"
    icon="$here/fortrekplus.png"
    build=0
fi
target="${XDG_DATA_HOME:-$HOME/.local/share}/FortrekPlus"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
exe="$target/FortrekPlus"

case "$(uname -m)" in
    aarch64|arm64) rid=linux-arm64 ;;
    *) rid=linux-x64 ;;
esac

if [ "$build" = 1 ]; then
    echo "Compilando (Release, $rid, executável único)..."
    dotnet publish "$root/src/Fortrek.App/Fortrek.App.csproj" -c Release -r "$rid" -o "$publish" --nologo -v q
fi

pkill -x FortrekPlus 2>/dev/null && sleep 1 || true

mkdir -p "$target" "$apps"
install -m 755 "$publish/FortrekPlus" "$exe"
install -m 644 "$icon" "$target/fortrekplus.png"

cat > "$apps/fortrekplus.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Fortrek Plus
Comment=Configurador do mouse Fortrek
Exec="$exe"
Icon=$target/fortrekplus.png
Terminal=false
Categories=Settings;HardwareSettings;
StartupWMClass=FortrekPlus
EOF
update-desktop-database "$apps" >/dev/null 2>&1 || true

if [ "$udev" = 1 ]; then
    rule=/etc/udev/rules.d/70-fortrekplus.rules
    echo "Instalando a regra udev em $rule (acesso ao receptor 3554:F5D5 / cabo 3554:F511 sem root)..."
    # uaccess: libera o hidraw para o usuário logado na sessão local
    sudo tee "$rule" >/dev/null <<'EOF'
# Fortrek Plus: acesso do usuário da sessão aos mouses Fortrek (Compx, VID 3554)
KERNEL=="hidraw*", ATTRS{idVendor}=="3554", TAG+="uaccess"
EOF
    sudo udevadm control --reload-rules
    sudo udevadm trigger --subsystem-match=hidraw
    echo "Se o receptor já estava conectado e o app não o encontrar, reconecte-o."
fi

if [ "$startup" = 1 ]; then
    mkdir -p "$HOME/.config/autostart"
    sed "s|^Exec=.*|Exec=\"$exe\" --tray|" "$apps/fortrekplus.desktop" > "$HOME/.config/autostart/fortrekplus.desktop"
fi

echo "Instalado em $target"
nohup "$exe" >/dev/null 2>&1 &
