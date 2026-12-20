# Luxi Beta 0.1.10 · Private test

Install this build once over 0.1.9. Your next **Check for updates** uses the private tester feed. An older public build cannot discover private releases. Anyone with a copy of this build can fetch subsequent test updates. Only distribute it to invited testers.

- Windows uses **luxibrowsersetup.exe**. Choose **Luxi-arm64.dmg** for Apple Silicon or **Luxi-x64.dmg** for Intel and drag Luxi to Applications.
- These test images are ad hoc signed. Apple has not notarized them. If you trust the source and macOS says Apple cannot check for malicious software, try opening the app once, then use **System Settings → Privacy & Security → Open Anyway** for Luxi. Keep system protections enabled. See [Apple’s guidance](https://support.apple.com/en-us/102445).
- **Settings → VPN and proxy** lets you open the desktop VPN setup, check the public IP or supply a trusted browser proxy. Windows needs a restart after changing proxy settings. Use a desktop VPN for device-wide traffic. The Browsec extension cannot establish a verified tunnel through Electron’s limited Chrome APIs.
- Mac gains startup controls, custom search, wallpaper selection, memory presets, protected tabs, background notification handling, per-site permission reset, extension controls and settings transfer. Export preferences as JSON and import on the other platform. Website permissions, passwords, extension folders and wallpaper files stay local.
- Live VPN provider connections, Apple Passwords integration and background notification delivery still require testing on a configured Mac. Mac does not support every Chrome extension API or all Windows autofill behavior.

## Included from 0.1.9

- **Appearance** in the browser menu cycles through Dark, Light and System. You can also choose a mode in Settings. Website colors stay independent.
- **Account → Devices** lists signed-in sessions for your account. See which session is current, when each signed in and when its token last refreshed. Multiple sessions can belong to one device.
- **Luxi for macOS** is now available as a preview. Choose **Luxi-arm64.dmg** for Apple Silicon or **Luxi-x64.dmg** for Intel. Drag Luxi to Applications before opening it. The build is ad hoc signed, without Apple Developer ID signing or notarization. Gatekeeper may block launch.
- **Windows** users can use Check for updates or install **luxibrowsersetup.exe**. Both apps check GitHub for newer beta releases. Mac updates require a writable installation location.
- Sign into the same account for encrypted saved logins. Use **History & bookmarks → Save to account** on one device and **Merge into Luxi** on the other. Browsing data is shared manually. Tabs, preferences, extensions and local notes stay on that device.

The Mac preview shares the interface and account format with Windows. Extension APIs, passkeys, background notifications, site permissions, memory controls and settings are platform-dependent. The Mac preview does not yet provide all Windows features.

## Included from 0.1.8

- **Ctrl+Shift+Space** searches across workspaces, groups, addresses and titles. Use the arrow keys and Enter to jump to a result.
- **Ctrl+F** opens live find with match counts, highlighting, whole words and case sensitivity.
- **Ctrl+J** opens searchable downloads with filters, progress, pause and resume where supported, and individual history removal. New downloads support Show in folder.
- **Reader view** gains typefaces, line spacing, line focus, a progress slider and estimated time left. Reopen Reader in the same tab to resume.
- **Ctrl+M** toggles tab audio. Click the speaker to mute a background tab. **Ctrl+Shift+L** opens Split View or swaps the two sides. The command palette can balance the panes.

This update also keeps F11 active when you open a tab, adds a Stop button during page loads and targets tabs by identity so rapid close and reorder commands cannot accidentally target a different tab at the same position.

Use **Check for updates** in Luxi or download **luxibrowsersetup.exe** for Windows x64.

## Included from 0.1.7

Account opens in a normal tab at **luxi://account**. Standard sign-in forms can trigger a save prompt. Luxi fills the website address, then you enter the username and password in Account and save to sync. Luxi does not copy secrets from submitted forms.

**luxi://extensions** lists installed extensions and featured listings. **Add to Luxi** now appears inside supported Chrome Web Store listings. Review the permissions before installing. Extension compatibility still depends on WebView2.

Fullscreen keeps Speed Dial, Focus and Customize visible. Standard required-field messages use Luxi styling. The account service also limits registration bursts and synced writes.

## Included from 0.1.6

**Account** now uses just your email and password. Set it up on first launch or open **Settings → Account**. Add a login to sync it automatically. Luxi suggests the current website and encrypts your entries before upload. Browser autofill and passkeys stay separate.

On Mac, download **LuxiAccount.html** from this release, open it in a modern browser and sign in. Passwords appear automatically. Sharing history and bookmarks is optional.

Email is a sign-in identifier. There is no email verification or password recovery. Use a strong, unique password. Choose **Stay signed in** only on a trusted Windows account.

**Upgrading from 0.1.5** creates a separate account system. Previous encrypted files and backups are preserved but do not import automatically. If you need earlier entries, access them in 0.1.5 before updating and add them to Account separately.

## Included from 0.1.5

**Settings → Luxi Account & vault** lets you create a device PIN, save logins, reveal passwords for 15 seconds and lock the vault. PIN setup appears after the upgrade guide or on first launch. Existing WebView2 autofill passwords and Windows passkeys remain separate.

**Account & backup** lets you create a username and password and choose what to save. Use a separate backup passphrase. Each manual backup replaces the previous snapshot. Save again after changes or deletions. The account password, PIN and backup passphrase have no recovery service.

**On Mac**, download **LuxiAccount.html** from this release and open it in a modern browser. Set a local PIN, sign in and open your backup with the same passphrase. View passwords and history in Cloud library. Merging keeps a local copy of new logins after sign-out. This companion does not modify Safari or Chrome history.

**Settings → Set Luxi as default browser** opens Windows Default apps. Choose Luxi Browser and confirm. Windows can send HTTP, HTTPS, HTM and HTML to the running Luxi window.

Use **Check for updates** to upgrade or **luxibrowsersetup.exe** for a fresh Windows x64 installation.

## Included from 0.1.4

Luxi shows desktop alerts when its window is in the background, minimized or closed to the system tray. Click an alert to restore its original workspace and tab and send the click back to the site.

Leave the site tab open with notifications allowed. Closing the window keeps Luxi running in the tray while a regular notification tab is open. Launch Luxi again to return, or right-click its tray icon and choose **Quit Luxi** to stop delivery. Disable this behaviour under **Settings → Startup and search**. Private windows do not run in the tray or show desktop alerts.

## Included from 0.1.3

Website notifications appear inside Luxi while the browser is open. Click to return to the sending tab or dismiss with ×. For a previously blocked HTTPS site, open **Site controls → Notifications → Allow** and reload.

Permission requests, site dialogs, page context menus, snapshot choices and settings confirmations now use Luxi styling. Pages receive a dark colour preference. Google account selectors, Windows authentication, file pickers and other protected system surfaces keep their own interface.

## Included from 0.1.2

Sign-in popups now keep their connection to the original page, including when a site opens a blank popup before redirecting. They can send results back and close automatically. Luxi protects both tabs from automatic unloading for up to ten minutes.

After updating, start sign-in again from the original site. An expired or missing sign-in session cannot be recovered by refreshing the error page.

## Included from 0.1.1

After an upgrade, **Update successful** offers two choices. **See new features** covers every release since your previous version. **Read full feature list** shows the whole guide. Reopen it from **Browser menu → What’s new** and change the starting version anytime.

Older installs may need you to choose the starting version once. The guide works offline. Use **Check for updates** in an existing beta or the unsigned Windows x64 installer for a fresh installation.

## Included from 0.1.0

**Speed Dial** now has two original animated scenes, Silk and Orbit, a still mode, six light colours, clock options and a personal greeting. Choose **Customize** to make it yours.

- **Tab Atlas** · Ctrl+Shift+A brings up a searchable overview with in-memory page previews and multi-tab workspace moves. Private tabs skip previews.
- **Capture** · Ctrl+Shift+S captures the visible webpage. Crop, draw, add arrows or numbered steps, redact, undo and export to PNG or the clipboard.
- **Notes** · Ctrl+Shift+Y opens a searchable local notebook with page attachments and undo deletion. Private notes stay in memory.
- **Focus** · Pick a timer and optional Breeze or Rain ambience in the dock.
- **Command palette** · Copy links without common tracking tags, copy Markdown links or manage saved snapshots.

From an installed beta choose **Browser menu → Check for updates → Download update → Restart to update**. The unsigned Windows x64 installer is for fresh installations.

## Included from 0.0.9

Open a new tab with **+** or **Ctrl+T** and start typing immediately. Speed Dial now focuses the search box, keeps drafts separate across open tabs and leaves the **+** button visible on crowded tab strips.

- **Faster searches.** Preview calculations and unit conversions locally. Try `20% of 80` or `5 km to mi`. Search specific sites with `!yt`, `!w`, `!gh`, `!maps` and `!img`. Google remains the default.
- **Speed Dial.** Drag saved shortcuts to reorder them. Middle-click or Ctrl+click one to open it in the background.
- **Tabs.** Duplicate, copy a link, mute, move to either end or close related tabs. Bulk close asks for confirmation and keeps pinned and protected tabs, active downloads and playing audio. Choose a tab from **History → Recently closed**.
- **Bookmarks and reading list.** Open **⋯** to rename or remove a saved page, open it in the background or Split View, or save it to the other list. Filter unread articles and mark them read or unread.
- **Reader view.** Choose from three themes and widths, adjust text size, check reading time and track progress. Regular windows remember formatting.
- **Keyboard controls.** Use **Ctrl+1–8** to jump to a tab, **Ctrl+9** for the last one, **Ctrl+Shift+Tab** to go back one tab, **Ctrl+Shift+K** to duplicate and **Alt+Enter** to open a query in a new tab. Find the shortcut guide in **Ctrl+Shift+P**.

Existing beta users can choose **Browser menu → Check for updates → Download update → Restart to update**. For a new Windows x64 installation, use `luxibrowsersetup.exe`. The installer is unsigned.

## Included from 0.0.8

The toolbar’s puzzle-piece button lists your installed extensions. Their controls open in a compact popup within the Luxi window.

## Included from 0.0.6

- Luxi setup uses the Luxi name, icon, and dark artwork. Setup mentions the WebView2 Runtime only when that prerequisite is missing.
- Extensions has three actions for adding, browsing, and managing your extensions. Your existing extensions and their controls stay available.

## Included from 0.0.5

The Extensions Store can install OpenAI’s signed ChatGPT extension and open its panel as a preview. Luxi can render the sign-in screen. Signed-in functionality and tab control are unverified, and OpenAI’s desktop connection still requires a supported browser.

## Included from 0.0.4

The in-place updater now waits for the installed browser to close. It handles Luxi exiting while the update helper starts.

## Included from 0.0.3

The in-place updater now verifies files using .NET SHA-256 directly and starts its helper with the Windows PowerShell module paths. This fixes an update error when Luxi was started from PowerShell 7.

## Included from 0.0.2

- **Add to Luxi** appears beside the address bar on Chrome Web Store extension listings. Luxi verifies the signed package and asks for permission before installing it. You can also paste a listing link into the Extensions Store.
- **Passwords and passkeys** adds WebView2 password-save prompts and autofill in regular windows, a password reset action, and a shortcut to Windows passkey settings.
- Browsec remains available from the store. Some Chrome extensions rely on browser APIs that WebView2 lacks. OpenAI’s ChatGPT browser-control extension still requires a browser on its supported list.

Open **Browser menu → Check for updates** in Luxi Beta 0.0.1 to update in place. For a fresh installation, use the installer from the 0.0.1 release first.

## Included from 0.0.1

This Windows x64 beta includes the current Luxi Browser features.

- Google search by default, Speed Dial, workspaces, split view, private windows, and middle-click tab closing.
- An Extensions Store at luxi://extensions with Browsec VPN and a button to open its connection and location controls.
- Persistent download history, with separate controls for clearing downloads, search history, and browsing history.
- Faster first-page startup and in-place updates through **Browser menu → Check for updates**.
- A Windows uninstall option to remove Luxi’s local profile, settings, bookmarks, history, and extensions.

Luxi targets x64 Windows 10 build 19041 or later and Windows 11, and requires Microsoft Edge WebView2 Evergreen.
