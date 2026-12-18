#!/bin/bash
# sims-online: builds the Android APK.
#   1. publishes the Linux client to collect the merged Content/ folder the game expects,
#   2. packs Content/ + version.json into Assets/content.zip,
#   3. builds a signed release APK.
# Usage: build-apk.sh <version.json> <out-dir>
# Signing: ANDROID_KEYSTORE (path), ANDROID_KEYSTORE_PASS, ANDROID_KEY_ALIAS; without them a debug key is used.
set -euo pipefail
VERSION_JSON=$(realpath "$1")
OUT=$(realpath -m "$2")
HERE=$(cd "$(dirname "$0")" && pwd)
TSOCLIENT=$(dirname "$HERE")
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

dotnet publish "$TSOCLIENT/FSO.Unix" -c Release -r linux-x64 --self-contained -o "$WORK/linux" -v q -nologo
mkdir -p "$WORK/pack" "$HERE/Assets"
cp -r "$WORK/linux/Content" "$WORK/pack/Content"
cp "$VERSION_JSON" "$WORK/pack/version.json"
# desktop GL effects -> GLSL ES compatible (see patch-gles-shaders.py)
python3 -I "$HERE/patch-gles-shaders.py" "$WORK/pack/Content/OGL/Effects"
rm -f "$HERE/Assets/content.zip"
(cd "$WORK/pack" && zip -q -r -9 "$HERE/Assets/content.zip" Content version.json)
ls -l "$HERE/Assets/content.zip"

SIGN=()
if [ -n "${ANDROID_KEYSTORE:-}" ]; then
  SIGN=(-p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$ANDROID_KEYSTORE" "-p:AndroidSigningKeyAlias=$ANDROID_KEY_ALIAS"
        "-p:AndroidSigningKeyPass=env:ANDROID_KEYSTORE_PASS" "-p:AndroidSigningStorePass=env:ANDROID_KEYSTORE_PASS")
fi
dotnet publish "$HERE/FSO.Android.csproj" -c Release -f net9.0-android -o "$WORK/apk" -nologo "${SIGN[@]}"
mkdir -p "$OUT"
cp "$WORK"/apk/*-Signed.apk "$OUT/"
ls -l "$OUT"
