using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Obj = System.Collections.Generic.Dictionary<string, object>;

[assembly: AssemblyTitle("Offheft")]
[assembly: AssemblyProduct("Offheft")]
[assembly: AssemblyVersion("0.2.0")]
[assembly: AssemblyFileVersion("0.2.0")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

// One file, folder or program, as the lists show it.
public sealed class Item
{
    public int Id, Files; public long Size; public uint Time; public bool Dir, Program;
    public string Path, Name, Verdict, Title, Reason, By, Lock; public List<App> Apps = new List<App>();
}
public sealed class Outcome { public string Path, Error; public long Size; public bool Ok; }
// A deletion in progress or just finished. Never changed once published, so any thread can read it.
public sealed class Work { public string Kind, Now = ""; public int Done, Of, Finished, Failed; public long Freed; public List<Outcome> Results; }

public static partial class Program
{
    static int port = 7791;
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static string data;
    public static readonly object G = new object(), SaveLock = new object();
    public static Tree tree; public static Rules rules; public static int gen, rev = 1, said;
    public static string root = "C:\\", phase = "idle", message = ""; public static long pd, pn;
    public static readonly Dictionary<int, string> marks = new Dictionary<int, string>();   // node -> who marked it
    static List<Tip> tips = new List<Tip>(), found = new List<Tip>(); static Dictionary<int, Tip> tipAt = new Dictionary<int, Tip>();
    static List<string[]> saved = new List<string[]>();
    static readonly List<Obj> notes = new List<Obj>();                  // suggestions from an assistant, kept across scans
    static readonly HashSet<string> dismissed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public static Work job;
    static readonly DateTime Epoch = new DateTime(1970, 1, 1);

    static bool Busy { get { Work j = job; return j != null && j.Finished == 0; } }
    static void Say(string s) { message = s; said++; Bump(); }

    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);

    [STAThread]
    public static void Main(string[] a)
    {
        if (a.Length == 3 && a[0] == "--mft") { Mft.Child(a[1] + "\\", a[2]); return; }
        bool window = true, admin = false; string export = null;
        // Portable when a "data" folder sits beside the exe, otherwise in the user's profile.
        data = Path.Combine(Home, "data");
        if (!Directory.Exists(data)) data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Offheft");
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == "--no-window") window = false;
            else if (a[i] == "--port") port = int.Parse(a[++i]);
            else if (a[i] == "--data") data = Path.GetFullPath(a[++i]);
            else if (a[i] == "--export") export = Path.GetFullPath(a[++i]);
            else if (a[i] == "--admin") admin = true;
            else if (a[i] == "--demo") { Demo.On = true; port = 7792; }
            else if (a[i] == "--root") root = a[++i].Substring(0, 1).ToUpperInvariant() + ":\\";
        }
        if (export != null) { Environment.ExitCode = Export(export, admin); return; }
        if (Demo.On) root = "C:\\"; else Directory.CreateDirectory(data);
        Run(window);
    }

    // On its own, so that an export and the elevated helper never load the window libraries.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(bool window)
    {
        // A second start only brings the window of the first one to the front.
        bool first; Mutex one = new Mutex(true, "Offheft-" + port, out first);
        EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Offheft-show-" + port);
        if (!first) { if (window) { AllowSetForegroundWindow(-1); show.Set(); } return; }
        if (!Listen() && !window) { Environment.ExitCode = 1; return; }       // without the API the window still works
        Begin();

        Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Shell shell = null;
        Action open = delegate()
        {
            if (shell != null) { shell.Front(); return; }
            shell = new Shell(); shell.Closed += delegate { shell = null; lastHit = Environment.TickCount; if (window && !Busy) app.Shutdown(); }; shell.Show();
        };
        ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(open); }, null, -1, false);
        // With the window closed: finish a running deletion and leave. Started with --no-window: leave after 20 quiet minutes.
        DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        idle.Tick += delegate { if (shell == null && !Busy && (window || phase != "scanning" && unchecked(Environment.TickCount - lastHit) > 20 * 60000)) app.Shutdown(); }; idle.Start();
        if (window) open();
        app.Run(); GC.KeepAlive(one);
    }

    // Loads the last scan, or makes one.
    public static void Begin()
    {
        if (!Demo.On) Restore();
        phase = "loading"; Thread boot = new Thread(Boot); boot.IsBackground = true; boot.Start();
    }
    public static void UseData(string dir, string drive) { data = dir; root = drive; Directory.CreateDirectory(dir); }      // for the tests

    static string Snap(string r) { return Path.Combine(data, r == "C:\\" ? "last.snap" : "last-" + r[0] + ".snap"); }
    public static long TotalSize { get { return Demo.On ? Demo.Size : new DriveInfo(root).TotalSize; } }
    public static long FreeSpace { get { return Demo.On ? Demo.Free : new DriveInfo(root).TotalFreeSpace; } }

    static void Boot()
    {
        string snap = Snap(root);
        if (!Demo.On && File.Exists(snap)) try { Tree t = Tree.Load(snap); if (t.Root == root) { Install(t); return; } } catch { }
        Scan("walk");
    }

    // ---------------------------------------------------------------- scanning
    static void Bump() { Interlocked.Increment(ref rev); }

    // --export: scan, write every file and folder to a CSV, exit.
    static int Export(string file, bool admin)
    {
        try
        {
            Action<long, long> none = delegate(long d, long n) { };
            Tree t = Demo.On ? Demo.Make() : admin ? Mft.ViaHelper(root, none, delegate() { }) : Walk.Scan(root, none);
            Gap(t); t.Build(); t.Csv(file); return 0;
        }
        catch (Exception x) { try { File.WriteAllText(file, "Scan failed: " + x.Message); } catch { } return 1; }
    }

    // What the drive says is used, minus what was found, gets its own visible block.
    static void Gap(Tree t)
    {
        long sum = 0; for (int i = 0; i < t.N; i++) if (t.Parent[i] >= 0) sum += t.Alloc[i];
        long gap = TotalSize - FreeSpace - sum - (Demo.On ? Demo.Bin : 0);
        if (gap <= 1 << 20) return;
        string nm = "System and unreadable"; int at = t.Names.Length - 64; nm.CopyTo(0, t.Names, at, nm.Length);
        int k = t.N++; t.Parent[k] = 0; t.Alloc[k] = t.Logical[k] = gap; t.Flags[k] = Tree.SYNTH; t.NameOff[k] = at; t.NameLen[k] = (ushort)nm.Length;
    }

    static void Scan(string mode)
    {
        lock (G)
        {
            if (phase == "scanning" || phase == "approval" || Busy) return;
            phase = mode == "fast" && !Demo.On ? "approval" : "scanning"; message = ""; pd = pn = 0; Bump();
        }
        try
        {
            Stopwatch sw = Stopwatch.StartNew(); Tree t;
            Action<long, long> prog = delegate(long d, long n) { pd = d; pn = n; };
            if (Demo.On) { for (int i = 1; i <= 24; i++) { Thread.Sleep(60); pd = i * 2100; pn = i * (19L << 30); } t = Demo.Make(); }
            else if (mode == "fast") t = Mft.ViaHelper(root, prog, delegate() { phase = "scanning"; sw.Restart(); Bump(); });
            else { t = Walk.Scan(root, prog); t.Mode = "walk"; }
            Gap(t);
            t.Build(); t.When = DateTime.UtcNow; t.ScanSeconds = sw.Elapsed.TotalSeconds;
            Install(t); if (!Demo.On) Save();
        }
        catch (OperationCanceledException) { phase = tree == null ? "idle" : "ready"; Say("The full scan needs administrator approval. Nothing changed."); }
        catch (Exception x) { phase = tree == null ? "idle" : "ready"; Say("Scan failed: " + x.Message); }
    }

    static void Install(Tree t)
    {
        List<string[]> extra = new List<string[]>(); string mine = Path.Combine(data, "protected.txt");
        if (!Demo.On && File.Exists(mine))
            foreach (string l in File.ReadAllLines(mine)) { string[] c = l.Split('|'); if (!l.StartsWith("#") && c[0].Trim() != "") extra.Add(new string[] { c[0].Trim(), c.Length > 1 ? c[1].Trim() : "Protected by you." }); }
        Rules r = new Rules(t, extra, new string[] { Assembly.GetExecutingAssembly().Location, data }); List<Tip> f = r.Find();
        lock (G)
        {
            if (tree != null) Park();
            tree = t; rules = r; gen++;
            foreach (string[] k in saved.ToArray()) if (k[0].StartsWith(t.Root, StringComparison.OrdinalIgnoreCase)) { saved.Remove(k); int n = t.Find(k[0]); if (n > 0 && r.Lock(n) == null) marks[n] = k[1]; }
            found = f; Retip(); phase = "ready"; Bump();
        }
        GC.Collect();
    }

    static void Park() { foreach (KeyValuePair<int, string> m in marks) saved.Add(new string[] { tree.PathOf(m.Key), m.Value }); marks.Clear(); }
    public static List<string> Drives()
    {
        List<string> l = new List<string>(); if (Demo.On) { l.Add("C:\\"); return l; }
        foreach (DriveInfo d in DriveInfo.GetDrives()) try { if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) l.Add(d.Name); } catch (IOException) { }
        return l;
    }

    static void Retip()
    {
        Dictionary<int, Tip> m = new Dictionary<int, Tip>();
        foreach (Tip x in found) if (!dismissed.Contains(x.Path) && !tree.Has(x.Node, Tree.GONE)) m[x.Node] = x;
        foreach (Obj c in notes)
        {
            string p = (string)c["path"]; int n = tree.Find(p);
            if (n <= 0 || dismissed.Contains(p) || (rules.Lock(n) != null && (string)c["verdict"] != "uninstall")) continue;
            m[n] = new Tip { Node = n, Path = tree.PathOf(n), Verdict = (string)c["verdict"], Title = (string)c["title"], Reason = (string)c["reason"], By = "assistant" };
        }
        // Never count the same bytes twice: the outermost suggestion wins.
        List<int> drop = new List<int>();
        foreach (int n in m.Keys) for (int p = tree.Parent[n]; p > 0; p = tree.Parent[p]) if (m.ContainsKey(p) || tree.Has(p, Tree.GONE)) { drop.Add(n); break; }
        foreach (int n in drop) m.Remove(n);
        tipAt = m; tips = new List<Tip>(m.Values);
        tips.Sort(delegate(Tip x, Tip y) { return tree.Alloc[y.Node].CompareTo(tree.Alloc[x.Node]); });
    }

    static void Save()
    {
        lock (SaveLock)
            try { Tree t = tree; t.Save(Snap(t.Root)); } catch (Exception x) { Say("Could not save the scan: " + x.Message); }
    }

    static void Persist()
    {
        if (Demo.On) return;
        List<object> ms = new List<object>();
        foreach (KeyValuePair<int, string> m in marks) ms.Add(new string[] { tree.PathOf(m.Key), m.Value });
        foreach (string[] m in saved) ms.Add(m);
        string f = Path.Combine(data, "state.json"), tmp = f + ".tmp";
        File.WriteAllText(tmp, Json().Serialize(new Obj { { "marks", ms }, { "notes", notes }, { "dismissed", new List<string>(dismissed) } }));
        if (File.Exists(f)) File.Delete(f);
        File.Move(tmp, f);
    }
    static void Restore()
    {
        try
        {
            Obj d = Json().Deserialize<Obj>(File.ReadAllText(Path.Combine(data, "state.json")));
            foreach (object m in (IEnumerable)d["marks"]) { ArrayList l = (ArrayList)m; saved.Add(new string[] { (string)l[0], (string)l[1] }); }
            foreach (object n in (IEnumerable)d["notes"]) notes.Add((Obj)n);
            foreach (object s in (IEnumerable)d["dismissed"]) dismissed.Add((string)s);
        }
        catch { }
    }

    // ---------------------------------------------------------------- looking (callers hold G)
    static int Node(string path) { int n = tree.Find(path); if (n < 0) throw new Exception("Not in this scan: " + path); return n; }
    public static int MarkedBy(int n) { for (int p = n; p > 0; p = tree.Parent[p]) if (marks.ContainsKey(p)) return p; return -1; }
    public static Tip TipOver(int n) { Tip t = null; for (int p = n; p > 0 && t == null; p = tree.Parent[p]) tipAt.TryGetValue(p, out t); return t; }

    public static Item ItemOf(int n)
    {
        return new Item { Id = n, Path = tree.PathOf(n), Name = tree.Name(n), Size = tree.Alloc[n], Files = tree.Files[n], Time = tree.Time[n], Dir = tree.Has(n, Tree.DIR) };
    }
    public static List<Item> Marks() { List<Item> l = new List<Item>(); foreach (KeyValuePair<int, string> m in marks) { Item i = ItemOf(m.Key); i.By = m.Value; l.Add(i); } return l; }
    public static List<Item> Tips()
    {
        List<Item> l = new List<Item>();
        foreach (Tip t in tips) { Item i = ItemOf(t.Node); i.Verdict = t.Verdict; i.Title = t.Title; i.Reason = t.Reason; i.By = t.By; if (t.Verdict == "uninstall") i.Apps = rules.Apps(t.Node); l.Add(i); }
        return l;
    }

    // Largest files (or name matches) below a folder.
    public static List<Item> Top(int d, int n, string find, int days, bool deletable)
    {
        long before = days == 0 ? long.MaxValue : (long)(DateTime.UtcNow - Epoch).TotalSeconds - days * 86400L; List<Item> l = new List<Item>();
        if (deletable) for (int p = d; p > 0; p = tree.Parent[p]) if (rules.DeepHere(p)) return l;
        SortedSet<long> best = new SortedSet<long>(); Dictionary<long, int> who = new Dictionary<long, int>();
        Stack<int> st = new Stack<int>(); st.Push(d); long cut = 0;
        while (st.Count > 0)
        {
            int x = st.Pop();
            for (int k = tree.First[x], e = k + tree.Count[x]; k < e; k++)
            {
                int i = tree.Kids[k];
                if (tree.Alloc[i] < cut) break;                        // sorted, so nothing further can make the list
                if (tree.Has(i, Tree.GONE)) continue;
                if (deletable && rules.DeepHere(i)) continue;
                bool dir = tree.Has(i, Tree.DIR); if (dir) st.Push(i);
                if (find == null ? dir || tree.Has(i, Tree.SYNTH) : !Contains(i, find)) continue;
                if (tree.Time[i] > before) continue;
                long key = (tree.Alloc[i] >> 8 << 23) | (uint)(i & 0x7FFFFF); while (!best.Add(key)) key++;
                who[key] = i;
                if (best.Count > n) { long m = best.Min; best.Remove(m); who.Remove(m); cut = (best.Min >> 23) << 8; }
            }
        }
        foreach (long k in best.Reverse()) { Item i = ItemOf(who[k]); i.Lock = rules.Lock(who[k]); if (i.Lock != null) i.Apps = rules.Apps(who[k]); l.Add(i); }
        return l;
    }
    static bool Contains(int i, string f)
    {
        int o = tree.NameOff[i], e = tree.NameLen[i] - f.Length;
        for (int s = 0; s <= e; s++)
        {
            int k = 0; while (k < f.Length && char.ToUpperInvariant(tree.Names[o + s + k]) == char.ToUpperInvariant(f[k])) k++;
            if (k == f.Length) return true;
        }
        return false;
    }

    // What the map draws. Only what is big enough to see: everything under ~20 square pixels is folded into one block per folder.
    public static List<Block> View(int at, double px)
    {
        List<Block> b = new List<Block>(); bool lk = false; for (int p = at; p > 0; p = tree.Parent[p]) if (rules.DeepHere(p)) lk = true;
        Emit(b, at, -1, Math.Max(1, (long)(Math.Max(1, tree.Alloc[at]) / px * 22)), lk, 0); return b;
    }
    static void Emit(List<Block> b, int n, int parent, long min, bool locked, int depth)
    {
        int me = b.Count; bool dir = tree.Has(n, Tree.DIR); locked |= rules.DeepHere(n); Tip t; tipAt.TryGetValue(n, out t);
        b.Add(new Block { Id = n, Parent = parent, Size = tree.Alloc[n], Dir = dir, Verdict = t == null ? null : t.Verdict, Locked = locked, Time = tree.Time[n], Name = tree.Name(n) });
        if (!dir || depth > 60) return;
        int k = tree.First[n], e = k + tree.Count[n], left = 0; long rest = 0;
        for (; k < e && tree.Alloc[tree.Kids[k]] >= min; k++) if (!tree.Has(tree.Kids[k], Tree.GONE)) Emit(b, tree.Kids[k], me, min, locked, depth + 1);
        for (; k < e; k++) if (!tree.Has(tree.Kids[k], Tree.GONE)) { rest += tree.Alloc[tree.Kids[k]]; left++; }
        if (rest >= min) b.Add(new Block { Id = -1, Parent = me, Size = rest, Locked = locked, Name = left + " smaller items" });
    }

    // ---------------------------------------------------------------- changes
    static void Ready() { if (tree == null) throw new Exception("No scan yet."); if (Busy) throw new Exception("Wait until the current deletion finishes."); }

    public static void StartScan(string mode) { Thread s = new Thread(delegate() { Scan(mode); }); s.IsBackground = true; s.Start(); }

    public static void SwitchDrive(string d)
    {
        if (!Drives().Contains(d)) throw new Exception("No such drive.");
        lock (G)
        {
            if (phase == "scanning" || phase == "approval" || phase == "loading" || Busy) throw new Exception("Wait until the current work finishes.");
            if (d == root) return;
            if (tree != null) Park(); tree = null; root = d; phase = "loading"; gen++; Bump();
        }
        Thread s = new Thread(Boot); s.IsBackground = true; s.Start();
    }

    // Returns what was refused, with the reason.
    public static List<string> Mark(IEnumerable<string> paths, string who)
    {
        lock (G)
        {
            Ready(); List<string> no = new List<string>();
            foreach (string s in paths)
            {
                int n = Node(s); string l = rules.Lock(n);
                if (l != null) { no.Add(tree.Name(n) + ": " + l); continue; }
                if (MarkedBy(n) >= 0) continue;
                foreach (int m in new List<int>(marks.Keys)) for (int q = m; q > 0; q = tree.Parent[q]) if (q == n) { marks.Remove(m); break; }
                marks[n] = who;
            }
            Persist(); Bump(); return no;
        }
    }
    public static void Unmark(IEnumerable<string> paths)                      // null: everything
    {
        lock (G) { Ready(); if (paths == null) marks.Clear(); else foreach (string s in paths) marks.Remove(tree.Find(s)); Persist(); Bump(); }
    }
    public static void Suggest(string at, string verdict, string title, string reason)
    {
        lock (G)
        {
            Ready(); int n = Node(at); string path = tree.PathOf(n), l = rules.Lock(n); if (l != null && verdict != "uninstall") throw new Exception("Protected: " + l);
            notes.RemoveAll(delegate(Obj x) { return path.Equals((string)x["path"], StringComparison.OrdinalIgnoreCase); });
            notes.Add(new Obj { { "path", path }, { "verdict", verdict == "safe" || verdict == "uninstall" ? verdict : "review" }, { "title", title ?? "Suggested" }, { "reason", reason ?? "" } });
            dismissed.Remove(path); gen++; Retip(); Persist(); Bump();
        }
    }
    public static void Dismiss(IEnumerable<string> paths, bool on)
    {
        lock (G)
        {
            Ready(); foreach (string s in paths) if (on) { dismissed.Add(s); marks.Remove(tree.Find(s)); } else dismissed.Remove(s);
            gen++; Retip(); Persist(); Bump();
        }
    }

    // ---------------------------------------------------------------- only for the window: these have no web address
    public static void Reveal(string path)
    {
        if (Demo.On) throw new Exception("This is the demo drive, so there is nothing to show in Explorer.");
        Process.Start("explorer.exe", "/select,\"" + path + "\"");
    }
    public static void Uninstall(App ap)                                      // null: just open Windows' own list
    {
        if (ap == null) { if (!Demo.On) Process.Start("ms-settings:appsfeatures"); return; }
        string where; long size;
        lock (G) { int at = rules.NodeOf(ap); where = tree.PathOf(at); size = tree.Alloc[at]; }
        if (Demo.On) Demo.Remove(ap.Where, size, true);
        ap.Run(); Thread w = new Thread(delegate() { WaitGone(ap, where, size); }); w.IsBackground = true; w.Start();
    }
    public static void StartDelete(List<string> ps, bool forever)
    {
        lock (G)
        {
            Ready(); if (phase != "ready") throw new Exception("Wait until the scan finishes.");
            foreach (string s in ps) if (!marks.ContainsKey(Node(s)) || rules.Lock(Node(s)) != null) throw new Exception("Not marked, or protected: " + s);
            job = new Work { Kind = forever ? "permanent" : "recycle", Of = ps.Count };
            Thread th = new Thread(delegate() { Delete(ps, forever); }); th.SetApartmentState(ApartmentState.STA); th.Start(); Bump();
        }
    }
    public static void StartEmptyBin()
    {
        lock (G) { Ready(); job = new Work { Kind = "bin", Of = 1 }; Thread th = new Thread(EmptyBin); th.SetApartmentState(ApartmentState.STA); th.Start(); Bump(); }
    }

    // Uninstallers hand over to other processes, so watch the registration instead. Rescan once it is gone.
    static void WaitGone(App a, string where, long before)
    {
        for (int i = 0; i < 600; i++)
        {
            Thread.Sleep(Demo.On ? 600 : 2000); if (a.Installed) continue;
            long last = -1;                                             // let it finish removing files
            for (int k = 0; k < 60; k++) { long f = FreeSpace; if (Demo.On || last >= 0 && Math.Abs(f - last) < 20 << 20) break; last = f; Thread.Sleep(3000); }
            while (phase != "ready" || Busy) Thread.Sleep(500);
            Scan("walk"); int n = tree.Find(where); double gb = (before - (n < 0 ? 0 : tree.Alloc[n])) / 1073741824.0;
            Say(a.Name + " is uninstalled." + (gb > 0.1 ? " " + gb.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " GB removed." : "")); return;
        }
    }
    static void EmptyBin()
    {
        bool ok = false; try { if (Demo.On) { Demo.EmptyBin(); ok = true; } else ok = Remover.EmptyBin(root); } catch { }
        lock (G) { job = null; Say(ok ? "Recycle Bin emptied." : "The Recycle Bin was not emptied."); }
    }

    static void Delete(List<string> ps, bool forever)
    {
        string kind = forever ? "permanent" : "recycle"; long freed = 0; int i = 0, bad = 0; List<Outcome> res = new List<Outcome>();
        foreach (string s in ps)
        {
            int n; long size; bool dir;
            lock (G) { n = tree.Find(s); size = tree.Alloc[n]; dir = tree.Has(n, Tree.DIR); job = new Work { Kind = kind, Done = i, Of = ps.Count, Now = s }; }
            string err = null;
            if (Demo.On) { Thread.Sleep(350); Demo.Remove(s, size, forever); }
            else try { if (Remover.Exists(s)) err = forever ? Remover.Erase(s) : Remover.Recycle(s, size, root); } catch (Exception x) { err = x.Message; }
            bool gone = Demo.On || !Remover.Exists(s); long cut = gone ? size : 0;
            if (!gone && dir) try { cut = Math.Max(0, size - Measure(s)); } catch { }       // partly deleted: credit only what went
            lock (G)
            {
                if (gone) { marks.Remove(n); tree.Shrink(n, size, tree.Files[n], true); }
                else { bad++; if (cut > 0) tree.Shrink(n, cut, 0, false); }
                freed += cut;
            }
            Outcome r = new Outcome { Path = s, Size = cut, Ok = gone, Error = gone ? null : err ?? "Still there." }; res.Add(r); i++;
            if (!Demo.On) try { File.AppendAllText(Path.Combine(data, "history.jsonl"), Json().Serialize(new Obj { { "at", DateTime.Now.ToString("s") }, { "mode", kind }, { "item", new Obj { { "path", r.Path }, { "size", r.Size }, { "ok", r.Ok }, { "error", r.Error } } } }) + "\n"); } catch { }
        }
        lock (G)
        {
            gen++; Retip(); try { Persist(); } catch { }
            job = new Work { Kind = kind, Done = ps.Count, Of = ps.Count, Freed = freed, Failed = bad, Results = res, Finished = gen }; Bump();
            if (!Demo.On) Save();
        }
    }
    static long Measure(string path) { Tree t = Walk.Scan(path, null); long s = 0; for (int k = 0; k < t.N; k++) s += t.Alloc[k]; return s; }
}
