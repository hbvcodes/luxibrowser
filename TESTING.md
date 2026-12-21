# Testing Luxi desktop

## Public beta migration

Versions 0.1.10 and 0.1.11 have public rebuilds. Keep the old tester feed pinned to the public 0.1.12 patch so previous testers can migrate. Future private tests need a separate feed. Only builds compiled with LuxiPrivateTest enabled use tester updates.

## Historical private distribution

Use the private tester repository for releases. Leave the public release feed unchanged. Windows testers need the private installer once. After that, Check for updates reads only the private manifest, requests temporary download links, verifies package size and SHA-256 and stages the matching platform update. No tester needs a GitHub token or account. The shared reader capability is recoverable by anyone with the installer. It cannot publish updates. There is no per-tester revocation. Rotate it by issuing a new installer if leaked.

1. Keep the local reader and publisher keys out of Git. The local files under `dist/private-0110` are ignored. Preserve them privately. Do not commit plaintext keys, decrypted installers or logs containing signed URLs.
2. Deploy the `luxi-updates` function with the two placeholder hashes replaced by the SHA-256 hex digests of the matching 64-character access keys. It authenticates requests itself. The runtime service key stays on Supabase. Never put publisher access in a browser build.
3. Use `build.ps1 -PrivateTest` for Windows. Place luxibrowsersetup.exe, luxi-update-win-x64.zip and LuxiAccount.html in the versioned directory, for example `dist/private-0111` for 0.1.11. Keep the keys in their original directory.
4. Stage all three assets on a prerelease draft in the private repository. Verify every digest. Run `node tools/publish-test-feed.cjs` to mirror the Windows patch and switch the current manifest. Verify the download before publishing. Monitor storage and egress on the free plan.
5. Test updates against disposable copies. Never patch the working desktop profile for a release check.
