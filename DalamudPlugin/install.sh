#!/usr/bin/env bash
set -euo pipefail
source_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
target_dir="$(cd "$source_dir/../../../Dalamud/plugins/AetherGotchi" && pwd)"
cp "$source_dir"/*.cs "$source_dir"/*.csproj "$source_dir"/*.json "$source_dir"/NuGet.Config "$source_dir"/README.md "$target_dir"/
mkdir -p "$target_dir/Assets"
cp -r "$source_dir/Assets/." "$target_dir/Assets/"
dotnet build "$target_dir/AetherGotchi.csproj" -c Debug
printf 'AetherGotchi copied to %s\n' "$target_dir"
