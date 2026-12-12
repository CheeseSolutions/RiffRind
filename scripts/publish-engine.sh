#!/usr/bin/env bash
# Publishes the isolated NativeAOT engine (ADR 0001) to artifacts/engine/<rid>/.
# The app copies it next to itself on build if it exists; otherwise the app falls back to the in-process engine.
set -euo pipefail
cd "$(dirname "$0")/.."
case "$(uname -s)-$(uname -m)" in
  Linux-x86_64) rid=linux-x64 ;;
  Linux-aarch64) rid=linux-arm64 ;;
  Darwin-arm64) rid=osx-arm64 ;;
  Darwin-x86_64) rid=osx-x64 ;;
  *) rid=win-x64 ;;
esac
dotnet publish src/RiffRind.Audio.Engine.Native -c Release -r "$rid" -o "artifacts/engine/$rid" -v q -nologo
ls -l artifacts/engine/$rid/
