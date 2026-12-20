#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
arch=$(uname -m)
if [[ $arch == arm64 ]]; then
  sha=4b70082b29acbb746d1a0d4f20290ca7f988f2c07a29a2082b2b3b88bac79b1e
else
  arch=x64
  sha=5f24b6b10fdc4c40ca1ff4927cc4f7f29a3743f63230a4970d10c282f5b8ab2f
fi
ver=$(node -p "require('./mac/package.json').version.split('-')[0]")
out=$(mktemp -d)
curl --retry 3 -fsSL "https://github.com/electron/electron/releases/download/v45.8.2/electron-v45.8.2-darwin-$arch.zip" -o "$out/runtime.zip"
echo "$sha  $out/runtime.zip" | shasum -a 256 -c -
ditto -xk "$out/runtime.zip" "$out"
mkdir "$out/volume"
app="$out/volume/Luxi.app"
mv "$out/Electron.app" "$app"
res="$app/Contents/Resources"
mkdir "$res/app"
cp mac/*.js mac/*.json mac/install.sh "$res/app"
if [[ -n ${LUXI_TEST_ACCESS:-} && $1 == --test ]]; then
  [[ $LUXI_TEST_ACCESS =~ ^[a-fA-F0-9]{64}$ ]]
  printf '%s' "$LUXI_TEST_ACCESS" > "$res/app/tester.key"
  unset LUXI_TEST_ACCESS
fi
{
  cat mac/site.js
  echo "document.addEventListener('DOMContentLoaded',()=>{"
  cat PageIntegration.js
  echo "},{once:true})"
} > "$res/app/site.js"
dotnet publish mac/store -c Release -r "osx-$arch" -o "$out/store"
cp "$out/store/LuxiStore" "$res/app/"
codesign --force --sign - "$res/app/LuxiStore"
cp -R Assets/Chrome "$res/app/"
cp "$out/LICENSE" "$res/app/LICENSE.electron"
cp "$out/LICENSES.chromium.html" "$res/app/" || test -f "$res/LICENSES.chromium.html"
mv "$app/Contents/MacOS/Electron" "$app/Contents/MacOS/Luxi"
plist="$app/Contents/Info.plist"
setkey(){ plutil -replace "$1" -string "$2" "$plist"; }
setkey CFBundleIdentifier dev.hsbweb.luxi.beta
setkey CFBundleName Luxi
setkey CFBundleDisplayName Luxi
setkey CFBundleExecutable Luxi
setkey CFBundleShortVersionString "$ver"
setkey CFBundleVersion "$ver"
setkey CFBundleIconFile Luxi.icns
setkey NSCameraUsageDescription 'Luxi uses your camera only for sites you allow.'
setkey NSMicrophoneUsageDescription 'Luxi uses your microphone only for sites you allow.'
setkey NSLocationUsageDescription 'Luxi shares location with sites you allow.'
plutil -replace CFBundleURLTypes -json '[{"CFBundleURLName":"Web","CFBundleURLSchemes":["http","https"],"CFBundleTypeRole":"Viewer"}]' "$plist"
mkdir "$out/Luxi.iconset"
sips -s format png Assets/Luxi.ico --out "$out/icon.png"
for n in 16 32 128 256 512; do
  sips -z $n $n "$out/icon.png" --out "$out/Luxi.iconset/icon_${n}x$n.png" >/dev/null
  sips -z $((n*2)) $((n*2)) "$out/icon.png" --out "$out/Luxi.iconset/icon_${n}x$n@2x.png" >/dev/null
done
iconutil -c icns "$out/Luxi.iconset" -o "$res/Luxi.icns"
case "${1:-}" in
  --test) codesign --force --deep --sign - "$app" ;;
  --release) source mac/sign.sh ;;
  *) echo 'Specify --test or --release'; exit 1 ;;
esac
codesign --verify --deep --strict "$app"
"$app/Contents/MacOS/Luxi" --luxi-smoke
ln -s /Applications "$out/volume/Applications"
hdiutil create -fs HFS+ -volname "Luxi Beta" -srcfolder "$out/volume" -format UDZO "Luxi-$arch.dmg"
hdiutil verify "Luxi-$arch.dmg"
if [[ $1 == --release ]]; then
  codesign --force --timestamp --keychain "$keychain" --sign "$identity" "Luxi-$arch.dmg"
  notarize "Luxi-$arch.dmg" "Luxi-$arch.dmg"
  spctl --assess --type open --context context:primary-signature --verbose=4 "Luxi-$arch.dmg"
fi
mkdir "$out/test"
node mac/check-update.js "$out/test" "$PWD/Luxi-$arch.dmg"
if [[ $1 == --test ]]; then mv "Luxi-$arch.dmg" "TEST-ONLY-$arch.dmg"; fi
