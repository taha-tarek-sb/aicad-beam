#!/usr/bin/env bash
# Build the single-file Windows exe (self-contained, trimmed, compressed).
# The AutoCAD adapter still needs AiCad.Core on netstandard2.0, and trimming refuses that
# target, so this script switches Core to net8.0 for the publish and restores it afterwards.
set -euo pipefail
cd "$(dirname "$0")/.."
CORE=src/AiCad.Core/AiCad.Core.csproj
BAK=$(mktemp)
cp "$CORE" "$BAK"
restore() { cp "$BAK" "$CORE"; rm -f "$BAK"; }
trap restore EXIT
python3 - "$CORE" <<'PY'
import sys
p = sys.argv[1]
s = open(p, encoding='utf-8').read()
s = s.replace('<TargetFrameworks>netstandard2.0;net8.0</TargetFrameworks>', '<TargetFramework>net8.0</TargetFramework>')
open(p, 'w', encoding='utf-8').write(s)
PY
dotnet publish src/AiCad.Cli/AiCad.Cli.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true \
  -o publish/win
ls -la publish/win/aicad.exe
