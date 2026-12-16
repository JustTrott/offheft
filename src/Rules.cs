using System;
using System.Collections.Generic;
using System.IO;

public sealed class Tip { public int Node; public string Path, Verdict, Title, Reason, By; }

// What must never go, and what usually can.
public sealed class Rules
{
    readonly Tree t;
    readonly Dictionary<int, string> deep = new Dictionary<int, string>(), self = new Dictionary<int, string>();
    static string Me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // extra: the user's own protected.txt, lines of "path | reason". own: Offheft's files.
    public Rules(Tree tree, List<string[]> extra, string[] own)
    {
        t = tree; if (Demo.On) Me = Demo.User;
        Self("", "This is the drive itself.");
        Deep("Windows", "Windows itself. Use Settings › Storage › Cleanup recommendations to trim it.");
        Deep("Program Files", "Installed programs. Uninstall them from Settings › Apps instead.");
        Deep("Program Files (x86)", "Installed programs. Uninstall them from Settings › Apps instead.");
        Deep("Riot Games", "Installed games. Uninstall them from the Riot Client.");
        Deep("hiberfil.sys", "Memory saved for hibernation and fast startup. Turning hibernation off (powercfg /h off) removes it.");
        Deep("pagefile.sys", "Windows virtual memory. Windows manages its size.");
        Deep("swapfile.sys", "Windows virtual memory. Windows manages its size.");
        Deep("System Volume Information", "Restore points. Managed in System Protection.");
        Deep("$Recycle.Bin", "The Recycle Bin. Use Empty Recycle Bin instead.");
        Deep("Windows.old", "Your previous Windows version. Remove it from Settings › Storage › Temporary files.");
        foreach (string s in new string[] { "Recovery", "Boot", "EFI", "$WinREAgent", "$WINDOWS.~BT", "$Windows.~WS", "Documents and Settings" })
            Deep(s, "Used by Windows to start, update or repair itself.");
        Self("ProgramData", "Holds shared data for every program. Look inside it instead.");
        Deep("ProgramData\\Microsoft", "Windows and Microsoft app data.");
        Deep("ProgramData\\Package Cache", "Installers Windows needs to repair or uninstall programs.");
        Deep("ProgramData\\Packages", "Windows app data.");
        Self("Users", "Holds every user account.");
        int u = t.Find(t.Root + "Users");
        if (u >= 0) foreach (int p in Kids(u)) if (t.Has(p, Tree.DIR)) Profile(p);
        foreach (int f in Kids(0))
            if ((t.Name(f).StartsWith("$") || t.Has(f, Tree.SYNTH)) && !deep.ContainsKey(f))
                deep[f] = t.Has(f, Tree.SYNTH)
                    ? "Space in use that this scan could not attribute: folders only an administrator can read, restore points and file-system overhead."
                    : "File-system internals.";
        foreach (string o in own) { int n = t.Find(o); if (n > 0) deep[n] = "Offheft itself."; }
        foreach (string[] e in extra) { int n = t.Find(e[0]); if (n > 0) deep[n] = e[1]; }
        // Anything that contains something protected is protected as a whole too.
        foreach (int d in new List<int>(deep.Keys))
            for (int p = t.Parent[d]; p > 0; p = t.Parent[p])
                if (!self.ContainsKey(p)) self[p] = "Contains protected items (" + t.Name(d) + "). Look inside it instead.";
        MatchApps();
    }

