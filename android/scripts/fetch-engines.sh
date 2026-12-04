#!/usr/bin/env bash
# Puts the phone's engines (llama.cpp and whisper.cpp, built by the android-engines workflow) into
# app/src/main/jniLibs as lib*.so so the APK carries them. Usage: fetch-engines.sh [abi...]
set -euo pipefail
cd "$(dirname "$0")/.."
tag="${ENGINES_TAG:-models-android-1.0.0}"
url="https://github.com/seemoova-source/rawnaq/releases/download/$tag"
for abi in "${@:-arm64-v8a x86_64}"; do
  for abi in $abi; do
    mkdir -p "app/src/main/jniLibs/$abi"
    curl -sfL -o "app/src/main/jniLibs/$abi/libllama_server.so" "$url/libllama-server-$abi.so"
    curl -sfL -o "app/src/main/jniLibs/$abi/libwhisper_server.so" "$url/libwhisper-server-$abi.so"
    ls -l "app/src/main/jniLibs/$abi"
  done
done
