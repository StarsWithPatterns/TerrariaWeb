#!/usr/bin/env bash
# Downloads the build tools and open-source libraries into .tools/ (about 3 GB). Run once.
# Works in Git Bash on Windows and on Linux. Needs git, curl and Node 20 or newer.
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
SDK=10.0.405 FNA=26.04
STATICS=https://github.com/r58Playz/FNA-WASM-Build/releases/download/eb111fb8-7474-4f75-a1b7-848fc6293aa5
mkdir -p .tools/statics

if [ ! -e .tools/dotnet/sdk/$SDK ]; then
  if [ "${OS:-}" = Windows_NT ]; then
    curl -fsSL https://dot.net/v1/dotnet-install.ps1 -o .tools/dotnet-install.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File .tools/dotnet-install.ps1 -Version $SDK -InstallDir .tools/dotnet -NoPath
  else
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o .tools/dotnet-install.sh
    bash .tools/dotnet-install.sh --version $SDK --install-dir .tools/dotnet --no-path
  fi
fi
export DOTNET_ROOT="$PWD/.tools/dotnet"
"$(ls .tools/dotnet/dotnet.exe .tools/dotnet/dotnet 2>/dev/null | head -1)" workload install wasm-tools

if [ ! -e .tools/FNA ]; then
  git clone -c core.autocrlf=false --branch $FNA --depth 1 --recurse-submodules --shallow-submodules https://github.com/FNA-XNA/FNA .tools/FNA
  patch -d .tools/FNA -p1 < patches/FNA.patch
fi

while read -r sum name; do
  [ -e ".tools/statics/$name" ] || curl -fL "$STATICS/$name" -o ".tools/statics/$name"
  echo "$sum  .tools/statics/$name" | sha256sum -c -
done <<'SUMS'
1b0f28739c837db4702304dcd169c46dc5ebd9d3b0eeec0f859f085f31d6dc59 FAudio.a
4619e3aeef4d492a6780feb70e0f315f0ea515fb302b7a98996b6bdfece66e7a FNA3D.a
a208ba8c6df2449dd8487679b0041335ba96cf972c697cb380aa6e1a69717b79 SDL3.a
ec482b00526301fdf17dfa3ad701b9de6f6f3d1d1d412531f2cdd00754afd355 libmojoshader.a
SUMS
echo 'Ready. Build with: bash tools/build.sh'
