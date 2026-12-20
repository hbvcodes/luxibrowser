# Testing Luxi desktop

## Private distribution

Use the private tester repository for releases. Leave the public release feed unchanged. The Mac and Windows testers need the private installer once. After that, Check for updates reads only the private manifest, requests temporary download links, verifies package size and SHA-256 and stages the matching platform update. No tester needs a GitHub token or account. The shared reader capability is recoverable by anyone with the installer. It cannot publish updates. There is no per-tester revocation. Rotate it by issuing a new installer if leaked.

1. Keep the local reader, publisher and age decryption keys out of Git. The local files under `dist/private-0110` are ignored. Preserve them privately. Do not commit plaintext keys, decrypted installers or logs containing signed URLs.
2. Deploy the `luxi-updates` function with the two placeholder hashes replaced by the SHA-256 hex digests of the matching 64-character access keys. It authenticates requests itself. The runtime service key stays on Supabase. Never put publisher access in a browser build.
3. Use `build.ps1 -PrivateTest` for Windows. The Mac test workflow takes the same read-only capability from the Actions secret LUXI_TEST_ACCESS. Set LUXI_TEST_RECIPIENT to an age public recipient for encrypted transfer. The corresponding age identity must stay with the maintainer.
4. Verify the workflow run and compare each decrypted DMG hash to the build log. Place the two DMGs and Windows patch in `dist/private-0110`. Stage all five assets on a prerelease draft in the private repository. Verify every digest. Run `node tools/publish-test-feed.cjs` to mirror only the three updater packages and switch the current manifest. Verify the downloads before publishing. Monitor storage and egress on the free plan. Retire unused versions through the Storage API before exceeding the quota.
5. Test both update paths against disposable copies. Never patch the working desktop profile for a release check.

## Apple distribution

The macOS workflow's release option requires the main branch and the following GitHub Actions secrets. MAC_CERT_P12_BASE64 is an exported Developer ID Application identity with its private key. MAC_CERT_PASSWORD protects that export. APPLE_TEAM_ID, APPLE_ID and APPLE_APP_PASSWORD identify the enrolled team and its app-specific credential. Use a protected signing environment for distribution. The workflow signs nested components, submits the app and disk image separately, staples tickets and assesses both with Gatekeeper. This path needs real Apple credentials and remains unverified until that run succeeds. See [Apple’s notarization guide](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution).
