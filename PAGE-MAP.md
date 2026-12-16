# Luxi Browser page map

Luxi uses a two-row horizontal layout with tabs above the address bar. A slim feature rail gives the most-used panels a permanent entry point. Vertical tabs can sit on either side of the webpage. Open **Help and page map** from the rail or browser menu to search for and open a screen inside Luxi.

## Where everything opens

| Surface | How to get there | What it does |
| --- | --- | --- |
| Speed Dial | **Ctrl+T**, **+**, or Home with an empty homepage | Type immediately into the search field. Preview calculations and unit conversions. Drag saved shortcuts to reorder or middle-click for a background tab. |
| Webpage | Address bar, Speed Dial, or a library result | Browse with back, forward, reload, find, zoom, and fullscreen. The browser frame is separate from the opaque page viewport. |
| Address suggestions | Type into the address bar | Suggest local bookmarks and history. Search terms use the configured engine. Google and DuckDuckGo have built-in aliases. |
| Private browsing | Browser menu or **Ctrl+Shift+N** | Opens a separate private window. Its visits stay out of ordinary history and session restore. |
| Page recovery | Select an unloaded tab or encounter a renderer failure | Selecting an unloaded tab reopens it. The recovery screen offers **Reload tab** after a manual unload or failed renderer. |
| Workspaces | Tab strip workspace picker or rail | Switch, add, and rename workspaces. Move tabs between them from the tab menu. |
| Command palette and tab search | Toolbar search icon or **Ctrl+Shift+P** | Find tabs, bookmarks, actions, keyboard shortcuts and settings. Use the arrow keys to choose a result. |
| Tab menu | Right-click a horizontal or vertical tab | Duplicate, copy the link, mute, pin, move, split or close related tabs. **Tab resources** holds background protection, resource mode and manual unload. |
| Recently closed | Browser menu or History | Choose from the last 100 tabs closed in this window. **Ctrl+Shift+T** directly reopens the last one. |
| Split View | Right-click a second tab → **Open in Split View** | Opens two panes with a draggable divider and a focus outline. Both visible panes count as foreground. |
| Quick Compare | Right-click a web link → **Compare in Split View** | Opens the link beside the current page. Close Split View from the browser menu. |
| Bookmarks | Rail or palette | Search saved pages or manage one with **⋯**. Use the toolbar star or **Ctrl+D** to save the current page. |
| History | Rail, browser menu, or **Ctrl+H** | Search recently visited pages in the ordinary profile. |
| Downloads | Rail, browser menu, or **Ctrl+J** | View download state and progress, and cancel an active download. The save dialog appears when a download starts. |
| Reading list | Rail or palette | Save a page, show unread entries and use **⋯** to change read status, rename or remove an article. |
| Reader view | Browser menu on a compatible article | Choose theme, text size and line width. See word count, reading time and progress. |
| Find in page | Browser menu or **Ctrl+F** on a webpage | Enter a search term, then jump to matches in WebView2. |
| Media controls | Browser menu | Jump to an audible tab, mute the active page, or request picture-in-picture where the site supports it. |
| Site controls | Browser menu on a webpage | Set a hostname’s resource mode and reset saved permissions for the active origin. Permission requests appear when supported sites ask. |
| Session snapshots | Browser menu in an ordinary window | Save the current workspace’s tabs and reopen them here or in a new workspace. Background tabs load on selection. |
| Performance | Rail, browser menu, or **Ctrl+Shift+M** | View Luxi and WebView2 process totals, tab lifecycle states, the ordinary-view cap, and the reason a tab stays alive. |
| Settings | Rail, browser menu, or palette in an ordinary window | Search and edit preferences. Select a section on the left to browse it. |
| Page map | Rail, browser menu, palette, or About | Search feature destinations and open them. The map also points to the tab and link menus. |
| About Luxi Browser | Browser menu | See the browser version and installed WebView2 runtime version. |
| Windows installer | Run `luxibrowsersetup.exe` | Install per user, optionally add a desktop shortcut, and check for WebView2 Evergreen. Windows manages uninstall. |

## Settings destinations

| Section | Available controls |
| --- | --- |
| Appearance | Accent, separate local images for Speed Dial and frame, scaling, tab orientation and side, sidebar width, and Speed Dial columns. Previews show both background surfaces. |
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

The desktop redesign uses native window controls and static WPF graphics for the new-tab artwork. Local wallpapers can replace the Speed Dial artwork. Windows high contrast uses system brushes.
