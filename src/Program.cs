using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

[assembly: AssemblyTitle("Offheft")]
[assembly: AssemblyProduct("Offheft")]
[assembly: AssemblyVersion("0.1.0")]
[assembly: AssemblyFileVersion("0.1.0")]
[assembly: AssemblyCopyright("MIT License")]

public static class Program
{
    static int port = 7791;
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static string data;
    static readonly string Token = Guid.NewGuid().ToString("N");       // only the window gets it; deleting needs it
    static readonly string RunId = Guid.NewGuid().ToString("N");        // lets an open window notice a restart and reload
    static readonly object G = new object(), SaveLock = new object();
    static Tree tree; static Rules rules; static int gen, rev = 1;
    static string root = "C:\\", phase = "idle", message = ""; static long pd, pn;
    static readonly Dictionary<int, string> marks = new Dictionary<int, string>();   // node -> who marked it
    static List<Tip> tips = new List<Tip>(), found = new List<Tip>(); static Dictionary<int, Tip> tipAt = new Dictionary<int, Tip>();
    static List<string[]> saved = new List<string[]>();
    static readonly List<Obj> notes = new List<Obj>();                  // suggestions from an assistant, kept across scans
    static readonly HashSet<string> dismissed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static Obj job; static int lastHit = Environment.TickCount;
    static HttpListener http;

    static bool Busy { get { return job != null && !job.ContainsKey("finished"); } }

