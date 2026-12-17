using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// The window. The layout is ui\window.xaml; this fills it and passes clicks on to Program.
public sealed class Shell : Window
{
    readonly FrameworkElement ui; readonly Map map = new Map(); readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    T Get<T>(string name) where T : class { return (T)ui.FindName(name); }
    TextBlock Text(string name) { return Get<TextBlock>(name); }

    // ---------------------------------------------------------------- words
    static readonly CultureInfo En = CultureInfo.InvariantCulture;
    public static string Size(long n)
    {
        if (n < 1024) return n + " B"; string[] u = { "KB", "MB", "GB", "TB" }; double b = n; int i = -1;
        do { b /= 1024; i++; } while (b >= 999.5 && i < 3);
        return b.ToString(b < 10 ? "0.0" : b < 100 && i > 1 ? "0.#" : "0", En) + " " + u[i];
    }
    public static double Days(uint t) { return Math.Max(0, (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - t) / 86400; }
    static string Ago(uint t)
    {
        if (t == 0) return "–"; double d = Days(t);
        return d < 1 ? "today" : d < 2 ? "yesterday" : d < 60 ? (int)d + " days ago" : d < 700 ? Math.Round(d / 30.4) + " months ago" : (d / 365).ToString("0.0", En) + " years ago";
    }
    static string Count(long n, string w) { return n.ToString("N0", En) + " " + w + (n == 1 ? "" : w.EndsWith("ch") ? "es" : "s"); }
    static string Last(string p) { return p.Substring(p.TrimEnd('\\').LastIndexOf('\\') + 1); }
    static string Tail(string p) { List<string> a = new List<string>(p.Split('\\')); a.RemoveAt(a.Count - 1); return a.Count < 4 ? string.Join("\\", a) : "…\\" + string.Join("\\", a.Skip(a.Count - 2)); }
    static string HeadOf(string verdict) { return verdict == "safe" ? "Safe to clear" : verdict == "review" ? "Your call" : "Installed program"; }
    static string ColorOf(string verdict) { return verdict == "safe" ? "#00a888" : verdict == "review" ? "#e76624" : verdict == "uninstall" ? "#2b74c4" : "#878b90"; }

    // ---------------------------------------------------------------- start
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);

    public Shell()
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml")) ui = (FrameworkElement)XamlReader.Load(s);
        Content = ui; Title = Demo.On ? "Offheft demo" : "Offheft"; Background = (Brush)ui.FindResource("Back"); MinWidth = 860; MinHeight = 520;
        Width = Math.Min(1500, SystemParameters.WorkArea.Width); Height = Math.Min(940, SystemParameters.WorkArea.Height); WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Get<Grid>("Stage").Children.Add(map); Get<Border>("GHatch").Background = Map.Hatch;
        AutomationProperties.SetName(map, "Map of disk usage. The lists on the right hold the same information as text.");

