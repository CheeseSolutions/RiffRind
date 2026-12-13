#!/usr/bin/env bash
# Builds the C test plugins into $1 (default: ./out). Linux/gcc; used by the native plugin host tests. On Windows the
# test project runs the same commands with MinGW's gcc (RiffRind.Audio.PluginFormats.Tests.csproj).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
out="${1:-$here/out}"
mkdir -p "$out"
inc="$here/../../third_party"
gcc -std=c11 -O1 -Wall -Wextra -Werror -fPIC -shared -fvisibility=hidden -I"$inc/clap/include" -o "$out/test-gain.clap" "$here/clap_test.c"
if [ -f "$here/vst3_test.c" ]; then
    mkdir -p "$out/test-gain.vst3/Contents/x86_64-linux"
    gcc -std=c11 -O1 -Wall -Wextra -Werror -Wno-unused-parameter -fPIC -shared -fvisibility=hidden -I"$inc/vst3_c_api" -o "$out/test-gain.vst3/Contents/x86_64-linux/test-gain.so" "$here/vst3_test.c"
fi
