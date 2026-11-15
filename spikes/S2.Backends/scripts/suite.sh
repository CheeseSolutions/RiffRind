#!/usr/bin/env bash
# S2 scheduling/latency probes on the ATR2100x (same-clock in/out), muted pass-through.
# Also captures the S6 software latency report while each quantum is live.
set -u
cd "$(dirname "$0")/.."
B=bin/Release/net10.0/S2.Backends
R=../S6.Latency/bin/Release/net10.0/S6.Latency
D=${DURATION:-30}
probe() { echo "=== $*"; "$B" --mute --duration "$D" "$@" | sed -n '/^## S2/,$p'; }
for f in 128 64; do
  for b in jack pipewire; do
    "$B" --mute --duration "$D" --backend $b --frames $f > /tmp/s2-$$.log 2>&1 &
    pid=$!
    sleep 6; echo "=== S6 software report while $b @ $f is running"; "$R" report
    wait $pid; echo "=== $b $f"; sed -n '/^## S2/,$p' /tmp/s2-$$.log
  done
done
probe --backend ma-jack --frames 128 --ma-capture "" --ma-playback ""
probe --backend ma-pulse --frames 128
probe --backend ma-pulse --frames 64
probe --backend ma-alsa --frames 128 --ma-capture "PipeWire Sound" --ma-playback "PipeWire Sound"
rm -f /tmp/s2-$$.log
