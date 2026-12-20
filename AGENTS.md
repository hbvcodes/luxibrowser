# Luxi development

Keep all new test releases in the private tester repository. Never publish a test installer or updater on the public source repository. See TESTING.md for the tester channel and signed release requirements.

New features and fixes must cover both Windows and macOS. Keep browser UI, copy, theme, account data formats and web integrations shared. Windows host code lives in the root WPF project. The macOS host is under `mac/`. For OS-specific capabilities implement the matching native behavior where supported and document gaps explicitly.

- Run the isolated Windows smoke test, JavaScript checks and the macOS workflow for Apple Silicon and Intel. Add cross-platform regression tests for new behavior.
- Keep the installed desktop app and personal profile untouched during release testing.
- Keep the Windows project, installer and mac/package.json versions aligned. Publish each beta as a GitHub prerelease with luxibrowsersetup.exe, luxi-update-win-x64.zip, Luxi-arm64.dmg, Luxi-x64.dmg and LuxiAccount.html. Verify uploaded hashes before publishing. Keep stable and beta update channels separate.
- Update the cumulative in-app release list, README, LUXI.md and release notes. Distinguish tested features from platform limitations.
