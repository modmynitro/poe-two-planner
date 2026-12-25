#!/usr/bin/env bash
# Downloads the latest official PoE2 passive tree export from GGG
# (https://github.com/grindinggear/poe2-skilltree-export) into the web app.
set -euo pipefail
ref="${1:-main}"
dest="$(dirname "$0")/../src/PoeTwoPlanner.Web/wwwroot/data/tree.json"
curl -fsSL "https://raw.githubusercontent.com/grindinggear/poe2-skilltree-export/${ref}/data.json" -o "$dest"
echo "Wrote $dest ($(wc -c < "$dest") bytes)"
