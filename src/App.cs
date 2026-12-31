// Alt Launcher: the windows and buttons.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

static class Program
{
    [STAThread]
    static void Main()
    {
        bool first;
        using (var only = new Mutex(true, "AltLauncher.SingleInstance", out first))
        {
            // After an update the old copy may need a moment to finish closing.
            try { if (!first && !only.WaitOne(4000)) { MessageBox.Show("Alt Launcher is already open.", "Alt Launcher"); return; } }
            catch (AbandonedMutexException) { }
            Native.MakeSharp();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Updater.CleanUp(Application.ExecutablePath);
            Application.Run(new MainForm(Store.Load()));
        }
    }
}

// ---------- look ----------

static class Look
{
    public static readonly Color Back = Hex(0x17181B), Side = Hex(0x1E2024), Raised = Hex(0x2D3037), Line = Hex(0x33363D),
        Text = Hex(0xF1F2F4), Dim = Hex(0xA3A8B1), Blue = Hex(0x5B9DFF), BlueText = Hex(0x8DBBFF), Ink = Hex(0x0B1220),
        Green = Hex(0x4ADE80), Red = Hex(0xFF8A80), Field = Hex(0x24272C);
    public static readonly float Scale = PickScale();

    static Color Hex(int rgb) { return Color.FromArgb(255, rgb >> 16, (rgb >> 8) & 255, rgb & 255); }

    static float PickScale()
    {
        float dpi;
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
        var area = Screen.PrimaryScreen.WorkingArea;
        return Math.Max(0.6f, Math.Min(dpi, Math.Min(area.Width * 0.95f / 960f, area.Height * 0.9f / 600f)));
    }

    public static int S(float x) { return (int)Math.Round(x * Scale); }

