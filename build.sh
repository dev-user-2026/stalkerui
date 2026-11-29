#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

CONFIG="Debug"
NO_RUN=0
for arg in "$@"; do
  case "$arg" in
    --no-run) NO_RUN=1 ;;
    Release|Debug) CONFIG="$arg" ;;
  esac
done

if command -v xmllint >/dev/null 2>&1; then
  find "$ROOT/src" -name "*.axaml" -exec xmllint --noout {} +
fi

pkill -f "StalkerUI" >/dev/null 2>&1 || true

dotnet build "$ROOT/src/StalkerUI.Desktop/StalkerUI.Desktop.csproj" -c "$CONFIG"

echo "Build erfolgreich ($CONFIG)."
if [ "$NO_RUN" -eq 0 ]; then
  OUT_DIR="$ROOT/src/StalkerUI.Desktop/bin/$CONFIG/net10.0"
  cd "$OUT_DIR"
  exec "./StalkerUI"
fi