#!/usr/bin/env bash
# Fortrek Plus: gera "Fortrek Plus.app" para macOS (rodar no próprio Mac, com o .NET 10 SDK).
#   - arquitetura do Mac atual (Apple Silicon: osx-arm64, Intel: osx-x64); use --rid para escolher
#   - --install copia o app para ~/Applications e o abre
#
# O app não é assinado: na primeira abertura use clique direito > Abrir.
# Para a troca de perfil por app, o macOS pode pedir permissão de Automação/Acessibilidade;
# para o teste de taxa real, permissão de "Monitoramento de Entrada".
set -euo pipefail

install=0
build=1
rid=""
version=""
while [ $# -gt 0 ]; do
    case "$1" in
        --install) install=1 ;;
        --rid) rid="$2"; shift ;;
        --version) version="$2"; shift ;;
        --no-build) build=0 ;;  # usa o que já está em publish/<rid>
        *) echo "Opção desconhecida: $1" >&2; exit 2 ;;
    esac
    shift
done
if [ -z "$rid" ]; then
    [ "$(uname -m)" = "arm64" ] && rid=osx-arm64 || rid=osx-x64
fi

root="$(cd "$(dirname "$0")/.." && pwd)"
publish="$root/publish/$rid"
app="$root/publish/Fortrek Plus.app"
[ -n "$version" ] || version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/src/Fortrek.App/Fortrek.App.csproj")"

if [ "$build" = 1 ]; then
    echo "Compilando (Release, $rid)..."
    dotnet publish "$root/src/Fortrek.App/Fortrek.App.csproj" -c Release -r "$rid" -p:Version="$version" -o "$publish" --nologo -v q
fi

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$publish/FortrekPlus" "$app/Contents/MacOS/FortrekPlus"
chmod +x "$app/Contents/MacOS/FortrekPlus"

# Ícone .icns a partir do PNG (ferramentas nativas do macOS)
if command -v sips >/dev/null && command -v iconutil >/dev/null; then
    iconset="$(mktemp -d)/app.iconset"
    mkdir -p "$iconset"
    for s in 16 32 128 256; do
        sips -z $s $s "$root/src/Fortrek.App/Assets/app.png" --out "$iconset/icon_${s}x${s}.png" >/dev/null
        d=$((s * 2))
        sips -z $d $d "$root/src/Fortrek.App/Assets/app.png" --out "$iconset/icon_${s}x${s}@2x.png" >/dev/null
    done
    iconutil -c icns "$iconset" -o "$app/Contents/Resources/app.icns"
fi

cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Fortrek Plus</string>
    <key>CFBundleDisplayName</key><string>Fortrek Plus</string>
    <key>CFBundleIdentifier</key><string>com.fortrekplus.app</string>
    <key>CFBundleVersion</key><string>$version</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleExecutable</key><string>FortrekPlus</string>
    <key>CFBundleIconFile</key><string>app.icns</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>LSMinimumSystemVersion</key><string>12.0</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSAppleEventsUsageDescription</key><string>Detectar o programa ativo para trocar o perfil do mouse.</string>
</dict>
</plist>
EOF

# Assinatura ad-hoc: necessária para rodar em Apple Silicon
codesign --force --deep --sign - "$app" 2>/dev/null || true

echo "Gerado: $app"
if [ "$install" = 1 ]; then
    mkdir -p "$HOME/Applications"
    rm -rf "$HOME/Applications/Fortrek Plus.app"
    cp -R "$app" "$HOME/Applications/"
    open "$HOME/Applications/Fortrek Plus.app"
fi
