# Luxi Browser

Luxi Beta 0.1.5 is a dark Windows desktop browser built in C# and WPF with the WebView2 Evergreen Runtime. Its HTML interface, icons and fonts are bundled locally. The address bar and Speed Dial use Google by default.

After an upgrade, see changes since your previous version or read the full feature list. Reopen **Browser menu → What’s new** to compare versions offline.

## Accounts and default browser

Open **Settings → Luxi Account & vault**. A 6–12 digit device PIN is required to access the vault. Use **Add login** to save passwords. WebView2 autofill passwords and OS passkeys are separate. Password reveals expire after 15 seconds. The vault locks after two minutes of inactivity. Closing the window clears the account session.

Use **Account & backup** to create a username, sign in, and explicitly select vault passwords or browsing history and bookmarks. Save a manual encrypted snapshot with a separate passphrase of at least 16 characters. Replacing the snapshot overwrites all previously selected categories. Deleting local data does not delete a cloud snapshot. Use **Delete cloud backup** separately. There is no PIN, passphrase or account password recovery. The shared free project limits registrations to 30 attempts per ten minutes and encrypted snapshots to 4 MiB per account.

The [release downloads](https://github.com/hbvcodes/luxibrowser/releases) include **LuxiAccount.html**, a standalone companion. Open it in a modern Mac browser, set a local PIN, sign in and open the backup. **Cloud library** displays remote history, bookmarks and logins. Merge copies new logins to browser storage. Existing entries win. Clearing browser storage or moving the file can make the local copy unavailable. Windows merge also adds missing web history and bookmarks. Neither mode modifies other browsers’ history.

Windows stores the vault encrypted with Web Crypto and wrapped with current-user DPAPI. Browser companions store the PIN-encrypted local vault in local storage. Each cloud snapshot uses fresh random salt and IV, PBKDF2-SHA256 (650,000 iterations), and AES-256-GCM with account-bound additional data. The PIN is a local access control. Use a long, unique passphrase for backups. This beta has not received an independent security audit.

To self-host, apply the migration under `supabase/migrations`, deploy `luxi-register` with its own publishable-key check and gateway JWT verification off, and update the public URL and publishable key in `Assets/Chrome/accounts/config.js` and the CSP in its sibling HTML. Server keys belong only in the function environment. Run `tools/Build-Companion.ps1` to generate the standalone companion.

Use **Settings → Set Luxi as default browser** to choose Luxi in Windows Default apps. The installer registers HTTP, HTTPS, HTM and HTML for the current user. The in-app updater also registers these handlers on the next installed launch. Windows requires the user to confirm default associations.

## New in 0.1.0

Use **Customize** on Speed Dial to pick a scene, accent, clock and greeting. **Focus** starts an adjustable timer with optional locally generated ambience.

- **Ctrl+Shift+A** opens Tab Atlas. Search across workspaces, move selected tabs together or open two pages side by side. Previews stay in memory and are disabled in private windows.
- **Ctrl+Shift+S** captures the visible part of a web page. Crop, annotate or cover sensitive details before copying or saving a PNG.
- **Ctrl+Shift+Y** opens searchable Notes. Attach a page to a note or undo a deletion. Regular notes are stored locally. Private notes live only in that window.
- **Ctrl+Shift+P** opens the command palette. Try **Copy clean link**, **Copy as Markdown** or **Manage snapshots**.

## Quick start

Press **Ctrl+T** or click **+** and start typing. The cursor goes straight to Speed Dial. Each open Speed Dial keeps its unfinished search in memory until you navigate away, close the tab or quit. **Ctrl+L** selects the address bar. **Alt+Enter** opens your input in a new tab.

Try `(42 + 8) / 2`, `20% of 80` or `5 km to mi`. Speed Dial previews the result locally as you type. Choose **Use result** to continue with it. Pressing **Enter** still submits a normal search. Prefix a query with `!yt`, `!w`, `!gh`, `!maps` or `!img` to search YouTube, Wikipedia, GitHub, Google Maps or Google Images.

Drag saved shortcuts to reorder them. Middle-click or Ctrl+click a shortcut to open it in the background. In **Bookmarks** and **Reading list**, use **⋯** beside a saved link to manage it or open it in Split View.

Right-click a tab to duplicate, copy, mute, move or close related tabs. **Ctrl+1–8** selects by position and **Ctrl+9** selects the last tab. Use **Ctrl+Shift+T** for the last closed tab or **History → Recently closed** to choose one. Find more shortcuts in **Ctrl+Shift+P → Keyboard shortcuts**.

For long articles, try **Browser menu → Reader view**. Choose Obsidian, Graphite or Paper. Use **W** to change line width, **+** and **−** to resize text, **0** to reset the size and **Esc** to leave. Formatting preferences are saved in regular windows.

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

Run `node --test tools/quick-answer.test.cjs` for calculation checks. On Windows, run `dotnet run --project tools/SmokeTest -c Release -r win-x64 --self-contained true` to test the WPF and WebView2 interface in a separate temporary profile.

For each beta release, commit and push the release source to GitHub, tag that commit with the matching `vX.Y.Z-beta` version, and mark it as a prerelease. Attach the tested `luxi-update-win-x64.zip` for in-place updates and `luxibrowsersetup.exe` for new installations.

See [benchmarks](BENCHMARKS.md), [release notes](RELEASE.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
