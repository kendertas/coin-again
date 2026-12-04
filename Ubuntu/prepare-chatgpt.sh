#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
node -e 'if(Number(process.versions.node.split(".")[0])<24)process.exit(1)' || { echo "Node.js 24+ and npm required"; exit 1; }
commit=0a36fefeb913055c8c7a1a29b63d82b96b2e841a
dest="$HOME/.local/share/coin-again/app/ChatGPT"
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
curl -fsSL "https://codeload.github.com/openai/sign-in-with-chatgpt-devkit/tar.gz/$commit" -o "$scratch/sdk.tgz"
mkdir -p "$scratch/sdk" "$dest"
tar xzf "$scratch/sdk.tgz" -C "$scratch/sdk" --strip-components=1
cp ../ChatGPT/bridge.ts "$scratch/bridge.ts"
(cd "$scratch/sdk" && npm ci --no-audit --no-fund)
"$scratch/sdk/node_modules/.bin/esbuild" "$scratch/bridge.ts" --bundle --platform=node --format=cjs --target=node24 --outfile="$dest/bridge.cjs"
cp "$scratch/sdk/LICENSE" "$scratch/sdk/THIRD_PARTY_NOTICES.md" "$dest/"
ln -sfn "$(command -v node)" "$dest/node"
