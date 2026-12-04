# Luxi Beta 0.0.7

The toolbar’s puzzle-piece button lists your installed extensions. Their controls open in a compact popup within the Luxi window.

For a fresh installation, use `luxibrowsersetup.exe` from Beta 0.0.6 and then choose **Browser menu → Check for updates**.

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
