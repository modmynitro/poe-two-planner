#!/usr/bin/env bash
# Downloads the latest official PoE2 passive tree export from GGG
# (https://github.com/grindinggear/poe2-skilltree-export) into the web app:
# the tree data plus the sprite sheets used for node icons and frames.
set -euo pipefail
ref="${1:-main}"
base="https://raw.githubusercontent.com/grindinggear/poe2-skilltree-export/${ref}"
data="$(dirname "$0")/../src/PoeTwoPlanner.Web/wwwroot/data"
mkdir -p "$data/assets"

curl -fsSL "$base/data.json" -o "$data/tree.json"
echo "Wrote $data/tree.json"

for sheet in skills skills-disabled frame; do
  for ext in json webp; do
    curl -fsSL "$base/assets/$sheet.$ext" -o "$data/assets/$sheet.$ext"
    echo "Wrote $data/assets/$sheet.$ext"
  done
done
