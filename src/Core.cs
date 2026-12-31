// Accounts, links, Chrome, logins and updates. Nothing in this file draws.
//
// The app never reads, stores or sends passwords, codes or cookies. It learns
// whether an account is signed in from the address its own Chrome window ends
// up at: Roblox sends you to your profile if you're signed in, or to the
// login page if you aren't.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using Microsoft.Win32;

class Account
{
    public int Id;              // Never reused, so it always matches one Chrome folder.
    public string Name = "";    // The Roblox name, once known.
    public bool SignedIn;
}

class Store
{
    public const int Most = 50;
    public string Game = "";
    public bool LostShareLink;   // An older version saved a link that joins by itself.
    public List<Account> Accounts = new List<Account>();
    int nextId = 1;

    public static string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AltLauncher");
    static string FilePath { get { return Path.Combine(Folder, "accounts.txt"); } }
    public static string Profiles { get { return Path.Combine(Folder, "Profiles"); } }
    public static string Profile(int id) { return Path.Combine(Profiles, id.ToString()); }

    public int Groups { get { return (Accounts.Count + 4) / 5; } }
    public List<Account> Group(int g) { return Accounts.Skip(g * 5).Take(5).ToList(); }
    public string Range(int g)
    {
        int first = g * 5 + 1, last = g * 5 + Group(g).Count;
        return first == last ? first.ToString() : first + "\u2013" + last;
    }
    public string NameOf(Account a)
    {
        return a.Name != "" && a.SignedIn ? a.Name : "Account " + (Accounts.IndexOf(a) + 1);
    }

    public Account Add()
    {
        var a = new Account { Id = nextId++ };
        Accounts.Add(a);
        return a;
    }

    public static Store Load()
    {
        var s = new Store();
        if (File.Exists(FilePath))
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int at = line.IndexOf('=');
                if (at < 0) continue;
                string key = line.Substring(0, at), value = line.Substring(at + 1), url;
                int n;
                if (key == "game" && GameLink.TryParse(value, out url)) s.Game = url;
                else if (key == "game" && GameLink.JoinsByItself(value)) s.LostShareLink = true;
                else if (key == "next" && int.TryParse(value, out n)) s.nextId = Math.Max(s.nextId, n);
                else if (key == "account")
                {
                    var part = value.Split('|');
                    if (part.Length == 3 && int.TryParse(part[0], out n) && n > 0 && s.Accounts.Count < Most
                        && s.Accounts.All(a => a.Id != n))
                    {
                        s.Accounts.Add(new Account { Id = n, SignedIn = part[1] == "1", Name = part[2] });
                        s.nextId = Math.Max(s.nextId, n + 1);
                    }
                }
            }
        while (s.Accounts.Count == 0 || (!File.Exists(FilePath) && s.Accounts.Count < 5)) s.Add();
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var lines = new List<string> { "game=" + Game, "next=" + nextId };
        lines.AddRange(Accounts.Select(a => "account=" + a.Id + "|" + (a.SignedIn ? "1" : "0") + "|" + a.Name));
        var temp = FilePath + ".new";
        File.WriteAllLines(temp, lines.ToArray());
        if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath);
    }
}

