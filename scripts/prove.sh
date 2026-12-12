#!/bin/bash
# The proof of docs/code-quality.md §8: capture what a build plans, renders and draws, and compare two captures.
#
#   scripts/prove.sh capture <name>            builds Release and writes ~/.cache/riffrind/prove/<name>
#   scripts/prove.sh compare <name> [against]  against another capture (default: before)
#
# QUICK=1 leaves the pictures and the drawn hands out (capture: a minute instead of six; compare: says they are missing).
# Run from the repository root. The songs are the user's own (tools/prove-songs.txt, names in RIFFRIND_SONGS,
# default ~/Music/RiffRind/Songs); the stills need a display. A refactor passes when everything is "same" and no
# still changed; pictures count as changed only when a pixel moves by more than 1 % (some differ by sub-level noise
# between two runs of one build).
set -u
ROOT=~/.cache/riffrind/prove
SONGS=${RIFFRIND_SONGS:-~/Music/RiffRind/Songs}
HURRICANE="$SONGS/Scorpions_Rock-You-Like-A-Hurricane_v1_p.psarc"
TEXTS="texts-missing.txt dump.txt render.txt synth.wav fingering-score.txt fingering-check.txt fingering-lint.txt theory.txt index.txt keys-demo.txt keys-sample.txt hands-guitar.txt hands-keys.txt"

capture() {
  local out=$ROOT/$1
  rm -rf "$out"; mkdir -p "$out"
  # (A capture of a build that failed would be the last build's: stop.)
  if ! dotnet build -c Release RiffRind.slnx > "$out/build.log" 2>&1; then
    grep -E " error " "$out/build.log" | sort -u | head -5
    echo "the build failed: nothing captured"; rm -rf "$out"; exit 1
  fi
  local takes="dotnet run -c Release --no-build --project tools/RiffRind.Takes --"
  local shots="dotnet run -c Release --no-build --project tools/RiffRind.Shots --"
  sed "s#^#$SONGS/#" tools/prove-songs.txt > "$out/songs.txt"
  $takes --dump "$out/songs.txt" lessons > "$out/dump.txt" 2> "$out/dump.err"
  $takes --fingering "$HURRICANE" --score > "$out/fingering-score.txt" 2>&1
  $takes --fingering "$HURRICANE" --check > "$out/fingering-check.txt" 2>&1
  $takes --fingering "$HURRICANE" --lint --list > "$out/fingering-lint.txt" 2>&1
  $takes --theory "$HURRICANE" --progressions > "$out/theory.txt" 2>&1
  # (The Learn index's facts of the first 150 songs, as one hash: what a change to the theory must leave alone.)
  $takes --index "$SONGS" 150 2>&1 | grep '^facts' > "$out/index.txt"
  $takes --synth "$HURRICANE" "$out/synth.wav" --from 30 --to 50 > "$out/synth.txt" 2>&1
  $takes --keys demo --fingering --list > "$out/keys-demo.txt" 2>&1
  $takes --keys --sample tools/keys-fingering-sample.txt --fingering > "$out/keys-sample.txt" 2>&1
  dotnet run -c Release --no-build --project tools/RiffRind.Bench -- render > "$out/render.txt" 2>&1
  # (Every text key a screen asks for by name is in a string table: this must stay empty.)
  comm -23 <(grep -rhoE '\bT\("[A-Za-z0-9._-]+"' src/RiffRind.App | sed -E 's/T\("//; s/"$//' | grep -v '\.$' | sort -u) \
    <(grep -hoE '^\s*\["[A-Za-z0-9._-]+"\]' src/RiffRind.App/Screens/Texts.cs src/RiffRind.Ui/Strings.cs | sed -E 's/.*\["//; s/"\]//' | sort -u) > "$out/texts-missing.txt"
  [ -s "$out/texts-missing.txt" ] && echo "TEXT KEYS MISSING: $(tr '\n' ' ' < "$out/texts-missing.txt")"
  if [ -n "${QUICK:-}" ]; then echo "captured $out without pictures (QUICK)"; return; fi
  $shots "$out/shots" > "$out/shots.log" 2>&1
  $shots "$out/shots" --only learn > "$out/shots-learn.log" 2>&1
  $shots "$out/shots" --only keys > "$out/shots-keys.log" 2>&1
  # The drawn hands measured frame by frame (off-place fingertips must stay 0); the line with this machine's speed left out.
  $shots --song "$HURRICANE" --check 2>&1 | grep -v "ms to draw" > "$out/hands-guitar.txt"
  $shots --only keys --check 2>&1 | grep -v "ms to draw" > "$out/hands-keys.txt"
  grep -h "drawn outside" "$out/hands-guitar.txt" "$out/hands-keys.txt"
  (cd "$out" && find shots -type f -name '*.png' | sort | xargs sha256sum > stills.sha)
  echo "captured $out: $(find "$out/shots" -name '*.png' | wc -l) stills, $(wc -l < "$out/dump.txt") dump lines"
}

compare_to() {
  local a=$ROOT/$1 b=$ROOT/${2:-before} n=0 t=0 d
  for f in $TEXTS; do
    if [ ! -f "$a/$f" ]; then echo "not captured $f"; continue; fi
    cmp -s "$b/$f" "$a/$f" && echo "same $f" || echo "DIFF $f"
  done
  if [ ! -d "$a/shots" ]; then echo "stills: not captured"; return; fi
  for f in $(cd "$b" && find shots -name '*.png' | sort); do
    t=$((t+1))
    if [ ! -f "$a/$f" ]; then echo "missing $f"; n=$((n+1)); continue; fi
    cmp -s "$b/$f" "$a/$f" && continue
    d=$(compare -metric AE -fuzz 1% "$b/$f" "$a/$f" /dev/null 2>&1 | awk '{print int($1)}')
    [ "$d" != "0" ] && { echo "changed $f: $d pixels"; n=$((n+1)); }
  done
  echo "stills: $n of $t changed; $(cd "$a" && find shots -name '*.png' | wc -l) drawn"
}

case "${1:-}" in
  capture) capture "${2:?name}" ;;
  compare) compare_to "${2:?name}" "${3:-before}" ;;
  *) sed -n 2,10p "$0" ;;
esac
