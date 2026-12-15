#!/usr/bin/env bash
# Remove o Fortrek Plus do usuário atual. Os perfis em ~/.config/FortrekPlus são mantidos (use --remove-data para apagar).
set -euo pipefail

remove_data=0
[ "${1:-}" = "--remove-data" ] && remove_data=1

pkill -x FortrekPlus 2>/dev/null || true
rm -rf "${XDG_DATA_HOME:-$HOME/.local/share}/FortrekPlus"
rm -f "${XDG_DATA_HOME:-$HOME/.local/share}/applications/fortrekplus.desktop"
rm -f "$HOME/.config/autostart/fortrekplus.desktop"
if [ -f /etc/udev/rules.d/70-fortrekplus.rules ]; then
    echo "Removendo a regra udev (pede sudo)..."
    sudo rm -f /etc/udev/rules.d/70-fortrekplus.rules && sudo udevadm control --reload-rules || true
fi
[ "$remove_data" = 1 ] && rm -rf "$HOME/.config/FortrekPlus"
echo "Fortrek Plus removido."
