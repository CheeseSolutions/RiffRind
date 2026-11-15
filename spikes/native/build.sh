#!/usr/bin/env bash
# Builds native helpers for the spikes. miniaudio (public domain / MIT-0) is downloaded, not committed.
set -euo pipefail
cd "$(dirname "$0")"
MA_VERSION=0.11.22
mkdir -p third_party/miniaudio build
if [ ! -f third_party/miniaudio/miniaudio.h ]; then
  curl -sfL -o third_party/miniaudio/miniaudio.h "https://raw.githubusercontent.com/mackron/miniaudio/${MA_VERSION}/miniaudio.h"
fi
gcc -O2 -shared -fPIC -o build/libfbma.so ma_probe.c -lpthread -lm -ldl
echo "built $(pwd)/build/libfbma.so"
