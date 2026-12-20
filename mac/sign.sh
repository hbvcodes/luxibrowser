#!/bin/bash
# Sourced by build.sh only for Developer ID builds.
: "${MAC_CERT_P12_BASE64:?Missing Developer ID Application certificate}"
: "${MAC_CERT_PASSWORD:?Missing certificate password}"
: "${APPLE_TEAM_ID:?Missing Apple Team ID}"
: "${APPLE_ID:?Missing Apple ID}"
: "${APPLE_APP_PASSWORD:?Missing app-specific password}"
umask 077
keychain="$out/luxi.keychain-db"
password=$(openssl rand -hex 32)
security create-keychain -p "$password" "$keychain"
trap 'security delete-keychain "$keychain" || true; rm -f "$out/identity.p12"' EXIT
security unlock-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 7200 "$keychain"
printf '%s' "$MAC_CERT_P12_BASE64" | base64 -D > "$out/identity.p12"
security import "$out/identity.p12" -k "$keychain" -P "$MAC_CERT_PASSWORD" -T /usr/bin/codesign
rm -f "$out/identity.p12"
security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$password" "$keychain" >/dev/null
identity=$(security find-identity -v -p codesigning "$keychain" | awk -v team="($APPLE_TEAM_ID)" '/Developer ID Application:/ && index($0,team){print $2}')
[[ "$identity" =~ ^[A-F0-9a-f]{40}$ ]] || { echo "Expected one valid Developer ID Application identity for this team"; exit 1; }
xcrun notarytool store-credentials luxi --keychain "$keychain" --apple-id "$APPLE_ID" --team-id "$APPLE_TEAM_ID" --password "$APPLE_APP_PASSWORD"
unset MAC_CERT_P12_BASE64 MAC_CERT_PASSWORD APPLE_APP_PASSWORD APPLE_ID password
sign_code(){
  codesign --force --options runtime --timestamp --keychain "$keychain" --sign "$identity" "$@"
}
notarize(){
  xcrun notarytool submit "$1" --keychain "$keychain" --keychain-profile luxi --wait --timeout 25m --output-format json > "$out/notary.json"
  if [[ $(plutil -extract status raw "$out/notary.json") != Accepted ]]; then
    cat "$out/notary.json"
    exit 1
  fi
  xcrun stapler staple "$2"
  xcrun stapler validate "$2"
}
# Sign embedded binaries and nested bundles before signing the parent.
printf '%s' "$APPLE_TEAM_ID" > "$res/app/team.txt"
while IFS= read -r -d '' file; do
  if file -b "$file" | grep -q 'Mach-O'; then sign_code "$file"; fi
done < <(find "$app/Contents" -type f -print0)
while IFS= read -r -d '' bundle; do
  case "$bundle" in
    *.app) sign_code --entitlements mac/entitlements.plist "$bundle" ;;
    *) sign_code "$bundle" ;;
  esac
done < <(find "$app/Contents" -depth \( -name '*.app' -o -name '*.framework' -o -name '*.xpc' \) -type d -print0)
sign_code --entitlements mac/entitlements.plist "$app"
codesign --verify --deep --strict "$app"
ditto -c -k --keepParent "$app" "$out/Luxi.zip"
notarize "$out/Luxi.zip" "$app"
spctl --assess --type execute --verbose=4 "$app"
