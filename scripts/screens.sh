#!/bin/bash
# A contact sheet of the menu screens: one still of each, and an index.html to look at them side by side.
#
#   scripts/screens.sh <name> [only...]     writes ~/.cache/riffrind/screens/<name> (only: some of the stills' names)
#   scripts/screens.sh sheet <before> <after>   one page with both, screen by screen
#
# Run from the repository root; needs a display and ImageMagick. The app runs on a copy of the user's configuration
# (CONFIG=<folder> for another one; models, IRs and plugins are linked, not copied), so the screens show real songs,
# gear and tones and nothing the stills change is kept. BUILD=Release takes that build instead of Debug.
set -u
ROOT=~/.cache/riffrind/screens
BUILD=${BUILD:-Debug}

# still's name | --screen | RIFFRIND_KEYS (to bring the screen into a state)
SCREENS="
main||
songs|songs|
song-details|songdetails|
song-tones|songtones|
sync|sync|
pause|pause|
learn|learn|
reference-chords|reference:chords|
reference-scales|reference:scales|
studio|studio|
studio-recorder|studio|ctrl+tab
folder|folder|
tuner|tuner|
tunings|tunings|
tunings-search|tunings|ctrl+f,text:drop c,ctrl+shift+left
tuning-edit|tuningedit|
intonation|intonation|
profiles|profiles|
look|look|
keys-look|keyslook|
gear|gear|
settings|settings|
settings-display|settings|down
settings-library|settings|down,down,down,down
details|details|
setup|setup|
setup-latency|latency|
setup-guitar|guitar|
setup-folders|folders|
"

shoot() {
  local out=$ROOT/$1; shift
  local config=${CONFIG:-~/.config/CheeseHub/RiffRind} scratch
  mkdir -p "$out"
  dotnet build -c "$BUILD" src/RiffRind.App > "$out/build.log" 2>&1 || { grep -E " error " "$out/build.log" | sort -u | head -5; echo "the build failed"; exit 1; }
  while IFS='|' read -r name screen keys; do
    [ -z "$name" ] && continue
    [ $# -gt 0 ] && [[ ! " $* " == *" $name "* ]] && continue
    # (A fresh copy per still: a screen's keys may change the settings.)
    scratch=$(mktemp -d)
    for f in "$config"/*; do
      case "$(basename "$f")" in
        models|irs|plugins) ln -s "$f" "$scratch/" ;;
        *) cp -r "$f" "$scratch/" ;;
      esac
    done
    RIFFRIND_SCREENSHOT="$out/$name.ppm" RIFFRIND_KEYS="$keys" \
      dotnet run -c "$BUILD" --no-build --project src/RiffRind.App -- --config "$scratch" ${screen:+--screen "$screen"} > "$out/$name.log" 2>&1
    rm -rf "$scratch"
    if [ -f "$out/$name.ppm" ]; then magick "$out/$name.ppm" "$out/$name.png" && rm "$out/$name.ppm" && echo "drawn $name"; else echo "FAILED $name: $(tail -1 "$out/$name.log")"; fi
  done <<< "$SCREENS"
  {
    echo "<!doctype html><meta charset=utf-8><title>RiffRind screens: $(basename "$out")</title>"
    echo "<style>body{background:#111;color:#ddd;font:14px sans-serif;margin:16px}div{display:inline-block;margin:8px;vertical-align:top}img{width:620px;display:block;border:1px solid #333}</style>"
    for f in "$out"/*.png; do n=$(basename "$f" .png); echo "<div><a href=\"$n.png\"><img src=\"$n.png\"></a>$n</div>"; done
  } > "$out/index.html"
  echo "sheet: $out/index.html"
}

sheet() {
  local a=$ROOT/$1 b=$ROOT/$2 page=$ROOT/$1-$2.html
  {
    echo "<!doctype html><meta charset=utf-8><title>RiffRind screens: $1 and $2</title>"
    echo "<style>body{background:#111;color:#ddd;font:14px sans-serif;margin:16px}img{width:48%;border:1px solid #333;margin-right:1%}h3{margin:24px 0 6px}</style>"
    for f in "$b"/*.png; do n=$(basename "$f"); echo "<h3>${n%.png}</h3>"; [ -f "$a/$n" ] && echo "<img src=\"$1/$n\">"; echo "<img src=\"$2/$n\">"; done
  } > "$page"
  echo "sheet: $page"
}

case "${1:-}" in
  "") sed -n 2,9p "$0" ;;
  sheet) sheet "${2:?before}" "${3:?after}" ;;
  *) shoot "$@" ;;
esac