    void Profile(int p)
    {
        string b = "Users\\" + t.Name(p);
        Self(b, "A whole user account. Look inside it instead.");
        foreach (string s in new string[] { "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music", "OneDrive", "AppData", "AppData\\Local",
            "AppData\\LocalLow", "AppData\\Roaming", "AppData\\Local\\Temp", "AppData\\Local\\Packages", "AppData\\Local\\Programs",
            "AppData\\Local\\Microsoft", "AppData\\Roaming\\Microsoft" })
            Self(b + "\\" + s, "A standard folder Windows expects to exist. Look inside it instead.");
        foreach (string s in new string[] { ".ssh", ".gnupg", "AppData\\Roaming\\Microsoft\\Protect", "AppData\\Roaming\\Microsoft\\Crypto",
            "AppData\\Roaming\\Microsoft\\Credentials", "AppData\\Local\\Microsoft\\Credentials", "AppData\\Local\\Microsoft\\WindowsApps",
            "AppData\\Local\\Microsoft\\Windows" })
            Deep(b + "\\" + s, "Keys, credentials or Windows settings.");
        foreach (int f in Kids(p))
            if (t.Name(f).StartsWith("NTUSER", StringComparison.OrdinalIgnoreCase)) deep[f] = "Your account's registry.";
    }

    IEnumerable<int> Kids(int d)
    {
        for (int k = t.First[d], e = k + t.Count[d]; k < e; k++) if (!t.Has(t.Kids[k], Tree.GONE)) yield return t.Kids[k];
    }
    void Deep(string p, string why) { int n = t.Find(t.Root + p); if (n > 0) deep[n] = why; }
    void Self(string p, string why) { int n = t.Find(t.Root + p); if (n >= 0) self[n] = why; }

    public bool DeepHere(int n) { return deep.ContainsKey(n); }
    public string Lock(int n)
    {
        string s;
        if (self.TryGetValue(n, out s)) return s;
        for (int p = n; p > 0; p = t.Parent[p]) if (deep.TryGetValue(p, out s)) return s;
        return null;
    }

    // Plain-language answer to "what is this?" for anything without a suggestion.
    public string Describe(int n)
    {
        string p = t.PathOf(n);
        string r = p.StartsWith(Me + "\\", StringComparison.OrdinalIgnoreCase) ? p.Substring(Me.Length + 1) : null;
        if (t.Has(n, Tree.LINK)) return "A shortcut to another folder. It takes no space itself, and what it points to is never touched.";
        if (t.Has(n, Tree.SHARED)) return "The same file also appears under another name. Space is freed only when every copy of the name is gone.";
        if (t.Has(n, Tree.CLOUD)) return "Stored in the cloud and mostly not on this disk.";
        if (r != null)
        {
            string[] s = r.Split('\\');
            if (s[0].Equals("AppData", StringComparison.OrdinalIgnoreCase) && s.Length > 2)
            {
                string app = s[2];
                if ((app == "Programs" || app == "Packages" || app == "Microsoft") && s.Length > 3) app = s[3];
                return s[2] == "Programs"
                    ? "Program files of " + app + ". Uninstall it from Settings › Apps instead."
                    : "Data kept by " + app + ". Deleting it can reset or break that app.";
            }
            if (s[0].StartsWith(".")) return "Settings or data of a command-line tool (" + s[0] + ").";
            return "Your own files. Nothing will recreate them.";
        }
        return "Not recognised. Open it in Explorer before deciding.";
    }

    public List<Tip> Find() { List<Tip> o = new List<Tip>(); Go(0, o, "projects", 0); Installed(o); return o; }

    // Programs and games are never deleted from here, but the big idle ones are worth pointing out.
    void Installed(List<Tip> o)
    {
        Dictionary<string, long> played = Played();
        foreach (KeyValuePair<int, List<App>> a in appsAt)
        {
            int n = a.Key; bool holds = false;
            if (t.Alloc[n] < 300L << 20 || Lock(n) == null) continue;      // outside Program Files the folder keeps its ordinary advice
            foreach (int m in appsAt.Keys) for (int p = t.Parent[m]; p > 0; p = t.Parent[p]) if (p == n) holds = true;
            if (holds) continue;                                            // a launcher that contains other programs, such as Steam
            if (a.Value.Exists(delegate(App x) { return x.Name == "Riot Vanguard" || x.Name.StartsWith("Microsoft Edge"); })) continue;   // needed by League and by Windows
            List<string> names = new List<string>(); string why = null;
            foreach (App x in a.Value)
            {
                long at; names.Add(x.Name);
                if (played.TryGetValue(x.Key.Substring(x.Key.LastIndexOf('\\') + 1), out at))
                    why = at == 0 ? "Steam has no record of you playing it." : "Last played " + Ago((int)((Now() - at) / 86400)) + ", according to Steam.";
            }
            o.Add(new Tip { Node = n, Path = t.PathOf(n), By = "rule", Verdict = "uninstall",
                Title = names.Count > 2 ? names[0] + " and " + (names.Count - 1) + " more" : string.Join(" and ", names.ToArray()),
                Reason = why ?? "Its files last changed " + Ago(Days(n)) + "." });
        }
    }