    public static Font Font(float px, bool strong = false)
    {
        return new Font(strong ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Lighter(Color c)
    {
        return Color.FromArgb(Math.Min(255, c.R + 14), Math.Min(255, c.G + 14), Math.Min(255, c.B + 14));
    }

    public static Label Words(string text, float px, bool strong, Color color, Rectangle r, ContentAlignment align = ContentAlignment.TopLeft)
    {
        return new Label
        {
            Text = text, Font = Font(px, strong), ForeColor = color, BackColor = Color.Transparent, TextAlign = align,
            Bounds = r, UseMnemonic = false, AutoEllipsis = true
        };
    }
}

// Every button in the app. A real Button, so Tab, Enter, Space and screen
// readers work.
class FlatButton : Button
{
    public Color Face = Look.Raised, Ink = Look.Text, NoteColor = Look.Dim;
    public string Note = "";
    public bool Plus, AlignLeft;
    readonly float size;
    bool down, over;

    public FlatButton(string text, float size, Rectangle r, Action click)
    {
        Text = text; this.size = size; Bounds = r;
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Click += (s, e) => click();
        MouseDown += (s, e) => { down = true; Invalidate(); };
        MouseUp += (s, e) => { down = false; Invalidate(); };
        MouseEnter += (s, e) => { over = true; Invalidate(); };
        MouseLeave += (s, e) => { over = down = false; Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var behind = Parent == null ? Look.Back : Parent.BackColor;
        g.Clear(behind);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        var face = Face == Color.Transparent ? (over ? Look.Lighter(behind) : behind) : over && !down ? Look.Lighter(Face) : Face;
        using (var p = Look.Round(r, Look.S(8))) using (var b = new SolidBrush(face)) g.FillPath(b, p);
        const TextFormatFlags flat = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        int pad = Look.S(14);
        using (var font = Look.Font(size, true)) using (var small = Look.Font(14))
        {
            if (!AlignLeft) TextRenderer.DrawText(g, Text, font, new Rectangle(0, 0, Width, Height), Ink, flat | TextFormatFlags.HorizontalCenter);
            else
            {
                int x = pad;
                if (Plus)
                {
                    float m = Height / 2f, h = Look.S(5);
                    using (var pen = new Pen(Ink, Math.Max(1.5f, Look.S(2)))) { g.DrawLine(pen, x, m, x + h * 2, m); g.DrawLine(pen, x + h, m - h, x + h, m + h); }
                    x += Look.S(22);
                }
                int w = Note == "" ? 0 : TextRenderer.MeasureText(g, Note, small).Width;
                TextRenderer.DrawText(g, Text, font, new Rectangle(x - Look.S(3), 0, Width - x - w - pad, Height), Ink, flat);
                if (w > 0) TextRenderer.DrawText(g, Note, small, new Rectangle(Width - w - pad + Look.S(3), 0, w + 2, Height), NoteColor, flat);
            }
        }
        if (Focused && ShowFocusCues)
            using (var p = Look.Round(RectangleF.Inflate(r, -2, -2), Look.S(7))) using (var pen = new Pen(Face == Look.Blue ? Look.Ink : Look.BlueText, 2)) g.DrawPath(pen, p);
    }
}

// The coloured dot and words that say whether an account is signed in.
class Status : Control
{
    readonly Color color;
    public Status(string text, Color color, Rectangle r)
    {
        Text = text; this.color = color; Bounds = r;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StaticText;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Look.Back : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var font = Look.Font(15))
        {
            int w = TextRenderer.MeasureText(g, Text, font).Width, dot = Look.S(9), x = Width - w;
            TextRenderer.DrawText(g, Text, font, new Rectangle(x, 0, w + 2, Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using (var b = new SolidBrush(color)) g.FillEllipse(b, x - dot - Look.S(4), (Height - dot) / 2f, dot, dot);
        }
    }
}

// ---------- the app ----------

class Session
{
    public bool OpenGame;       // Go on to the game once we know you're signed in.
    public bool CloseAfter;     // Opened only to log in.
    public bool Known, SawLogin, SawWindow, Placed;
    public DateTime Started = DateTime.UtcNow;
}

class MainForm : Form
{
    const int W = 960, H = 600, SideWidth = 250;
    const string JoinsMessage = "That link joins a server by itself. Open the game on Roblox and copy its page link.";
    readonly Store store;
    readonly Dictionary<int, Session> sessions = new Dictionary<int, Session>();
    readonly Timer watch = new Timer { Interval = 1300 };
    bool looking, settingsOpen, compact, away, closing, quitting, moving, updating;
    List<int> picked = new List<int> { 0 };
    int anchor, changing = -1;
    string note = "", error = "", draft;
    // Mass login: several accounts, one after another. You do each login.
    List<int> queue;
    int current, queueTotal;
    bool skipping;
    List<ChromeWindow> latest = new List<ChromeWindow>();
    Guid home;
    Size inner;   // Kept here because Windows reports a size of zero while minimized.
    Updater.Release update;
    string updateNote = "", checkSays = "Check for updates";
    readonly Timer recheck = new Timer { Interval = 10 * 60 * 1000 };

    public MainForm(Store store)
    {
        this.store = store;
        Text = "Alt Launcher";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Look.Back;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Look.S(W), Look.S(H));
        inner = ClientSize;
        settingsOpen = store.Game == "";
        if (store.LostShareLink) error = JoinsMessage;
        if (Native.IsWindows) try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
        watch.Tick += (s, e) => LookAtChrome();
        Render();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.DarkTitle(Handle); }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        watch.Start();
        CheckForUpdate(false);
        recheck.Tick += (s, a) => { if (update == null) CheckForUpdate(false); };
        recheck.Start();
    }

    // ---------- drawing ----------

    static Rectangle R(float x, float y, float w, float h) { return new Rectangle(Look.S(x), Look.S(y), Look.S(w), Look.S(h)); }

    void Render()
    {
        SuspendLayout();
        var old = Controls.Cast<Control>().ToArray();
        string focus = ActiveControl == null ? null : ActiveControl.AccessibleName ?? ActiveControl.Text;
        foreach (var c in old) c.Visible = false;
        Controls.Clear();
        // Later, because one of these may be the button being clicked now.
        if (old.Length > 0) After(200, () => { foreach (var c in old) c.Dispose(); });

        int tall = (int)Math.Round(inner.Height / Look.Scale);
        var side = new Panel { BackColor = Look.Side, Bounds = new Rectangle(0, 0, Look.S(SideWidth), inner.Height) };
        DrawSide(side, tall);
        Controls.Add(side);
        if (!compact)
        {
            var main = new Panel { BackColor = Look.Back, Bounds = new Rectangle(Look.S(SideWidth), 0, inner.Width - Look.S(SideWidth), inner.Height) };
            if (closing) DrawClosing(main); else if (settingsOpen) DrawSettings(main); else DrawAccounts(main);
            Controls.Add(main);
        }
        ResumeLayout();
        if (focus != null && !(ActiveControl is TextBox))
        {
            var again = Everything(this).FirstOrDefault(c => c is FlatButton && (c.AccessibleName ?? c.Text) == focus);
            if (again != null) ActiveControl = again;
        }
    }

    static IEnumerable<Control> Everything(Control c)
    {
        foreach (Control child in c.Controls) { yield return child; foreach (var x in Everything(child)) yield return x; }
    }

    int Missing(int g) { return store.Group(g).Count(a => !a.SignedIn); }

    void DrawSide(Panel side, int tall)
    {
        side.Controls.Add(Look.Words("Alt Launcher", 15, true, Look.Text, R(25, 18, 200, 26)));
        float y = 50;
        for (int i = 0; i < store.Groups; i++)
        {
            int g = i, missing = Missing(i), all = store.Group(i).Count;
            int open = store.Group(i).Count(a => sessions.ContainsKey(a.Id) && !sessions[a.Id].CloseAfter);
            bool on = !settingsOpen && picked.Contains(i);
            var b = new FlatButton(store.Range(i), 16, R(14, y, 222, 37), () => Pick(g))
            {
                AlignLeft = true, Face = on ? Look.Raised : Color.Transparent,
                Note = open > 0 ? open + " open" : missing == 0 ? "Signed in" : missing == all ? "Login required" : missing + " need" + (missing == 1 ? "s" : "") + " login",
                NoteColor = open > 0 ? Look.BlueText : missing == 0 ? Look.Green : Look.Red
            };
            b.AccessibleName = "Accounts " + b.Text + ", " + b.Note + (on ? ", selected" : "");
            side.Controls.Add(b);
            y += 39;
        }
        if (store.Accounts.Count < Store.Most) { side.Controls.Add(new FlatButton("Add account", 16, R(14, y, 222, 37), AddAccount) { AlignLeft = true, Plus = true, Face = Color.Transparent }); y += 39; }
        if (store.Groups > 1 && store.Groups < 9) side.Controls.Add(Look.Words("Shift-click to pick several.", 14, false, Look.Dim, R(25, y + 4, 215, 24)));

        if (compact)
        {
            if (closing) { side.Controls.Add(Look.Words("Closing\u2026", 18, true, Look.Text, R(25, tall - 60, 200, 34))); return; }
            if (note != "") side.Controls.Add(Look.Words(note, 14, false, Look.Dim, R(22, tall - 256, 212, 80), ContentAlignment.BottomLeft));
            side.Controls.Add(queue != null ? new FlatButton("Stop", 18, R(14, tall - 166, 222, 50), StopQueue) : LaunchButton(R(14, tall - 166, 222, 50)));
            side.Controls.Add(new FlatButton("Show accounts", 15, R(14, tall - 110, 222, 42), () => Reshape(false)));
            side.Controls.Add(new FlatButton("Close everything", 15, R(14, tall - 62, 222, 48), CloseEverything));
            return;
        }
        // Always here, on every screen, so it's easy to find.
        if (update == null) side.Controls.Add(new FlatButton(checkSays, 15, R(14, tall - 92, 222, 37), () => CheckForUpdate(true)) { AlignLeft = true, Face = Color.Transparent, Note = Updater.Current.ToString() });
        else side.Controls.Add(new FlatButton(updating ? "Updating\u2026" : "Update to " + update.Version, 15, R(14, tall - 98, 222, 40), InstallUpdate) { Face = Look.Blue, Ink = Look.Ink });
        side.Controls.Add(new FlatButton("Settings", 16, R(14, tall - 51, 222, 37), () => { settingsOpen = true; note = error = ""; changing = -1; Render(); }) { AlignLeft = true, Face = settingsOpen ? Look.Raised : Color.Transparent });
    }

    List<Account> Chosen() { return picked.SelectMany(g => store.Group(g)).ToList(); }
    List<Account> Launchable() { return Chosen().Where(a => a.SignedIn && !sessions.ContainsKey(a.Id)).ToList(); }

    FlatButton LaunchButton(Rectangle r)
    {
        var chosen = Chosen();
        var go = Launchable();
        string text = go.Count > 0 ? "Launch " + (go.Count == chosen.Count && go.Count > 1 ? "all " : "") + go.Count
            : chosen.Any(a => a.SignedIn) ? "Already open" : chosen.Count > 1 ? "Mass login (" + chosen.Count + ")" : "Log in";
        if (chosen.Count == 1 && go.Count == 1) text = "Launch";
        return new FlatButton(text, 18, r, () =>
        {
            if (go.Count > 0) Launch(go);
            else if (!chosen.Any(a => a.SignedIn)) MassLogin(chosen);
            else { note = "These accounts are already open."; Render(); }
        }) { Face = Look.Blue, Ink = Look.Ink };
    }

    void DrawAccounts(Panel main)
    {
        bool one = picked.Count == 1;
        var chosen = Chosen();
        int missing = chosen.Count(a => !a.SignedIn), ready = chosen.Count - missing;
        main.Controls.Add(Look.Words(!one ? picked.Count + " groups selected" : (chosen.Count == 1 ? "Account " : "Accounts ") + store.Range(picked[0]), 34, true, Look.Text, R(36, 26, 640, 52)));
        string sub = note != "" ? note : !one ? ready + (ready == 1 ? " account" : " accounts") + " will open, each in its own Chrome window"
            : missing > 0 ? "Each account needs one login on this PC." : "OPENS CHROME PROFILES (CLICK PLAY IN BROWSER)";
        main.Controls.Add(Look.Words(sub, 16, false, Look.Dim, R(39, 80, 632, 28)));
        float y = 124;
        if (one) foreach (var a in chosen) { DrawAccount(main, a, y); y += 62; }
        else foreach (int g in picked)
        {
            if (y > 450) break;
            float step = Math.Min(62, 330f / picked.Count);
            int all = store.Group(g).Count, off = Missing(g);
            main.Controls.Add(new Panel { BackColor = Look.Line, Bounds = new Rectangle(Look.S(40), Look.S(y), Look.S(630), 1) });
            main.Controls.Add(Look.Words(store.Range(g), 17, false, Look.Text, R(37, y + 1, 300, step - 2), ContentAlignment.MiddleLeft));
            main.Controls.Add(new Status(off == 0 ? "All signed in" : all - off + " of " + all + " signed in", off == 0 ? Look.Green : Look.Red, R(370, y + 1, 300, step - 2)));
            y += step;
        }
        string foot = ready == 0 ? "Log in to at least one account first."
            : missing > 0 ? (missing == 1 ? "1 account needs login, so it won\u2019t open." : missing + " accounts need login, so they won\u2019t open.")
            : chosen.Count > 5 ? chosen.Count + " windows at once can slow a PC down."
            : away ? "Opens next to the games you have open." : "Opens on a separate desktop, with this app next to it.";
        if (queue != null) foot = "The next account opens by itself after each login.";
        main.Controls.Add(Look.Words(foot, 15, false, Look.Dim, R(38, 468, 632, 26)));
        float left = 40, room = away ? 442 : 680;
        if (away) main.Controls.Add(new FlatButton("Close everything", 16, R(452, 504, 218, 56), CloseEverything));
        if (queue != null)
        {
            main.Controls.Add(new FlatButton("Skip this one", 16, R(left, 504, (room - left) / 2 - 10, 56), SkipInQueue));
            main.Controls.Add(new FlatButton("Stop", 16, R(left + (room - left) / 2, 504, (room - left) / 2 - 10, 56), StopQueue));
            return;
        }
        if (ready > 0 && missing > 1)
        {
            float w = away ? 170 : 230;
            main.Controls.Add(new FlatButton("Mass login (" + missing + ")", 16, R(room - 10 - w, 504, w, 56), () => MassLogin(chosen)));
            room -= w + 10;
        }
        main.Controls.Add(LaunchButton(R(left, 504, room - left - 10, 56)));
    }

    void DrawAccount(Panel main, Account a, float y)
    {
        main.Controls.Add(new Panel { BackColor = Look.Line, Bounds = new Rectangle(Look.S(40), Look.S(y), Look.S(630), 1) });
        string name = store.NameOf(a);
        Session s;
        sessions.TryGetValue(a.Id, out s);
        bool waiting = s != null && !s.Known && !a.SignedIn;
        main.Controls.Add(Look.Words(name, 17, false, a.SignedIn ? Look.Text : Look.Dim, R(37, y + 1, changing == a.Id ? 200 : 260, 60), ContentAlignment.MiddleLeft));
        if (changing == a.Id)
        {
            Add(main, "Switch account", name, R(248, y + 9, 156, 44), () => Switch(a));
            Add(main, "Remove", name, R(414, y + 9, 118, 44), () => Remove(a));
            Add(main, "Cancel", name, R(542, y + 9, 128, 44), () => { changing = -1; Render(); });
            return;
        }
        main.Controls.Add(new Status(waiting ? "Waiting for sign-in" : a.SignedIn ? "Signed in" : "Not signed in", waiting ? Look.Dim : a.SignedIn ? Look.Green : Look.Red, R(298, y + 1, 176, 60)));
        Add(main, a.SignedIn ? "Open" : "Log in", name, R(490, y + 9, 85, 44), () => { if (a.SignedIn) Launch(new List<Account> { a }); else LogIn(a, false); });
        // With no login there's nothing to switch, and nothing to lose by removing it.
        if (a.SignedIn) Add(main, "Change", name, R(585, y + 9, 85, 44), () => { changing = a.Id; note = ""; Render(); });
        else Add(main, "Remove", name, R(585, y + 9, 85, 44), () => Remove(a));
    }

    static void Add(Panel main, string text, string about, Rectangle r, Action click)
    {
        main.Controls.Add(new FlatButton(text, 15, r, click) { AccessibleName = text + ", " + about });
    }

    void DrawSettings(Panel main)
    {
        bool first = store.Game == "";
        main.Controls.Add(Look.Words(first ? "Paste Game Link (tech plaza)" : "Settings", 34, true, Look.Text, R(36, 26, 640, 52)));
        if (first) main.Controls.Add(Look.Words("You can change it later in Settings.", 16, false, Look.Dim, R(39, 80, 632, 28)));
        main.Controls.Add(Look.Words("Game link", 16, true, Look.Text, R(38, 128, 400, 28)));

        var frame = new Panel { BackColor = Look.Field, Bounds = R(40, 160, 630, 50) };
        var box = new TextBox
        {
            Text = draft ?? store.Game, BorderStyle = BorderStyle.None, BackColor = Look.Field, ForeColor = Look.Text,
            Font = Look.Font(17), Bounds = R(14, 13, 602, 26), AccessibleName = "Game link"
        };
        var example = Look.Words("Example: https://www.roblox.com/games/920587237", 17, false, Look.Dim, R(11, 0, 600, 50), ContentAlignment.MiddleLeft);
        example.Cursor = Cursors.IBeam;
        example.Click += (s, e) => box.Focus();
        example.Visible = box.Text == "";
        frame.Controls.Add(example);
        frame.Controls.Add(box);
        main.Controls.Add(frame);
        var wrong = Look.Words(error, 16, false, Look.Red, R(38, 220, 632, 28));
        main.Controls.Add(wrong);
        box.TextChanged += (s, e) => { draft = box.Text; example.Visible = box.Text == ""; wrong.Text = error = ""; };
        box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveGame(box.Text); } };

        {
            main.Controls.Add(new Panel { BackColor = Look.Line, Bounds = new Rectangle(Look.S(40), Look.S(268), Look.S(630), 1) });
            main.Controls.Add(Look.Words("Version " + Updater.Current, 16, true, Look.Text, R(38, 286, 380, 26)));
            main.Controls.Add(Look.Words(updateNote != "" ? updateNote : "Checks when it opens and every 10 minutes.", 15, false, Look.Dim, R(38, 312, 440, 26)));
            main.Controls.Add(update == null
                ? new FlatButton("Check for updates", 15, R(500, 288, 170, 44), () => CheckForUpdate(true))
                : new FlatButton(updating ? "Updating\u2026" : "Update to " + update.Version, 15, R(500, 288, 170, 44), InstallUpdate) { Face = Look.Blue, Ink = Look.Ink });
        }
        main.Controls.Add(new FlatButton(first ? "Save and continue" : "Save", 18, R(40, 504, 630, 56), () => SaveGame(box.Text)) { Face = Look.Blue, Ink = Look.Ink });
    }

