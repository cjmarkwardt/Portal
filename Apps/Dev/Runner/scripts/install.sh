#!/bin/sh
# Installs the Dev runner: sh install.sh <address of Dev> <pairing code>
set -eu

url="${1%/}"
code="$2"
home="${DEV_RUNNER_HOME:-${XDG_DATA_HOME:-$HOME/.local/share}/dev-runner}"
mkdir -p "$home"
chmod 700 "$home"

dotnet="$(command -v dotnet || true)"
if [ -z "$dotnet" ] || ! "$dotnet" --list-sdks | grep -q '^10\.'; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$home/dotnet-install.sh"
  bash "$home/dotnet-install.sh" --channel 10.0 --install-dir "$home/dotnet"
  dotnet="$home/dotnet/dotnet"
fi

curl -fsSL "$url/runner/linux" -o "$home/package.zip"
rm -rf "$home/app/install"
mkdir -p "$home/app/install"
if command -v unzip >/dev/null; then
  unzip -q "$home/package.zip" -d "$home/app/install"
else
  python3 -I -m zipfile -e "$home/package.zip" "$home/app/install"
fi
rm "$home/package.zip"

DEV_RUNNER_HOME="$home" "$dotnet" "$home/app/install/dev-runner.dll" install "$url" "$code"