    [STAThread]
    static void Main(string[] a)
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
        http = new HttpListener(); http.Prefixes.Add("http://localhost:" + port + "/");
        try { http.Start(); } catch (HttpListenerException) { if (window) Open(); return; }     // already running: just show it
        if (!Demo.On) Restore();
        phase = "loading";
        Thread boot = new Thread(Boot); boot.IsBackground = true; boot.Start();
        http.BeginGetContext(Got, null);
        if (window) Open();
        while (true)
        {
            Thread.Sleep(30000);
            if (unchecked(Environment.TickCount - lastHit) > 20 * 60000 && phase != "scanning" && !Busy) break;   // window closed long ago
        }
    }

    static string Snap(string r) { return Path.Combine(data, r == "C:\\" ? "last.snap" : "last-" + r[0] + ".snap"); }
    static long TotalSize { get { return Demo.On ? Demo.Size : new DriveInfo(root).TotalSize; } }
    static long FreeSpace { get { return Demo.On ? Demo.Free : new DriveInfo(root).TotalFreeSpace; } }

    static void Boot()
    {
        string snap = Snap(root);
        if (!Demo.On && File.Exists(snap)) try { Tree t = Tree.Load(snap); if (t.Root == root) { Install(t); return; } } catch { }
        Scan("walk");
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern int GetSystemMetrics(int i);      // 16, 17: screen minus taskbar
    static void Open()
    {
        string url = "http://localhost:" + port + "/";
        try { Process.Start(new ProcessStartInfo("msedge.exe", "--app=" + url + " --window-size=" + Math.Min(1500, GetSystemMetrics(16)) + "," + Math.Min(940, GetSystemMetrics(17))) { UseShellExecute = true }); }
        catch { Process.Start(url); }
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
        catch (OperationCanceledException) { phase = tree == null ? "idle" : "ready"; message = "The full scan needs administrator approval. Nothing changed."; Bump(); }
        catch (Exception x) { phase = tree == null ? "idle" : "ready"; message = "Scan failed: " + x.Message; Bump(); }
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
    static List<object> Drives()
    {
        List<object> l = new List<object>(); if (Demo.On) { l.Add("C:\\"); return l; }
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
            try { Tree t = tree; t.Save(Snap(t.Root)); } catch (Exception x) { message = "Could not save the scan: " + x.Message; }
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

    // ---------------------------------------------------------------- http
    static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

    static void Got(IAsyncResult ar)
    {
        HttpListenerContext c = null;
        try { c = http.EndGetContext(ar); } catch { }
        http.BeginGetContext(Got, null);
        if (c == null) return;
        lastHit = Environment.TickCount;
        int code = 200; string type = "application/json; charset=utf-8", body;
        try
        {
            string self = "localhost:" + port, org = c.Request.Headers["Origin"], site = c.Request.Headers["Sec-Fetch-Site"], p = c.Request.Url.AbsolutePath;
            // Other websites must not be able to read or drive this.
            if (c.Request.Headers["Host"] != self || (org != null && org != "http://" + self) || (p != "/" && site != null && site != "same-origin" && site != "none"))
            { code = 403; body = "{\"error\":\"forbidden\"}"; }
            else if (p == "/")
            {
                type = "text/html; charset=utf-8"; body = Page(); c.Response.Headers["X-Frame-Options"] = "DENY";
                c.Response.Headers["Content-Security-Policy"] = "default-src 'self' 'unsafe-inline'; frame-ancestors 'none'";
            }
            else if (p == "/icon.png")
            {
                using (Stream i = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.png"))
                { c.Response.ContentType = "image/png"; c.Response.ContentLength64 = i.Length; i.CopyTo(c.Response.OutputStream); }
                c.Response.Close(); return;
            }
            else if (c.Request.HttpMethod == "POST")
            {
                if ((c.Request.ContentType ?? "").IndexOf("application/json") < 0) throw new Exception("Send JSON.");
                Obj b;
                using (StreamReader r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) b = Json().Deserialize<Obj>(r.ReadToEnd()) ?? new Obj();
                body = Post(p, b, c.Request.Headers["X-Token"]);
            }
            else body = Get(p, c.Request.QueryString);
        }
        catch (Exception x) { code = 400; body = Json().Serialize(new Obj { { "error", x.Message } }); }
        try
        {
            byte[] o = Encoding.UTF8.GetBytes(body); c.Response.StatusCode = code; c.Response.ContentType = type; c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.ContentLength64 = o.Length; c.Response.OutputStream.Write(o, 0, o.Length); c.Response.Close();
        }
        catch { }
    }

    static string Page()
    {
        string f = Path.Combine(Home, "ui\\index.html"), s;
        if (File.Exists(f)) s = File.ReadAllText(f);
        else using (StreamReader r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("index.html"))) s = r.ReadToEnd();
        return s.Replace("%TOKEN%", Token);
    }

    static string S(Obj b, string k) { object v; return b.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
    static List<string> Paths(Obj b)
    {
        List<string> l = new List<string>(); object v;
        if (b.TryGetValue("paths", out v)) foreach (object o in (IEnumerable)v) l.Add((string)o);
        else if (b.ContainsKey("path")) l.Add((string)b["path"]);
        return l;
    }
    static int Node(string path) { int n = tree.Find(path); if (n < 0) throw new Exception("Not in this scan: " + path); return n; }
    static int Arg(NameValueCollection q)
    {
        if (q["path"] != null) return Node(q["path"]);
        int id = int.Parse(q["id"] ?? "0");
        return id < 0 || id >= tree.N || tree.Has(id, Tree.GONE) ? 0 : id;
    }

    static string Get(string p, NameValueCollection q)
    {
        lock (G)
        {
            if (p == "/api/state") return State(q["rev"]);
            if (tree == null) throw new Exception("No scan yet.");
            if (p == "/api/view") return View(Arg(q), Math.Max(50, int.Parse(q["w"] ?? "1200")) * (double)Math.Max(50, int.Parse(q["h"] ?? "800")));
            if (p == "/api/info") return Json().Serialize(Info(Arg(q)));
            if (p == "/api/ls")
            {
                int d = Arg(q), n = int.Parse(q["n"] ?? "40"); List<object> l = new List<object>();
                for (int k = tree.First[d], e = k + tree.Count[d]; k < e && l.Count < n; k++) if (!tree.Has(tree.Kids[k], Tree.GONE)) l.Add(Row(tree.Kids[k]));
                return Json().Serialize(new Obj { { "self", Row(d) }, { "count", tree.Count[d] }, { "items", l } });
            }
            if (p == "/api/top" || p == "/api/find")
            {
                long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - long.Parse(q["days"] ?? "0") * 86400;
                return Json().Serialize(new Obj { { "items", Top(Arg(q), int.Parse(q["n"] ?? "60"), p == "/api/find" ? q["q"] ?? "" : null, q["days"] == null ? long.MaxValue : now, q["free"] == "1") } });
            }
        }
        throw new Exception("Unknown address.");
    }

    static string State(string known)
    {
        Obj o = new Obj { { "rev", rev }, { "gen", gen }, { "phase", phase }, { "message", message }, { "done", pd }, { "total", pn }, { "root", root }, { "boot", RunId } };
        if (job != null) o["job"] = job;
        if (known == rev.ToString()) return Json().Serialize(o);
        o["full"] = true; o["size"] = TotalSize; o["free"] = FreeSpace; o["bin"] = Demo.On ? Demo.Bin : Remover.BinSize(root); o["binCap"] = Demo.On ? -1 : Remover.BinCapacity(root); o["drives"] = Drives(); o["demo"] = Demo.On;
        if (tree != null)
        {
            o["when"] = (long)(tree.When - new DateTime(1970, 1, 1)).TotalSeconds; o["seconds"] = tree.ScanSeconds; o["mode"] = tree.Mode; o["files"] = tree.Files[0];
            List<object> ms = new List<object>(), ts = new List<object>();
            foreach (KeyValuePair<int, string> m in marks) { Obj r = Row(m.Key); r["by"] = m.Value; ms.Add(r); }
            foreach (Tip t in tips) { Obj r = Row(t.Node); r["verdict"] = t.Verdict; r["title"] = t.Title; r["reason"] = t.Reason; r["by"] = t.By; if (t.Verdict == "uninstall") r["apps"] = AppRows(t.Node); ts.Add(r); }
            o["marks"] = ms; o["tips"] = ts;
        }
        return Json().Serialize(o);
    }

    // Largest files (or name matches) below a folder.
    static List<object> Top(int d, int n, string find, long before, bool deletable)
    {
        if (deletable) for (int p = d; p > 0; p = tree.Parent[p]) if (rules.DeepHere(p)) return new List<object>();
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
        List<object> l = new List<object>(); foreach (long k in best.Reverse()) { Obj r = Row(who[k]); string w = rules.Lock(who[k]); if (w != null) { r["lock"] = w; r["apps"] = AppRows(who[k]); } l.Add(r); }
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

    static Obj Row(int n)
    {
        return new Obj { { "id", n }, { "path", tree.PathOf(n) }, { "name", tree.Name(n) }, { "size", tree.Alloc[n] }, { "files", tree.Files[n] }, { "time", tree.Time[n] }, { "dir", tree.Has(n, Tree.DIR) } };
    }

    static int MarkedBy(int n) { for (int p = n; p > 0; p = tree.Parent[p]) if (marks.ContainsKey(p)) return p; return -1; }

    static Obj Info(int n)
    {
        Obj o = Row(n); o["logical"] = tree.Logical[n]; o["lock"] = rules.Lock(n); o["denied"] = tree.Has(n, Tree.DENIED);
        int m = MarkedBy(n); if (m >= 0) o["marked"] = tree.PathOf(m);
        Tip t = null; for (int p = n; p > 0 && t == null; p = tree.Parent[p]) tipAt.TryGetValue(p, out t);
        if (t != null) o["tip"] = new Obj { { "verdict", t.Verdict }, { "title", t.Title }, { "reason", t.Reason }, { "by", t.By }, { "path", t.Path } };
        o["apps"] = AppRows(n); o["about"] = rules.Describe(n); o["crumbs"] = Crumbs(n); return o;
    }
    static List<object> Crumbs(int n)
    {
        List<object> c = new List<object>(); for (int p = n; p >= 0; p = p == 0 ? -1 : tree.Parent[p]) c.Insert(0, new object[] { p, tree.Name(p) });
        return c;
    }

    // Only what is big enough to see: everything under ~20 square pixels is folded into one block per folder.
    static string View(int at, double px)
    {
        StringBuilder b = new StringBuilder(1 << 18); long min = Math.Max(1, (long)(Math.Max(1, tree.Alloc[at]) / px * 22)); int count = 0;
        b.Append("{\"gen\":").Append(gen).Append(",\"crumbs\":").Append(Json().Serialize(Crumbs(at))).Append(",\"nodes\":[");
        bool lk = false; for (int p = at; p > 0; p = tree.Parent[p]) if (rules.DeepHere(p)) lk = true;
        Emit(b, at, -1, min, ref count, lk, 0);
        return b.Append("]}").ToString();
    }

    // [id, parent index, size, flags, time, files, name]  flags: 1 folder, 2 safe, 4 review, 8 protected, 16 cloud, 32 uninstall
    static void Emit(StringBuilder b, int n, int pi, long min, ref int count, bool locked, int depth)
    {
        int me = count++; if (me > 0) b.Append(',');
        bool dir = tree.Has(n, Tree.DIR); locked |= rules.DeepHere(n); Tip t; tipAt.TryGetValue(n, out t);
        int f = (dir ? 1 : 0) | (t == null ? 0 : t.Verdict == "safe" ? 2 : t.Verdict == "review" ? 4 : 32) | (locked ? 8 : 0) | (tree.Has(n, Tree.CLOUD) ? 16 : 0);
        b.Append('[').Append(n).Append(',').Append(pi).Append(',').Append(tree.Alloc[n]).Append(',').Append(f).Append(',').Append(tree.Time[n]).Append(',').Append(tree.Files[n]).Append(",\"");
        foreach (char c in tree.Name(n))
        {
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c < 32 || char.IsSurrogate(c)) b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        b.Append("\"]");
        if (!dir || depth > 60) return;
        int k = tree.First[n], e = k + tree.Count[n], left = 0; long rest = 0;
        for (; k < e && tree.Alloc[tree.Kids[k]] >= min; k++) Emit(b, tree.Kids[k], me, min, ref count, locked, depth + 1);
        for (; k < e; k++) if (!tree.Has(tree.Kids[k], Tree.GONE)) { rest += tree.Alloc[tree.Kids[k]]; left++; }
        if (rest >= min)
        {
            b.Append(",[-1,").Append(me).Append(',').Append(rest).Append(',').Append(locked ? 8 : 0).Append(",0,0,\"").Append(left).Append(" smaller items\"]"); count++;
        }
    }

    // ---------------------------------------------------------------- changes
    const string Ok = "{\"ok\":true}";
    static string Post(string p, Obj b, string token)
    {
        if (p == "/api/scan")
        {
            string m = S(b, "mode") == "fast" ? "fast" : "walk";
            Thread s = new Thread(delegate() { Scan(m); }); s.IsBackground = true; s.Start(); return Ok;
        }
        if (p == "/api/drive")
        {
            string d = (S(b, "drive") ?? "").ToUpperInvariant(); if (!Drives().Contains(d)) throw new Exception("No such drive.");
            lock (G)
            {
                if (phase == "scanning" || phase == "approval" || phase == "loading" || Busy) throw new Exception("Wait until the current work finishes.");
                if (d == root) return Ok;
                if (tree != null) Park(); tree = null; root = d; phase = "loading"; gen++; Bump();
            }
            Thread s = new Thread(Boot); s.IsBackground = true; s.Start(); return Ok;
        }
        bool window = token == Token;
        lock (G)
        {
            if (tree == null) throw new Exception("No scan yet.");
            if (p == "/api/reveal" && Demo.On) throw new Exception("This is the demo drive, so there is nothing to show in Explorer.");
            if (p == "/api/reveal") { Process.Start("explorer.exe", "/select,\"" + tree.PathOf(Node(S(b, "path"))) + "\""); return Ok; }
            if (p == "/api/uninstall")
            {
                if (!window) throw new Exception("Only the person at the window can start an uninstall.");
                App ap = rules.ByKey(S(b, "key"));
                if (Demo.On && ap != null) { Demo.Remove(ap.Where, tree.Alloc[rules.NodeOf(ap)], true); }
                if (ap == null) { Process.Start("ms-settings:appsfeatures"); return Ok; }
                int at = rules.NodeOf(ap); string where = tree.PathOf(at); long size = tree.Alloc[at];
                ap.Run();
                Thread w = new Thread(delegate() { WaitGone(ap, where, size); }); w.IsBackground = true; w.Start(); return Ok;
            }
            if (Busy) throw new Exception("Wait until the current deletion finishes.");
            if (p == "/api/mark")
            {
                List<string> no = new List<string>();
                foreach (string s in Paths(b))
                {
                    int n = Node(s); string l = rules.Lock(n);
                    if (l != null) { no.Add(tree.Name(n) + ": " + l); continue; }
                    if (MarkedBy(n) >= 0) continue;
                    foreach (int m in new List<int>(marks.Keys)) for (int q = m; q > 0; q = tree.Parent[q]) if (q == n) { marks.Remove(m); break; }
                    marks[n] = window ? "you" : "assistant";
                }
                Persist(); Bump(); return Json().Serialize(new Obj { { "ok", no.Count == 0 }, { "refused", no } });
            }
            if (p == "/api/unmark")
            {
                if (b.ContainsKey("all")) marks.Clear(); else foreach (string s in Paths(b)) marks.Remove(tree.Find(s));
                Persist(); Bump(); return Ok;
            }
            if (p == "/api/suggest")
            {
                int n = Node(S(b, "path")); string path = tree.PathOf(n), l = rules.Lock(n); if (l != null && S(b, "verdict") != "uninstall") throw new Exception("Protected: " + l);
                notes.RemoveAll(delegate(Obj x) { return path.Equals((string)x["path"], StringComparison.OrdinalIgnoreCase); });
                notes.Add(new Obj { { "path", path }, { "verdict", S(b, "verdict") == "safe" || S(b, "verdict") == "uninstall" ? S(b, "verdict") : "review" }, { "title", S(b, "title") ?? "Suggested" }, { "reason", S(b, "reason") ?? "" } });
                dismissed.Remove(path); gen++; Retip(); Persist(); Bump(); return Ok;
            }
            if (p == "/api/dismiss" || p == "/api/undismiss")
            {
                foreach (string s in Paths(b)) if (p == "/api/dismiss") { dismissed.Add(s); marks.Remove(tree.Find(s)); } else dismissed.Remove(s);
                gen++; Retip(); Persist(); Bump(); return Ok;
            }
            if (p == "/api/delete" || p == "/api/emptybin")
            {
                if (!window) throw new Exception("Only the person at the window can delete. Use /api/mark or /api/suggest.");
                if (phase != "ready") throw new Exception("Wait until the scan finishes.");
                List<string> ps = p == "/api/delete" ? Paths(b) : null; bool forever = S(b, "mode") == "permanent";
                if (ps != null) foreach (string s in ps) if (!marks.ContainsKey(Node(s)) || rules.Lock(Node(s)) != null) throw new Exception("Not marked, or protected: " + s);
                job = Job(ps == null ? "bin" : forever ? "permanent" : "recycle", 0, ps == null ? 1 : ps.Count, "");
                Thread th = new Thread(delegate() { if (ps == null) EmptyBin(); else Delete(ps, forever); });
                th.SetApartmentState(ApartmentState.STA); th.Start(); Bump(); return Ok;
            }
        }
        throw new Exception("Unknown address.");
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
            message = a.Name + " is uninstalled." + (gb > 0.1 ? " " + gb.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " GB removed." : ""); Bump(); return;
        }
    }
    static List<object> AppRows(int n)
    {
        List<object> l = new List<object>(); foreach (App a in rules.Apps(n)) l.Add(new Obj { { "key", a.Key }, { "name", a.Name } });
        return l;
    }

    static Obj Job(string kind, int done, int of, string now) { return new Obj { { "kind", kind }, { "done", done }, { "of", of }, { "now", now } }; }

    static void EmptyBin()
    {
        bool ok = false; try { if (Demo.On) { Demo.EmptyBin(); ok = true; } else ok = Remover.EmptyBin(root); } catch { }
        lock (G) { job = null; message = ok ? "Recycle Bin emptied." : "The Recycle Bin was not emptied."; Bump(); }
    }

    static void Delete(List<string> ps, bool forever)
    {
        string kind = forever ? "permanent" : "recycle"; long freed = 0; int i = 0, bad = 0; List<object> res = new List<object>();
        foreach (string s in ps)
        {
            int n; long size; bool dir;
            lock (G) { n = tree.Find(s); size = tree.Alloc[n]; dir = tree.Has(n, Tree.DIR); job = Job(kind, i, ps.Count, s); }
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
            Obj r = new Obj { { "path", s }, { "size", cut }, { "ok", gone }, { "error", gone ? null : err ?? "Still there." } }; res.Add(r); i++;
            if (!Demo.On) try { File.AppendAllText(Path.Combine(data, "history.jsonl"), Json().Serialize(new Obj { { "at", DateTime.Now.ToString("s") }, { "mode", kind }, { "item", r } }) + "\n"); } catch { }
        }
        lock (G)
        {
            gen++; Retip(); try { Persist(); } catch { }
            Obj j = Job(kind, ps.Count, ps.Count, ""); j["freed"] = freed; j["failed"] = bad; j["results"] = res; j["finished"] = gen; job = j; Bump();
            if (!Demo.On) Save();
        }
    }
    static long Measure(string path) { Tree t = Walk.Scan(path, null); long s = 0; for (int k = 0; k < t.N; k++) s += t.Alloc[k]; return s; }
}
