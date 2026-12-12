#!/bin/bash
# Draws the UI's icon atlas (assets/ui/icons.png) from Lucide's SVG files (third_party/lucide/icons), in the order
# of the Icon enum (src/RiffRind.Ui/Icon.cs): the enum is the list. Run from the repository root after adding an
# icon; needs ImageMagick with librsvg. The grid (columns, cell, margin) is IconAtlas's.
set -eu
ICONS=third_party/lucide/icons
OUT=assets/ui/icons.png
SOURCE=src/RiffRind.Ui/Icon.cs
number() { grep -oE "$1 = [0-9]+" "$SOURCE" | head -1 | grep -oE '[0-9]+'; }
COLUMNS=$(number Columns); CELL=$(number Cell); MARGIN=$(number Margin)
SIZE=$((CELL - 2 * MARGIN))
# The enum's members after None, PascalCase to kebab-case: Trash2 -> trash-2, VolumeX -> volume-x.
NAMES=$(sed -n '/^public enum Icon/,/^}/p' "$SOURCE" | grep -E '^    [A-Z]' | tr -d ' \n' | tr ',' '\n' | grep -v '^None$' \
  | sed -E 's/([a-z0-9])([A-Z])/\1-\2/g; s/([a-z])([0-9])/\1-\2/g' | tr 'A-Z' 'a-z')
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
n=0
for name in $NAMES; do
  [ -f "$ICONS/$name.svg" ] || { echo "no $ICONS/$name.svg for the enum's $name"; exit 1; }
  # The icon's coverage as white on black, the stroke drawn at the cell's size (24 units at 96 per inch are 24 pixels).
  magick -background none -density $((96 * SIZE / 24)) "$ICONS/$name.svg" -resize "${SIZE}x${SIZE}" -alpha extract \
    -gravity center -background black -extent "${CELL}x${CELL}" "$work/$(printf '%03d' $n).png"
  n=$((n + 1))
done
mkdir -p "$(dirname "$OUT")"
magick montage "$work"/*.png -tile "${COLUMNS}x" -geometry "${CELL}x${CELL}+0+0" -background black -colorspace Gray -depth 8 -strip "$OUT"
echo "$n icons in $OUT ($(magick identify -format '%wx%h' "$OUT"))"
