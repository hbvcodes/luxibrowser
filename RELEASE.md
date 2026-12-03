# Luxi Browser 0.1.0-beta.1

The first Windows x64 beta ships the WPF browser shell, Speed Dial, workspaces, lazy session restore, per-tab resource overrides, Split View, private windows, downloads, and reading tools.

- Installer filename is `luxisetup.exe`. The installer is unsigned.
- Targets Windows 10 build 19041 or later and Windows 11 on x64. Tested on Windows 11 x64.
- Requires Microsoft Edge WebView2 Evergreen. Setup detects the runtime and offers Microsoft’s download page when it is absent.
- The release build script prints the installer’s SHA-256 checksum.

## Beta limitations

- Luxi detects WebView2 audio and its own in-progress downloads. Use **Keep running in background** for forms, uploads, and calls.
- Speed Dial and the frame support local wallpaper files. Wallpaper presets, tint and brightness controls, native backdrop effects, and per-workspace themes are pending.
- Tab groups, Speed Dial folders, bookmark file import, theme presets, configurable shortcuts and aliases, customizable toolbars, and tracker-blocking rules are pending.
- Back/forward history inside an unloaded view, page application state, and work in progress may be lost when a page reloads.
- Picture-in-picture depends on site and runtime support. The installed-runtime path was exercised. Setup’s missing-runtime path, Windows 10, high-DPI and accessibility coverage, and extended stability and media benchmarks still need validation.
