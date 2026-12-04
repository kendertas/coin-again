#!/usr/bin/env bash
set -euo pipefail
case "$(uname -m)" in
  x86_64) arch=x64; runtime=bfd3da4c02d8ef0df39c4a136a91c8f407f30076fa204a8ad743d27f64c06863 ;;
  aarch64) arch=arm64; runtime=a05b95cb603e8a6c2e2b03f7bca881699497d4342c8052edf68b0653a0fe4572 ;;
  *) echo "Unsupported llama.cpp binary architecture" >&2; exit 1 ;;
esac
dest="$HOME/.local/share/coin-again/app/MarketAI"
cache=$(mktemp -d)
trap 'rm -rf -- "$cache"' EXIT
tag=b12986
model="https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/9217f5db79a29953eb74d5343926648285ec7e67"
cd "$cache"
curl -fLsS --retry 2 "https://github.com/ggml-org/llama.cpp/releases/download/$tag/llama-$tag-bin-ubuntu-$arch.tar.gz" -o runtime.tgz
echo "$runtime  runtime.tgz" | sha256sum -c -
mkdir unpack
tar xzf runtime.tgz -C unpack
exe=$(find unpack -name llama-completion -print -quit)
test -n "$exe"
"$exe" --version
curl -fLsS --retry 2 "$model/qwen2.5-0.5b-instruct-q4_k_m.gguf" -o model.gguf
echo "74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db  model.gguf" | sha256sum -c -
mkdir -p "$dest"
cp -a "$(dirname "$exe")/." "$dest/"
cp model.gguf "$dest/"
curl -fLsS "$model/LICENSE" -o "$dest/LICENSE-Qwen"