    Dictionary<string, long> Played()
    {
        if (Demo.On) return Demo.Played();
        Dictionary<string, long> d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (string lib in new string[] { "Program Files (x86)\\Steam\\steamapps", "SteamLibrary\\steamapps" })
            try
            {
                foreach (string f in Directory.GetFiles(t.Root + lib, "appmanifest_*.acf"))
                {
                    string x = File.ReadAllText(f); long at; if (long.TryParse(Key(x, "LastPlayed"), out at)) d["Steam App " + Key(x, "appid")] = at;
                }
            }
            catch (Exception) { }
        return d;
    }

    readonly Dictionary<int, List<App>> appsAt = new Dictionary<int, List<App>>();
    void MatchApps()
    {
        foreach (App a in Demo.On ? Demo.Apps() : App.All())
        {
            int n = a.Where.Length > 3 ? t.Find(a.Where) : -1;
            if (n <= 0 || !t.Has(n, Tree.DIR) || self.ContainsKey(n) || t.PathOf(n).StartsWith(t.Root + "Windows\\", StringComparison.OrdinalIgnoreCase)) continue;
            List<App> l; if (!appsAt.TryGetValue(n, out l)) appsAt[n] = l = new List<App>();
            l.Add(a);
        }
    }
    // The programs a file or folder belongs to: the nearest folder that something was installed into.
    public List<App> Apps(int n)
    {
        List<App> l; for (int p = n; p > 0; p = t.Parent[p]) if (appsAt.TryGetValue(p, out l)) return l;
        return new List<App>();
    }
    public App ByKey(string key) { foreach (List<App> l in appsAt.Values) foreach (App a in l) if (a.Key == key) return a; return null; }
    public int NodeOf(App a) { foreach (KeyValuePair<int, List<App>> k in appsAt) if (k.Value.Contains(a)) return k.Key; return -1; }

