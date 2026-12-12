#!/usr/bin/env bash
# Builds a plugin project and installs it into RiffRind's plugin folder. A running RiffRind reloads it
# (hot reload): edit, run this again, listen. Usage: install-plugin.sh [project folder] (default: the sample).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
project="${1:-$here/RiffRind.SamplePlugins}"
project="$(cd "$project" && pwd)"
name="$(basename "$project")"
plugins="${XDG_DATA_HOME:-$HOME/.local/share}/CheeseHub/RiffRind/plugins"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT

dotnet build "$project" -c Release -o "$out" --nologo -v q
mkdir -p "$plugins/$name"
# The host provides the SDK; everything else (the plugin, its pdb, its dependencies) goes in.
for f in "$out"/*.dll "$out"/*.pdb "$out"/*.deps.json; do
    [ -e "$f" ] || continue
    case "$(basename "$f")" in RiffRind.Sdk.*) continue ;; esac
    # Copy then rename: the app never sees a half-written file.
    cp "$f" "$plugins/$name/.$(basename "$f").tmp"
    mv -f "$plugins/$name/.$(basename "$f").tmp" "$plugins/$name/$(basename "$f")"
done
echo "Installed $name into $plugins/$name"