static class GameLink
{
    // Accepts a place ID or a roblox.com game link and gives back the game's
    // plain page. Private server links join by themselves as soon as they
    // open, so the private part is dropped: nothing joins until you click.
    // The link is rebuilt from its number, so nothing else can reach Chrome.
    public static bool TryParse(string text, out string url)
    {
        url = "";
        var m = Regex.Match((text ?? "").Trim(), @"^(?:(?:https?://)?(?:www\.)?roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?games/)?([0-9]{1,20})(?:[/?#].*)?$", RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        url = "https://www.roblox.com/games/" + m.Groups[1].Value;
        return true;
    }

    // These hold no game number, so there's no plain page to open instead.
    public static bool JoinsByItself(string text)
    {
        return Regex.IsMatch((text ?? "").Trim(), @"^(?:https?://)?(?:www\.)?roblox\.com/share(?:-links)?/?\?", RegexOptions.IgnoreCase);
    }
}

// ---------- what an address says about the login ----------

enum Page { Unknown, Login, OwnProfile, Home }

static class Address
{
    public static Page Read(string address, out string userId)
    {
        userId = "";
        var m = Regex.Match((address ?? "").Trim(), @"^(?:https?://)?(?:www\.)?roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?([^?#]*)", RegexOptions.IgnoreCase);
        if (!m.Success) return Page.Unknown;
        string path = m.Groups[1].Value.TrimEnd('/').ToLowerInvariant();
        if (path == "login" || path == "newlogin" || path.StartsWith("login/")) return Page.Login;
        if (path == "home") return Page.Home;
        var id = Regex.Match(path, "^users/([0-9]{1,20})/profile$");
        if (!id.Success) return Page.Unknown;
        userId = id.Groups[1].Value;
        return Page.OwnProfile;
    }
}

// ---------- Chrome ----------

class ChromeWindow { public int AccountId; public IntPtr Handle; public string Address = ""; }

static class Chrome
{
    // Goes to your own profile if you're signed in, or to the login page.
    public const string WhoAmI = "https://www.roblox.com/users/profile";
    public static Func<string> Find = FindInstalled;
    public static Action<string, string> Start = (exe, args) =>
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
    public static Func<List<ChromeWindow>> Look = LookForWindows;

    static string FindInstalled()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            using (var k = root.OpenSubKey(key))
            {
                var path = k == null ? null : k.GetValue(null) as string;
                if (path != null && File.Exists(path.Trim('"'))) return path.Trim('"');
            }
        foreach (var variable in new[] { "ProgramFiles", "ProgramFiles(x86)", "LocalAppData" })
        {
            var folder = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(folder)) continue;
            var path = Path.Combine(folder, @"Google\Chrome\Application\chrome.exe");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    public static void Open(string exe, int accountId, string url, bool newWindow)
    {
        var folder = Store.Profile(accountId);
        Directory.CreateDirectory(folder);
        // The last switch keeps games running while you're on your other desktop.
        Start(exe, "--user-data-dir=\"" + folder + "\" --no-first-run --no-default-browser-check "
            + "--disable-backgrounding-occluded-windows " + (newWindow ? "--new-window " : "") + "\"" + url + "\"");
    }

    // Only Chrome windows that use this app's own folders.
    static List<ChromeWindow> LookForWindows()
    {
        var found = new List<ChromeWindow>();
        if (!Native.IsWindows) return found;
        var owners = new Dictionary<uint, int>();
        using (var search = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='chrome.exe'"))
        using (var results = search.Get())
            foreach (ManagementObject p in results)
                using (p)
                {
                    int id = AccountOf(p["CommandLine"] as string);
                    if (id > 0) owners[(uint)p["ProcessId"]] = id;
                }
        if (owners.Count == 0) return found;
        foreach (var w in Native.VisibleWindows(owners.ContainsKey))
            found.Add(new ChromeWindow { AccountId = owners[w.Value], Handle = w.Key, Address = AddressBar.Read(w.Key) });
        return found;
    }

    public static int AccountOf(string commandLine)
    {
        if (commandLine == null || commandLine.Contains("--type=")) return 0;
        int at = commandLine.IndexOf(Store.Profiles + "\\", StringComparison.OrdinalIgnoreCase), id;
        if (at < 0) return 0;
        var m = Regex.Match(commandLine.Substring(at + Store.Profiles.Length + 1), "^([0-9]+)(?:[\"\\s]|$)");
        return m.Success && int.TryParse(m.Groups[1].Value, out id) ? id : 0;
    }
}

static class AddressBar
{
    // Reads the address bar the way a screen reader does. Skips the web page
    // itself, and works in every language because it doesn't look at labels.
    public static string Read(IntPtr window)
    {
        try
        {
            int budget = 400;
            return Search(AutomationElement.FromHandle(window), 0, ref budget) ?? "";
        }
        catch (Exception) { return ""; }   // The window closed or is busy. Try again next time.
    }

