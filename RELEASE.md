# Luxi Browser 1.0.1 Stable

Middle-click a tab with the scroll-wheel button to close it in either tab layout. The tab can still be reopened with Ctrl+Shift+T.

This release includes an Extensions panel for importing extensions already installed in Chrome, loading unpacked folders, and managing installed extensions. Declared extension controls open in a separate window. Extensions are isolated from the browser interface and disabled in private windows.

A local Manifest V3 test extension opened its controls, configured the profile proxy, and served a page through that proxy. Disable and removal were tested. Browsec 4.1.2 opened its first-use screen and rendered its VPN controls. Live Browsec server switching remains unverified and requires the user to accept Browsec’s terms. The installer ships Luxi itself, and Browsec is installed separately per profile. Direct Store installation, automatic Store updates, and OS-wide VPN routing are unavailable.

- Installer filename is `setup.exe`. The installer is unsigned.
- Targets Windows 10 build 19041 or later and Windows 11 on x64. Tested on Windows 11 x64.
- Requires Microsoft Edge WebView2 Evergreen. Setup detects the runtime and offers Microsoft’s download page when it is absent.
- The release build script prints the installer’s SHA-256 checksum.

## Known limitations

- Luxi detects WebView2 audio and its own in-progress downloads. Use **Keep running in background** for forms, uploads, and calls.
- Speed Dial and the frame support local wallpaper files. Wallpaper presets, tint and brightness controls, and per-workspace themes are pending.
- Speed Dial folders, bookmark file import, theme presets, configurable shortcuts and aliases, customizable toolbars, and tracker-blocking rules are pending.
- Back/forward history inside an unloaded view, page application state, and work in progress may be lost when a page reloads.
- Picture-in-picture depends on site and runtime support. The installed-runtime path was exercised. Setup’s missing-runtime path, Windows 10, high-DPI and accessibility coverage, and extended stability and media benchmarks still need validation.
