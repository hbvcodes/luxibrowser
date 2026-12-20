# Luxi development

Luxi targets Windows x64. Keep the installed desktop app and personal profile untouched during release testing.

- Run the isolated Windows smoke test and JavaScript checks. Add regression tests for new behavior.
- Keep the Windows project and installer versions aligned. Publish test releases only to the private tester repository. Never publish tester assets on the public source repository.
- Attach luxibrowsersetup.exe, luxi-update-win-x64.zip and LuxiAccount.html to the matching private GitHub prerelease. Verify uploaded hashes before publishing. Keep stable, public beta and private tester channels separate.
- Update the cumulative in-app release list, README, LUXI.md and release notes. See TESTING.md for distribution.
