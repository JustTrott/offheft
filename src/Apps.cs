using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

// Installed programs, from the same registry list Settings > Apps uses, matched to their folders.
public sealed class App
{
    public string Key, Name, Where, Command;
    RegistryKey hive; string sub;

    static string S(RegistryKey k, string n) { object v = k.GetValue(n); return v == null ? "" : v.ToString().Trim(); }

    public static List<App> All()
    {
        List<App> l = new List<App>(); HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string U = "Microsoft\\Windows\\CurrentVersion\\Uninstall";
        Read(l, seen, Registry.LocalMachine, "SOFTWARE\\" + U);
        Read(l, seen, Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\" + U);
        Read(l, seen, Registry.CurrentUser, "SOFTWARE\\" + U);
        return l;
    }

    static void Read(List<App> l, HashSet<string> seen, RegistryKey hive, string at)
    {
        using (RegistryKey r = hive.OpenSubKey(at))
        {
            if (r == null) return;
            foreach (string n in r.GetSubKeyNames())
                try
                {
                    using (RegistryKey k = r.OpenSubKey(n))
                    {
                        if (k == null) continue;
                        App a = new App { Key = hive.Name + "\\" + at + "\\" + n, Name = S(k, "DisplayName"), Command = S(k, "UninstallString"), hive = hive, sub = at + "\\" + n };
                        if (a.Name == "" || a.Command == "" || S(k, "SystemComponent") == "1" || S(k, "ParentKeyName") != "") continue;
                        a.Where = Folder(S(k, "InstallLocation"), S(k, "DisplayIcon"), a.Command);
                        if (seen.Add(a.Name + "|" + a.Where)) l.Add(a);
                    }
                }
                catch (Exception) { }
        }
    }

    static string Folder(string loc, string icon, string cmd)
    {
        loc = loc.Trim('"').Replace('/', '\\').TrimEnd('\\');
        if (loc.Length > 3) return loc;
        string exe, args; Split(cmd, out exe, out args);
        foreach (string c in new string[] { icon.Split(',')[0].Trim('"'), exe })
        {
            if (c.Length < 4 || c[1] != ':' || !c.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            string low = c.ToLowerInvariant();
            if (low.Contains("\\windows\\") || low.Contains("package cache") || low.Contains("installation information") || low.EndsWith("steam.exe") || low.Contains("riot client")) continue;
            try { return Path.GetDirectoryName(c); } catch (Exception) { }
        }
        return "";
    }

    static void Split(string cmd, out string exe, out string args)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd); exe = cmd; args = "";
        if (cmd.StartsWith("\""))
        {
            int q = cmd.IndexOf('"', 1);
            if (q > 0) { exe = cmd.Substring(1, q - 1); args = cmd.Substring(q + 1).Trim(); }
            return;
        }
        int e = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);          // unquoted paths may contain spaces
        if (e > 0) { exe = cmd.Substring(0, e + 4); args = cmd.Substring(e + 4).Trim(); }
    }

    public bool Installed { get { if (Demo.On) return false; using (RegistryKey k = hive.OpenSubKey(sub)) return k != null; } }

    // Starts the program's own uninstaller exactly as Windows would. It does its own asking.
    public void Run()
    {
        if (Demo.On) return;
        string exe, args; Split(Command, out exe, out args);
        if (exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            exe = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
            if (args.StartsWith("/I{", StringComparison.OrdinalIgnoreCase)) args = "/X" + args.Substring(2);   // /I opens "repair"; /X removes
        }
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
    }
}
