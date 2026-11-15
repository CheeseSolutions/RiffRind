#!/usr/bin/env bash
# Option A (managed) vs option B (isolated NativeAOT engine) under realistic and extreme GC stress.
# Each run records $DURATION s (default 60) after a 3 s warm-up. Results land in ../results/.
set -u
cd "$(dirname "$0")/.."
B=bin/Release/net10.0/S1.GcStress
D=${DURATION:-60}
W=${WORK:-500}
run() { local label=$1; shift; echo "=== $label"; "$@" --mute --duration "$D" --report 30 --work "$W" --label "$label" | grep -E 'xruns|Late|Entry delay|End offset|Host GCs'; }
run G1-managed-game10           $B --game-alloc 10
run G2-managed-game100          $B --game-alloc 100
run G3-managed-game100-heap512  $B --game-alloc 100 --heap-mb 512
DOTNET_GCgen0size=0x10000000 run G4-managed-game100-sll-gen0-256M $B --game-alloc 100 --latency-mode SustainedLowLatency
run B1-native-game100-heap512   $B --engine native --game-alloc 100 --heap-mb 512
run B2-native-full-stress       $B --engine native --full-stress
run B3-native-full-stress-64    $B --engine native --full-stress --frames 64