    void DrawClosing(Panel main)
    {
        main.Controls.Add(Look.Words("Closing your games\u2026", 34, true, Look.Text, R(36, 26, 640, 52)));
        main.Controls.Add(Look.Words("You\u2019ll be back on your normal desktop in a moment.", 16, false, Look.Dim, R(39, 80, 632, 28)));
    }

    // ---------- what the buttons do ----------

    void Pick(int g)
    {
        var keys = ModifierKeys;
        if ((keys & Keys.Shift) != 0) picked = Enumerable.Range(Math.Min(anchor, g), Math.Abs(anchor - g) + 1).Where(x => x < store.Groups).ToList();
        else if ((keys & Keys.Control) != 0)
        {
            if (!picked.Remove(g)) picked.Add(g);
            if (picked.Count == 0) picked.Add(g);
            picked.Sort();
            anchor = g;
        }
        else { picked = new List<int> { g }; anchor = g; }
        settingsOpen = false; note = error = ""; changing = -1; draft = null;
        Render();
    }

    void AddAccount()
    {
        store.Add();
        store.Save();
        anchor = store.Groups - 1;
        picked = new List<int> { anchor };
        settingsOpen = false; changing = -1;
        note = "Account " + store.Accounts.Count + " added. Log in once to use it.";
        Render();
    }

