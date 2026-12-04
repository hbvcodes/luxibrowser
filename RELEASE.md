# Luxi Browser 1.1.2

Luxi now applies updates directly to the existing installation. **Check for updates → Download update → Restart to update** downloads a GitHub release patch, verifies its SHA-256 digest, replaces changed files, and restarts Luxi. The existing browsing profile and shortcuts carry over. Builds through 1.1.1 need a one-time bootstrap to gain the in-place updater.

## Included from 1.1.1

- Use **History → Clear browsing history** to remove all page visits and searches. **Clear search history** remains available for searches only. Restoring old tabs no longer adds their existing URLs back to Luxi’s History.
- Luxi prepares its first website view during startup and keeps recently used background tabs from being unloaded immediately when the live-view limit is exceeded.

## Included from 1.1.0

Open **Extensions Store** from the browser menu or at `luxi://extensions`. It opens in a regular tab and offers Browsec VPN from the Chrome Web Store. Luxi verifies the signed package before installation and opens the extension’s controls in a separate window. Browsec may ask you to review its terms on first use.

**Manage extensions** still supports importing installed Chrome extensions, loading unpacked folders, disabling, and removal. Extensions are disabled in private windows. The store links to OpenAI’s compatibility guide for the ChatGPT browser-control extension.

Windows Uninstall now offers to remove Luxi’s local profiles, bookmarks, history, settings, cookies, cache and extensions in the same operation. Files saved outside Luxi’s data directory stay on disk.

Downloads now opens in a regular tab at `luxi://downloads`. Its history survives restarts until you clear it. Clearing keeps downloaded files and active transfers. Private downloads stay in their private window and are discarded from history when it closes.

Use **History → Clear search history** to remove past searches from Luxi’s History and address bar suggestions while keeping regular page visits.

Middle-click a tab with the scroll-wheel button to close it in either tab layout. The tab can still be reopened with Ctrl+Shift+T.

- Installer filename is `setup.exe`. The installer is unsigned.
- Targets Windows 10 build 19041 or later and Windows 11 on x64. Tested on Windows 11 x64.
- Requires Microsoft Edge WebView2 Evergreen. Setup detects the runtime and offers Microsoft’s download page when it is absent.
- The release build script prints the installer’s SHA-256 checksum.

## Known limitations

- Browsec connection and location switching require first-use setup. Automatic Chrome Web Store updates and OS-wide VPN routing are unavailable.
- Luxi detects WebView2 audio and its own in-progress downloads. Use **Keep running in background** for forms, uploads, and calls.
- Speed Dial and the frame support local wallpaper files. Wallpaper presets, tint and brightness controls, and per-workspace themes are pending.
- Speed Dial folders, bookmark file import, theme presets, configurable shortcuts and aliases, customizable toolbars, and tracker-blocking rules are pending.
- Back/forward history inside an unloaded view, page application state, and work in progress may be lost when a page reloads.
- Picture-in-picture depends on site and runtime support. The installed-runtime path was exercised. Setup’s missing-runtime path, Windows 10, high-DPI and accessibility coverage, and extended stability and media benchmarks still need validation.
