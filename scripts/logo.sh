#!/bin/bash
# Draws the app's logo for the UI and the window's icon (assets/ui/logo.png) from the master icon
# (packaging/icon/icon.svg). Run from the repository root after the icon changes; needs ImageMagick with librsvg.
set -eu
SOURCE=packaging/icon/icon.svg
OUT=assets/ui/logo.png
SIZE=256
magick -background none -density $((96 * SIZE / 1024 * 4)) "$SOURCE" -resize "${SIZE}x${SIZE}" -depth 8 -strip "PNG32:$OUT"
echo "$OUT ($(magick identify -format '%wx%h' "$OUT"))"
