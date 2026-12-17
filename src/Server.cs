using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

// The local API for assistants and scripts (docs/api.md). It can look, suggest and mark.
// There is deliberately no way to delete or uninstall from here: only the window does that, inside the process.
public static partial class Program
{
    static HttpListener http; static int lastHit = Environment.TickCount;

    static bool Listen()
    {
        http = new HttpListener(); http.Prefixes.Add("http://localhost:" + port + "/");
        try { http.Start(); } catch (HttpListenerException) { return false; }
        http.BeginGetContext(Got, null); return true;
    }

    static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

    static void Got(IAsyncResult ar)
    {
        HttpListenerContext c = null;
        try { c = http.EndGetContext(ar); } catch { }
        try { http.BeginGetContext(Got, null); } catch { return; }
        if (c == null) return;
        lastHit = Environment.TickCount;
        int code = 200; string body;
        try
        {
            string self = "localhost:" + port, site = c.Request.Headers["Sec-Fetch-Site"], p = c.Request.Url.AbsolutePath;
            // Websites must not be able to read or drive this, so anything sent by a web page is refused.
            if (c.Request.Headers["Host"] != self || c.Request.Headers["Origin"] != null || (site != null && site != "none"))
            { code = 403; body = "{\"error\":\"forbidden\"}"; }
            else if (c.Request.HttpMethod == "POST")
            {
                if ((c.Request.ContentType ?? "").IndexOf("application/json") < 0) throw new Exception("Send JSON.");
                Obj b;
                using (StreamReader r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) b = Json().Deserialize<Obj>(r.ReadToEnd()) ?? new Obj();
                body = Json().Serialize(Post(p, b));
            }
            else body = Json().Serialize(Get(p, c.Request.QueryString));
        }
        catch (Exception x) { code = 400; body = Json().Serialize(new Obj { { "error", x.Message } }); }
        try
        {
            byte[] o = Encoding.UTF8.GetBytes(body); c.Response.StatusCode = code; c.Response.ContentType = "application/json; charset=utf-8"; c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.ContentLength64 = o.Length; c.Response.OutputStream.Write(o, 0, o.Length); c.Response.Close();
        }
        catch { }
    }

    static string S(Obj b, string k) { object v; return b.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
    static List<string> Paths(Obj b)
    {
        List<string> l = new List<string>(); object v;
        if (b.TryGetValue("paths", out v)) foreach (object o in (IEnumerable)v) l.Add((string)o);
        else if (b.ContainsKey("path")) l.Add((string)b["path"]);
        return l;
    }
    static int Arg(NameValueCollection q) { return q["path"] != null ? Node(q["path"]) : 0; }

    static Obj Get(string p, NameValueCollection q)
    {
        lock (G)
        {
            if (p == "/api/state") return State(q["rev"]);
            if (tree == null) throw new Exception("No scan yet.");
            if (p == "/api/info")
            {
                int n = Arg(q), m = MarkedBy(n); Obj o = Row(ItemOf(n)); Tip t = TipOver(n);
                o["logical"] = tree.Logical[n]; o["lock"] = rules.Lock(n); o["denied"] = tree.Has(n, Tree.DENIED); o["about"] = rules.Describe(n);
                if (m >= 0) o["marked"] = tree.PathOf(m);
                if (t != null) o["tip"] = new Obj { { "verdict", t.Verdict }, { "title", t.Title }, { "reason", t.Reason }, { "by", t.By }, { "path", t.Path } };
                return o;
            }
            if (p == "/api/ls")
            {
                int d = Arg(q), n = int.Parse(q["n"] ?? "40"); List<object> l = new List<object>();
                for (int k = tree.First[d], e = k + tree.Count[d]; k < e && l.Count < n; k++) if (!tree.Has(tree.Kids[k], Tree.GONE)) l.Add(Row(ItemOf(tree.Kids[k])));
                return new Obj { { "self", Row(ItemOf(d)) }, { "count", tree.Count[d] }, { "items", l } };
            }
            if (p == "/api/top" || p == "/api/find")
                return new Obj { { "items", Rows(Top(Arg(q), int.Parse(q["n"] ?? "60"), p == "/api/find" ? q["q"] ?? "" : null, int.Parse(q["days"] ?? "0"), q["free"] == "1")) } };
        }
        throw new Exception("Unknown address.");
    }

    static Obj State(string known)
    {
        Obj o = new Obj { { "rev", rev }, { "gen", gen }, { "phase", phase }, { "message", message }, { "done", pd }, { "total", pn }, { "root", root } };
        Work j = job;
        if (j != null)
        {
            Obj w = new Obj { { "kind", j.Kind }, { "done", j.Done }, { "of", j.Of }, { "now", j.Now }, { "finished", j.Finished } }; o["job"] = w;
            if (j.Results != null) { List<object> l = new List<object>(); foreach (Outcome r in j.Results) l.Add(new Obj { { "path", r.Path }, { "size", r.Size }, { "ok", r.Ok }, { "error", r.Error } }); w["freed"] = j.Freed; w["failed"] = j.Failed; w["results"] = l; }
        }
        if (known == rev.ToString()) return o;
        o["size"] = TotalSize; o["free"] = FreeSpace; o["drives"] = Drives(); o["demo"] = Demo.On;
        if (tree == null) return o;
        o["when"] = (long)(tree.When - Epoch).TotalSeconds; o["seconds"] = tree.ScanSeconds; o["mode"] = tree.Mode; o["files"] = tree.Files[0];
        o["marks"] = Rows(Marks()); o["tips"] = Rows(Tips()); return o;
    }

    static List<object> Rows(List<Item> a) { List<object> l = new List<object>(); foreach (Item i in a) l.Add(Row(i)); return l; }
    static Obj Row(Item i)
    {
        Obj o = new Obj { { "path", i.Path }, { "name", i.Name }, { "size", i.Size }, { "files", i.Files }, { "time", i.Time }, { "dir", i.Dir } };
        if (i.Verdict != null) { o["verdict"] = i.Verdict; o["title"] = i.Title; o["reason"] = i.Reason; }
        if (i.By != null) o["by"] = i.By; if (i.Lock != null) o["lock"] = i.Lock;
        if (i.Apps.Count > 0) { List<string> a = new List<string>(); foreach (App x in i.Apps) a.Add(x.Name); o["apps"] = a; }
        return o;
    }

    static Obj Post(string p, Obj b)
    {
        Obj ok = new Obj { { "ok", true } };
        if (p == "/api/scan") { StartScan(S(b, "mode") == "fast" ? "fast" : "walk"); return ok; }
        if (p == "/api/drive") { SwitchDrive((S(b, "drive") ?? "").ToUpperInvariant()); return ok; }
        if (p == "/api/mark") { List<string> no = Mark(Paths(b), "assistant"); return new Obj { { "ok", no.Count == 0 }, { "refused", no } }; }
        if (p == "/api/unmark") { Unmark(b.ContainsKey("all") ? null : Paths(b)); return ok; }
        if (p == "/api/suggest") { Suggest(S(b, "path"), S(b, "verdict"), S(b, "title"), S(b, "reason")); return ok; }
        if (p == "/api/dismiss" || p == "/api/undismiss") { Dismiss(Paths(b), p == "/api/dismiss"); return ok; }
        if (p == "/api/delete" || p == "/api/uninstall" || p == "/api/emptybin") throw new Exception("Only the person at the window can do that. Use /api/mark or /api/suggest.");
        throw new Exception("Unknown address.");
    }
}
