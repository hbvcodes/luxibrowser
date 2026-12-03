# Luxi Browser

Luxi Browser 1.0.1 is a dark Windows desktop browser built in C# and WPF with the Microsoft Edge WebView2 Evergreen Runtime. Its Stitch-based HTML interface, icons and fonts are bundled locally. The address bar and Speed Dial use Google by default.

## Extensions

In an ordinary window, open **Browser menu → Extensions**. Choose **Import from Chrome** to copy an installed extension into Luxi, or **Load unpacked** to load a folder in place. Select the version folder containing `manifest.json`. When Chrome uses its default Windows data location, extensions live under `%LOCALAPPDATA%\Google\Chrome\User Data\<profile>\Extensions\<extension-id>\<version>`.

Open the installed extension’s row to enable, disable, remove, or open its declared controls page. Updates require a fresh import. An extension without a stable ID may appear as a separate entry. Direct Chrome Web Store installation and automatic Store updates are unavailable. Luxi’s local test extension successfully routed an HTTP page through a proxy. VPN providers that depend on Chrome’s toolbar, identity, or a provider-specific extension ID may require additional support.

Luxi includes Speed Dial, bookmarks and history, workspaces, horizontal and vertical tabs, Split View and Quick Compare, downloads, private windows, reader view, a reading list, session snapshots, and keyboard tab search. Middle-click a tab to close it. Press **Ctrl+Shift+P** for the command palette or **Ctrl+Shift+M** for the performance panel.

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

Build from Windows with the .NET 10 SDK and Inno Setup 6. Open PowerShell in the repository root and run:

```powershell
dotnet build -c Release --source https://api.nuget.org/v3/index.json
./build.ps1
```

Pass `-Dotnet` or `-Iscc` to use non-default tool paths. The packaging script writes `dist/setup.exe` and prints its SHA-256 checksum. The installer is unsigned.

See [benchmarks](BENCHMARKS.md), [release notes](RELEASE.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
