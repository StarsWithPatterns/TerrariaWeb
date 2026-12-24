#!/usr/bin/env bash
# Builds the site into dist/. Run tools/setup.sh once first.
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_ROOT="$PWD/.tools/dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
D=$(ls .tools/dotnet/dotnet.exe .tools/dotnet/dotnet 2>/dev/null | head -1)
rm -rf src/Loader/bin/Release/net10.0/publish
"$D" build -c Release src/Shims -v q
"$D" publish -c Release src/Loader -v q "$@"
node tools/bundle.mjs
