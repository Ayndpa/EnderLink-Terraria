#!/bin/sh
# Builds the macOS bridge for the tModLoader mod: out/mac/enderlink-bridge (universal arm64 + x86_64) plus the EOS SDK's
# dylib next to it. Run on macOS from the repo root: sh native/build-mac.sh [path to the EOS SDK]
# (build.ps1 -MacHost user@mac copies the sources over and runs this for you.)
set -e
SDK=${1:-third_party/eos/SDK}
OUT=out/mac
mkdir -p "$OUT"
[ -f "$SDK/Include/eos_sdk.h" ] || { echo "EOS SDK missing: unzip the EOS C SDK so that $SDK/Include exists"; exit 1; }

# The SDK's dylib has an @rpath install name: ship it next to the bridge and load it from @executable_path.
# Minimum macOS 12: what tModLoader's .NET 8 needs anyway (older targets also make libc++ warn).
# -Werror=unguarded-availability: fail instead of shipping a binary that will not start on old macOS.
clang++ -std=c++17 -O2 -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 \
  -Werror=unguarded-availability -Werror=unguarded-availability-new \
  -Wall -Wno-unused-function -Wno-deprecated-declarations \
  -I"$SDK/Include" native/src/*.cpp -o "$OUT/enderlink-bridge" \
  "$SDK/Bin/libEOSSDK-Mac-Shipping.dylib" -framework CoreFoundation -Wl,-rpath,@executable_path
cp "$SDK/Bin/libEOSSDK-Mac-Shipping.dylib" "$OUT/"
# arm64 refuses to run unsigned code; an ad-hoc signature is enough for a file the game writes itself
codesign --force -s - "$OUT/enderlink-bridge"
lipo -info "$OUT/enderlink-bridge"
otool -L "$OUT/enderlink-bridge"