    static string Key(string x, string k) { return System.Text.RegularExpressions.Regex.Match(x, "\"" + k + "\"\\s+\"([^\"]*)\"").Groups[1].Value; }
    static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }
    static string Ago(int d) { return d < 1 ? "today" : d == 1 ? "yesterday" : d < 60 ? d + " days ago" : (d / 30) + " months ago"; }
    const long Min = 40L << 20;
    void Go(int d, List<Tip> o, string zone, int depth)
    {
        foreach (int k in Kids(d))
        {
            if (t.Alloc[k] < Min) break;                      // sorted largest first
            if (deep.ContainsKey(k) || t.Has(k, Tree.LINK)) continue;
            Tip x = self.ContainsKey(k) ? null : Match(k, d, zone);
            if (x != null) { x.Node = k; x.Path = t.PathOf(k); x.By = "rule"; o.Add(x); continue; }
            if (t.Has(k, Tree.DIR) && depth < 40) Go(k, o, zone != "projects" ? zone : t.NameIs(k, "AppData") ? "appdata" : t.NameIs(k, "ProgramData") ? "shared" : zone, depth + 1);
        }
    }

    static Tip Safe(string a, string b) { return new Tip { Verdict = "safe", Title = a, Reason = b }; }
    static Tip Review(string a, string b) { return new Tip { Verdict = "review", Title = a, Reason = b }; }
    int Days(int n) { return (int)((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalDays - t.Time[n] / 86400.0); }
    string AppName(int n)
    {
        string last = t.Name(n);
        for (int p = n; p > 0; p = t.Parent[p])
        {
            if (t.NameIs(p, "Local") || t.NameIs(p, "Roaming") || t.NameIs(p, "LocalLow") || t.NameIs(p, "ProgramData")) return last;
            last = t.Name(p);
        }
        return "the app";
    }
    // ---- rules.txt
    sealed class Line { public bool Dir; public string Where, Verdict, Title, Reason; public string[][] Names; public string[] Beside; }
    static List<Line> lines;
    static List<Line> Lines()
    {
        if (lines != null) return lines;
        List<Line> l = new List<Line>();
        using (StreamReader r = new StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("rules.txt")))
            for (string x; (x = r.ReadLine()) != null; )
            {
                string[] c = x.Split('|'); if (x.StartsWith("#") || c.Length != 6) continue;
                string[] m = c[3].Split(';'); Line n = new Line { Verdict = c[0].Trim(), Dir = c[1].Trim() == "dir", Where = c[2].Trim(), Title = c[4].Trim(), Reason = c[5].Trim(), Names = new string[m.Length][], Beside = new string[m.Length] };
                for (int i = 0; i < m.Length; i++)
                {
                    string[] b = m[i].Split('+'); n.Beside[i] = b.Length > 1 ? b[1].Trim() : null;
                    n.Names[i] = b[0].Trim().Split('\\'); Array.Reverse(n.Names[i]);
                }
                l.Add(n);
            }
        return lines = l;
    }

    bool Fits(int n, string[] names)
    {
        foreach (string s in names)
        {
            if (n <= 0) return false;
            if (s[0] == '*' ? !t.Name(n).EndsWith(s.Substring(1), StringComparison.OrdinalIgnoreCase) : !t.NameIs(n, s)) return false;
            n = t.Parent[n];
        }
        return true;
    }

    Tip Match(int k, int d, string zone)
    {
        bool dir = t.Has(k, Tree.DIR), dl = false; int age = Days(k);
        for (int p = d; p > 0; p = t.Parent[p]) if (t.NameIs(p, "Downloads")) dl = true;

        // Rules that depend on age live here; everything else is in rules.txt.
        if (zone != "projects" && t.NameIs(d, "Temp"))
            return age >= 3 ? Safe("Old temporary files", "Left behind by a program and untouched for " + age + " days.")
                            : Review("Recent temporary files", "Changed within the last 3 days, so something may still be using them.");
        if (dir && zone == "projects" && t.Child(k, "pyvenv.cfg") >= 0)
            return Review("Python environment", "Installed packages for " + t.Name(d) + ". The project will not run until you recreate it from its requirements.");
        if (dl && (Fits(k, new string[] { "*.exe" }) || Fits(k, new string[] { "*.msi" }) || Fits(k, new string[] { "*.msix" })) && !dir)
            return age >= 14 ? Safe("Old installer", "Downloaded " + age + " days ago. The installed program does not need it.")
                             : Review("Recent installer", "Not needed once the program is installed.");

        foreach (Line l in Lines())
        {
            if (l.Dir != dir || !(l.Where == "any" || l.Where == zone || l.Where == "downloads" && dl)) continue;
            for (int i = 0; i < l.Names.Length; i++)
                if (Fits(k, l.Names[i]) && (l.Beside[i] == null || t.Child(d, l.Beside[i]) >= 0))
                    return new Tip { Verdict = l.Verdict == "safe" ? "safe" : "review", Title = Words(l.Title, k, d), Reason = Words(l.Reason, k, d) };
        }
        if (!dir && zone == "projects" && t.Alloc[k] > (1L << 30) && age > 365)
            return Review("Large and untouched", "Not changed for " + (age / 365.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " years.");
        return null;
    }
    string Words(string s, int k, int d) { return s.Replace("{app}", AppName(k)).Replace("{parent}", t.Name(d)); }
}
