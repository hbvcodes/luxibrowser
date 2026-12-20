# Luxi Browser — project guide

## Private test channel · 0.1.10

The private Windows and Mac testers use **Check for updates** after a one-time install of the private build. See [test notes](RELEASE.md) for macOS first launch, network settings, cross-platform preferences and limits. Keep test installers private. The public 0.1.9 downloads below stay on the public feed.

Build an isolated Mac test with `bash mac/build.sh --test`. Distribution builds require `--release`, a Developer ID Application certificate and Apple notarization. The GitHub workflow tests Apple Silicon and Intel separately. [Testing and distribution](TESTING.md)

## Public channel

[Feature directory](#feature-directory) · [Accounts](#accounts-and-default-browser) · [Quick start](#quick-start) · [Extensions](#extensions) · [Source map](#source-map) · [Build](#build-and-install) · [Version history](#version-history)

Luxi Beta 0.1.9 runs on Windows x64 and is available as a macOS preview for Apple Silicon and Intel. Both use the same local HTML interface, icons, fonts and account client. Windows uses WPF and WebView2. macOS uses Electron with isolated Chromium website views. Google is the default search provider.

## macOS preview and shared features

Download [Luxi for Apple Silicon](https://github.com/hbvcodes/luxibrowser/releases/download/v0.1.9-beta/Luxi-arm64.dmg) or [Luxi for Intel](https://github.com/hbvcodes/luxibrowser/releases/download/v0.1.9-beta/Luxi-x64.dmg). Drag Luxi to Applications and open it there. These preview builds are ad hoc signed and have no Apple notarization. Gatekeeper may prevent launch.

- Choose **Appearance** in the browser menu to cycle between Dark, Light and System. This changes Luxi and Account while keeping website colors independent.
- Open **Account → Devices** for the current session, platform and token refresh times. Multiple sessions can belong to one computer. This is not a live presence indicator. Sign out on the device to end its session.
- Saved logins use the same encrypted account on both platforms. Remembered sessions use Windows DPAPI or Electron safeStorage on Mac. Use **History & bookmarks** to save a snapshot on one device and merge it on another. Open tabs, notes, settings and extensions are local.
- **Check for updates** selects the matching GitHub beta. The Mac updater verifies the DMG digest, mounts it read-only, verifies the staged bundle and version, then restarts from the replaced app. It requires a writable Applications folder and retains the previous build beside the app in a hidden update folder.
- Common Mac shortcuts accept Command in place of Ctrl. The Mac host implements tabs, workspaces, Speed Dial, search, split panes, Tab Atlas, Reader, Focus, Notes, Capture, downloads, bookmarks, history, site permissions, private windows and extension management. Chrome Store installs use the shared CRX signature verifier. Extension API support varies. A verified package may still be incompatible.

The remaining guide describes the Windows feature set. The preview lacks full Windows background notification behavior, WebView2 autofill and Windows passkey management, advanced memory policies, some site controls, wallpaper settings and import/export options. Mac dialogs and popup behavior can differ. Build on a Mac with Node, .NET 10 and Xcode command-line tools using `bash mac/build.sh`. The GitHub macOS workflow builds and tests each architecture on its own runner.

Search tabs across workspaces with **Ctrl+Shift+Space**. Use **Ctrl+F** for live page search, **Ctrl+M** to mute a tab, **Ctrl+Shift+L** for Split View and **Ctrl+J** to manage downloads. New download records store their destination locally so Explorer can reveal a file. Removing a history entry keeps the file.

After an upgrade, see changes since your previous version or read the full feature list. Reopen **Browser menu → What’s new** to compare versions offline.

## Feature directory

The rail is the slim dock on the left. Press **Ctrl+Shift+P** to find commands by name.

| Surface | How to get there | What it does |
| --- | --- | --- |
| Speed Dial | **Ctrl+T**, **+**, or Home with an empty homepage | Type immediately into the search field. Preview calculations and unit conversions. Drag saved shortcuts to reorder or middle-click for a background tab. |
| Customize | Speed Dial → **Customize** | Choose Silk, Orbit or Still, adjust the light colour and animation, and switch between a 12-hour clock, a 24-hour clock and the Luxi logo. Regular windows also offer a personal greeting and shortcut visibility. |
| Focus timer | Speed Dial → **Focus** or the timer on the rail | Pick a duration, start, pause or reset the timer. Choose an optional ambient sound and adjust its volume. Closing the drawer keeps the timer running. |
| Notes | Rail or **Ctrl+Shift+Y** | Write and search notes, attach a link to the current page, or undo a deletion. Regular notes stay on this device. Private notes last only for the private window. |
| Webpage | Address bar, Speed Dial, or a library result | Browse with back, forward, reload, find, zoom, and fullscreen. |
| Capture | Browser menu → **Capture** or **Ctrl+Shift+S** on a webpage | Crop the visible page, draw arrows, number steps or cover sensitive details with redaction. Copy the result or save a PNG. |
| Link sharing | **Ctrl+Shift+P** on a webpage → **Copy clean link** or **Copy as Markdown** | Remove known tracking parameters from a copied link. Markdown includes the page title. Review any remaining query parameters before sharing. |
| Address suggestions | Type into the address bar | Suggest local bookmarks and history. Search terms use the configured engine. Google and DuckDuckGo have built-in aliases. |
| Private browsing | Browser menu or **Ctrl+Shift+N** | Opens a separate private window. Its visits stay out of ordinary history and session restore. |
| Page recovery | Select an unloaded tab or encounter a renderer failure | Selecting an unloaded tab reopens it. The recovery screen offers **Reload tab** after a manual unload or failed renderer. |
| Workspaces | Tab strip workspace picker or rail | Switch, add, and rename workspaces. Move tabs between them from the tab menu. |
| Tab switcher | **Ctrl+Shift+Space** | Search titles, URLs, groups and workspaces. Use arrows and Enter to switch or Shift+Delete to close an unpinned tab. |
| Account | `luxi://account` | Manage encrypted logins and share history and bookmark snapshots. |
| Desktop notifications | Site controls → Notifications → Allow | Reload and keep the tab open. Click an alert to return. Tray mode keeps eligible regular tabs running after window close. Quit Luxi stops delivery. |
| What’s new | Browser menu | Review changes since your last version or the complete in-app list. |
| Tab Atlas | Tab overview icon, browser menu or **Ctrl+Shift+A** | Search across workspaces, filter by workspace, open a tab in Split View or move several tabs together. Available previews stay in memory and are disabled in private windows. |
| Command palette and tab search | Toolbar search icon or **Ctrl+Shift+P** | Find tabs, bookmarks, actions, keyboard shortcuts and settings. Use the arrow keys to choose a result. |
| Tab menu | Right-click a horizontal or vertical tab | Duplicate, copy the link, mute, pin, move, split or close related tabs. **Tab resources** holds background protection, resource mode and manual unload. |
| Recently closed | Browser menu or History | Choose from the last 100 tabs closed in this window. **Ctrl+Shift+T** directly reopens the last one. |
| Split View | Right-click a second tab → **Open in Split View** | Opens two panes with a draggable divider and a focus outline. Ctrl+Shift+L opens or swaps panes. Balance them from the palette. Both visible panes count as foreground. |
| Quick Compare | Right-click a web link → **Compare in Split View** | Opens the link beside the current page. Close Split View from the browser menu. |
| Bookmarks | Rail or palette | Search saved pages or manage one with **⋯**. Use the toolbar star or **Ctrl+D** to save the current page. |
| History | Rail or **Ctrl+H** | Search visited pages, clear searches separately or clear browsing history. |
| Downloads | Rail, **Ctrl+J** or `luxi://downloads` | Search and filter downloads, cancel, pause or resume supported transfers, reveal new downloads in Explorer or remove individual records. Clearing download history leaves saved files in place. |
| Extensions | Browser menu → **Extensions** or `luxi://extensions` | Add and manage extensions. Use the puzzle piece on the toolbar to open installed controls. |
| Reading list | Rail or palette | Save a page, show unread entries and use **⋯** to change read status, rename or remove an article. |
| Reader view | Browser menu on a compatible article | Choose theme, text size and line width. See word count, reading time and progress. |
| Find in page | Browser menu or **Ctrl+F** on a webpage | See highlighted matches and counts. Match case or whole words. Use Enter and Shift+Enter to move between results. |
| Media controls | Browser menu | Jump to an audible tab, mute the active page, or request picture-in-picture where the site supports it. |
| Site controls | Browser menu on a webpage | Set a hostname’s resource mode and reset saved permissions for the active origin. Permission requests appear when supported sites ask. |
| Session snapshots | **Ctrl+Shift+P** → **Session snapshots** in a regular window | Save a workspace’s tabs and reopen them here or in a new workspace. Use **Manage snapshots** in the palette to rename or delete a snapshot. |
| Performance | Rail or **Ctrl+Shift+M** | View Luxi and WebView2 process totals, tab states and the reasons tabs stay active. |
| Settings | Rail or browser menu in a regular window | Choose a section to search and edit preferences. |
| Passwords and passkeys | Browser menu → **Passwords and passkeys** | Manage password saving and open Windows passkey settings. |
| Updates | Browser menu → **Check for updates** | Check for a newer beta, download the update and restart to apply it in place. |
| Page map | Rail, palette, or About | Search feature destinations and open them. |
| About Luxi Browser | Page map → **About Luxi Browser** | See the browser version and installed WebView2 runtime version. |
| Windows installer | Run `luxibrowsersetup.exe` | Install per user, optionally add a desktop shortcut, and check for WebView2 Evergreen. Windows manages uninstall. |

## Settings destinations

| Section | Available controls |
| --- | --- |
| Appearance & Liquid Glass | Customize Speed Dial, choose separate local wallpapers for the home page and frame, adjust image scaling, change tab orientation and side, and set sidebar width or Speed Dial columns. |
| Memory | Low Memory or Balanced preset, ordinary live-view soft cap, and idle timeout. |
| Startup and search | Restore the previous session, opt in to reopening protected tabs at startup, set a homepage, and configure the search URL. |
| Import and export | Versioned JSON preferences with a change preview on import. Profiles, cookies, history, and saved sessions stay outside the export. |

## Tab resource controls

**Keep running in background** is an independent toggle. **Resource mode** offers **Use browser default**, **Memory saver**, and **Performance**. A per-tab choice overrides the site mode. Performance protects the tab while Windows and WebView2 continue to manage resources. An accent indicator identifies protected tabs. **Unload tab** asks before interrupting a protected tab or one with detectable audio or an active download.

## Accounts and default browser

Open **luxi://account** or **Settings → Account** to register with an email address and a unique password of at least 12 characters. Email is a sign-in ID only. There is no email verification or recovery. Windows can optionally remember a session using current-user DPAPI. Sign out before leaving a shared computer.

Use **Add login** to save an entry. New entries, edits and deletions sync automatically to the account. The current website is suggested. WebView2 autofill and OS passkeys are separate. Use **History & bookmarks** to share a snapshot explicitly. The [release downloads](https://github.com/hbvcodes/luxibrowser/releases) include **LuxiAccount.html**, a standalone companion for modern browsers on Mac and other platforms. Sign in with the same credentials. The legacy 0.1.5 store remains separate and is not migrated.

The client normalizes the email and maps it to a pseudonymous login ID. Separate PBKDF2-SHA256 derivations (650,000 iterations each) produce a login credential and an account-bound encryption key. Only the login credential is submitted for authentication. Password entries and shared browsing data are sealed locally using AES-256-GCM with a fresh IV and account-bound additional data. The account limit is 4 MiB. A weak password, compromised client or malicious software update could expose data. This beta has not been independently audited.

To self-host, apply the migrations under `supabase/migrations`, deploy `luxi-register` with its own publishable-key check and gateway JWT verification off, and update the public URL and publishable key in `Assets/Chrome/accounts/config.js` and the CSP in its sibling HTML. Server keys belong only in the function environment. Run `tools/Build-Companion.ps1` to generate the standalone companion.

Use **Settings → Set Luxi as default browser** to choose Luxi in Windows Default apps. The installer registers HTTP, HTTPS, HTM and HTML for the current user. The in-app updater also registers these handlers on the next installed launch. Windows requires the user to confirm default associations.

## Workspace tools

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

For long articles, try **Browser menu → Reader view**. Choose Obsidian, Graphite or Paper. Use **W** to change line width, **+** and **−** to resize text, **0** to reset the size and **Esc** to leave. Adjust typeface, spacing and line focus, check time remaining or jump with the progress slider. Reopening Reader in the same tab restores your position. Formatting preferences are saved in regular windows.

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

## Source map

| Area | Files to start with |
| --- | --- |
| Windows host | App.xaml.cs, BrowserWindow.cs, BrowserViews.cs, Navigation.cs |
| Local HTML interface | Assets/Chrome/, BrowserChrome.cs, BrowserPanels.cs |
| Tabs | TabTools.cs, TabAtlas.cs, TabSwitcher.cs, WorkspaceTools.cs |
| Search and library | SearchTools.cs, SearchHistory.cs, LibraryTools.cs, DownloadHistory.cs |
| Accounts | LuxiAccounts.cs, Credentials.cs, Assets/Chrome/accounts/, supabase/ |
| Extensions and sites | BrowserExtensions.cs, ChromeStorePackage.cs, PageIntegration.cs, DesktopNotifications.cs |
| Updates | build.ps1, installer/, ReleaseUpdates.cs, UpdateReceipt.cs |
| Tests | tools/SmokeTest/Program.cs |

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

## Version history

Earlier entries describe features at release time. Refer to the guide above for current behavior.

### Beta 0.1.9

Light and system themes, account session list and the first macOS preview with in-app updates.

### Beta 0.1.8

- **Ctrl+Shift+Space** searches across workspaces, groups, addresses and titles. Use the arrow keys and Enter to jump to a result.
- **Ctrl+F** opens live find with match counts, highlighting, whole words and case sensitivity.
- **Ctrl+J** opens searchable downloads with filters, progress, pause and resume where supported, and individual history removal. New downloads support Show in folder.
- **Reader view** gains typefaces, line spacing, line focus, a progress slider and estimated time left. Reopen Reader in the same tab to resume.
- **Ctrl+M** toggles tab audio. Click the speaker to mute a background tab. **Ctrl+Shift+L** opens Split View or swaps the two sides. The command palette can balance the panes.

This update also keeps F11 active when you open a tab, adds a Stop button during page loads and targets tabs by identity so rapid close and reorder commands cannot accidentally target a different tab at the same position.

Use **Check for updates** in Luxi or download **luxibrowsersetup.exe** for Windows x64.

### Beta 0.1.7

Account opens in a normal tab at **luxi://account**. Standard sign-in forms can trigger a save prompt. Luxi fills the website address, then you enter the username and password in Account and save to sync. Luxi does not copy secrets from submitted forms.

**luxi://extensions** lists installed extensions and featured listings. **Add to Luxi** now appears inside supported Chrome Web Store listings. Review the permissions before installing. Extension compatibility still depends on WebView2.

Fullscreen keeps Speed Dial, Focus and Customize visible. Standard required-field messages use Luxi styling. The account service also limits registration bursts and synced writes.

### Beta 0.1.6

**Account** now uses just your email and password. Set it up on first launch or open **Settings → Account**. Add a login to sync it automatically. Luxi suggests the current website and encrypts your entries before upload. Browser autofill and passkeys stay separate.

On Mac, download **LuxiAccount.html** from this release, open it in a modern browser and sign in. Passwords appear automatically. Sharing history and bookmarks is optional.

Email is a sign-in identifier. There is no email verification or password recovery. Use a strong, unique password. Choose **Stay signed in** only on a trusted Windows account.

**Upgrading from 0.1.5** creates a separate account system. Previous encrypted files and backups are preserved but do not import automatically. If you need earlier entries, access them in 0.1.5 before updating and add them to Account separately.

### Beta 0.1.5

**Settings → Luxi Account & vault** lets you create a device PIN, save logins, reveal passwords for 15 seconds and lock the vault. PIN setup appears after the upgrade guide or on first launch. Existing WebView2 autofill passwords and Windows passkeys remain separate.

**Account & backup** lets you create a username and password and choose what to save. Use a separate backup passphrase. Each manual backup replaces the previous snapshot. Save again after changes or deletions. The account password, PIN and backup passphrase have no recovery service.

**On Mac**, download **LuxiAccount.html** from this release and open it in a modern browser. Set a local PIN, sign in and open your backup with the same passphrase. View passwords and history in Cloud library. Merging keeps a local copy of new logins after sign-out. This companion does not modify Safari or Chrome history.

**Settings → Set Luxi as default browser** opens Windows Default apps. Choose Luxi Browser and confirm. Windows can send HTTP, HTTPS, HTM and HTML to the running Luxi window.

Use **Check for updates** to upgrade or **luxibrowsersetup.exe** for a fresh Windows x64 installation.

### Beta 0.1.4

Luxi shows desktop alerts when its window is in the background, minimized or closed to the system tray. Click an alert to restore its original workspace and tab and send the click back to the site.

Leave the site tab open with notifications allowed. Closing the window keeps Luxi running in the tray while a regular notification tab is open. Launch Luxi again to return, or right-click its tray icon and choose **Quit Luxi** to stop delivery. Disable this behaviour under **Settings → Startup and search**. Private windows do not run in the tray or show desktop alerts.

### Beta 0.1.3

Website notifications appear inside Luxi while the browser is open. Click to return to the sending tab or dismiss with ×. For a previously blocked HTTPS site, open **Site controls → Notifications → Allow** and reload.

Permission requests, site dialogs, page context menus, snapshot choices and settings confirmations now use Luxi styling. Pages receive a dark colour preference. Google account selectors, Windows authentication, file pickers and other protected system surfaces keep their own interface.

### Beta 0.1.2

Sign-in popups now keep their connection to the original page, including when a site opens a blank popup before redirecting. They can send results back and close automatically. Luxi protects both tabs from automatic unloading for up to ten minutes.

After updating, start sign-in again from the original site. An expired or missing sign-in session cannot be recovered by refreshing the error page.

### Beta 0.1.1

After an upgrade, **Update successful** offers two choices. **See new features** covers every release since your previous version. **Read full feature list** shows the whole guide. Reopen it from **Browser menu → What’s new** and change the starting version anytime.

Older installs may need you to choose the starting version once. The guide works offline. Use **Check for updates** in an existing beta or the unsigned Windows x64 installer for a fresh installation.

### Beta 0.1.0

**Speed Dial** now has two original animated scenes, Silk and Orbit, a still mode, six light colours, clock options and a personal greeting. Choose **Customize** to make it yours.

- **Tab Atlas** · Ctrl+Shift+A brings up a searchable overview with in-memory page previews and multi-tab workspace moves. Private tabs skip previews.
- **Capture** · Ctrl+Shift+S captures the visible webpage. Crop, draw, add arrows or numbered steps, redact, undo and export to PNG or the clipboard.
- **Notes** · Ctrl+Shift+Y opens a searchable local notebook with page attachments and undo deletion. Private notes stay in memory.
- **Focus** · Pick a timer and optional Breeze or Rain ambience in the dock.
- **Command palette** · Copy links without common tracking tags, copy Markdown links or manage saved snapshots.

From an installed beta choose **Browser menu → Check for updates → Download update → Restart to update**. The unsigned Windows x64 installer is for fresh installations.

### Beta 0.0.9

Open a new tab with **+** or **Ctrl+T** and start typing immediately. Speed Dial now focuses the search box, keeps drafts separate across open tabs and leaves the **+** button visible on crowded tab strips.

- **Faster searches.** Preview calculations and unit conversions locally. Try `20% of 80` or `5 km to mi`. Search specific sites with `!yt`, `!w`, `!gh`, `!maps` and `!img`. Google remains the default.
- **Speed Dial.** Drag saved shortcuts to reorder them. Middle-click or Ctrl+click one to open it in the background.
- **Tabs.** Duplicate, copy a link, mute, move to either end or close related tabs. Bulk close asks for confirmation and keeps pinned and protected tabs, active downloads and playing audio. Choose a tab from **History → Recently closed**.
- **Bookmarks and reading list.** Open **⋯** to rename or remove a saved page, open it in the background or Split View, or save it to the other list. Filter unread articles and mark them read or unread.
- **Reader view.** Choose from three themes and widths, adjust text size, check reading time and track progress. Regular windows remember formatting.
- **Keyboard controls.** Use **Ctrl+1–8** to jump to a tab, **Ctrl+9** for the last one, **Ctrl+Shift+Tab** to go back one tab, **Ctrl+Shift+K** to duplicate and **Alt+Enter** to open a query in a new tab. Find the shortcut guide in **Ctrl+Shift+P**.

Existing beta users can choose **Browser menu → Check for updates → Download update → Restart to update**. For a new Windows x64 installation, use `luxibrowsersetup.exe`. The installer is unsigned.

### Beta 0.0.8

The toolbar’s puzzle-piece button lists your installed extensions. Their controls open in a compact popup within the Luxi window.

### Beta 0.0.6

- Luxi setup uses the Luxi name, icon, and dark artwork. Setup mentions the WebView2 Runtime only when that prerequisite is missing.
- Extensions has three actions for adding, browsing, and managing your extensions. Your existing extensions and their controls stay available.

### Beta 0.0.5

The Extensions Store can install OpenAI’s signed ChatGPT extension and open its panel as a preview. Luxi can render the sign-in screen. Signed-in functionality and tab control are unverified, and OpenAI’s desktop connection still requires a supported browser.

### Beta 0.0.4

The in-place updater now waits for the installed browser to close. It handles Luxi exiting while the update helper starts.

### Beta 0.0.3

The in-place updater now verifies files using .NET SHA-256 directly and starts its helper with the Windows PowerShell module paths. This fixes an update error when Luxi was started from PowerShell 7.

### Beta 0.0.2

- **Add to Luxi** appears beside the address bar on Chrome Web Store extension listings. Luxi verifies the signed package and asks for permission before installing it. You can also paste a listing link into the Extensions Store.
- **Passwords and passkeys** adds WebView2 password-save prompts and autofill in regular windows, a password reset action, and a shortcut to Windows passkey settings.
- Browsec remains available from the store. Some Chrome extensions rely on browser APIs that WebView2 lacks. OpenAI’s ChatGPT browser-control extension still requires a browser on its supported list.

Open **Browser menu → Check for updates** in Luxi Beta 0.0.1 to update in place. For a fresh installation, use the installer from the 0.0.1 release first.

### Beta 0.0.1

This Windows x64 beta includes the current Luxi Browser features.

- Google search by default, Speed Dial, workspaces, split view, private windows, and middle-click tab closing.
- An Extensions Store at luxi://extensions with Browsec VPN and a button to open its connection and location controls.
- Persistent download history, with separate controls for clearing downloads, search history, and browsing history.
- Faster first-page startup and in-place updates through **Browser menu → Check for updates**.
- A Windows uninstall option to remove Luxi’s local profile, settings, bookmarks, history, and extensions.

Luxi targets x64 Windows 10 build 19041 or later and Windows 11, and requires Microsoft Edge WebView2 Evergreen.