        SourceInitialized += delegate
        {
            Sharpen(); IntPtr h = new WindowInteropHelper(this).Handle; int on = 1, color = 0x1b1a19;
            DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref color, 4);          // dark title bar, in the header's colour
        };
        Get<Button>("Rescan").Click += delegate { Program.StartScan("walk"); };
        Get<Button>("Full").Click += delegate { Program.StartScan("fast"); };
        ComboBox dr = Get<ComboBox>("Drive"); dr.SelectionChanged += delegate { string d = dr.SelectedItem as string; if (d != null && d != Program.root && !filling) Try(delegate { Select(0); at = 0; Program.SwitchDrive(d); }); };
        Lens("LensDecide", "decide"); Lens("LensAge", "age"); Lens("LensType", "type");
        Get<RadioButton>("TabTips").Click += delegate { Get<TextBox>("Find").Text = ""; ShowTab("tips"); };
        Get<RadioButton>("TabTop").Click += delegate { Get<TextBox>("Find").Text = ""; ShowTab("top"); };
        ComboBox so = Get<ComboBox>("Sort"); so.SelectionChanged += delegate { sort = (string)((ComboBoxItem)so.SelectedItem).Tag; keepScroll = false; List(); };
        DispatcherTimer typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; TextBox find = Get<TextBox>("Find");
        find.TextChanged += delegate { Text("Hint").Visibility = find.Text == "" ? Visibility.Visible : Visibility.Hidden; typing.Stop(); typing.Start(); };
        find.IsKeyboardFocusedChanged += delegate { Get<Border>("FindBox").BorderBrush = find.IsKeyboardFocused ? Brushes.White : (Brush)ui.FindResource("Line"); };
        typing.Tick += delegate { typing.Stop(); Search(); };
        Get<Button>("InspClose").Click += delegate { Select(0); };
        Get<Button>("Review").Click += delegate { forever = false; Sheet(); };
        map.Hovered += Hovering; map.Clicked += Clicked;
        map.SizeChanged += delegate { if (gen > 0) { Load(null); } };
        SizeChanged += delegate { Get<ColumnDefinition>("Side").Width = new GridLength(ActualWidth < 1000 ? 320 : 400); Legend(); };
        DpiChanged += delegate { Sharpen(); };
        TextInput += delegate(object o, TextCompositionEventArgs e) { if (e.Text == "/" && !(e.OriginalSource is TextBox) && Get<Grid>("Dim").Visibility != Visibility.Visible) { find.Focus(); e.Handled = true; } };
        KeyDown += Keys; clock.Tick += delegate { Tick(); }; Loaded += delegate { Legend(); Tick(); clock.Start(); map.Focus(); }; Closed += delegate { clock.Stop(); };
        Dispatcher.UnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { e.Handled = true; Say(e.Exception.Message); };
    }
    // Letters snap to whole pixels on ordinary screens. Scaled screens have pixels enough to keep their true shapes.
    void Sharpen() { TextOptions.SetTextFormattingMode(this, VisualTreeHelper.GetDpi(this).DpiScaleX > 1 ? TextFormattingMode.Ideal : TextFormattingMode.Display); map.Draw(); }
    public void Front() { if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }

    void Try(Action a) { try { a(); } catch (Exception x) { Say(x.Message); } Tick(); }
    DispatcherTimer toast;
    void Say(string s)
    {
        if (toast == null) { toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; toast.Tick += delegate { toast.Stop(); Get<Border>("Toast").Visibility = Visibility.Collapsed; }; }
        Text("ToastText").Text = s; Get<Border>("Toast").Visibility = Visibility.Visible; toast.Stop(); toast.Start();
    }

    // ---------------------------------------------------------------- following the app's state
    int rev = -1, gen, said, at, sel; string atPath, selPath; DateTime when; double seconds; int files; DateTime stamped; bool filling, ready;
    List<Item> marks = new List<Item>(), tips = new List<Item>(); readonly HashSet<int> marked = new HashSet<int>(); long size, free, bin, binCap = -1;

    public void Tick()
    {
        if (Program.rev != rev) Follow();
        Cover(); Job(); if (when != DateTime.MinValue && (DateTime.UtcNow - stamped).TotalSeconds > 20) Stamp();
    }
    void Follow()
    {
        bool moved; string msg = null;
        lock (Program.G)
        {
            rev = Program.rev; moved = Program.gen != gen; gen = Program.gen; ready = Program.tree != null;
            if (Program.said != said) { said = Program.said; msg = Program.message; }
            marks = ready ? Program.Marks() : new List<Item>(); tips = ready ? Program.Tips() : new List<Item>();
            if (ready) { when = Program.tree.When; seconds = Program.tree.ScanSeconds; files = Program.tree.Files[0]; }
        }
        marked.Clear(); foreach (Item m in marks) marked.Add(m.Id);
        if (!string.IsNullOrEmpty(msg)) Say(msg);
        Space(); Head(); Stamp();
        if (!ready) { map.Show(new List<Block>(), null); Select(0); List(); return; }
        if (moved)                                                           // new scan or new suggestions: find the same places again
        {
            lock (Program.G) { at = atPath == null ? 0 : Math.Max(0, Program.tree.Find(atPath)); sel = selPath == null ? 0 : Math.Max(0, Program.tree.Find(selPath)); if (Program.tree.Has(at, Tree.GONE)) at = 0; if (Program.tree.Has(sel, Tree.GONE)) sel = 0; }
            Load(null); Select(sel); if (tab == "top") LoadTop(); else if (tab == "find") Search(); else List();
        }
        else { Under(); map.Marked = marked; map.Draw(); Select(sel); List(); }
    }
    void Space()                                                             // asking Windows about the bin can take a moment
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            long s, f, b, c; try { s = Program.TotalSize; f = Program.FreeSpace; b = Demo.On ? Demo.Bin : Remover.BinSize(Program.root); c = Demo.On ? -1 : Remover.BinCapacity(Program.root); } catch { return; }
            Dispatcher.BeginInvoke(new Action(delegate { size = s; free = f; bin = b; binCap = c; Head(); }));
        });
    }
    void Head()
    {
        long m = marks.Sum(delegate(Item x) { return x.Size; }), used = size - free; string d = Program.root.Substring(0, 2);
        if (size > 0)
        {
            Text("Free").Text = Size(free) + " free"; Text("Of").Text = "of " + Size(size) + " on " + d; Text("After").Text = m > 0 ? "→ " + Size(free + m) + " free once the marked items are gone" : "";
            Get<ColumnDefinition>("GUsed").Width = new GridLength(Math.Max(0, used - m), GridUnitType.Star); Get<ColumnDefinition>("GMark").Width = new GridLength(m, GridUnitType.Star); Get<ColumnDefinition>("GRest").Width = new GridLength(Math.Max(1, free), GridUnitType.Star);
            AutomationProperties.SetName(Get<Border>("Gauge"), Size(used) + " used of " + Size(size));
        }
        Text("TrayTitle").Text = marks.Count > 0 ? Size(m) + " marked" : "Nothing marked"; Text("TrayText").Text = marks.Count > 0 ? Count(marks.Count, "item") : "Tick items to delete them together"; Get<Button>("Review").IsEnabled = marks.Count > 0;
        List<string> l = Program.Drives(); ComboBox c = Get<ComboBox>("Drive"); filling = true;
        if (c.ItemsSource == null || !l.SequenceEqual((List<string>)c.ItemsSource)) c.ItemsSource = l;
        c.SelectedItem = Program.root; c.Visibility = l.Count > 1 ? Visibility.Visible : Visibility.Collapsed; filling = false;
    }
    void Stamp()
    {
        if (when == DateTime.MinValue) return; stamped = DateTime.UtcNow; double min = (DateTime.UtcNow - when).TotalMinutes;
        Text("Stamp").Text = "Scanned " + (min < 60 ? Math.Max(1, Math.Round(min)) + " min ago" : Ago((uint)(when - new DateTime(1970, 1, 1)).TotalSeconds));
        Text("Stamp").ToolTip = Count(files, "file") + " in " + seconds.ToString("0.0", En) + " s";
    }
    bool spinning;
    void Cover()
    {
        string p = Program.phase; bool busy = p == "scanning" || p == "approval" || p == "loading" || !ready; Get<Border>("Cover").Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        bool wait = p == "scanning" || p == "approval" || p == "loading"; Get<Button>("Rescan").IsEnabled = Get<Button>("Full").IsEnabled = !wait;
        Border bar = Get<Border>("TrackBar"); if (!busy) { if (spinning) { bar.RenderTransform = null; spinning = false; } return; }
        long done = Program.pd, total = Program.pn;                           // the file-table scan counts records, the normal one bytes
        Text("CoverTitle").Text = p == "approval" ? "Waiting for your approval" : p == "scanning" ? "Scanning " + Program.root.Substring(0, 2) : p == "idle" ? "No scan yet" : "Opening the last scan";
        Text("CoverText").Text = p == "approval" ? "Windows is asking whether Offheft may read the drive as administrator." : p != "scanning" ? "" : total > 1e9 || total == 0 ? Count(done, "item") + ", " + Size(total) : Count(done, "record") + " of " + total.ToString("N0", En);
        bool known = p == "scanning" && total > 0 && total < 1e9; Get<Border>("TrackBox").Visibility = p == "idle" ? Visibility.Hidden : Visibility.Visible; bar.Width = known ? Math.Min(280, 280.0 * done / total) : 84;
        if (known) { bar.RenderTransform = null; spinning = false; }
        else if (!spinning && SystemParameters.ClientAreaAnimation)
        {
            TranslateTransform t = new TranslateTransform(); bar.RenderTransform = t; spinning = true;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 196, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    // ---------------------------------------------------------------- map
    void Under() { lock (Program.G) { map.UnderMark = Program.MarkedBy(at) >= 0; Tip t = Program.TipOver(at); map.UnderTip = t == null ? null : t.Verdict; } }
    void Load(Rect? from)
    {
        if (!ready || map.ActualWidth < 10 || map.ActualHeight < 10) return; List<Block> b; List<KeyValuePair<int, string>> c = new List<KeyValuePair<int, string>>();
        lock (Program.G)
        {
            if (Program.tree == null) return; b = Program.View(at, map.ActualWidth * map.ActualHeight); atPath = Program.tree.PathOf(at);
            for (int p = at; p >= 0; p = p == 0 ? -1 : Program.tree.Parent[p]) c.Insert(0, new KeyValuePair<int, string>(p, Program.tree.Name(p)));
        }
        Under(); map.Marked = marked; map.Show(b, from); crumbs = c;
        StackPanel s = Get<StackPanel>("Crumbs"); s.Children.Clear();
        for (int i = 0; i < c.Count; i++)
        {
            if (i > 0) s.Children.Add(new TextBlock { Text = "›", Foreground = Ink("Ink3"), VerticalAlignment = VerticalAlignment.Center });
            int id = c[i].Key; Button k = Btn(c[i].Value, "Quiet", delegate { Open(id, null); Select(id); }); k.Padding = new Thickness(6, 3, 6, 4); if (i == c.Count - 1) { k.Foreground = Ink("Ink"); k.FontWeight = FontWeights.SemiBold; } s.Children.Add(k);
        }
        Get<ScrollViewer>("CrumbScroll").ScrollToRightEnd();
    }
    List<KeyValuePair<int, string>> crumbs = new List<KeyValuePair<int, string>>();
    public void Open(int id, Rect? from) { if (id == at) return; at = id; HideTip(); Load(from); if (tab == "top") LoadTop(); }
    void Up() { if (crumbs.Count > 1) { int was = at; Open(crumbs[crumbs.Count - 2].Key, null); Select(was); } }

    public void Clicked(int i, int clicks, MouseButton b)
    {
        int id = map.Blocks[i].Id;
        if (b == MouseButton.Left && clicks == 2)
        {
            while (i > 0 && !map.Blocks[i].Dir) i = map.Blocks[i].Parent;
            if (i > 0) { Block k = map.Blocks[i]; Open(k.Id, new Rect(k.X, k.Y, Math.Max(1, k.W), Math.Max(1, k.H))); }
        }
        else if (b == MouseButton.Left) Select(id);
        else if (b == MouseButton.Right && i > 0) { Select(id); Toggle(); }
    }
    void HideTip() { Get<Border>("Tip").Visibility = Visibility.Collapsed; }
    void Hovering(int i)
    {
        Border t = Get<Border>("Tip"); if (i <= 0) { HideTip(); return; }
        Block b = map.Blocks[i]; string v = null; bool m = map.UnderMark; for (int p = i; p >= 0; p = map.Blocks[p].Parent) { if (v == null) v = map.Blocks[p].Verdict; if (marked.Contains(map.Blocks[p].Id)) m = true; }
        if (v == null) v = map.UnderTip;
        Text("TipName").Text = b.Name; Text("TipSize").Text = Size(b.Size) + (b.Time > 0 ? ", changed " + Ago(b.Time) : "");
        string n = m ? "Marked for deletion" : v != null ? HeadOf(v) : b.Locked ? "Protected" : ""; Text("TipNote").Text = n; Text("TipNote").Visibility = n == "" ? Visibility.Collapsed : Visibility.Visible;
        t.Visibility = Visibility.Visible; t.Measure(new Size(360, 400)); Point q = Mouse.GetPosition(ui);
        Canvas.SetLeft(t, Math.Min(ui.ActualWidth - t.DesiredSize.Width - 8, q.X + 14)); Canvas.SetTop(t, q.Y + 18 + t.DesiredSize.Height > ui.ActualHeight ? q.Y - t.DesiredSize.Height - 10 : q.Y + 18);
    }
    void Lens(string button, string lens) { Get<RadioButton>(button).Checked += delegate { map.Lens = lens; map.Draw(); Legend(); }; }
    void Legend()
    {
        WrapPanel w = Get<WrapPanel>("Legend"); w.Children.Clear();
        Action<Brush, string, bool> key = delegate(Brush b, string s, bool edge)
        {
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 1) };
            p.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = b, BorderBrush = Map.Paint("#55595e"), BorderThickness = new Thickness(edge ? 1 : 0), Margin = new Thickness(0, 1, 6, 0) });
            p.Children.Add(new TextBlock { Text = s, Foreground = Ink("Ink2") }); w.Children.Add(p);
        };
        if (map.Lens == "decide") { key(Map.Paint("#00a888"), "Safe to clear", false); key(Map.Paint("#e76624"), "Your call", false); key(Map.Paint("#2b74c4"), "Installed programs", false); key(Map.Paint("#3d4145"), "No suggestion", false); key(Map.Paint("#26282a"), "Protected", true); }
        else if (map.Lens == "age") { w.Children.Add(new TextBlock { Text = "Brighter = untouched for longer.", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 16, 0) }); foreach (Map.Key k in Map.Ages) key(Map.Paint(k.Color), k.Text, false); }
        else { foreach (Map.Key k in Map.Types) key(Map.Paint(k.Color), k.Text, false); key(Map.Paint("#54595e"), "Other", false); }
        key(Map.Hatch, "Marked", false); if (ActualWidth > 1300) w.Children.Add(new TextBlock { Text = "Double-click opens, Space marks", Foreground = Ink("Ink3") });
    }

    void Keys(object o, KeyEventArgs e)
    {
        bool typing = e.OriginalSource is TextBox;
        if (Get<Grid>("Dim").Visibility == Visibility.Visible) { if (e.Key == Key.Escape && !running) { CloseSheet(); e.Handled = true; } return; }
        if (typing) { if (e.Key == Key.Escape) { Get<TextBox>("Find").Text = ""; map.Focus(); e.Handled = true; } return; }
        if (e.OriginalSource is ComboBox || e.OriginalSource is ComboBoxItem) return;
        if (e.Key == Key.Back || e.Key == Key.Escape) Up();
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) Get<TextBox>("Find").Focus();
        else if (e.Key == Key.F5) { if (Get<Button>("Rescan").IsEnabled) Program.StartScan("walk"); }
        else if (e.Key == Key.Space || e.Key == Key.Delete) Toggle();
        else if (e.Key == Key.Enter && sel > 0 && cur.Dir) Open(sel, null);
        else return;
        e.Handled = true;
    }

    // ---------------------------------------------------------------- one item in detail
    Item cur; string curMarked;
    public void Select(int id)
    {
        sel = id; map.Selected = id == 0 ? -1 : id; Border box = Get<Border>("Insp");
        foreach (Border r in rows) Tint(r, false);
        if (id == 0 || !ready) { sel = 0; cur = null; selPath = null; box.Visibility = Visibility.Collapsed; return; }
        string about, locked; Tip t; List<App> apps;
        lock (Program.G)
        {
            if (Program.tree == null || id >= Program.tree.N) { Select(0); return; }
            cur = Program.ItemOf(id); int m = Program.MarkedBy(id); curMarked = m < 0 ? null : Program.tree.PathOf(m); t = Program.TipOver(id); locked = Program.rules.Lock(id); about = Program.rules.Describe(id); apps = Program.rules.Apps(id);
        }
        Item x = cur; selPath = x.Path; box.Visibility = Visibility.Visible; bool program = t != null && t.Verdict == "uninstall", own = curMarked == x.Path;
        Text("InspName").Text = x.Name; Text("InspName").ToolTip = x.Name; Text("InspPath").Text = x.Path.Substring(0, x.Path.Length - x.Name.Length); Text("InspPath").ToolTip = x.Path;
        StackPanel f = Get<StackPanel>("InspFacts"); f.Children.Clear(); double share = size > 0 ? 100.0 * x.Size / size : 0;
        Fact(f, Size(x.Size), share.ToString(share < 10 ? "0.0" : "0", En) + "% of drive"); Fact(f, Ago(x.Time), "last change"); if (x.Dir) Fact(f, x.Files.ToString("N0", En), x.Files == 1 ? "file" : "files");

        InlineCollection say = Text("InspSay").Inlines; say.Clear();
        if (locked != null && !program) Reason(say, "#878b90", "Protected", false, locked);
        else if (t != null) Reason(say, ColorOf(t.Verdict), HeadOf(t.Verdict) + ": " + t.Title, t.By == "assistant", t.Reason + (t.Path == x.Path ? "" : " (" + Last(t.Path) + ")"));
        else Reason(say, null, "No suggestion", false, about);

        WrapPanel w = Get<WrapPanel>("InspButtons"); w.Children.Clear();
        Action<Button, string> add = delegate(Button b, string tip) { b.Margin = new Thickness(0, 0, 6, 4); b.Padding = new Thickness(10, 5, 10, 6); if (tip != null) b.ToolTip = tip; w.Children.Add(b); };
        if (program || locked != null && apps.Count > 0)
        {
            if (apps.Count == 0) add(Btn("Open installed apps", "Go", delegate { Remove(null); }), null);
            for (int i = 0; i < apps.Count && i < 3; i++) { App a = apps[i]; add(Btn(apps.Count < 2 ? "Uninstall" : "Uninstall " + (a.Name.Length > 20 ? a.Name.Substring(0, 19) + "…" : a.Name), i == 0 ? "Go" : null, delegate { Remove(a); }), "Runs its own uninstaller"); }
        }
        else if (own) add(Btn("Unmark", "Go", Toggle), null);
        else if (curMarked != null) { Button b = Btn("Marked with " + Last(curMarked), null, null); b.IsEnabled = false; add(b, null); }
        else if (locked == null) { add(Btn("Mark for deletion", "Go", Toggle), null); add(Btn("Recycle now", null, delegate { Quick(x.Path); }), "Moves it to the Recycle Bin right away"); }
        if (!program && locked == null && apps.Count > 0) { App a = apps[0]; add(Btn("Uninstall " + a.Name, null, delegate { Remove(a); }), null); }
        if (x.Dir && x.Id != at) add(Btn("Open", null, delegate { Open(x.Id, null); Select(x.Id); }), null);
        add(Btn("Explorer", null, delegate { Try(delegate { Program.Reveal(x.Path); }); }), "Show in Explorer");
        if (t != null && t.Path == x.Path) add(Btn("Keep", "Quiet", delegate { Try(delegate { Program.Dismiss(new string[] { x.Path }, true); }); }), "Stop suggesting this");
    }
    void Fact(StackPanel p, string big, string small)
    {
        StackPanel s = new StackPanel { Margin = new Thickness(0, 0, 18, 0) }; s.Children.Add(new TextBlock { Text = big, FontSize = 15, FontWeight = FontWeights.SemiBold }); s.Children.Add(new TextBlock { Text = small, FontSize = 12, Foreground = Ink("Ink2") }); p.Children.Add(s);
    }
    void Reason(InlineCollection c, string dot, string head, bool ai, string text)
    {
        if (dot != null) c.Add(new InlineUIContainer(Dot(dot, 6)) { BaselineAlignment = BaselineAlignment.Center });
        c.Add(new Run(head) { FontWeight = FontWeights.SemiBold, Foreground = Ink("Ink") }); if (ai) c.Add(new InlineUIContainer(Ai()) { BaselineAlignment = BaselineAlignment.Center });
        c.Add(new LineBreak()); c.Add(new Run(text));
    }
    void Toggle()
    {
        if (cur == null) return; string p = cur.Path;
        if (curMarked != null && curMarked != p) { Say("Already marked as part of " + curMarked); return; }
        Try(delegate { if (curMarked != null) Program.Unmark(new string[] { p }); else Refused(Program.Mark(new string[] { p }, "you")); });
    }
    bool Refused(List<string> no) { if (no.Count > 0) Say(no[0]); return no.Count > 0; }
    void Remove(App a) { Try(delegate { Program.Uninstall(a); Say(a != null ? "Uninstaller opened. The map updates by itself when it finishes." : "Opened Windows Settings."); }); }
    string fast;
    void Quick(string p) { Try(delegate { if (Refused(Program.Mark(new string[] { p }, "you"))) return; fast = p; try { Program.StartDelete(new List<string> { p }, false); Say("Moving to the Recycle Bin…"); } catch { fast = null; throw; } }); }

    // ---------------------------------------------------------------- lists
    string tab = "tips", cat = "safe", sort = "size"; int topDays; bool system, keepScroll = true; List<Item> top = new List<Item>(), matches = new List<Item>(); readonly List<Border> rows = new List<Border>(); ScrollViewer scroll;
    Brush Ink(string k) { return (Brush)ui.FindResource(k); }
    Button Btn(object text, string style, Action act) { Button b = new Button { Content = text }; if (style != null) b.Style = (Style)ui.FindResource(style); if (act != null) b.Click += delegate { act(); }; return b; }
    static Border Dot(string color, double right) { return new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = Map.Paint(color), Margin = new Thickness(0, 1, right, 0), VerticalAlignment = VerticalAlignment.Center }; }
    Border Ai() { return new Border { Background = Map.Paint("#3c4044"), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "AI", FontSize = 11, FontWeight = FontWeights.Normal, Foreground = Ink("Ink") } }; }
    bool IsMarked(Item x) { return marked.Contains(x.Id) || marks.Exists(delegate(Item m) { return x.Path.StartsWith(m.Path + "\\"); }); }
    void Tint(Border r, bool hot) { Item x = r.Tag as Item; r.Background = x != null && x.Id == sel && sel > 0 ? Map.Paint("#2a2d30") : hot ? Ink("Raise") : Brushes.Transparent; }

    Border Row(Item x, string title, string sub, CheckBox box, bool age, UIElement right)
    {
        Grid g = new Grid(); foreach (GridLength w in new GridLength[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        if (box != null) { box.Margin = new Thickness(0, 0, 13, 0); AutomationProperties.SetName(box, "Mark " + x.Name + " for deletion"); g.Children.Add(box); }
        DockPanel name = new DockPanel { LastChildFill = false }; TextBlock t = new TextBlock { Text = title ?? x.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        if (x.By == "assistant") { Border ai = Ai(); Grid both = new Grid(); both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 200 }); both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); both.Children.Add(t); Grid.SetColumn(ai, 1); both.Children.Add(ai); name.Children.Add(both); }
        else { name.LastChildFill = true; name.Children.Add(t); }
        StackPanel s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(name); s.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = Ink("Ink2"), TextTrimming = TextTrimming.CharacterEllipsis }); Grid.SetColumn(s, 1); g.Children.Add(s);
        StackPanel z = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; z.Children.Add(new TextBlock { Text = Size(x.Size), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right });
        if (age) z.Children.Add(new TextBlock { Text = Ago(x.Time), FontSize = 12, Foreground = Ink("Ink2"), HorizontalAlignment = HorizontalAlignment.Right }); Grid.SetColumn(z, 2); g.Children.Add(z);
        if (right != null) { Grid.SetColumn(right, 3); g.Children.Add(right); }
        Border r = new Border { Child = g, Padding = new Thickness(16, 6, 16, 6), Tag = x, Background = Brushes.Transparent, ToolTip = x.Path }; AutomationProperties.SetName(r, (title ?? x.Name) + ", " + Size(x.Size)); return r;
    }
    Border ListRow(Item x, string title, string sub, bool box, bool age, bool uninstall)
    {
        CheckBox c = box ? new CheckBox { IsChecked = IsMarked(x) } : null;
        if (c != null) c.Click += delegate
        {
            bool on = c.IsChecked == true; if (!on && !marked.Contains(x.Id)) { c.IsChecked = true; Say("Marked as part of a folder. Unmark the folder instead."); return; }
            Try(delegate { if (on) { if (Refused(Program.Mark(new string[] { x.Path }, "you"))) c.IsChecked = false; } else Program.Unmark(new string[] { x.Path }); });
        };
        Button u = null; if (uninstall && x.Apps.Count == 1) { App a = x.Apps[0]; u = Btn("Uninstall", null, delegate { Remove(a); }); u.Padding = new Thickness(9, 2, 9, 3); u.Margin = new Thickness(10, 0, 0, 0); u.VerticalAlignment = VerticalAlignment.Center; u.ToolTip = "Runs " + a.Name + "'s own uninstaller"; }
        Border r = Row(x, title, sub, c, age, u); r.Cursor = Cursors.Hand; r.Focusable = true; r.FocusVisualStyle = (Style)ui.FindResource("FocusIn"); KeyboardNavigation.SetIsTabStop(r, c == null);
        r.MouseEnter += delegate { Tint(r, true); map.Hover = map.Index(x.Id); }; r.MouseLeave += delegate { Tint(r, false); map.Hover = -1; };
        r.MouseLeftButtonUp += delegate { Locate(x.Id); }; r.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Space) { Locate(x.Id); e.Handled = true; } };
        rows.Add(r); Tint(r, false); return r;
    }
    Border FileRow(Item x)
    {
        if (x.Program) return ListRow(x, x.Title, "Program, " + Count(x.Files, "file"), false, true, true);
        if (x.Lock != null) return ListRow(x, null, x.Apps.Count > 0 ? "Part of " + x.Apps[0].Name : "Protected: " + x.Lock, false, true, true);
        return ListRow(x, null, Tail(x.Path), true, true, false);
    }
    IEnumerable<Item> Order(IEnumerable<Item> a)
    {
        if (sort == "size") return a.OrderByDescending(delegate(Item x) { return x.Size; });
        if (sort == "old") return a.OrderBy(delegate(Item x) { return x.Time == 0 ? uint.MaxValue : x.Time; });
        return a.OrderBy(delegate(Item x) { return x.Title ?? x.Name; }, StringComparer.CurrentCultureIgnoreCase);
    }
    ScrollViewer Scroller(IEnumerable<Border> items)
    {
        StackPanel p = new StackPanel { Margin = new Thickness(0, 4, 0, 4) }; foreach (Border b in items) p.Children.Add(b);
        return new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    TextBlock None(string s) { return new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Ink("Ink2"), Margin = new Thickness(16, 24, 16, 24) }; }
    Border Line(UIElement e) { return new Border { Child = e, BorderBrush = Ink("Line"), BorderThickness = new Thickness(0, 0, 0, 1) }; }

    void List()
    {
        Grid g = Get<Grid>("List"); double keep = keepScroll && scroll != null ? scroll.VerticalOffset : 0; keepScroll = true; scroll = null; rows.Clear();
        string had = FocusKey(); g.Children.Clear(); g.RowDefinitions.Clear();
        Action<UIElement, bool> add = delegate(UIElement e, bool grow) { Grid.SetRow(e, g.RowDefinitions.Count); g.RowDefinitions.Add(new RowDefinition { Height = grow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto }); g.Children.Add(e); };
        if (tab == "tips")
        {
            string[] vs = { "safe", "review", "uninstall" }, names = { "Safe to clear", "Your call", "Installed programs" };
            if (cat != "" && tips.Count > 0 && !tips.Exists(delegate(Item x) { return x.Verdict == cat; })) cat = vs.First(delegate(string v) { return tips.Exists(delegate(Item x) { return x.Verdict == v; }); });
            for (int i = 0; i < 3; i++)
            {
                string v = vs[i]; List<Item> a = tips.FindAll(delegate(Item x) { return x.Verdict == v; }); if (a.Count == 0) continue; bool open = v == cat;
                DockPanel h = new DockPanel(); h.Children.Add(Dot(ColorOf(v), 9)); h.Children.Add(new TextBlock { Text = names[i], FontWeight = FontWeights.SemiBold });
                TextBlock chev = new TextBlock { Text = "›", Foreground = Ink("Ink2"), RenderTransformOrigin = new Point(.5, .6), RenderTransform = new RotateTransform(open ? 90 : 0) }; DockPanel.SetDock(chev, Dock.Right); h.Children.Add(chev);
                h.Children.Add(new TextBlock { Text = Size(a.Sum(delegate(Item x) { return x.Size; })) + ", " + Count(a.Count, "item"), Foreground = Ink("Ink2"), Margin = new Thickness(9, 0, 0, 0) });
                Button b = Btn(h, "Head", delegate { cat = cat == v ? "" : v; keepScroll = false; List(); }); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Tag = "cat " + v; AutomationProperties.SetName(b, names[i] + (open ? ", open" : ", closed"));
                DockPanel line = new DockPanel();
                if (v == "safe" && open)
                {
                    bool left = a.Exists(delegate(Item x) { return !IsMarked(x); }); List<string> ps = a.ConvertAll(delegate(Item x) { return x.Path; });
                    Button all = Btn(left ? "Tick all" : "Untick all", null, delegate { Try(delegate { if (left) Refused(Program.Mark(ps, "you")); else Program.Unmark(ps); }); }); all.Tag = "all"; all.Padding = new Thickness(10, 2, 10, 3); all.Margin = new Thickness(0, 0, 16, 0); all.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(all, Dock.Right); line.Children.Add(all);
                }
                line.Children.Add(b); add(Line(line), false);
                if (open) { scroll = Scroller(Order(a).Select(delegate(Item x) { return ListRow(x, x.Title, x.Reason, v != "uninstall", v != "uninstall", v == "uninstall"); })); add(Line(scroll), true); }
            }
            if (tips.Count == 0 && ready) add(None("Nothing obvious to clear. Explore the map or check Largest."), true);
        }
        else if (tab == "top")
        {
            string inside = crumbs.Count > 1 ? " in " + crumbs[crumbs.Count - 1].Value : ""; DockPanel f = new DockPanel { Margin = new Thickness(16, 9, 16, 9), LastChildFill = false }; ComboBox c = new ComboBox { Tag = "days" }; AutomationProperties.SetName(c, "Filter by age");
            int[] days = { 0, 30, 90, 180, 365 }; string[] say = { "Any age", "Untouched for a month", "Untouched for 3 months", "Untouched for 6 months", "Untouched for a year" };
            for (int i = 0; i < 5; i++) { c.Items.Add(new ComboBoxItem { Content = say[i], Tag = days[i] }); if (days[i] == topDays) c.SelectedIndex = i; }
            c.SelectionChanged += delegate { topDays = (int)((ComboBoxItem)c.SelectedItem).Tag; keepScroll = false; LoadTop(); };
            CheckBox s = new CheckBox { Content = new TextBlock { Text = "System files", Foreground = Ink("Ink2") }, IsChecked = system, Tag = "system" }; s.Click += delegate { system = s.IsChecked == true; keepScroll = false; LoadTop(); }; DockPanel.SetDock(s, Dock.Right); f.Children.Add(c); f.Children.Add(s); add(Line(f), false);
            if (top.Count > 0) { scroll = Scroller(Order(top).Select(FileRow)); add(scroll, true); }
            else if (ready) add(None(system || topDays > 0 ? "Nothing matches" + inside + "." : "Everything" + inside + " belongs to programs or Windows, so there is nothing to delete by hand. Tick “System files” to see it."), true);
        }
        else
        {
            DockPanel f = new DockPanel { Margin = new Thickness(16, 9, 16, 9) }; Button b = Btn("Clear", null, delegate { Get<TextBox>("Find").Text = ""; ShowTab("tips"); }); DockPanel.SetDock(b, Dock.Right); f.Children.Add(b);
            f.Children.Add(new TextBlock { Text = (matches.Count >= 80 ? "80 largest matches" : Count(matches.Count, "match")) + " for “" + Get<TextBox>("Find").Text.Trim() + "”", Foreground = Ink("Ink2"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); add(Line(f), false);
            if (matches.Count > 0) { scroll = Scroller(Order(matches).Select(FileRow)); add(scroll, true); } else add(None("No file or folder has that name."), true);
        }
        if (scroll != null && keep > 0) { scroll.UpdateLayout(); scroll.ScrollToVerticalOffset(keep); }
        if (had != null) Refocus(g, had);
    }
    // The list is rebuilt after every change, so put the keyboard back where it was.
    string FocusKey()
    {
        DependencyObject f = Keyboard.FocusedElement as DependencyObject; if (f == null || !Get<Grid>("List").IsAncestorOf2(f)) return null;
        if (f is CheckBox && ((CheckBox)f).Tag == null) { Border r = ((FrameworkElement)((FrameworkElement)f).Parent).Parent as Border; return r != null && r.Tag is Item ? "box " + ((Item)r.Tag).Path : null; }
        object t = ((FrameworkElement)f).Tag; return t is Item ? "row " + ((Item)t).Path : t as string;
    }
    void Refocus(Grid g, string key)
    {
        g.UpdateLayout(); foreach (Border r in rows) { string p = ((Item)r.Tag).Path; if (key == "row " + p) { r.Focus(); return; } if (key == "box " + p) { ((Grid)r.Child).Children[0].Focus(); return; } }
        foreach (FrameworkElement e in g.Under<FrameworkElement>()) if (key.Equals(e.Tag as string)) { e.Focus(); return; }
        map.Focus();
    }
    void LoadTop()
    {
        if (!ready) return; List<Item> f, inst = tips.FindAll(delegate(Item t) { return t.Verdict == "uninstall"; }); string here;
        lock (Program.G) { if (Program.tree == null) return; f = Program.Top(at, system ? 400 : 80, null, topDays, !system); here = Program.tree.PathOf(at).TrimEnd('\\') + "\\"; }
        // A program counts as one item, however many files it has.
        f.RemoveAll(delegate(Item x) { return inst.Exists(delegate(Item t) { return x.Path.StartsWith(t.Path + "\\"); }); });
        foreach (Item t in inst) if ((t.Path + "\\").StartsWith(here) && (topDays == 0 || Days(t.Time) >= topDays)) { t.Program = true; f.Add(t); }
        top = f.OrderByDescending(delegate(Item x) { return x.Size; }).Take(80).ToList(); if (tab == "top") List();
    }
    void Search()
    {
        string q = Get<TextBox>("Find").Text.Trim(); if (q.Length < 2) { if (tab == "find") ShowTab("tips"); return; } if (!ready) return;
        lock (Program.G) matches = Program.Top(0, 80, q, 0, false);
        ShowTab("find");
    }
    public void ShowTab(string t) { tab = t; keepScroll = false; Get<RadioButton>("TabTips").IsChecked = t == "tips"; Get<RadioButton>("TabTop").IsChecked = t == "top"; if (t == "top") LoadTop(); else List(); }
    public void Category(string v) { cat = v; keepScroll = false; List(); }
    public void Locate(int id)                                               // bring the map to where the item is visible
    {
        int i = map.Index(id); if (i < 0 || map.Blocks[i].W < 24 || map.Blocks[i].H < 16) { int p; lock (Program.G) p = Program.tree == null ? 0 : Math.Max(0, Program.tree.Parent[id]); Open(p, null); }
        Select(id);
    }

    // ---------------------------------------------------------------- review and delete
    bool forever, running; int seen;
    void OpenDim() { Grid d = Get<Grid>("Dim"); if (d.Visibility == Visibility.Visible) return; d.Visibility = Visibility.Visible; HideTip(); d.UpdateLayout(); }
    void CloseSheet() { Get<Grid>("Dim").Visibility = Visibility.Collapsed; map.Focus(); }
    void Buttons(Button left, params Button[] right)
    {
        DockPanel p = new DockPanel { LastChildFill = false }; if (left != null) p.Children.Add(left);
        for (int i = right.Length - 1; i >= 0; i--) { DockPanel.SetDock(right[i], Dock.Right); right[i].Margin = new Thickness(8, 0, 0, 0); p.Children.Add(right[i]); }
        StackPanel s = Get<StackPanel>("SheetButtons"); s.Children.Clear(); s.Children.Add(p);
    }
    void Sheet()
    {
        if (marks.Count == 0) { CloseSheet(); return; }
        List<Item> a = marks.OrderByDescending(delegate(Item x) { return x.Size; }).ToList(); long total = a.Sum(delegate(Item x) { return x.Size; }); List<string> paths = a.ConvertAll(delegate(Item x) { return x.Path; });
        Text("SheetTitle").Text = "Delete " + Count(a.Count, "item"); Text("SheetText").Text = Size(total) + " in " + Count(a.Sum(delegate(Item x) { return (long)x.Files; }), "file") + ". Untick anything you want to keep.";
        StackPanel l = Get<StackPanel>("SheetList"); l.Children.Clear();
        foreach (Item i in a)
        {
            Item x = i, t = tips.Find(delegate(Item q) { return q.Id == x.Id; }); CheckBox c = new CheckBox { IsChecked = true }; c.Click += delegate { Try(delegate { Program.Unmark(new string[] { x.Path }); }); Sheet(); };
            l.Children.Add(Row(x, null, (t != null ? t.Title + ", " : "") + Tail(x.Path), c, true, null));
        }
        StackPanel how = Get<StackPanel>("SheetHow"); how.Children.Clear(); how.Visibility = Visibility.Visible;
        RadioButton bin = Choice("Move to the Recycle Bin", "You can restore items. The space comes back when you empty the bin.", binCap == 0 ? "The Recycle Bin is switched off for this drive, so items will be skipped." : binCap > 0 && total + this.bin > binCap ? "The bin holds " + Size(binCap) + " and already has " + Size(this.bin) + ". Items that do not fit will be skipped, not erased." : null);
        RadioButton gone = Choice("Delete permanently", "Frees the space right away. Nothing can be restored.", null);
        (forever ? gone : bin).IsChecked = true; bin.Click += delegate { forever = false; Sheet(); }; gone.Click += delegate { forever = true; Sheet(); }; how.Children.Add(bin); how.Children.Add(gone);
        Button run = null; bool perm = forever; run = Btn(perm ? "Delete " + Size(total) + " permanently" : "Move " + Size(total) + " to Recycle Bin", perm ? "Danger" : "Go", delegate { run.IsEnabled = false; Try(delegate { Program.StartDelete(paths, perm); running = true; }); });
        if (perm) { CheckBox sure = new CheckBox { Content = "I understand these files cannot be recovered", Margin = new Thickness(0, 0, 0, 10), Name = "Sure" }; sure.Click += delegate { run.IsEnabled = sure.IsChecked == true; }; how.Children.Add(sure); run.IsEnabled = false; }
        Button none = Btn("Unmark all", "Quiet", delegate { CloseSheet(); Try(delegate { Program.Unmark(null); }); }), cancel = Btn("Cancel", null, CloseSheet);
        Buttons(none, cancel, run); bool fresh = Get<Grid>("Dim").Visibility != Visibility.Visible; OpenDim(); if (fresh) { Get<ScrollViewer>("SheetScroll").ScrollToTop(); cancel.Focus(); } else (forever ? gone : bin).Focus();
    }
    RadioButton Choice(string title, string text, string warn)
    {
        StackPanel s = new StackPanel(); s.Children.Add(new TextBlock { Text = title }); s.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Foreground = Ink("Ink2"), TextWrapping = TextWrapping.Wrap });
        if (warn != null) s.Children.Add(new TextBlock { Text = warn, FontSize = 12.5, Foreground = Map.Paint("#f5b08c"), TextWrapping = TextWrapping.Wrap });
        RadioButton r = new RadioButton { Content = s, GroupName = "how", Style = (Style)ui.FindResource("Radio"), Margin = new Thickness(0, 0, 0, 10) }; AutomationProperties.SetName(r, title); return r;
    }
    void Job()
    {
        Work j = Program.job; if (j == null || j.Kind == "bin") return;
        if (fast != null)
        {
            if (j.Finished == 0 || j.Finished == seen || j.Results[0].Path != fast) return; seen = j.Finished; fast = null; Outcome r = j.Results[0];
            if (r.Ok) Say(Size(r.Size) + " moved to the Recycle Bin. Empty the bin to get the space back."); else { Say("Not deleted: " + r.Error); Program.Unmark(new string[] { r.Path }); } return;
        }
        if (j.Finished == 0)
        {
            running = true; OpenDim(); Get<StackPanel>("SheetHow").Visibility = Visibility.Collapsed; Text("SheetTitle").Text = j.Kind == "permanent" ? "Deleting…" : "Moving to the Recycle Bin…"; Text("SheetText").Text = (j.Done + 1) + " of " + j.Of + ": " + j.Now;
            Button w = Btn("Working…", null, null); w.IsEnabled = false; Buttons(null, w); Get<StackPanel>("SheetList").IsEnabled = false; return;
        }
        if (!running || seen == j.Finished) return; running = false; seen = j.Finished; Get<StackPanel>("SheetHow").Visibility = Visibility.Collapsed; int ok = j.Of - j.Failed; bool rec = j.Kind == "recycle";
        Text("SheetTitle").Text = ok == 0 ? "Nothing was deleted" : Size(j.Freed) + (rec ? " moved to the Recycle Bin" : " freed");
        Text("SheetText").Text = j.Failed > 0 ? Count(ok, "item") + " done, " + j.Failed + " left in place and still marked." : rec ? "Empty the bin to get the space back." : Count(ok, "item") + " deleted.";
        StackPanel l = Get<StackPanel>("SheetList"); l.Children.Clear(); l.IsEnabled = true;
        foreach (Outcome r in j.Results.OrderBy(delegate(Outcome x) { return x.Ok; }))
        {
            DockPanel p = new DockPanel { Margin = new Thickness(16, 6, 16, 6) }; TextBlock z = new TextBlock { Text = r.Ok ? Size(r.Size) : "Kept", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(z, Dock.Right); p.Children.Add(z);
            StackPanel s = new StackPanel(); s.Children.Add(new TextBlock { Text = Last(r.Path), FontWeight = FontWeights.SemiBold }); if (!r.Ok) s.Children.Add(new TextBlock { Text = r.Error, FontSize = 12, Foreground = Map.Paint("#f08a8b"), TextWrapping = TextWrapping.Wrap });
            s.Children.Add(new TextBlock { Text = r.Path, FontSize = 12, Foreground = Ink("Ink3"), TextTrimming = TextTrimming.CharacterEllipsis }); p.Children.Add(s); l.Children.Add(p);
        }
        Button done = Btn("Done", "Go", CloseSheet); if (rec && ok > 0) Buttons(null, Btn("Empty Recycle Bin…", null, delegate { CloseSheet(); Try(Program.StartEmptyBin); }), done); else Buttons(null, done); done.Focus();
    }
}

public static class Visuals
{
    public static IEnumerable<T> Under<T>(this DependencyObject d) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { DependencyObject c = VisualTreeHelper.GetChild(d, i); if (c is T) yield return (T)c; foreach (T x in c.Under<T>()) yield return x; }
    }
    public static bool IsAncestorOf2(this Visual v, DependencyObject d) { return d is Visual && v.IsAncestorOf(d); }
}