    void SaveGame(string text)
    {
        string url;
        draft = text;
        if (!GameLink.TryParse(text, out url)) { error = GameLink.JoinsByItself(text) ? JoinsMessage : "Paste a roblox.com game link to continue."; Render(); return; }
        store.Game = url;
        store.Save();
        draft = null; error = ""; settingsOpen = false; note = "Game saved.";
        Render();
    }

    string ChromeOrExplain()
    {
        var exe = Chrome.Find();
        if (exe == null && MessageBox.Show(this, "Alt Launcher opens your games in Google Chrome, and it isn\u2019t on this PC yet. Open the download page?", "Install Google Chrome", MessageBoxButtons.YesNo) == DialogResult.Yes)
            Process.Start(new ProcessStartInfo("https://www.google.com/chrome/") { UseShellExecute = true });
        return exe;
    }

    void LogIn(Account a, bool thenGame)
    {
        if (sessions.ContainsKey(a.Id)) { note = "Log in inside its Chrome window, which is already open."; Render(); return; }
        var exe = ChromeOrExplain();
        if (exe == null) return;
        sessions[a.Id] = new Session { OpenGame = thenGame, CloseAfter = !thenGame };
        note = "Log in to Roblox in the Chrome window. It closes by itself once you\u2019re in.";
        TryOpen(exe, a, Chrome.WhoAmI);
        Render();
    }

