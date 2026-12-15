#!/usr/bin/env bash
# Gera um arquivo de release em ./dist (usado pelo workflow de release; também roda à mão).
#   Windows: FortrekPlus-<versao>-win-<arq>.exe        (executável único)
#   Linux:   FortrekPlus-<versao>-linux-<arq>.tar.gz   (executável + ícone + install.sh)
#   macOS:   FortrekPlus-<versao>-macos-<arq>.zip      (Fortrek Plus.app; precisa rodar no Mac)
# Uso: scripts/package-release.sh <versao> <rid>     ex.: scripts/package-release.sh 1.2.0 linux-x64
#      rid: win-x64 | win-arm64 | linux-x64 | linux-arm64 | osx-x64 | osx-arm64
# O nome dos arquivos é o que o atualizador do app procura: não mude sem mudar UpdateService.cs.
set -euo pipefail

version="${1:?informe a versão, ex.: 1.2.0}"
rid="${2:?informe o rid, ex.: linux-x64}"
arch="${rid##*-}"
root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/publish/$rid"
stage="$root/publish/stage-$rid"
dist="$root/dist"
rm -rf "$out" "$stage"
mkdir -p "$dist" "$stage"

echo "Publicando Fortrek Plus $version ($rid)..."
dotnet publish "$root/src/Fortrek.App/Fortrek.App.csproj" -c Release -r "$rid" -p:Version="$version" -o "$out" --nologo -v q

case "$rid" in
  win-*)
    file="$dist/FortrekPlus-$version-win-$arch.exe"
    cp "$out/FortrekPlus.exe" "$file"
    ;;
  linux-*)
    mkdir -p "$stage/FortrekPlus"
    install -m 755 "$out/FortrekPlus" "$stage/FortrekPlus/FortrekPlus"
    install -m 644 "$root/src/Fortrek.App/Assets/app.png" "$stage/FortrekPlus/fortrekplus.png"
    install -m 755 "$root/scripts/install-linux.sh" "$stage/FortrekPlus/install.sh"
    install -m 755 "$root/scripts/uninstall-linux.sh" "$stage/FortrekPlus/uninstall.sh"
    file="$dist/FortrekPlus-$version-linux-$arch.tar.gz"
    tar -C "$stage" -czf "$file" FortrekPlus
    ;;
  osx-*)
    "$root/scripts/build-macos.sh" --rid "$rid" --version "$version" --no-build
    file="$dist/FortrekPlus-$version-macos-$arch.zip"
    rm -f "$file"
    ditto -c -k --keepParent "$root/publish/Fortrek Plus.app" "$file"
    ;;
  *)
    echo "RID não suportado: $rid" >&2
    exit 1
    ;;
esac
echo "Gerado: $file"