    static string Search(AutomationElement element, int depth, ref int budget)
    {
        if (element == null || depth > 14 || --budget < 0) return null;
        var type = element.Current.ControlType;
        if (type == ControlType.Document) return null;
        if (type == ControlType.Edit)
        {
            object pattern;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return ((ValuePattern)pattern).Current.Value;
        }
        var walker = TreeWalker.ControlViewWalker;
        for (var child = walker.GetFirstChild(element); child != null; child = walker.GetNextSibling(child))
        {
            var found = Search(child, depth + 1, ref budget);
            if (found != null) return found;
        }
        return null;
    }
}

// ---------- the internet ----------

static class Web
{
    public static Func<string, byte[]> Get = url =>
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using (var client = new WebClient())
        {
            client.Headers["User-Agent"] = "AltLauncher/" + Updater.Current;
            return client.DownloadData(url);
        }
    };

    // Public information: the name that goes with a Roblox user number.
    public static string RobloxName(string userId)
    {
        var text = Encoding.UTF8.GetString(Get("https://users.roblox.com/v1/users/" + userId));
        var m = Regex.Match(text, "\"name\"\\s*:\\s*\"([A-Za-z0-9_]{1,40})\"");
        return m.Success ? m.Groups[1].Value : "";
    }
}

static class Updater
{
    public const string Repo = "RESOVER/alt-launcher";
    const string Releases = "https://github.com/" + Repo + "/releases/";
    public static readonly Version Current = Tidy(Assembly.GetExecutingAssembly().GetName().Version);

    static Version Tidy(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

    public class Release { public Version Version; public string Hash; }

    public static Release Check()
    {
        var newest = Newest();
        return newest.Version > Current ? newest : null;
    }

    // Asks GitHub's release list first, because it knows about a new version
    // right away. The "latest" link can be a few minutes behind.
    public static Release Newest()
    {
        try
        {
            var text = Encoding.UTF8.GetString(Web.Get("https://api.github.com/repos/" + Repo + "/releases/latest"));
            var tag = Regex.Match(text, "\"tag_name\"\\s*:\\s*\"v([0-9]+\\.[0-9]+\\.[0-9]+)\"");
            if (tag.Success) return Read(Releases + "download/v" + tag.Groups[1].Value + "/version.txt");
        }
        catch (WebException) { }   // It limits how often one network can ask. Use the link.
        return Read(Releases + "latest/download/version.txt");
    }

    // version.txt holds a version and the SHA-256 of its app file.
    static Release Read(string url)
    {
        var m = Regex.Match(Encoding.ASCII.GetString(Web.Get(url)), @"^\s*([0-9]+\.[0-9]+\.[0-9]+)\s+([0-9a-fA-F]{64})\s*$");
        if (!m.Success) throw new InvalidDataException("The update information couldn't be read.");
        return new Release { Version = new Version(m.Groups[1].Value), Hash = m.Groups[2].Value.ToLowerInvariant() };
    }

    // Puts the new app where this one is. Windows lets a running app be
    // renamed, so the old one steps aside and is deleted at the next start.
    public static void Install(Release release, string exe)
    {
        // By its number, because "latest" can lag behind for a while after a release.
        var bytes = Web.Get(Releases + "download/v" + release.Version + "/AltLauncher.exe");
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != release.Hash)
                throw new InvalidDataException("The download was damaged. Nothing was changed.");
        string fresh = exe + ".new", old = exe + ".old";
        File.WriteAllBytes(fresh, bytes);
        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);
        try { File.Move(fresh, exe); }
        catch { File.Move(old, exe); throw; }
    }

    public static void CleanUp(string exe)
    {
        foreach (var file in new[] { exe + ".old", exe + ".new" })
            try { if (File.Exists(file)) File.Delete(file); } catch (Exception) { }
    }
}