    void MassLogin(List<Account> accounts)
    {
        var need = accounts.Where(a => !a.SignedIn && !sessions.ContainsKey(a.Id)).Select(a => a.Id).ToList();
        if (need.Count == 0) { note = "Log in inside the Chrome windows that are already open."; Render(); return; }
        if (need.Count == 1) { LogIn(store.Accounts.First(a => a.Id == need[0]), false); return; }
        queue = need; queueTotal = need.Count; current = 0;
        NextInQueue();
    }

    void NextInQueue()
    {
        if (queue == null || closing) return;
        skipping = false;
        while (queue.Count > 0)
        {
            var a = store.Accounts.FirstOrDefault(x => x.Id == queue[0]);
            queue.RemoveAt(0);
            if (a == null || a.SignedIn || sessions.ContainsKey(a.Id)) continue;
            current = a.Id;
            LogIn(a, false);
            if (!sessions.ContainsKey(a.Id)) { queue = null; current = 0; Render(); return; }   // Chrome didn't open.
            note = "Log in to " + store.NameOf(a) + " in the Chrome window (" + (queueTotal - queue.Count) + " of " + queueTotal + ").";
            Render();
            return;
        }
        queue = null; current = 0;
        int left = store.Accounts.Count(a => !a.SignedIn);
        note = left == 0 ? "All accounts are signed in." : "Finished. " + left + (left == 1 ? " account still needs" : " accounts still need") + " login.";
        Render();
        if (Native.IsWindows) { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Native.Focus(Handle); }
    }

