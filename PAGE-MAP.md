# Luxi Beta 0.1.0 page map

Tabs sit above the address bar or vertically on either side of the webpage. The slim dock on the left is called the rail below. Select **Help & Page map** on the rail to browse destinations, or press **Ctrl+Shift+P** and type the name of an action.

## Where everything opens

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
| Tab Atlas | Tab overview icon, browser menu or **Ctrl+Shift+A** | Search across workspaces, filter by workspace, open a tab in Split View or move several tabs together. Available previews stay in memory and are disabled in private windows. |
| Command palette and tab search | Toolbar search icon or **Ctrl+Shift+P** | Find tabs, bookmarks, actions, keyboard shortcuts and settings. Use the arrow keys to choose a result. |
| Tab menu | Right-click a horizontal or vertical tab | Duplicate, copy the link, mute, pin, move, split or close related tabs. **Tab resources** holds background protection, resource mode and manual unload. |
| Recently closed | Browser menu or History | Choose from the last 100 tabs closed in this window. **Ctrl+Shift+T** directly reopens the last one. |
| Split View | Right-click a second tab → **Open in Split View** | Opens two panes with a draggable divider and a focus outline. Both visible panes count as foreground. |
| Quick Compare | Right-click a web link → **Compare in Split View** | Opens the link beside the current page. Close Split View from the browser menu. |
| Bookmarks | Rail or palette | Search saved pages or manage one with **⋯**. Use the toolbar star or **Ctrl+D** to save the current page. |
| History | Rail or **Ctrl+H** | Search visited pages, clear searches separately or clear browsing history. |
| Downloads | Rail, **Ctrl+J** or `luxi://downloads` | Track or cancel active downloads. Clearing download history leaves saved files in place. |
| Extensions | Browser menu → **Extensions** or `luxi://extensions` | Add and manage extensions. Use the puzzle piece on the toolbar to open installed controls. |
| Reading list | Rail or palette | Save a page, show unread entries and use **⋯** to change read status, rename or remove an article. |
| Reader view | Browser menu on a compatible article | Choose theme, text size and line width. See word count, reading time and progress. |
| Find in page | Browser menu or **Ctrl+F** on a webpage | Enter a search term, then jump to matches in WebView2. |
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

## Remaining design destinations from the brief

| Destination | Requested additions |
| --- | --- |
| Speed Dial and workspace appearance | Shortcut folders, bookmark import, wallpaper presets, brightness and tint, and workspace-specific backgrounds, accents, and icons. |
| Browser layout and keyboard settings | Native backdrop and glass intensity controls, adjustable toolbar order, sidebar visibility and labels, tab sizing, density, interface scaling, docked panels, editable shortcuts with conflict detection, and configurable search aliases. |
| Site controls | Tracker blocking with exceptions and a fuller permission inspector. |

The Silk and Orbit backgrounds are drawn locally. Turn off **Animate scene** in **Customize** for a still image or select **Still** for a plain background.
