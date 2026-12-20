#!/bin/zsh
# Builds the Godot C# project and runs core unit tests.
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DOTNET="${DOTNET:-/usr/local/share/dotnet/dotnet}"
"$DOTNET" build "$ROOT/game/godot/hookt/hookt.csproj" --nologo -v q
"$DOTNET" test "$ROOT/game/tests/Hookt.Core.Tests.csproj" --nologo -v q
