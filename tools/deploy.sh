#!/usr/bin/env bash
# Publishes dist/ as the gh-pages branch, replacing what was there.
# Extra arguments go to git commit-tree, for example -m "note".
set -euo pipefail
cd "$(dirname "$0")/.."
[ -e dist/index.html ] || { echo 'Run tools/build.sh first'; exit 1; }
# Nothing from the game may ever be published.
if find dist \( -iname '*.xnb' -o -iname '*.xwb' -o -iname '*.exe' -o -iname '*.pak' -o -iname 'terraria.*' -o -iname 'relogic*' -o -iname 'steamworks*' \) | grep .; then
  echo 'dist/ contains game files, stopping'; exit 1
fi
export GIT_INDEX_FILE="$PWD/.git/pages-index"
rm -f "$GIT_INDEX_FILE"
git --work-tree=dist -c core.autocrlf=false add -A -f .
commit=$(git commit-tree "$(git write-tree)" -m "Site built from $(git rev-parse --short HEAD)" "$@")
rm -f "$GIT_INDEX_FILE"
git push -f origin "$commit:refs/heads/gh-pages"
