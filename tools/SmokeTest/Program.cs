using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Luxi;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

// Runs the real chrome and its message bridge with a fresh, disposable profile.
// No global keystrokes, user accounts, external websites or desktop installation.
internal static class Program
{
    private static readonly string Profile = Path.Combine(Path.GetTempPath(), "LuxiSmoke-" + Guid.NewGuid().ToString("N"));
    private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
    private static BrowserWindow window = null!;
    private static WebView2CompositionControl View => Field<WebView2CompositionControl>("chromeView");
    private static T Field<T>(string name) => (T)typeof(BrowserWindow).GetField(name, NonPublic)!.GetValue(window)!;
    private static object? Call(string name, params object[] args) => typeof(BrowserWindow).GetMethod(name, NonPublic)!.Invoke(window, args);
    private static void Shortcut(Key key, bool shift = false) =>
        Call("HandleShortcut", key, ModifierKeys.Control | (shift ? ModifierKeys.Shift : ModifierKeys.None));

    [STAThread]
    public static int Main()
    {
        Directory.CreateDirectory(Profile);
        Environment.SetEnvironmentVariable("LUXI_DATA_DIR", Profile);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int result = 1;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                File.WriteAllText(Path.Combine(Profile, "library.json"), JsonSerializer.Serialize(new LibraryData
                {
                    Bookmarks = [new("Alpha", "https://alpha.invalid/"), new("Beta", "https://beta.invalid/")],
                    Reading = [new("First story", "https://first.invalid/")]
                }));
                File.WriteAllText(Path.Combine(Profile,"downloads.json"), JsonSerializer.Serialize(new[] {
                    new { Id=Guid.NewGuid(), File="manual.pdf", Started=DateTimeOffset.Now, State="Completed", Bytes=4096, Total=4096, Destination=Path.Combine(Profile,"missing.pdf") },
                    new { Id=Guid.NewGuid(), File="partial.zip", Started=DateTimeOffset.Now, State="Interrupted", Bytes=1234, Total=6000, Destination="" }
                }));
                if(Environment.GetEnvironmentVariable("LUXI_TEST_FEED")=="1")
                {
                    await TestFeed();
                    result=0;
                    return;
                }
                await Test();
                await TestDefaultBrowser();
                await TestProxy();
                await TestReceipt("0.0.7", true);
                await TestReceipt("0.1.0", false);
                result = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally
            {
                foreach (Window open in app.Windows.Cast<Window>().ToArray()) open.Close();
                for (int i = 0; i < 80 && app.Windows.Count > 0; ++i) await Task.Delay(50);
                app.Shutdown();
            }
        });
        app.Run();
        return result;
    }

    private static async Task TestFeed()
    {
        var type=typeof(BrowserWindow).Assembly.GetType("Luxi.ReleaseUpdates")!;
        async Task<object?> Run(string method, params object[] args)
        {
            var task=(Task)type.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,args)!;
            await task;
            return task.GetType().GetProperty("Result")!.GetValue(task);
        }
        var current=typeof(BrowserWindow).Assembly.GetName().Version!;
        if ((bool)type.GetProperty("PrivateBeta",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!)
            throw new Exception("Public build selected the private feed");
        var update=await Run("Check",new Version(current.Major,current.Minor,current.Build-1,0)) ?? throw new Exception("No public update");
        if(await Run("Check",current)!=null)throw new Exception("Repeat update");
        var staged=await Run("Download",update,new Progress<int>());
        Console.WriteLine("PASS public update download "+staged!.GetType().GetProperty("Package")!.GetValue(staged));
    }

    private static async Task TestProxy()
    {
        var parse=typeof(BrowserWindow).GetMethod("ProxyEndpoint",BindingFlags.Static|BindingFlags.NonPublic)!;
        foreach(var invalid in new[]{"file:///tmp/a","http://example.org:8080","https://host:443/path","https://user:secret@host"})
            if(parse.Invoke(null,[invalid])!=null)throw new Exception("Unsafe proxy accepted");
        using var server=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        server.Start();
        var proxy=(string?)parse.Invoke(null,["http://127.0.0.1:"+((System.Net.IPEndPoint)server.LocalEndpoint).Port]);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var token=timeout.Token;
        var fixture=Task.Run(async()=>{
            while(true)
            {
                using var client=await server.AcceptTcpClientAsync(token);
                using var stream=client.GetStream();
                using var reader=new StreamReader(stream);
                string? line=await reader.ReadLineAsync(token);
                while(!string.IsNullOrEmpty(await reader.ReadLineAsync(token))){}
                var match=line?.Contains("http://luxi-network-test.invalid/fixture")==true;
                await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nConnection: close\r\n\r\nverified"),token);
                if(match)return;
            }
        });
        var env=await CoreWebView2Environment.CreateAsync(userDataFolder:Path.Combine(Profile,"ProxyTest"),
            options:new CoreWebView2EnvironmentOptions{AdditionalBrowserArguments="--proxy-server="+proxy});
        using var view=new WebView2CompositionControl();
        var host=new Window{Content=view,ShowInTaskbar=false,Left=-12000};
        host.Show();
        try
        {
            await view.EnsureCoreWebView2Async(env);
            view.CoreWebView2.Navigate("http://luxi-network-test.invalid/fixture");
            await fixture;
            await Until(async()=>await view.CoreWebView2.ExecuteScriptAsync("document.body?.innerText.trim()==='verified'")=="true","WebView2 routed through local proxy");
        }
        finally{host.Close();}
    }

    private static async Task Until(Func<Task<bool>> predicate, string name)
    {
        for (int i = 0; i < 180; i++)
        {
            if (await predicate()) { Console.WriteLine("PASS " + name); return; }
            await Task.Delay(50);
        }
        throw new Exception("Timed out waiting for " + name);
    }

    private static Task<string> Js(string script) => View.CoreWebView2.ExecuteScriptAsync(script);
    private static Task Expect(string script, string name) => Until(async () => await Js("Boolean(" + script + ")") == "true", name);
    private static async Task Capture(string name)
    {
        if (Environment.GetEnvironmentVariable("LUXI_TEST_SCREENSHOTS") is not { Length: > 0 } directory) return;
        await Task.Delay(200);
        using var image = File.Create(Path.Combine(directory, name + ".png"));
        await View.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
    }

    private sealed class TestBrowser(bool isPrivate) : BrowserWindow(isPrivate)
    {
        protected override string? ChooseDownloadPath(string name) =>
            name == "luxi-transfer.txt" ? Path.Combine(Profile,name) : null;
    }

    private static async Task Open(bool isPrivate)
    {
        window = new TestBrowser(isPrivate) { ShowInTaskbar = false, Left = -12000, Top = -12000 };
        window.Show();
        await Until(() => Task.FromResult(Field<bool>("chromeReady")), "Chrome ready");
        if (!isPrivate) await TestAccount();
        await Expect("document.activeElement.id === 'dial-input' && !search.value && state.tabs.length === 1",
            isPrivate ? "Private Speed Dial focus" : "Initial Speed Dial focus");
        if (!isPrivate)
        {
            await Js("byId('luxi-theme').click()");
            await Task.Delay(300);
            await Capture("light");
            await Js("byId('luxi-theme').click();byId('luxi-theme').click()");
        }
    }

    private static async Task TestDefaultBrowser()
    {
        var type = typeof(BrowserWindow).Assembly.GetType("Luxi.DefaultBrowser")!;
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        const string exe = @"C:\Luxi Browser\LuxiBrowser.exe";
        var registration = (IEnumerable<(string Path, string Name, string Value)>)type.GetMethod("Registration", flags)!.Invoke(null,[exe])!;
        string path = @"Software\LuxiSmoke-" + Guid.NewGuid().ToString("N");
        var root = Microsoft.Win32.Registry.CurrentUser;
        using (var test = root.CreateSubKey(path, true, Microsoft.Win32.RegistryOptions.Volatile))
        {
            foreach (var (key,name,value) in registration)
            {
                using var sub = test.CreateSubKey(key,true,Microsoft.Win32.RegistryOptions.Volatile);
                sub.SetValue(name,value);
            }
            using var apps = test.OpenSubKey(@"Software\RegisteredApplications")!;
            var cap = apps.GetValue("Luxi Browser") as string;
            using var protocols = test.OpenSubKey(cap + @"\URLAssociations")!;
            using var files = test.OpenSubKey(cap + @"\FileAssociations")!;
            using var command = test.OpenSubKey(@"Software\Classes\LuxiBrowserHTML\shell\open\command")!;
            if ((string?)protocols.GetValue("https") != "LuxiBrowserHTML" || (string?)protocols.GetValue("http") != "LuxiBrowserHTML"
                || (string?)files.GetValue(".html") != "LuxiBrowserHTML" || (string?)command.GetValue("") != "\""+exe+"\" \"%1\"")
                throw new Exception("Invalid default browser registration");
        }
        root.DeleteSubKeyTree(path);
        Console.WriteLine("PASS Isolated Windows default app registration");
        var file = Path.Combine(Profile,"Local page.html");
        File.WriteAllText(file,"<!doctype html><title>Local test page</title>");
        string? Target(string input) => (string?)type.GetMethod("Target",flags)!.Invoke(null,[input]);
        if (Target("javascript:alert(1)")!=null || Target("https://example.invalid/") == null || Target(file)==null)
            throw new Exception("Invalid URL handling");
        var launch = typeof(BrowserWindow).Assembly.GetType("Luxi.ExternalLaunch")!;
        using var listener = (IDisposable)Activator.CreateInstance(launch)!;
        var task = (Task)launch.GetMethod("Listen",NonPublic)!.Invoke(listener,[window])!;
        Console.WriteLine("PASS External URL validation");
        if (!await Task.Run(() => (bool)launch.GetMethod("Forward",flags)!.Invoke(null,[file])!).WaitAsync(TimeSpan.FromSeconds(5))) throw new Exception("Could not forward HTML file");
        Console.WriteLine("PASS External URL forwarded");
        await Until(()=>Task.FromResult(Field<BrowserTab>("focused").Data.Title=="Local test page"),"External HTML opens in running Luxi");
        listener.Dispose();
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Call("CloseTab",Field<BrowserTab>("focused"));
    }

    private static async Task TestAccount()
    {
        await Until(() => Task.FromResult(Field<BrowserTab>("focused")?.Data.Url == "luxi://account" && Field<BrowserTab>("focused")?.AccountView?.CoreWebView2 != null), "Account tab offered");
        var account = Field<BrowserTab>("focused").AccountView!.CoreWebView2;
        Task<string> Run(string js) => account.ExecuteScriptAsync(js);
        async Task Check(string js, string label)
        {
            try { await Until(async () => await Run("Boolean("+js+")") == "true", label); }
            catch { Console.WriteLine(await Run("document.getElementById('status')?.textContent")); throw; }
        }
        await Check("!busy && creating && !$('gate').hidden && !$('pin') && $('email').type==='email'", "Simple email signup");
        await Check("!!$('devices') && !!$('refreshDevices') && $('home').hidden","Device list behind sign-in");
        await Js("byId('luxi-theme').click()");
        await Check("document.documentElement.classList.contains('light')","Account light mode");
        await Expect("document.documentElement.classList.contains('luxi-light')","Browser light mode");
        await Js("byId('luxi-theme').click();byId('luxi-theme').click()");
        await Check("!document.documentElement.classList.contains('light')","Account dark mode restored");
        await Run("$('submit').click()");
        await Check("!!document.querySelector('.field-error')","Themed required field");
        if (Environment.GetEnvironmentVariable("LUXI_LIVE_ACCOUNT_TEST") == "1")
        {
            var email=Guid.NewGuid().ToString("N")+"@example.invalid";
            string login=$"$('email').value='{email}';$('auth').value='{Guid.NewGuid():N}';$('submit').click()";
            await Run("$('remember').checked=true;"+login);
            await Check("session && !$('home').hidden && !busy","Email registration");
            Console.WriteLine("Disposable test id "+await Run("session.uid"));
            await Run("$('add').click();$('site').value='example.invalid';$('username').value='test';$('secret').value='test-value';$('editor').requestSubmit()");
            await Check("revision && entries.length===1 && !busy && !$('entries').textContent.includes('test-value')","Automatic encrypted sync");
            await Check("!savedSession.includes('test-value')","Saved session excludes logins");
            Field<LibraryData>("library").History.Add(new Link("Synthetic history","https://history.invalid/"));
            await Run("tab('library');$('share').click()");
            await Check("$('ask').open","History opt-in");
            await Run("$('ask').close('yes')");
            await Check("historyItems.length && !busy","History synced");
            Field<LibraryData>("library").History.RemoveAll(l=>l.Url=="https://history.invalid/");
            var second = new WebView2CompositionControl();
            var host = new Window {Content=second,ShowInTaskbar=false,Left=-12000,Top=-12000};
            host.Show();
            await second.EnsureCoreWebView2Async(account.Environment);
            var desktop=account;
            account=second.CoreWebView2;
            account.Settings.IsPasswordAutosaveEnabled=false;
            account.Navigate(new Uri(Path.GetFullPath("dist/LuxiAccount.html")).AbsoluteUri);
            await Check("!creating && !native","Companion sign in");
            await Run(login);
            await Check("!busy && entries[0]?.password==='test-value' && historyItems.some(h=>h.Url==='https://history.invalid/') && bookmarks.length>0","Second device decrypts automatically");
            await Run("$('entries').querySelector('button').click()");
            await Check("$('entries').textContent.includes('test-value')","Reveal password");
            await Run("edit(entries[0]);$('secret').value='changed-value';$('editor').requestSubmit()");
            await Check("!busy && entries[0]?.password==='changed-value'","Second device saves edit");
            await Run("$('logout').click()");
            await Check("!session && !busy && !entries.length && !$('entries').textContent.includes('test-value')","Sign out clears data");
            second.Dispose();
            host.Close();
            account=desktop;
            await Run("location.reload()");
            await Check("!busy && !!session && entries[0]?.password==='changed-value'","Remembered session restores remote change");
            await Run("$('logout').click()");
            await Check("!busy && !session && !savedSession","Sign out removes session");
        }
        Call("CloseTab", Field<BrowserTab>("focused"));
        await Expect("state.tabs.length === 1 && state.speedDial", "Account closes like a tab");
        await Js("search.focus()");
    }

    private static async Task TestReceipt(string from, bool skipped)
    {
        File.WriteAllText(Path.Combine(Profile, "beta-version.json"), JsonSerializer.Serialize(new { Installed = from }));
        Call("ShowUpdateReceipt", false);
        await Expect("byId('release-dialog').open && byId('release-heading').textContent === 'Update successful'", "Upgrade from " + from);
        await Js("byId('release-new').click()");
        await Expect("document.querySelector('#release-range select').value === '" + from + "' && !!document.querySelector('article[data-version=\"0.0.8\"]') === " + (skipped ? "true" : "false") + " && !document.querySelector('article[data-version=\"0.0.7\"]')", "Cumulative release boundary");
        await Js("byId('release-all').click()");
        await Expect("!!document.querySelector('article[data-version=\"0.0.1\"]')", "Full feature list");
        await Js("byId('release-close').click()");
        await Task.Delay(100);
        Call("ShowUpdateReceipt", false);
        await Task.Delay(100);
        await Expect("!byId('release-dialog').open", "No repeat on same version");
    }

    private static async Task TestProductivity()
    {
        await Js("byId('day-launch').click()");
        await Expect("!!byId('day-entry')","My day opens");
        await Js("byId('day-entry').value='Write draft';byId('day-form').requestSubmit()");
        await Expect("byId('day-count').textContent==='0/1' && document.querySelector('.day-task')","Create task");
        await Js("document.querySelector('.day-star').click()");
        await Expect("document.querySelector('.day-star').getAttribute('aria-pressed')==='true'","Star task");
        await Capture("day");
        await Js("document.querySelector('.day-check').click()");
        await Expect("byId('day-count').textContent==='1/1'","Task progress");
        await Js("luxiTools.close()");
        Shortcut(Key.B,true);
        await Expect("!!byId('lp-search')","Library opens");
        await Js("byId('lp-select').click();byId('lp-tag').value='Research';byId('lp-add').click()");
        await Expect("byId('lp-results').innerText.includes('Research')","Apply tags");
        await Capture("library-plus");
        await Js("luxiTools.close()");
        Shortcut(Key.P,true);
        await Expect("visible(palette) && !!document.querySelector('.command-pin')","Command palette pins");
        await Js("document.querySelector('.command-pin').click();document.querySelector('[data-kind=bookmark]').click()");
        await Expect("byId('palette-results').innerText.includes('Alpha') && !byId('palette-results').innerText.includes('New tab')","Palette bookmarks filter");
        await Js("document.querySelector('[data-kind=all]').click();paletteInput.value='45*2';paletteInput.dispatchEvent(new Event('input'))");
        await Expect("document.querySelector('.command-answer .mini-title')?.textContent==='90'","Palette calculation");
        await Js("paletteInput.value='';paletteInput.dispatchEvent(new Event('input'))");
        await Capture("commands");
        await Js("hidePanel(true)");
        var tabs=Field<List<BrowserTab>>("tabs");
        var space=Field<BrowserTab>("focused").Data.Workspace;
        const string url="https://cleanup.invalid/article";
        foreach(var pinned in new[]{true,false})
            tabs.Add(new BrowserTab(new TabRecord{Url=url,Title="Duplicate article",Workspace=space,Pinned=pinned}));
        Shortcut(Key.U,true);
        await Expect("document.querySelectorAll('#cleanup-list input[type=checkbox]').length===1","Only safe duplicate offered");
        await Capture("cleanup");
        tabs.Single(t=>t.Data.Url==url && t.Data.Pinned).Data.Url=url+"/changed";
        await Js("byId('cleanup-select').click();byId('cleanup-close').click()");
        await Expect("visible(entryModal)","Confirm stale duplicate review");
        await Js("byId('entry-submit').click()");
        await Expect("byId('cleanup-status')?.textContent.includes('original tab changed')","Keep last copy when original changes");
        tabs.Single(t=>t.Data.Url==url+"/changed").Data.Url=url;
        await Js("byId('cleanup-refresh').click()");
        await Expect("document.querySelectorAll('#cleanup-list input[type=checkbox]').length===1","Refresh duplicate review");
        await Js("byId('cleanup-select').click();byId('cleanup-close').click()");
        await Expect("visible(entryModal)","Confirm tab cleanup");
        await Js("byId('entry-submit').click()");
        await Until(()=>Task.FromResult(tabs.Count(t=>t.Data.Url==url)==1 && tabs.Any(t=>t.Data.Url==url && t.Data.Pinned)),"Cleanup keeps pinned copy");
        await Expect("byId('cleanup-undo') && !byId('cleanup-undo').disabled","Cleanup undo available");
        await Js("byId('cleanup-undo').click()");
        await Until(()=>Task.FromResult(tabs.Count(t=>t.Data.Url==url)==2),"Cleanup undo restores tab");
        await Js("luxiTools.close()");
        foreach(var tab in tabs.Where(t=>t.Data.Url==url).ToList())Call("CloseTabInternal",tab,false);
        await Expect("state.tabs.length===1","Cleanup fixture removed");
    }

    private static async Task Test()
    {
        await Open(false);
        await TestProductivity();
        Call("ToggleFullscreen");
        await Expect("state.fullscreen && [...document.querySelectorAll('#home-controls button')].every(b=>b.offsetWidth>0 && b.getBoundingClientRect().bottom<=innerHeight)", "Fullscreen Speed Dial controls");
        Shortcut(Key.T);
        await Expect("state.fullscreen && state.tabs.length===2 && document.activeElement===search","New tabs preserve browser fullscreen");
        Call("CloseTabInternal",Field<BrowserTab>("focused"),false);
        Call("ToggleFullscreen");
        await Until(()=>Task.FromResult(Field<WebView2CompositionControl>("warmPage")?.CoreWebView2 != null),"Extension profile ready");
        var folder=Directory.CreateDirectory(Path.Combine(Profile,"sample")).FullName;
        File.WriteAllText(Path.Combine(folder,"manifest.json"),"""{"name":"Sample extension","version":"1.0","manifest_version":3}""");
        var sample=await Field<WebView2CompositionControl>("warmPage").CoreWebView2.Profile.AddBrowserExtensionAsync(folder);
        Call("OpenExtensionStore");
        await Expect("state.extensionStore && byId('discover-list').children.length===4", "Discover extensions");
        await Expect("byId('installed-list').textContent.includes('Sample extension')", "Installed extension card");
        await sample.RemoveAsync();
        Call("CloseTabInternal", Field<BrowserTab>("focused"), false);
        Shortcut(Key.J);
        await Expect("document.querySelectorAll('.transfer-card').length===2","Download history loads");
        await Capture("transfers");
        await Js("const transferSearch=document.querySelector('.transfer-search');transferSearch.value='manual';transferSearch.dispatchEvent(new Event('input'))");
        await Expect("document.querySelectorAll('.transfer-card').length===1","Search download history");
        await Js("document.querySelector('.transfer-actions button').click()");
        await Expect("byId('downloads-list').innerText.includes('File moved')","Missing download handled");
        await Js("document.querySelector('.transfer-actions button').click()");
        await Expect("!document.querySelector('.transfer-card')","Remove individual download");
        Call("HandleShortcut",Key.Space,ModifierKeys.Control|ModifierKeys.Shift);
        await Expect("luxiSwitcher.isOpen() && document.querySelectorAll('#switcher-results [role=option]').length===2","Search across tabs");
        await Capture("switcher");
        await Js("const tabQuery=byId('switcher-query');tabQuery.value='Speed Dial';tabQuery.dispatchEvent(new Event('input'));tabQuery.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}))");
        await Expect("!luxiSwitcher.isOpen() && state.speedDial","Tab switcher selects result");
        Call("CloseTabInternal",Field<List<BrowserTab>>("tabs").Single(t=>t.Data.Url=="luxi://downloads"),false);
        await Js("search.focus()");
        await Expect("byId('silk').width > 300 && byId('dial-time').textContent.includes(':')", "Home artwork and clock");
        await Js("openTool('customize'); document.querySelector('[data-value=orbit]').click()");
        await Expect("state.home.scene === 'orbit'", "Orbit scene");
        await Capture("orbit");
        await Js("document.querySelector('[data-value=silk]').click();hidePanel(true)");
        await Expect("state.home.scene === 'silk'", "Restore Silk");
        await Js("openTool('focus');byId('focus-toggle').click()");
        await Expect("byId('focus-toggle').textContent.includes('Pause')", "Start Focus");
        await Js("byId('focus-reset').click();openTool('notes');byId('notes-new').click();byId('notes-editor').value='isolated note';byId('notes-editor').dispatchEvent(new Event('input'));hidePanel();openTool('notes')");
        await Expect("byId('notes-editor').value === 'isolated note'", "Reopen notes");
        await Js("hidePanel();search.focus()");
        await Js("search.value = '5 km to mi'; search.dispatchEvent(new Event('input'))");
        await Expect("byId('answer-value').textContent.startsWith('3.106')", "Local unit conversion");
        await Capture("speed-dial");
        await Js("byId('new-tab').click()");
        await Expect("state.tabs.length === 2 && document.activeElement === search && search.value === ''", "Plus button focuses an empty search");
        Shortcut(Key.L);
        await Expect("document.activeElement === address", "Ctrl+L still targets address");
        Shortcut(Key.T);
        await Expect("state.tabs.length === 3 && document.activeElement === search && !search.value", "Ctrl+T focuses Speed Dial");
        Shortcut(Key.D1);
        await Expect("document.activeElement === search && search.value === '5 km to mi'", "Draft belongs to original tab");
        await Js("byId('answer-use').click()");
        await Expect("search.value.endsWith(' mi') && document.activeElement === search", "Use local result");
        await Js("dialGrid.firstElementChild.dispatchEvent(new MouseEvent('auxclick', {button:1}))");
        await Expect("state.tabs.length === 4 && state.tabs[0].active && search.value.endsWith(' mi')", "Middle click opens shortcut in background");
        await Js("address.focus(); address.value='unfinished'; send('move-dial',{from:state.dial[0].url,to:state.dial[1].url})");
        await Expect("state.dial[0].title === 'Beta' && document.activeElement === address && address.value === 'unfinished'", "Reorder preserves address edit and focus");
        await Js("document.querySelector('#browser-menu [data-command=new]').click()");
        await Expect("state.tabs.length === 5 && !search.value && document.activeElement === search", "Menu opens focused Speed Dial");
        Shortcut(Key.K, true);
        await Expect("state.tabs.length === 6 && state.tabs[5].active", "Duplicate next to current tab");
        Shortcut(Key.Tab, true);
        await Expect("state.tabs[4].active", "Cycle backwards");
        Shortcut(Key.W);
        await Expect("state.tabs.length === 5", "Close tab");
        await Js("document.querySelector('[data-command=recent]').click()");
        await Expect("byId('panel-title').textContent === 'Recently closed tabs' && byId('panel-results').children.length === 1", "Closed tab picker");
        await Js("byId('panel-results').querySelector('button').click()");
        await Expect("state.tabs.length === 6 && document.activeElement === search", "Selective reopen");
        Shortcut(Key.P, true);
        await Expect("document.activeElement === paletteInput", "Palette focus");
        await Js("paletteInput.value='New tab'; paletteInput.dispatchEvent(new Event('input')); paletteInput.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}))");
        await Expect("state.tabs.length === 7 && document.activeElement === search", "New tab from palette");
        await Expect("byId('new-tab').getBoundingClientRect().right < innerWidth && byId('tab-strip').scrollWidth > byId('tab-strip').clientWidth && byId('new-tab').parentNode === byId('tab-anchor')", "Plus remains visible on overflowing strip");
        await Js("document.querySelector('[data-panel=reading]').click()");
        await Expect("document.querySelector('.saved-link-options') && byId('panel-title').textContent === 'Reading list'", "Reading list");
        await Js("document.querySelector('.saved-link-options').click()");
        await Expect("byId('panel-title').textContent === 'Saved page'", "Saved link options");
        await Js("document.querySelector('[aria-label=\"Mark as read\"]').click()");
        await Expect("byId('panel-title').textContent === 'Reading list' && byId('panel-results').innerText.includes('Show unread') && !byId('panel-results').innerText.includes('•')", "Mark as read");
        await Js("document.querySelector('[aria-label=\"Show unread\"]').click()");
        await Expect("byId('panel-body').innerText.includes('All caught up.')", "Unread filter");
        await Js("document.querySelector('[data-panel=bookmarks]').click()");
        await Expect("byId('panel-title').textContent === 'Bookmarks'", "Bookmarks panel");
        await Capture("library");
        await Js("document.querySelector('.saved-link-options').click()");
        await Expect("byId('panel-title').textContent === 'Bookmark'", "Bookmark options");
        await Js("document.querySelector('[aria-label=\"Rename\"]').click()");
        await Expect("visible(entryModal)", "Rename prompt");
        await Js("entryInput.value='Renamed'; byId('entry-submit').click()");
        await Expect("state.dial[0].title === 'Renamed'", "Bookmark rename reaches Speed Dial");
        await Js("hidePanel(true)");
        if ((string?)Call("Resolve", "today news") != "https://www.google.com/search?q=today%20news" ||
            (string?)Call("Resolve", "!yt a+b") != "https://www.youtube.com/results?search_query=a%2Bb")
            throw new Exception("Search routing failed");
        Console.WriteLine("PASS Google default and escaped shortcut");
        await TestArticle();
        await TestTabTools();
        var regular = window;
        await Open(true);
        Shortcut(Key.E,true);
        await Expect("byId('day-count')?.textContent==='0/0'","Private tasks isolated");
        await Js("luxiTools.close()");
        Shortcut(Key.P,true);
        await Expect("visible(palette) && !document.querySelector('[data-kind=history]') && !actions.rows.some(r=>r.kind==='bookmark')","Private palette excludes saved pages");
        await Js("hidePanel(true)");
        await Js("openTool('notes')");
        await Expect("!byId('notes-editor').value && !byId('notes-list').innerText.includes('isolated note')", "Private note isolation");
        await Js("hidePanel()");
        await Expect("state.privateWindow && state.dial.length === 0 && !search.value", "Private window isolation");
        Shortcut(Key.T);
        await Expect("state.tabs.length === 2 && document.activeElement === search", "Private Ctrl+T");
        window.Close();
        window = regular;
    }

    private static async Task TestTabTools()
    {
        Call("CloseComparison");
        Field<Preferences>("preferences").VerticalTabs = true;
        window.Height = 460;
        window.Width = 900;
        Shortcut(Key.T);
        await Expect("state.vertical && byId('new-tab').parentNode === byId('vertical-tabs') && byId('new-tab').getBoundingClientRect().bottom < innerHeight && byId('tab-strip').scrollHeight > byId('tab-strip').clientHeight", "Vertical plus always visible");
        await Js("byId('new-tab').click()");
        await Expect("state.tabs.length === 11 && document.activeElement === search", "Vertical plus focuses Speed Dial");
        await Js("byId('tab-strip').lastElementChild.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,clientX:163,clientY:338}))");
        await Expect("!!document.querySelector('[aria-label=\"Close multiple tabs\"]')", "Vertical tab menu");
        await Js("document.querySelector('[aria-label=\"Close multiple tabs\"]').click()");
        await Expect("byId('tab-context-menu').getBoundingClientRect().bottom < innerHeight && !!document.querySelector('[aria-label=\"Tabs above\"]')", "Submenu within window");
        await Capture("tab-menu");
        Field<List<BrowserTab>>("tabs")[0].Data.Pinned = true;
        await Js("document.querySelector('[aria-label=\"Duplicates of this tab\"]').click()");
        await Expect("visible(entryModal)", "Bulk action requests confirmation");
        await Js("byId('entry-cancel').click()");
        await Expect("!visible(entryModal) && state.tabs.length === 11", "Bulk cancellation");
        await Js("byId('tab-strip').lastElementChild.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}))");
        await Expect("!!document.querySelector('[aria-label=\"Close multiple tabs\"]')", "Reopen tab menu");
        await Js("document.querySelector('[aria-label=\"Close multiple tabs\"]').click();document.querySelector('[aria-label=\"Duplicates of this tab\"]').click()");
        await Expect("visible(entryModal)", "Duplicate cleanup confirmation");
        await Js("byId('entry-submit').click()");
        await Expect("state.tabs.length === 4 && state.tabs[0].pinned && state.tabs[3].active", "Duplicate cleanup preserves anchor, pinned and unrelated pages");
    }

    private static async Task TestArticle()
    {
        await Until(() => Task.FromResult(Field<WebView2CompositionControl>("warmPage")?.CoreWebView2 != null), "Page engine ready");
        var core = Field<WebView2CompositionControl>("warmPage").CoreWebView2;
        const string url = "https://article.invalid/";
        core.AddWebResourceRequestedFilter(url + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var html = "<!doctype html><title>Test reading</title><article>" + string.Concat(Enumerable.Repeat(
                "<p>One afternoon the skylarks returned to the meadow. The grass was tall and the sun was low.</p>", 80)) + "</article>";
            e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html)), 200, "OK", "Content-Type: text/html");
        };
        await Js("search.value='https://article.invalid/';search.form.requestSubmit()");
        await Expect("state.address === 'https://article.invalid/' && state.tabs.some(t => t.title === 'Test reading')", "Search form opens fixture");
        var opener = Field<BrowserTab>("focused");
        Shortcut(Key.M);
        await Expect("!!document.querySelector('[aria-label=\"Unmute tab\"]')","Muted tab indicator");
        await Js("document.querySelector('.tab-audio').click()");
        await Until(()=>Task.FromResult(!core.IsMuted),"Unmute via tab");
        Shortcut(Key.F);
        await Expect("document.activeElement===byId('find-text')","Live find bar");
        await Js("byId('find-text').value='skylarks';byId('find-text').dispatchEvent(new Event('input'))");
        await Expect("byId('find-count').textContent.endsWith('/ 80')","Find all matches");
        await Js("byId('find-next').click()");
        await Expect("byId('find-count').textContent==='2 / 80'","Move to next match");
        await Js("byId('find-close').click()");
        await Expect("!visible(byId('find-bar'))","Dismiss find bar");
        await core.ExecuteScriptAsync("(()=>{const a=document.createElement('a');a.download='luxi-transfer.txt';a.href=URL.createObjectURL(new Blob(['Luxi transfer test'],{type:'text/plain'}));a.click()})()");
        var downloadPath=Path.Combine(Profile,"luxi-transfer.txt");
        await Until(()=>Task.FromResult(File.Exists(downloadPath) && opener.Downloads==0),"Real WebView download finished");
        if (File.ReadAllText(downloadPath)!="Luxi transfer test") throw new Exception("Download mismatch");
        Shortcut(Key.J);
        await Js("document.querySelector('.transfer-search').value='';document.querySelector('.transfer-search').dispatchEvent(new Event('input'))");
        await Expect("!!document.querySelector('[aria-label=\"Show in folder · luxi-transfer.txt\"]')","Completed transfer offers Show in folder");
        await Js("document.querySelector('[aria-label=\"Remove from list · luxi-transfer.txt\"]').click()");
        await Expect("!byId('downloads-list').innerText.includes('luxi-transfer.txt')","Remove completed transfer");
        if (!File.Exists(downloadPath)) throw new Exception("History removal deleted a file");
        Call("CloseTabInternal",Field<BrowserTab>("focused"),false);
        Call("SelectTab",opener);
        await core.ExecuteScriptAsync("Notification.requestPermission().then(p=>window.permission=p);void 0");
        await Expect("visible(entryModal) && byId('entry-title').textContent.includes('notifications') && byId('entry-origin').textContent.includes('article.invalid')", "Luxi permission card");
        await Js("byId('entry-submit').click()");
        await Until(async () => await core.ExecuteScriptAsync("window.permission==='granted'") == "true", "Notification permission granted");
        await core.ExecuteScriptAsync("window.notice=new Notification('Test alert',{body:'Ready'});notice.onclick=()=>window.clicked=true;void 0");
        await Expect("byId('notices').textContent.includes('Test alert')", "Notification displayed");
        await Js("byId('notices').querySelector('button').click()");
        await Until(async () => await core.ExecuteScriptAsync("window.clicked===true") == "true", "Notification click reaches page");
        await core.ExecuteScriptAsync("window.nextNotice=new Notification('Dismiss me');void 0");
        await Expect("byId('notices').textContent.includes('Dismiss me')", "Second notification delivered");
        await core.ExecuteScriptAsync("window.nextNotice.close()");
        await Expect("!byId('notices').childElementCount", "Site can withdraw notification");
        var other = (BrowserTab)Call("NewTab", "", true)!;
        if ((bool)Call("Eligible", opener)!) throw new Exception("Notification tab can be unloaded");
        var cards = Field<Dictionary<int, Window>>("desktopNotices");
        await core.ExecuteScriptAsync("window.pendingNotice=new Notification('Pending alert');void 0");
        await Expect("byId('notices').textContent.includes('Pending alert')", "Pending alert in window");
        window.WindowState = WindowState.Minimized;
        await Until(() => Task.FromResult(cards.Count == 1), "Pending alert moves to desktop");
        await core.ExecuteScriptAsync("window.pendingNotice.close()");
        await Until(() => Task.FromResult(cards.Count == 0), "Desktop alert withdrawn");
        window.WindowState = WindowState.Normal;
        foreach (bool tray in new[] { false, true })
        {
            Call("SelectTab", other);
            if (tray) window.Close();
            else window.WindowState = WindowState.Minimized;
            await Until(() => Task.FromResult(tray ? !window.IsVisible && !Field<bool>("closing") :
                window.WindowState == WindowState.Minimized), tray ? "Window closed to tray" : "Minimized");
            await core.ExecuteScriptAsync("window.clicked=false;window.desktop=new Notification('Luxi test',{body:'Tab routing'});desktop.onclick=()=>window.clicked=true;void 0");
            await Until(() => Task.FromResult(cards.Count == 1), "Desktop notification delivered");
            var card = cards.Values.Single();
            var panel = (System.Windows.Controls.DockPanel)((System.Windows.Controls.Border)card.Content).Child;
            var openNotice = (System.Windows.Controls.Button)panel.Children[1];
            openNotice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Until(async () => window.IsVisible && window.WindowState != WindowState.Minimized && cards.Count == 0 &&
                Field<BrowserTab>("focused") == opener && await core.ExecuteScriptAsync("window.clicked===true") == "true",
                "Restored sending tab and delivered desktop click");
        }
        window.Close();
        if (!(bool)typeof(BrowserWindow).GetMethod("WakeTrayWindow", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!)
            throw new Exception("Tray wake signal missing");
        await Until(() => Task.FromResult(window.IsVisible), "Launching Luxi restores tray session");
        Call("CloseTab", other);
        await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, url, CoreWebView2PermissionState.Deny);
        await Until(async () => await core.ExecuteScriptAsync("Notification.permission==='denied'") == "true", "Block notifications");
        await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, url, CoreWebView2PermissionState.Default);
        await Until(async () => await core.ExecuteScriptAsync("Notification.permission==='default'") == "true", "Reset notification permission");
        await core.ExecuteScriptAsync("Notification.requestPermission().then(p=>window.secondPermission=p);void 0");
        await Expect("visible(entryModal) && byId('entry-cancel').textContent==='Not now'", "Ask again after reset");
        await Js("byId('entry-cancel').click()");
        await Until(async () => await core.ExecuteScriptAsync("window.secondPermission==='denied'") == "true", "Not now refuses permission");
        await core.ExecuteScriptAsync("setTimeout(()=>window.answer=prompt('A question','abc'),0)");
        await Expect("visible(entryModal) && entryInput.value==='abc'", "Luxi website prompt");
        await Js("entryInput.value='  text ';byId('entry-submit').click()");
        await Until(async () => await core.ExecuteScriptAsync("window.answer==='  text '") == "true", "Prompt preserves input");
        await core.ExecuteScriptAsync("sessionStorage.setItem('flow','test'); window.onmessage=e=>window.reply=e.data; window.child=window.open('about:blank','auth')");
        await Until(() => Task.FromResult(Field<BrowserTab>("focused") != opener), "Popup opens");
        var popup = Field<BrowserTab>("focused").View!.CoreWebView2;
        if ((bool)Call("Eligible", opener)! || await popup.ExecuteScriptAsync("!!window.opener && sessionStorage.getItem('flow')==='test'") != "true")
            throw new Exception("Popup lost sign-in context");
        popup.AddWebResourceRequestedFilter(url + "*", CoreWebView2WebResourceContext.All);
        popup.WebResourceRequested += (_, e) =>
        {
            const string callback = "<script>window.opener.postMessage(sessionStorage.getItem('flow')==='test'?'ok':'lost','https://article.invalid');setTimeout(()=>window.close(),100)</script>";
            e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(callback)), 200, "OK", "Content-Type: text/html");
        };
        await core.ExecuteScriptAsync("window.child.location='https://article.invalid/callback'");
        await Until(async () => await core.ExecuteScriptAsync("window.reply==='ok'") == "true", "Popup message");
        await Until(() => Task.FromResult(!Field<bool>("closing") && Field<BrowserTab>("focused") == opener), "Only popup closes");
        await Until(async () => Field<BrowserTab>("focused") == opener &&
            await core.ExecuteScriptAsync("window.child.closed && window.reply==='ok' && sessionStorage.getItem('flow')==='test'") == "true", "Popup returns sign-in result");
        await Expect("state.address==='https://article.invalid/'","Return to article before opening reader");
        await Js("document.querySelector('[data-command=reader]').click()");
        await Expect("visible(reader) && byId('reader-meta').innerText.includes('min read')", "Article and reading time");
        await Js("byId('reading-font').click();byId('reading-guide').click();byId('reading-leading').click()");
        await Expect("reader.dataset.typeface==='Serif' && reader.classList.contains('reading-focus') && byId('reading-leading').textContent==='Open'","Reader typography and guide");
        await Js("reader.querySelector('button[data-theme=graphite]').click();byId('reader-larger').click();byId('reader-width').click();readerContent.scrollTop=1000");
        await Expect("reader.dataset.theme === 'graphite' && byId('reader-size').textContent === '19 px' && Number(byId('reader-progress').getAttribute('aria-valuenow')) > 0", "Reader controls and scroll progress");
        await Capture("reader");
        await Js("byId('reader-close').click()");
        await Task.Delay(150);
        Shortcut(Key.A, true);
        await Expect("luxiAtlas.isOpen() && document.querySelectorAll('.atlas-card').length === 7", "Tab Atlas opens");
        await Capture("atlas");
        await Js("byId('atlas-query').value='Test reading';byId('atlas-query').dispatchEvent(new Event('input'))");
        await Expect("document.querySelectorAll('.atlas-card').length === 1", "Filter Atlas");
        await Js("byId('atlas-done').click()");
        await Expect("!luxiAtlas.isOpen()", "Dismiss Atlas");
        await Task.Delay(150);
        Shortcut(Key.S, true);
        await Expect("luxiCapture.isOpen() && byId('capture-canvas').width > 300", "Capture visible page");
        await Capture("capture");
        await Js("byId('capture-close').click()");
        await Expect("!luxiCapture.isOpen()", "Discard capture");
        await core.ExecuteScriptAsync("document.body.innerHTML='<form><input required type=email><input type=password required><button>Login</button></form>';document.querySelector('form').requestSubmit()");
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('[data-luxi-validation]')")=="true","Themed site validation");
        await core.ExecuteScriptAsync("document.querySelector('form').onsubmit=e=>e.preventDefault();document.querySelectorAll('input').forEach(i=>i.required=false)");
        await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", """{"expression":"document.querySelector('form').requestSubmit()","userGesture":true}""");
        await Expect("byId('notices').textContent.includes('Save a login')", "Login form prompts without reading fields");
        await Js("byId('notices').querySelector('button:last-child').click()");
        const string listing = "https://chromewebstore.google.com/detail/dark-reader/eimadpbcbfnmbkopoojfekhnkhdbieeh";
        if (Environment.GetEnvironmentVariable("LUXI_STORE_LIVE") != "1")
        {
            core.AddWebResourceRequestedFilter(listing+"*", CoreWebView2WebResourceContext.Document);
            core.WebResourceRequested += (_,e) =>
            {
                if(e.Request.Uri.StartsWith(listing))
                    e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<button>Add to Edge</button>")),200,"OK","Content-Type: text/html");
            };
        }
        core.Navigate(listing);
        if (Environment.GetEnvironmentVariable("LUXI_STORE_LIVE")=="1")
        {
            await Task.Delay(3500);
            if (await core.ExecuteScriptAsync("location.origin==='https://consent.google.com'")== "true")
            {
                await core.ExecuteScriptAsync("Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='Reject all')?.click()");
                await Task.Delay(4000);
            }
        }
        await Until(async()=>await core.ExecuteScriptAsync("document.querySelector('[data-luxi-install]')?.textContent==='Add to Luxi'")=="true","In-page Chrome Web Store button");
        Console.WriteLine("Listing placement "+await core.ExecuteScriptAsync("getComputedStyle(document.querySelector('[data-luxi-install]')).position"));
        if (Environment.GetEnvironmentVariable("LUXI_STORE_LIVE")=="1")
        {
            var center=JsonSerializer.Deserialize<double[]>(await core.ExecuteScriptAsync("(()=>{const b=document.querySelector('[data-luxi-install]');b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
            await Task.Delay(700);
            foreach (var type in new[]{"mousePressed","mouseReleased"})
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type,x=center[0],y=center[1],button="left",clickCount=1}));
            try
            {
                await Expect("visible(entryModal) && byId('entry-title').textContent.includes('Dark Reader')","Store click opens permission review");
                await Js("byId('entry-cancel').click()");
            }
            catch { Console.WriteLine("Listing result "+Field<string>("storeImportStatus")); throw; }
        }
        Field<BrowserTab>("focused").View!.Focus();
        Shortcut(Key.T);
        await Expect("document.activeElement === search && !search.value && !visible(reader)", "Return from webpage to a clean search box");
        await Js("document.querySelector('[data-command=split]').click()");
        await Expect("byId('panel-title').textContent === 'Split View'", "Split picker");
        await Js("byId('panel-results').querySelector('button').click()");
        await Expect("document.activeElement === search && state.dialPane === 'right'", "New split pane focuses search");
        Shortcut(Key.L,true);
        await Expect("state.dialPane==='left'","Swap split panes");
        Shortcut(Key.L,true);
        await Expect("state.dialPane==='right'","Swap split panes back");
    }
}