    void SkipInQueue()
    {
        var open = latest.Where(w => w.AccountId == current).ToList();
        if (open.Count == 0) { note = "Wait for the Chrome window to open, then skip."; Render(); return; }
        skipping = true;
        if (Native.IsWindows) foreach (var w in open) Native.AskToClose(w.Handle);
    }

    void StopQueue()
    {
        queue = null; current = 0;
        note = "Stopped. You can carry on whenever you like.";
        Render();
    }

    // The window for the current login has closed.
    void QueueWindowClosed()
    {
        var a = store.Accounts.FirstOrDefault(x => x.Id == current);
        if (skipping || (a != null && a.SignedIn)) After(500, NextInQueue);
        else StopQueue();   // You closed it yourself, so don't open another one.
    }

    void TryOpen(string exe, Account a, string url)
    {
        try { Chrome.Open(exe, a.Id, url, true); }
        catch (Exception e) { sessions.Remove(a.Id); note = "Chrome didn\u2019t open: " + e.Message; }
    }

    void Launch(List<Account> accounts)
    {
        if (moving || closing) return;
        if (store.Game == "") { settingsOpen = true; error = "Paste a roblox.com game link to continue."; Render(); return; }
        var exe = ChromeOrExplain();
        if (exe == null) return;
        if (accounts.All(a => sessions.ContainsKey(a.Id))) { note = "That account is already open."; Render(); return; }
        note = "";
        GoToGamesDesktop(() =>
        {
            foreach (var a in accounts)
            {
                if (sessions.ContainsKey(a.Id)) continue;
                sessions[a.Id] = new Session { OpenGame = true };
                TryOpen(exe, a, Chrome.WhoAmI);
            }
            Render();
        });
    }

    void Switch(Account a)
    {
        changing = -1;
        ForgetLogin(a, () => LogIn(a, false));
    }

    void Remove(Account a)
    {
        if (store.Accounts.Count == 1) { changing = -1; note = "Keep at least one account."; Render(); return; }
        if (a.SignedIn && MessageBox.Show(this, "Remove " + store.NameOf(a) + " from this PC? Its login is deleted here. The Roblox account isn\u2019t affected.", "Remove account", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        ForgetLogin(a, () =>
        {
            string name = store.NameOf(a);
            store.Accounts.Remove(a);
            store.Save();
            picked = picked.Where(g => g < store.Groups).DefaultIfEmpty(store.Groups - 1).ToList();
            anchor = picked[0]; changing = -1;
            note = name + " was removed.";
            Render();
        });
    }

    // Deletes this account's own Chrome folder, which signs it out on this PC.
    void ForgetLogin(Account a, Action then)
    {
        if (sessions.ContainsKey(a.Id)) { changing = -1; note = "Close this account\u2019s Chrome window first."; Render(); return; }
        try { if (Directory.Exists(Store.Profile(a.Id))) Directory.Delete(Store.Profile(a.Id), true); }
        catch (Exception) { changing = -1; note = "Chrome is still using this account. Wait a moment and try again."; Render(); return; }
        a.SignedIn = false;
        store.Save();
        then();
    }

    // ---------- the separate desktop ----------

    void GoToGamesDesktop(Action then)
    {
        if (away || !Desktops.Supported) { if (!away) { away = true; home = Guid.Empty; } then(); return; }
        moving = true;
        home = Desktops.Of(Handle);
        Native.DesktopShortcut(Keys.D);
        After(1000, () =>
        {
            // A new window appears on the new desktop, which tells us which one it is.
            var scout = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 1, 1), Text = "Alt Launcher" };
            scout.Show();
            After(400, () =>
            {
                var games = Desktops.Of(scout.Handle);
                bool moved = home != Guid.Empty && games != Guid.Empty && games != home && Desktops.Move(Handle, games);
                scout.Dispose();
                moving = false; away = true;
                if (!moved) home = Guid.Empty;   // Stay put. Everything still works on this desktop.
                Native.Focus(Handle);
                Reshape(moved);
                then();
            });
        });
    }

