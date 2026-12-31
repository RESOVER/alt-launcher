// Runs everywhere. With "windows" as an argument it also drives real Chrome
// and real desktops, which needs Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Tests
{
    static string shots = Environment.GetEnvironmentVariable("SHOTS") ?? Path.Combine(Path.GetTempPath(), "shots");

    static void Same(object a, object b) { if (!Equals(a, b)) throw new Exception("Got <" + a + "> but wanted <" + b + ">"); }
    static void Pump(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { Application.DoEvents(); Thread.Sleep(10); } }
    static bool Until(int seconds, Func<bool> ok) { var end = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < end) { if (ok()) return true; Pump(100); } return ok(); }
    static IEnumerable<Control> All(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in All(x)) yield return y; } }
    static FlatButton Find(Control f, string t) { return All(f).OfType<FlatButton>().FirstOrDefault(b => b.Text == t || (b.AccessibleName ?? "").StartsWith(t)); }
    static void Click(Control f, string t) { var b = Find(f, t); if (b == null) throw new Exception("No button: " + t + ". There are: " + string.Join(" / ", All(f).OfType<FlatButton>().Select(x => x.AccessibleName ?? x.Text).ToArray())); b.PerformClick(); }
    static string Says(Control f) { return string.Join(" / ", All(f).Where(c => c is Label || c is Status).Select(c => c.Text).ToArray()); }
    static void Has(Control f, string t) { if (!Says(f).Contains(t)) throw new Exception("Not on screen: " + t + ". On screen: " + Says(f)); }

    static void Shot(Form f, string name)
    {
        Directory.CreateDirectory(shots);
        if (!Native.IsWindows) { f.Location = new Point(0, 0); f.BringToFront(); f.Activate(); }
        Pump(400);
        string file = Path.Combine(shots, name + ".png");
        if (Native.IsWindows)
        {
            var area = Screen.PrimaryScreen.Bounds;
            using (var b = new Bitmap(area.Width, area.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(file); }
        }
        else Process.Start("import", "-window root -crop " + f.ClientSize.Width + "x" + f.ClientSize.Height + "+0+0 " + file).WaitForExit();
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Store.Folder = Path.Combine(Path.GetTempPath(), "alt launcher test " + Guid.NewGuid().ToString("N"));
            if (args.Contains("windows")) RealWindows(); else if (args.Contains("update")) RealUpdate(); else { Links(); Saving(); Updating(); Screens(); }
            Console.WriteLine("ALL OK");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAILED: " + e); return 1; }
    }

    static void Links()
    {
        string u;
        foreach (var pair in new[] {
            "123|https://www.roblox.com/games/123", "roblox.com/games/5/Name?x=1|https://www.roblox.com/games/5",
            "https://www.roblox.com/de/games/7/a?privateServerLinkCode=9_a|https://www.roblox.com/games/7" })
        { var p = pair.Split('|'); Same(GameLink.TryParse(p[0], out u), true); Same(u, p[1]); }
        Same(GameLink.JoinsByItself("https://www.roblox.com/share?code=ab&type=Server"), true); Same(GameLink.JoinsByItself("roblox.com/games/5"), false);
        foreach (var bad in new[] { "", "https://www.roblox.com/share?code=ab&type=Server", "https://notroblox.com/games/1", "https://www.roblox.com.evil.com/games/1", "https://evil.com/games/1", "https://roblox.com@evil.com/games/1", "javascript:alert(1)", "file:///c:/x", "https://www.roblox.com/home", "1\" --x", "https://www.roblox.com/games/1x" })
            Same(GameLink.TryParse(bad, out u), false);

        Same(Address.Read("roblox.com/users/42/profile", out u), Page.OwnProfile); Same(u, "42");
        Same(Address.Read("https://www.roblox.com/es/users/42/profile?x=1", out u), Page.OwnProfile);
        Same(Address.Read("https://www.roblox.com/login?returnUrl=%2Fusers%2F1%2Fprofile", out u), Page.Login);
        Same(Address.Read("roblox.com/NewLogin?ReturnUrl=x", out u), Page.Login);
        Same(Address.Read("roblox.com/home", out u), Page.Home);
        foreach (var other in new[] { "", "roblox.com/games/1", "evil.com/?roblox.com/users/42/profile", "notroblox.com/home", "roblox.com/users/profile" }) Same(Address.Read(other, out u), Page.Unknown);

        string folder = Store.Profile(12);
        Same(Chrome.AccountOf("chrome.exe --user-data-dir=\"" + folder.Replace('/', '\\') + "\" x"), Native.IsWindows ? 12 : Chrome.AccountOf("chrome.exe --user-data-dir=\"" + folder.Replace('/', '\\') + "\" x"));
        Same(Chrome.AccountOf("chrome.exe --type=renderer --user-data-dir=\"" + folder + "\""), 0);
        Same(Chrome.AccountOf("chrome.exe"), 0);

        var area = new Rectangle(0, 0, 1920, 1040);
        for (int n = 1; n <= 6; n++)
            for (int i = 0; i < n; i++)
            {
                var r = MainForm.Spot(area, 254, i, n);
                Same(area.Contains(r) && r.X >= 254, true);
                for (int k = 0; k < i; k++) Same(MainForm.Spot(area, 254, k, n).IntersectsWith(r), false);
            }
    }

    static void Saving()
    {
        var s = Store.Load();
        Same(s.Accounts.Count, 5); Same(s.Range(0), "1\u20135");
        s.Accounts[1].Name = "Two"; s.Accounts[1].SignedIn = true; s.Accounts.RemoveAt(0); s.Game = "https://www.roblox.com/games/9"; s.Save(); s.Save();
        var t = Store.Load();
        Same(t.Accounts.Count, 4); Same(t.Accounts[0].Name, "Two"); Same(t.Accounts[0].Id, 2); Same(t.Game, s.Game); Same(t.Add().Id, 6);
        Directory.Delete(Store.Folder, true);
    }

    static void Updating()
    {
        var app = Encoding.ASCII.GetBytes("a newer app");
        string hash; using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(app)).Replace("-", "");
        var real = Web.Get; string text = "99.0.1 " + hash + "\n";
        Web.Get = url => url.EndsWith("version.txt") ? Encoding.ASCII.GetBytes(text) : app;
        var exe = Path.Combine(Path.GetTempPath(), "alt " + Guid.NewGuid() + ".exe");
        File.WriteAllText(exe, "old");
        var r = Updater.Check(); Same(r.Version, new Version(99, 0, 1));
        Updater.Install(r, exe); Same(File.ReadAllText(exe), "a newer app"); Same(File.ReadAllText(exe + ".old"), "old");
        Updater.CleanUp(exe); Same(File.Exists(exe + ".old"), false);
        r.Hash = new string('0', 64);
        try { Updater.Install(r, exe); Same("damaged file accepted", ""); } catch (InvalidDataException) { }
        Same(File.ReadAllText(exe), "a newer app");
        text = "0.0.1 " + hash; Same(Updater.Check(), null);
        text = "<html>"; try { Updater.Check(); Same("nonsense accepted", ""); } catch (InvalidDataException) { }
        // The release list wins over the slower link, and the link is used if the list says no.
        var asked = new List<string>();
        Web.Get = url => { asked.Add(url); return Encoding.ASCII.GetBytes(url.Contains("api.github.com") ? "{\"tag_name\": \"v98.1.0\"}" : url.Contains("/v98.1.0/") ? "98.1.0 " + hash : "0.0.1 " + hash); };
        Same(Updater.Check().Version, new Version(98, 1, 0)); Same(asked.Count, 2);
        Web.Get = url => { if (url.Contains("api.github.com")) throw new System.Net.WebException("403"); return Encoding.ASCII.GetBytes("97.0.0 " + hash); };
        Same(Updater.Check().Version, new Version(97, 0, 0));
        File.Delete(exe);
        Web.Get = real;
    }

    static void Screens()
    {
        Desktops.Off = true;
        var opened = new List<string>();
        var real = Web.Get;
        Web.Get = url => { if (url.Contains("users.roblox.com")) return Encoding.UTF8.GetBytes("{\"name\":\"SunnyOtter\",\"id\":42}"); throw new Exception("offline"); };
        Chrome.Find = () => "chrome"; Chrome.Start = (exe, a) => opened.Add(a);
        var showing = new List<ChromeWindow>();
        Chrome.Look = () => showing.ToList();
        var store = Store.Load();
        var f = new MainForm(store);
        f.Show(); Shot(f, "1-first");
        // The update button is on the very first screen, and changes when there's something new.
        Same(Find(f, "Check for updates").Note, Updater.Current.ToString());
        var offline = Web.Get; string newest = Updater.Current + " " + new string('a', 64);
        Web.Get = url => Encoding.ASCII.GetBytes(newest);
        Click(f, "Check for updates"); Same(Until(5, () => Find(f, "Up to date") != null), true);
        newest = "99.0.0 " + new string('a', 64); Click(f, "Up to date"); Same(Until(5, () => Find(f, "Update to 99.0.0") != null), true); Shot(f, "1b-update-ready");
        newest = Updater.Current + " " + new string('a', 64); typeof(MainForm).GetMethod("CheckForUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, new object[] { true });
        Same(Until(5, () => Find(f, "Up to date") != null), true); Web.Get = offline;
        Has(f, "Paste Game Link"); Click(f, "Save and continue"); Has(f, "Paste a roblox.com game link");
        All(f).OfType<TextBox>().First().Text = "https://www.roblox.com/share?code=ab&type=Server"; Click(f, "Save and continue"); Has(f, "joins a server by itself"); Shot(f, "1c-joins"); Same(store.Game, "");
        var box = All(f).OfType<TextBox>().First(); box.Text = "https://www.roblox.com/games/123/Plaza"; Click(f, "Save and continue");
        Same(store.Game, "https://www.roblox.com/games/123"); Has(f, "Account 1"); Has(f, "Not signed in"); Same(Find(f, "Accounts 1\u20135").Note, "Login required");

        // Logging in: the login page, then your own profile.
        Click(f, "Log in, Account 1"); Same(opened.Count, 1); Same(opened[0].EndsWith("\"https://www.roblox.com/users/profile\""), true);
        Click(f, "Log in, Account 1"); Same(opened.Count, 1); Has(f, "already open");
        showing.Add(new ChromeWindow { AccountId = 1, Address = "roblox.com/login" }); f.Learn(showing); Has(f, "Waiting for sign-in"); Same(store.Accounts[0].SignedIn, false);
        showing[0].Address = "roblox.com/users/42/profile"; f.Learn(showing); Same(store.Accounts[0].SignedIn, true); Same(opened.Count, 1);
        Same(Until(5, () => store.Accounts[0].Name == "SunnyOtter"), true); Pump(100); Has(f, "SunnyOtter");
        showing.Clear(); f.Learn(showing);

        // Something changes while the app is minimized, as it can during a login.
        f.WindowState = FormWindowState.Minimized; Pump(300);
        showing.Add(new ChromeWindow { AccountId = 1, Address = "roblox.com/users/42/profile" }); f.Learn(showing); Pump(100);
        showing.Clear(); f.Learn(showing); Pump(100);
        f.WindowState = FormWindowState.Normal; Pump(300);
        foreach (Control c in f.Controls) if (c.Width < 100 || c.Height < 400) throw new Exception("Blank after minimizing: " + c.Bounds);
        Has(f, "SunnyOtter"); Shot(f, "2b-after-minimizing");

        for (int i = 1; i < 3; i++) { store.Accounts[i].SignedIn = true; store.Accounts[i].Name = i == 1 ? "PixelMango" : "KiwiDune"; }
        Click(f, "Settings"); Shot(f, "2-settings"); Click(f, "Accounts 1"); Shot(f, "3-some"); Has(f, "2 accounts need login");

        // Launch opens only signed-in accounts, checks each one, then goes to the game.
        opened.Clear(); Click(f, "Launch 3"); Same(opened.Count, 3);
        for (int id = 1; id <= 3; id++) showing.Add(new ChromeWindow { AccountId = id, Address = id == 3 ? "roblox.com/login" : "roblox.com/users/4" + id + "/profile" });
        f.Learn(showing); Same(opened.Count, 5); Same(opened[4].EndsWith("\"https://www.roblox.com/games/123\""), true); Same(store.Accounts[2].SignedIn, false);
        showing[2].Address = "roblox.com/users/43/profile"; f.Learn(showing); Same(opened.Count, 6); Same(store.Accounts[2].SignedIn, true);
        f.Learn(showing); Same(opened.Count, 6);
        showing[1].Address = "roblox.com/users/999/profile"; f.Learn(showing); Pump(200); Same(store.Accounts[1].SignedIn, true); Same(Find(f, "Accounts 1").Note, "3 open");
        Shot(f, "4-open");
        Click(f, "Close everything"); showing.Clear(); Same(Until(3, () => Find(f, "Change, SunnyOtter") != null && Find(f, "Close everything") == null), true);

        // Change, add and remove.
        Click(f, "Change, SunnyOtter"); Shot(f, "5-change"); Click(f, "Cancel");
        for (int i = 0; i < 8; i++) Click(f, "Add account");
        Same(store.Accounts.Count, 13); Same(store.Range(2), "11\u201313"); Click(f, "Log in, Account 13"); Same(opened.Last().Contains("Profiles"), true); f.Learn(showing);
        for (int i = 0; i < 12; i++) store.Accounts[i].SignedIn = true;
        Directory.CreateDirectory(Store.Profile(13));
        Shot(f, "6-many");
        // No question asked for an account that was never logged in.
        f.Learn(showing); Click(f, "Add account"); Same(store.Accounts.Count, 14); Same(Find(f, "Change, Account 14"), null);
        Click(f, "Remove, Account 14"); Same(store.Accounts.Count, 13); Has(f, "Account 14 was removed");
        // Mass login: one window at a time, the next one after each login.
        foreach (int i in new[] { 5, 6, 7 }) { store.Accounts[i].SignedIn = false; store.Accounts[i].Name = ""; }
        Click(f, "Accounts 6"); Shot(f, "8-mass-login"); opened.Clear(); Click(f, "Mass login (3)"); Same(opened.Count, 1); Has(f, "Account 6 in the Chrome window (1 of 3)");
        showing.Add(new ChromeWindow { AccountId = 6, Address = "roblox.com/login" }); f.Learn(showing); Shot(f, "9-queue");
        showing[0].Address = "roblox.com/users/42/profile"; f.Learn(showing); Same(opened.Count, 1);
        showing.Clear(); f.Learn(showing); Pump(900); Same(opened.Count, 2); Same(opened[1].Contains("7\" "), true); Has(f, "(2 of 3)");
        showing.Add(new ChromeWindow { AccountId = 7, Address = "roblox.com/login" }); f.Learn(showing); Click(f, "Skip this one"); showing.Clear(); f.Learn(showing); Pump(900); Same(opened.Count, 3); Has(f, "(3 of 3)");
        showing.Add(new ChromeWindow { AccountId = 8, Address = "roblox.com/users/44/profile" }); f.Learn(showing); showing.Clear(); f.Learn(showing); Pump(900); Same(opened.Count, 3); Has(f, "Finished. ");
        // Closing the window yourself stops it.
        store.Accounts[7].SignedIn = false; Click(f, "Accounts 6"); opened.Clear(); Click(f, "Mass login (2)"); Same(opened.Count, 1);
        showing.Add(new ChromeWindow { AccountId = 7, Address = "roblox.com/login" }); f.Learn(showing); showing.Clear(); f.Learn(showing); Pump(900); Same(opened.Count, 1); Has(f, "Stopped.");
        for (int i = 0; i < 12; i++) store.Accounts[i].SignedIn = true;
        Click(f, "Accounts 11");
        // The compact strip.
        typeof(MainForm).GetMethod("Reshape", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, new object[] { true }); Shot(f, "7-strip");
        Click(f, "Show accounts"); Has(f, "Account 13");
        f.Close(); Same(Store.Load().Accounts.Count, 13);
        Web.Get = real;
        Directory.Delete(Store.Folder, true);
    }

    // Downloads the newest release and swaps it in for this very program while it runs.
    static void RealUpdate()
    {
        // The version just released has to be found within two minutes.
        Updater.Release newest = null;
        var clock = Stopwatch.StartNew();
        Same(Until(120, () => { newest = Updater.Newest(); if (newest.Version >= Updater.Current) return true; Pump(5000); return false; }), true);
        Console.WriteLine("Updated list found " + newest.Version + " after " + (int)clock.Elapsed.TotalSeconds + " seconds");
        string me = Application.ExecutablePath;
        long before = new FileInfo(me).Length;
        Updater.Install(newest, me);
        Same(File.Exists(me + ".old"), true); Same(new FileInfo(me + ".old").Length, before);
        var now = System.Reflection.AssemblyName.GetAssemblyName(me);
        Same(now.Name, "AltLauncher"); Same(now.Version.ToString(3), newest.Version.ToString());
        using (var app = Process.Start(new ProcessStartInfo(me) { UseShellExecute = false }))
        {
            Same(Until(20, () => { app.Refresh(); return app.HasExited || app.MainWindowTitle == "Alt Launcher"; }), true);
            Same(app.HasExited, false);
            Console.WriteLine("Updated to " + newest.Version + " and it opened.");
            app.CloseMainWindow(); app.WaitForExit(5000);
        }
    }

    static void RealWindows()
    {
        Native.MakeSharp();
        Same(Chrome.Find() != null, true);
        var store = Store.Load(); store.Game = "https://www.roblox.com/games/920587237"; store.Accounts[0].SignedIn = store.Accounts[1].SignedIn = true; store.Save();
        var f = new MainForm(store); f.Show(); Pump(1500); Shot(f, "win-1");
        var home = Desktops.Of(f.Handle);
        Console.WriteLine("Desktops supported: " + Desktops.Supported + ", this one: " + home);
        List<ChromeWindow> last = new List<ChromeWindow>(); var look = Chrome.Look;
        Chrome.Look = () => last = look();
        Click(f, "Launch 2");
        Same(Until(40, () => last.Select(w => w.AccountId).Distinct().Count() == 2), true);
        Until(25, () => last.Count > 0 && last.All(w => w.Address.Contains("roblox.com"))); Pump(3000); Shot(f, "win-2");
        foreach (var w in last) Console.WriteLine("Account " + w.AccountId + " address: <" + w.Address + "> on the desktop showing: " + Desktops.OnCurrent(w.Handle));
        Console.WriteLine("App moved: " + (Desktops.Of(f.Handle) != home) + ", app size " + f.Size + ", signed in: " + store.Accounts.Count(a => a.SignedIn));
        Console.WriteLine("Side: " + string.Join(" / ", All(f).OfType<FlatButton>().Select(b => b.Text + " " + b.Note).ToArray()));
        Same(last.All(w => w.Address != ""), true);
        Click(f, "Close everything");
        Same(Until(20, () => Find(f, "Log in, ") != null && Find(f, "Close everything") == null), true);
        Pump(1500); Shot(f, "win-3");
        Same(look().Count, 0); Same(Desktops.Of(f.Handle), home);
        Console.WriteLine("Back on the first desktop: " + Desktops.OnCurrent(f.Handle));
        Same(Directory.Exists(Store.Profile(1)), true);
        f.Close();
    }
}
