#!/usr/bin/env bash
# Screening ladder for option A (all managed). Each run records 60 s after warm-up.
set -u
cd "$(dirname "$0")/.."
B=bin/Release/net10.0/S1.GcStress
D=${DURATION:-60}
W=${WORK:-500}
run() { local label=$1; shift; echo "=== $label"; "$@" --mute --duration "$D" --report 30 --work "$W" --label "$label" | tail -16; }
run A0-idle            $B
run A1-alloc1          $B --alloc 1
run A2-alloc2-heap512  $B --alloc 2 --heap-mb 512
DOTNET_GCgen0size=0x10000000 run A3-alloc2-heap512-sll-gen0-256M $B --alloc 2 --heap-mb 512 --latency-mode SustainedLowLatency
DOTNET_GCgen0size=0x10000000 run A4-alloc1-sll-gen0-256M $B --alloc 1 --latency-mode SustainedLowLatency
run A5-frames64-alloc1 $B --frames 64 --alloc 1