    void Reshape(bool small)
    {
        compact = small;
        WindowState = FormWindowState.Normal;
        var area = Screen.FromControl(this).WorkingArea;
        if (small)
        {
            int frame = Width - ClientSize.Width, top = Height - ClientSize.Height;
            ClientSize = new Size(Look.S(SideWidth), area.Height - top);
            Location = new Point(area.X - frame / 2 + 1, area.Y);
        }
        else
        {
            ClientSize = new Size(Look.S(W), Look.S(H));
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        }
        inner = ClientSize;
        Render();
    }

    // Three across and two down, next to the strip. A seventh window starts over at the first spot.
    public static Rectangle Spot(Rectangle area, int left, int index, int count)
    {
        int shown = Math.Min(count, 6), row = 0, cell = index % 6;
        int top = shown <= 2 ? shown : (shown + 1) / 2, bottom = shown <= 2 ? 0 : shown - top;
        int across = top;
        if (cell >= top) { row = 1; cell -= top; across = bottom; }
        int width = (area.Width - left) / across, height = bottom == 0 ? area.Height : area.Height / 2, shift = index / 6 * 28;
        return new Rectangle(area.X + left + cell * width + shift, area.Y + row * height + shift, width, height);
    }

    // ---------- watching the Chrome windows ----------

