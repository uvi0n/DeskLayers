#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
out="${1:-macOS/dist}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
app="$out/Slot.app"
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
contents="$app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources" "$stage/Slot.iconset"
cp macOS/Info.plist "$contents/Info.plist"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" branding/Slot.png --out "$stage/Slot.iconset/icon_${size}x${size}.png" >/dev/null
  sips -z "$((size*2))" "$((size*2))" branding/Slot.png --out "$stage/Slot.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$stage/Slot.iconset" -o "$contents/Resources/Slot.icns"
sdk="$(xcrun --sdk macosx --show-sdk-path)"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -parse-as-library -O -sdk "$sdk" -target "$arch-apple-macosx13.0" macOS/Sources/*.swift -o "$stage/Slot-$arch"
done
lipo -create "$stage/Slot-arm64" "$stage/Slot-x86_64" -output "$contents/MacOS/Slot"
plutil -lint "$contents/Info.plist"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
lipo "$contents/MacOS/Slot" -verify_arch arm64 x86_64
"$contents/MacOS/Slot" --self-test
"$contents/MacOS/Slot" --window-test
rm -f -- "$out/Slot-macOS-0.1.0-preview.zip"
ditto -c -k --keepParent "$app" "$out/Slot-macOS-0.1.0-preview.zip"
ditto -x -k "$out/Slot-macOS-0.1.0-preview.zip" "$stage/recheck"
codesign --verify --deep --strict "$stage/recheck/Slot.app"
"$stage/recheck/Slot.app/Contents/MacOS/Slot" --self-test
"$stage/recheck/Slot.app/Contents/MacOS/Slot" --startup-test
(cd "$out" && shasum -a 256 Slot-macOS-0.1.0-preview.zip > SHA256SUMS-macOS.txt)
