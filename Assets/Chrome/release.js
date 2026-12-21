'use strict';
(() => {
  const releases = [
    ['0.1.12','Public beta updates','Luxi now checks the public GitHub beta feed. Your profile and settings stay in place.'],
    ['0.1.11','My day','Press Ctrl+Shift+E to plan today and tomorrow. Star priorities and track progress on Speed Dial. Unfinished tasks carry over.'],
    ['0.1.11','Tab cleanup','Ctrl+Shift+U finds duplicate, idle and sleeping tabs. Review them, move or close selected pages, and undo the last cleanup. Save form edits first.'],
    ['0.1.11','Organize saved pages','Ctrl+Shift+B opens bookmarks and reading list tools. Search, apply tags in bulk and filter unread pages.'],
    ['0.1.11','Command palette','Press Ctrl+Shift+P to pin commands, filter tabs, saved pages and recent history, or try 12 km to mi.'],
    ['0.1.10','Connection settings','Open Settings → VPN and proxy to configure browser routing.'],
    ['0.1.9','Light mode','Open the browser menu and select Appearance to cycle between Dark, Light and System. Website colors are unchanged.'],
    ['0.1.9','Signed-in devices','Open Account → Devices to review your sessions and see when each last refreshed.'],
    ['0.1.8','Search every workspace','Press Ctrl+Shift+Space to find a tab by title, address, group or workspace. Use the arrow keys and Enter to switch, or Shift+Delete to close an unpinned tab.'],
    ['0.1.8','Live find','Ctrl+F highlights matches and counts results as you type. Match case or whole words and move through results with Enter and Shift+Enter.'],
    ['0.1.8','Download manager','Search and filter transfers, pause or resume supported downloads, and remove individual records. New downloads can be revealed in Explorer.'],
    ['0.1.8','Reader controls','Choose a typeface and line spacing, focus on a few lines at a time, or jump through an article with the progress slider. Luxi remembers your position in each open tab.'],
    ['0.1.8','Tab controls','Click a speaker or press Ctrl+M to mute a tab. Stop loads from the toolbar. Ctrl+Shift+L opens Split View or swaps sides. New tabs now stay in F11 fullscreen.'],
    ['0.1.7','Account in a tab','Open luxi://account for your synced logins. After a supported sign-in form is submitted, choose the save prompt to enter the login in Account.'],
    ['0.1.7','Extensions','Manage installed extensions in luxi://extensions. Use Add to Luxi on a Chrome Web Store listing and review permissions before installation.'],
    ['0.1.7','Fullscreen & forms','Focus and Customize stay visible in fullscreen. Form validation follows Luxi’s dark theme.'],
    ['0.1.6','Account','Use your email and password to sign in. Logins added in Account sync automatically with end-to-end encryption. Browser autofill stays separate.'],
    ['0.1.6','Across devices','Sign in to LuxiAccount.html in a browser to see your saved logins. History and bookmarks are shared only when you choose Save to account. Older encrypted data stays separate.'],
    ['0.1.5','Default browser','Open Settings → Set Luxi as default browser, then confirm in Windows. Web links and HTML files open in your running Luxi window.'],
    ['0.1.4','Desktop notifications','Click a desktop alert to return to the exact tab and workspace. Closing Luxi keeps it in the system tray when notification tabs are open. Right-click the tray icon to quit.'],
    ['0.1.3','Site notifications','Click a notification to return to its tab. Open Site controls to allow, block or reset notifications for an HTTPS site.'],
    ['0.1.3','Luxi site prompts','Permission requests and website dialogs now show the requesting site in a dark glass card. Right-click menus use Luxi styling.'],
    ['0.1.2','Sign-in popups','Sign-in tabs can now return results to the original page and close automatically. Luxi keeps both tabs awake for up to ten minutes.'],
    ['0.1.1','Your update guide','Review everything added since your last version. Reopen this guide from the browser menu.'],
    ['0.1.0','Tab Atlas','Search tabs visually and move several into a workspace with Ctrl+Shift+A.'],
    ['0.1.0','Capture','Crop, draw, number steps and redact a screenshot with Ctrl+Shift+S. Save a PNG or copy it.'],
    ['0.1.0','Notes and Focus','Press Ctrl+Shift+Y for searchable notes and page attachments. Start a focus timer with optional rain or breeze sounds.'],
    ['0.1.0','Personal Speed Dial','Choose Silk, Orbit or a still background. Set the clock, colour, motion and greeting.'],
    ['0.1.0','Sharing and snapshots','Copy clean links or Markdown links. Rename or delete saved workspace snapshots.'],
    ['0.0.9','Instant search','New tabs focus search and keep separate drafts. Preview calculations and unit conversions or search with !yt, !w, !gh, !maps and !img.'],
    ['0.0.9','Faster tab controls','Drag shortcuts, open them in the background, duplicate or mute tabs, close duplicates and pick recently closed tabs. Ctrl+1–9 switches tabs.'],
    ['0.0.9','Reading and bookmarks','Organize saved pages, filter unread articles and customize Reader themes and widths. See reading time and progress.'],
    ['0.0.8','Extension popup refinements','A refined puzzle icon and improved popup sizing keep controls within the window.'],
    ['0.0.7','Toolbar extensions','Open extension controls from the puzzle button without leaving the page.'],
    ['0.0.6','Simpler setup','Luxi artwork and a streamlined extensions page with no preselected extensions.'],
    ['0.0.5','Extension panels','Open supported extension side panels. Some desktop integrations require a supported external browser.'],
    ['0.0.4','More reliable restarts','The updater waits for the browser to exit before replacing files.'],
    ['0.0.3','Update verification','Check downloaded update files using SHA-256.'],
    ['0.0.2','Extensions and sign-ins','Install compatible Chrome Web Store extensions with signature checks. Manage saved passwords and open Windows passkey settings.'],
    ['0.0.1','Browsing essentials','Search with Google, use Speed Dial, pin and group tabs, switch between horizontal and vertical tabs, and open private windows.'],
    ['0.0.1','Workspaces and Split View','Organize tabs in workspaces, save sessions, compare two pages and open links beside the current one.'],
    ['0.0.1','Library and reading','Save bookmarks and articles, use Reader view, find text, view downloads and clear history or searches separately.'],
    ['0.0.1','Browser tools','Open the command palette with Ctrl+Shift+P. Control media, site permissions, tab memory and background activity. Customize wallpapers and export settings.'],
    ['0.0.1','In-place updates','Check for beta releases from the browser menu and restart to update.']
  ];
  const compare = (a,b) => {
    const x = a.split('.').map(Number), y = b.split('.').map(Number);
    return x[0]-y[0] || x[1]-y[1] || x[2]-y[2];
  };
  const dialog = document.createElement('dialog');
  dialog.id = 'release-dialog';
  dialog.setAttribute('aria-labelledby','release-heading');
  dialog.innerHTML = `
    <button id="release-close" aria-label="Close update guide">×</button>
    <div class="receipt-mark"><svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="m5 12 4 4L19 6"/></svg></div>
    <div id="release-version"></div><h2 id="release-heading"></h2>
    <p id="release-lead"></p>
    <div class="release-actions"><button id="release-new">See new features</button><button id="release-all">Read full feature list</button></div>
    <label id="release-range">Changes since <select aria-label="Previous version"></select> ▾</label>
    <div id="release-items" tabindex="0"></div>`;
  document.body.append(dialog);
  const range = dialog.querySelector('select');
  const list = byId('release-items');
  let model, origin;
  function display(full) {
    const from = range.value;
    byId('release-range').hidden = full;
    byId('release-new').setAttribute('aria-pressed', String(!full));
    byId('release-all').setAttribute('aria-pressed', String(full));
    list.replaceChildren();
    let last;
    for (const [version,title,detail] of releases) {
      if (compare(version,model.version)>0 || (!full && compare(version,from)<=0)) continue;
      if (last !== version) {
        const heading = document.createElement('h3');
        heading.textContent = 'Luxi ' + version;
        list.append(heading);
        last = version;
      }
      const row = document.createElement('article');
      row.dataset.version = version;
      const label = document.createElement('strong');
      label.textContent = title;
      const text = document.createElement('p');
      text.textContent = detail;
      row.append(label,text);
      list.append(row);
    }
    list.scrollTop = 0;
    list.hidden = false;
  }
  range.onchange = () => display(false);
  byId('release-new').onclick = () => display(false);
  byId('release-all').onclick = () => display(true);
  byId('release-close').onclick = () => dialog.close();
  dialog.onclose = () => {
    send('receipt-close');
    scheduleLayout();
    if (origin?.isConnected) origin.focus({preventScroll:true});
  };
  host.addEventListener('message', ({data}) => {
    if (data.type !== 'receipt') return;
    model = data;
    origin = document.activeElement;
    closeMenus();
    range.replaceChildren();
    const versions = [...new Set(releases.map(r=>r[0]))].filter(v=>compare(v,data.version)<0);
    for (const version of versions) range.add(new Option(version,version));
    if (versions.includes(data.previous)) range.value = data.previous;
    byId('release-version').textContent = (data.beta ? 'Luxi Beta ' : 'Luxi ') + data.version;
    byId('release-heading').textContent = data.success ? 'Update successful' : 'What’s new';
    byId('release-lead').textContent = data.previous ? 'See what’s changed since ' + data.previous + ' or explore every feature.' :
      'Choose your previous version to see what’s new, or browse all features.';
    dialog.querySelector('.receipt-mark').hidden = !data.success;
    display(false);
    list.hidden = data.success;
    byId('release-range').hidden = data.success && !!data.previous;
    dialog.showModal();
    byId('release-new').focus();
    scheduleLayout();
  });
})();