    void LookAtChrome()
    {
        if (looking || closing) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            List<ChromeWindow> now = null;
            try { now = Chrome.Look(); } catch (Exception) { }
            try { BeginInvoke((Action)(() => { looking = false; if (now != null && !closing) Learn(now); })); }
            catch (InvalidOperationException) { }   // The app is closing.
        });
    }

    public void Learn(List<ChromeWindow> now)
    {
        latest = now;
        bool changed = false, queueClosed = false;
        var seen = new HashSet<int>();
        foreach (var w in now)
        {
            var a = store.Accounts.FirstOrDefault(x => x.Id == w.AccountId);
            if (a == null) continue;
            seen.Add(a.Id);
            Session s;
            if (!sessions.TryGetValue(a.Id, out s)) { sessions[a.Id] = s = new Session { Known = true, Placed = true }; changed = true; }
            s.SawWindow = true;
            string id;
            var page = Address.Read(w.Address, out id);
            if (page == Page.Login)
            {
                s.SawLogin = true; s.Known = false;
                if (a.SignedIn) { a.SignedIn = false; store.Save(); note = "An account was signed out by Roblox. Log in again in its Chrome window."; changed = true; }
            }
            else if (!s.Known && (page == Page.OwnProfile || page == Page.Home))
            {
                s.Known = true; changed = true;
                a.SignedIn = true;
                store.Save();
                if (page == Page.OwnProfile) FindName(a, id);
                if (s.CloseAfter)
                {
                    note = "Signed in.";
                    var handle = w.Handle;
                    After(1500, () =>
                    {
                        if (Native.IsWindows) Native.AskToClose(handle);
                        if (queue != null) return;   // The next login window is about to open.
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        Native.Focus(Handle);
                    });
                }
                else { note = ""; GoOnToGame(a, s); }
            }
            // If Chrome's address can't be read, don't leave you stuck on the profile page.
            else if (!s.Known && !s.SawLogin && s.OpenGame && (DateTime.UtcNow - s.Started).TotalSeconds > 25) GoOnToGame(a, s);
        }
        Arrange(now);
        foreach (int id in sessions.Keys.ToList())
            if (!seen.Contains(id) && (sessions[id].SawWindow || (DateTime.UtcNow - sessions[id].Started).TotalSeconds > 40)) { sessions.Remove(id); changed = true; queueClosed |= queue != null && id == current; }
        if (queueClosed) QueueWindowClosed();
        if (changed && !(settingsOpen && !compact)) Render();
    }

    void GoOnToGame(Account a, Session s)
    {
        if (!s.OpenGame) return;
        s.OpenGame = false;
        var exe = Chrome.Find();
        if (exe != null) try { Chrome.Open(exe, a.Id, store.Game, false); } catch (Exception) { }
    }

    void Arrange(List<ChromeWindow> now)
    {
        if (!away || !Native.IsWindows) return;
        var mine = sessions.Where(p => !p.Value.CloseAfter).Select(p => p.Key).OrderBy(id => store.Accounts.FindIndex(a => a.Id == id)).ToList();
        if (!now.Any(w => mine.Contains(w.AccountId) && !sessions[w.AccountId].Placed)) return;
        var area = Screen.FromControl(this).WorkingArea;
        foreach (var w in now)
        {
            int at = mine.IndexOf(w.AccountId);
            if (at < 0) continue;
            sessions[w.AccountId].Placed = true;
            Native.Place(w.Handle, Spot(area, compact ? Look.S(SideWidth) + 4 : 0, at, mine.Count));
        }
    }

    void FindName(Account a, string userId)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string name = "";
            try { name = Web.RobloxName(userId); } catch (Exception) { }
            if (name == "") return;
            try { BeginInvoke((Action)(() => { a.Name = name; store.Save(); if (!(settingsOpen && !compact)) Render(); })); }
            catch (InvalidOperationException) { }
        });
    }

    // ---------- closing ----------

    // Asks each window to close, as if you clicked its X, so Chrome saves its
    // logins. Nothing is ever forced to quit.
    public void CloseEverything()
    {
        if (closing || moving) return;
        closing = true;
        queue = null; current = 0;
        Render();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var handles = new List<IntPtr>();
            try { handles = Chrome.Look().Select(w => w.Handle).ToList(); } catch (Exception) { }
            try { BeginInvoke((Action)(() => AskAll(handles))); } catch (InvalidOperationException) { }
        });
    }

    void AskAll(List<IntPtr> handles)
    {
        if (Native.IsWindows && home != Guid.Empty && Desktops.OnCurrent(Handle))
        {
            var ids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta")) using (p) ids.Add((uint)p.Id);
            handles.AddRange(Native.VisibleWindows(ids.Contains).Select(w => w.Key).Where(Desktops.OnCurrent));
        }
        if (Native.IsWindows) foreach (var h in handles) Native.AskToClose(h);
        WaitUntilClosed(handles, 48);
    }

    void WaitUntilClosed(List<IntPtr> handles, int tries)
    {
        if (!Native.IsWindows || !handles.Any(Native.StillOpen)) { GoHome(); return; }
        if (tries > 0) { After(250, () => WaitUntilClosed(handles, tries - 1)); return; }
        closing = quitting = false;
        note = "One window is still open. Chrome may be asking you something. Answer it, then click Close everything again.";
        Render();
    }

    void GoHome()
    {
        // Only ever closes the desktop this app made, and only while it's showing.
        bool leave = home != Guid.Empty && Desktops.OnCurrent(Handle) && Desktops.Of(Handle) != home && Desktops.Move(Handle, home);
        if (leave) Native.DesktopShortcut(Keys.F4);
        After(leave ? 700 : 1, () =>
        {
            sessions.Clear();
            closing = away = false;
            home = Guid.Empty;
            if (quitting) { Close(); return; }
            note = "";
            Reshape(false);
            Native.Focus(Handle);
        });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (away && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; quitting = true; CloseEverything(); }
        base.OnFormClosing(e);
    }

    // ---------- updates ----------

    void CheckForUpdate(bool asked)
    {
        if (asked) { updateNote = checkSays = "Checking\u2026"; Render(); }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Updater.Release found = null;
            string say = "You have the newest version.", brief = "Up to date";
            try { found = Updater.Check(); if (found != null) say = "Version " + found.Version + " is ready."; }
            catch (Exception) { say = "Couldn\u2019t check. Try again when you\u2019re online."; brief = "Couldn\u2019t check"; }
            try { BeginInvoke((Action)(() => { update = found; if (asked || found != null) { updateNote = say; checkSays = brief; Render(); } })); }
            catch (InvalidOperationException) { }
        });
    }

    void InstallUpdate()
    {
        if (updating) return;
        if (sessions.Count > 0 || away) { note = updateNote = "Close your games first, then update."; Render(); return; }
        updating = true;
        Render();
        var release = update;
        string exe = Application.ExecutablePath;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string problem = null;
            try { Updater.Install(release, exe); }
            catch (UnauthorizedAccessException) { problem = "Windows won\u2019t let the app change this folder. Move it to Documents and try again."; }
            catch (Exception e) { problem = "The update didn\u2019t work: " + e.Message; }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    updating = false;
                    if (problem != null) { note = updateNote = problem; Render(); return; }
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
                    Close();
                }));
            }
            catch (InvalidOperationException) { }
        });
    }

    public static void After(int milliseconds, Action action)
    {
        var t = new Timer { Interval = milliseconds };
        t.Tick += (s, e) => { t.Stop(); t.Dispose(); action(); };
        t.Start();
    }
}
