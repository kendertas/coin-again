#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
[[ $(uname -s) == Linux ]] || { echo "Run on Ubuntu Desktop." >&2; exit 1; }
command -v dotnet >/dev/null && dotnet --list-sdks | grep -Eq '^10\.' || { echo ".NET SDK 10 required. See README-Ubuntu.md." >&2; exit 1; }
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
dotnet publish CoinAgain.Ubuntu.csproj -c Release --no-self-contained -o "$stage"
python3 tests/test_engine.py "$stage/CoinAgain.Ubuntu.dll"
bash install.sh "$stage"
