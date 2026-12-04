# Luxi Browser

Luxi Beta 0.0.8 is a dark Windows desktop browser built in C# and WPF with the WebView2 Evergreen Runtime. Its Stitch-based HTML interface, icons and fonts are bundled locally. The address bar and Speed Dial use Google by default.

## Extensions

Open **Browser menu → Extensions** or enter `luxi://extensions`. Use **Add extension** with a Chrome Web Store link or ID, or **Add to Luxi** on a listing. Luxi verifies the package signatures and asks for permission to install.

Use **Manage extensions** to open controls or sidebars, enable, disable, or remove an extension. You can also import from Chrome or load an unpacked folder. Compatibility depends on the APIs each extension needs.

Use the puzzle-piece button on the toolbar to open installed extensions in a popup. Click outside the popup or press **Esc** to dismiss it.

## Passwords and passkeys

Open **Browser menu → Passwords and passkeys** to control password saving, delete saved passwords from the current Luxi profile, or open Windows passkey settings. Regular tabs use WebView2’s native save prompts and autofill. Private tabs disable password saving. Sites that offer passkeys use the operating system’s authenticator flow, with Windows Hello or another available provider. The selected provider stores the passkey.

Luxi includes Speed Dial, bookmarks and history, workspaces, horizontal and vertical tabs, Split View and Quick Compare, downloads, private windows, reader view, a reading list, session snapshots, and keyboard tab search. Middle-click a tab to close it. Press **Ctrl+Shift+P** for the command palette or **Ctrl+Shift+M** for the performance panel.

Open **Downloads** with **Ctrl+J** or at `luxi://downloads`. Luxi keeps regular download history across restarts. **Clear download history** removes finished entries and keeps files and active transfers. In **History** (**Ctrl+H**), use **Clear search history** for past searches or **Clear browsing history** for all page visits and searches. Bookmarks, downloads, cookies and saved sign-ins are kept.

Use **Browser menu → Check for updates** to check for newer beta builds on GitHub Releases. Choose **Download update**, then **Restart to update**. Luxi verifies the patch, replaces the changed files in the existing installation and reopens itself. The browser keeps its current profile and shortcuts. Run the beta setup once to switch from any previous stable version.

Open **Help and page map** in the sidebar to find a screen, or read the [Luxi Browser page map](PAGE-MAP.md) for entry points and remaining design work.

## Tab resources

Right-click a tab to open its resource controls.

- **Keep running in background** protects the tab from Luxi’s automatic suspension and unloading.
- **Resource mode → Performance** also protects it and requests the runtime’s normal memory target. This preference leaves CPU and memory allocation to Windows and WebView2.
- **Resource mode → Memory saver** makes eligible background tabs easier to suspend. With Keep running enabled, the tab stays active and can use WebView2’s low-memory target.
- **Unload tab** releases the view and reloads the page on selection. Luxi asks first when the tab is protected or detectable activity is in progress. Protect pages with unsaved work, calls or uploads before switching away.

Low Memory uses a soft cap of two ordinary views. The selected page and a second visible page take priority. Protected tabs and detectable audio or downloads can keep additional views alive. Sessions preserve resource preferences and open inactive pages lazily. Settings offers an opt-in to reopen protected tabs at startup.

## Build and install

The installer targets x64 Windows 10 build 19041 or later and Windows 11. The build was exercised on Windows 11 x64. The installer includes the .NET desktop runtime and checks for WebView2 Evergreen. If WebView2 is missing, interactive setup offers Microsoft’s download page. Setup installs per user with a Start menu shortcut and an optional desktop shortcut. Profile data lives in `%LOCALAPPDATA%\Luxi Browser` and remains available across reinstalls.

To remove Luxi and its profile, close Luxi and open **Windows Settings → Apps → Installed apps → Luxi Browser → Uninstall**. Choose **Yes** when the uninstaller offers to remove local data to delete the profile, bookmarks, history, settings, cookies, cache and extensions in the same uninstall. Files saved outside Luxi’s data folder stay on disk. Silent uninstall keeps local data.

Build from Windows with the .NET 10 SDK and Inno Setup 6.7. Open PowerShell in the repository root and run:

```powershell
dotnet build -c Release --source https://api.nuget.org/v3/index.json
./build.ps1
```

Pass `-Dotnet` or `-Iscc` to use non-default tool paths. The packaging script writes `dist/luxibrowsersetup.exe`, `dist/luxi-update-win-x64.zip`, and their SHA-256 checksums. The installer is unsigned. Use `-PatchOnly` for a patch release and `-IncludeRuntimeInUpdate` when changing the bundled .NET runtime.

For each beta release, commit and push the release source to GitHub, tag that commit with the matching `vX.Y.Z-beta` version, and mark it as a prerelease. Attach the tested `luxi-update-win-x64.zip` for in-place updates and `luxibrowsersetup.exe` for new installations.

See [benchmarks](BENCHMARKS.md), [release notes](RELEASE.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
