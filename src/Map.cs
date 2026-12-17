using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

// One rectangle of the map. Id is the place in the scan, or -1 for "n smaller items".
public sealed class Block
{
    public int Id, Parent; public long Size; public bool Dir, Locked, Head; public string Verdict, Name; public uint Time;
    public double X, Y, W, H; public List<int> Kids;
}

// The treemap: squarified, so blocks stay close to square and are easy to compare.
public sealed class Map : FrameworkElement
{
    readonly DrawingVisual old = new DrawingVisual(), main = new DrawingVisual(), over = new DrawingVisual();
    readonly VisualCollection kids;
    public List<Block> Blocks = new List<Block>(); readonly Dictionary<int, int> index = new Dictionary<int, int>();
    public HashSet<int> Marked = new HashSet<int>(); public string Lens = "decide";
    public bool UnderMark; public string UnderTip;                     // what applies to the open folder itself, from further up
    int hover = -1, selected = -1; double dpi = 1;
    public event Action<int> Hovered; public event Action<int, int, MouseButton> Clicked;         // block, clicks, button

    public Map()
    {
        kids = new VisualCollection(this); kids.Add(old); kids.Add(main); kids.Add(over);
        ClipToBounds = true; Focusable = true; FocusVisualStyle = null;
        RenderOptions.SetEdgeMode(main, EdgeMode.Aliased); RenderOptions.SetEdgeMode(over, EdgeMode.Aliased);
    }
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }
    protected override int VisualChildrenCount { get { return kids.Count; } }
    protected override Visual GetVisualChild(int i) { return kids[i]; }
    protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

    // ---------------------------------------------------------------- layout
    public void Show(List<Block> blocks, Rect? from)
    {
        Block f = null; Drawing before = null;
        if (from != null && main.Drawing != null && SystemParameters.ClientAreaAnimation) { before = main.Drawing; f = new Block { X = from.Value.X, Y = from.Value.Y, W = from.Value.Width, H = from.Value.Height }; }
        Blocks = blocks; index.Clear(); hover = -1;
        for (int i = 0; i < blocks.Count; i++)
        {
            Block b = blocks[i]; if (b.Id >= 0) index[b.Id] = i;
            if (b.Parent >= 0) { Block p = blocks[b.Parent]; if (p.Kids == null) p.Kids = new List<int>(); p.Kids.Add(i); }
        }
        if (blocks.Count > 0) { blocks[0].W = Math.Floor(ActualWidth); blocks[0].H = Math.Floor(ActualHeight); }
        for (int i = 0; i < blocks.Count; i++)                              // parents always come before their children
        {
            Block b = blocks[i]; if (b.Kids == null) continue; double x = b.X, y = b.Y, w = b.W, h = b.H;
            if (i > 0)
            {
                if (w > 64 && h > 40) { b.Head = true; x += 3; y += 19; w -= 6; h -= 22; }
                else if (w > 14 && h > 14) { x += 2; y += 2; w -= 4; h -= 4; }
            }
            if (w < 3 || h < 3) b.Kids = null; else Squarify(b.Kids, x, y, w, h);
        }
        Draw(); Zoom(before, f);
    }

    void Squarify(List<int> k, double x, double y, double w, double h)
    {
        if (Blocks[k[k.Count - 1]].Id < 0) k.Sort(delegate(int a, int b) { int c = Blocks[b].Size.CompareTo(Blocks[a].Size); return c != 0 ? c : a.CompareTo(b); });
        double sum = 0; foreach (int i in k) sum += Blocks[i].Size; if (sum <= 0) return;
        double f = w * h / sum; int s = 0;
        while (s < k.Count && w > 0 && h > 0)
        {
            double side = Math.Min(w, h), a = 0, worst = double.PositiveInfinity; int e = s;
            while (e < k.Count)
            {
                double v = Blocks[k[e]].Size * f, na = a + v, mx = Blocks[k[s]].Size * f, q = side * side, r = Math.Max(q * mx / (na * na), na * na / (q * v));
                if (r > worst) break; worst = r; a = na; e++;
            }
            if (e == s) e = s + 1;
            double t = a / side, o = 0;
            for (int j = s; j < e; j++)
            {
                Block b = Blocks[k[j]]; double l = t > 0 ? b.Size * f / t : 0;
                if (w >= h) { b.X = x; b.Y = y + o; b.W = t; b.H = l; } else { b.X = x + o; b.Y = y; b.W = l; b.H = t; }
                o += l;
            }
            if (w >= h) { x += t; w -= t; } else { y += t; h -= t; }
            s = e;
        }
    }

    // ---------------------------------------------------------------- colours
    public sealed class Key { public string Color, Text; public double Days; }
    public static readonly Key[] Ages = { new Key { Days = 30, Color = "#34383c", Text = "Under a month" }, new Key { Days = 90, Color = "#1757ac", Text = "1 to 3 months" }, new Key { Days = 365, Color = "#519ced", Text = "3 to 12 months" }, new Key { Days = 1e9, Color = "#cce3fd", Text = "Over a year" } };
    public static readonly Key[] Types = { new Key { Color = "#338ced", Text = "Video, pictures, audio" }, new Key { Color = "#e76624", Text = "Archives, disks, game and AI data" }, new Key { Color = "#00a888", Text = "Programs and code" } };
    static readonly string[] TypeList = {
        "mp4 mkv mov avi webm wmv m4v mp3 wav flac ogg m4a opus aac wem bnk usm png jpg jpeg gif webp bmp tga dds psd raw heic svg ktx2 cr2",
        "zip 7z rar gz xz zst tar iso img vhdx vmdk cab msix msi pak ucas utoc wad client blk bundle assets ress safetensors gguf ckpt pt pth onnx bin dat db sqlite upk pck rpf dmp sys",
        "exe dll so pyd lib node js ts py pyc json jar class java cs cpp c h map css html xml wasm pdb sys winmd mui" };
    static readonly Dictionary<string, string> ext = Extensions();
    static Dictionary<string, string> Extensions()
    {
        Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Types.Length; i++) foreach (string e in TypeList[i].Split(' ')) if (!d.ContainsKey(e)) d[e] = Types[i].Color;
        return d;
    }
    static readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
    public static Brush Paint(string c)
    {
        Brush b; if (brushes.TryGetValue(c, out b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return brushes[c] = b;
    }
    static Brush Shade(string c)                                            // a folder's own colour behind its contents
    {
        string key = c + "/"; Brush b; if (brushes.TryGetValue(key, out b)) return b;
        Color v = (Color)ColorConverter.ConvertFromString(c); const double a = .34;
        b = new SolidColorBrush(Color.FromRgb((byte)(v.R * a + 26 * (1 - a)), (byte)(v.G * a + 27 * (1 - a)), (byte)(v.B * a + 28 * (1 - a)))); b.Freeze(); return brushes[key] = b;
    }
    static bool Bright(string c) { Color v = (Color)ColorConverter.ConvertFromString(c); return v.R * .3 + v.G * .59 + v.B * .11 > 105; }
    public static readonly Brush Hatch = MakeHatch();
    static Brush MakeHatch()
    {
        DrawingGroup g = new DrawingGroup(); Pen p = new Pen(Paint("#eb6263"), 3);
        using (DrawingContext d = g.Open())
        {
            d.PushClip(new RectangleGeometry(new Rect(0, 0, 10, 10))); d.DrawRectangle(Paint("#4a2022"), null, new Rect(0, 0, 10, 10));
            d.DrawLine(p, new Point(-3, 13), new Point(13, -3)); d.DrawLine(p, new Point(-3, 3), new Point(3, -3)); d.DrawLine(p, new Point(7, 13), new Point(13, 7));
        }
        DrawingBrush b = new DrawingBrush(g) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, ViewboxUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 10, 10), Viewbox = new Rect(0, 0, 10, 10) };
        b.Freeze(); return b;
    }
    string Fill(Block b, string verdict)
    {
        if (Lens == "decide") return verdict == "safe" ? "#00a888" : verdict == "review" ? "#e76624" : verdict == "uninstall" ? "#2b74c4" : b.Locked ? "#26282a" : "#3d4145";
        if (Lens == "age") { if (b.Time == 0) return "#26282a"; double d = Shell.Days(b.Time); foreach (Key k in Ages) if (d < k.Days) return k.Color; return Ages[3].Color; }
        if (b.Dir || b.Id < 0) return "#34373b";
        int e = b.Name.LastIndexOf('.'); string c; return e >= 0 && ext.TryGetValue(b.Name.Substring(e + 1), out c) ? c : "#54595e";
    }

    // ---------------------------------------------------------------- drawing
    double R(double v) { return Math.Round(v * dpi) / dpi; }
    public void Draw()
    {
        PresentationSource src = PresentationSource.FromVisual(this); dpi = src == null || src.CompositionTarget == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
        int n = Blocks.Count; string[] v = new string[n]; bool[] m = new bool[n]; double px = 1 / dpi;
        using (DrawingContext c = main.RenderOpen())
        {
            c.DrawRectangle(Paint("#141516"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            for (int i = 0; i < n; i++)
            {
                Block b = Blocks[i]; if (b.Parent >= 0) { if (Blocks[b.Parent].Kids == null) { b.Kids = null; continue; } v[i] = v[b.Parent]; m[i] = m[b.Parent]; } else { v[i] = UnderTip; m[i] = UnderMark; }
                if (b.Verdict != null) v[i] = b.Verdict; if (Marked.Contains(b.Id)) m[i] = true;
                double x = R(b.X), y = R(b.Y), w = R(b.X + b.W) - x - px, h = R(b.Y + b.H) - y - px; if (w < px || h < px) continue;
                string col = Fill(b, v[i]);
                if (b.Kids != null)
                {
                    if (i == 0) continue;
                    c.DrawRectangle(m[i] ? Paint("#3a1c1d") : Lens == "decide" && v[i] != null ? Shade(col) : Paint("#212325"), null, new Rect(x, y, w, h));
                    if (b.Head) Label(c, b.Name, Shell.Size(b.Size), x + 6, y + 10, w - 12, 12, true, Paint(b.Locked && Lens == "decide" ? "#a6a9ad" : "#efefef"));
                    continue;
                }
                c.DrawRectangle(m[i] ? Hatch : Paint(col), null, new Rect(x, y, w, h));
                if (w <= 46 || h <= 18) continue;
                Brush ink = Paint(m[i] ? "#ffffff" : Lens == "decide" && b.Locked && v[i] == null ? "#a6a9ad" : Bright(col) ? "#0c0d0d" : "#f2f2f2");
                if (m[i]) c.DrawRectangle(Paint("#4a2022"), null, new Rect(x + 3, y + 3, w - 6, Math.Min(h - 6, h > 36 ? 34 : 17)));
                if (h > 36) { Label(c, b.Name, null, x + 6, y + 12, w - 12, 12, false, ink); Label(c, Shell.Size(b.Size), null, x + 6, y + 27, w - 12, 11, false, ink); }
                else Label(c, b.Name, null, x + 6, y + h / 2, w - 12, 12, false, ink);
            }
        }
        Outline();
    }

    static readonly GlyphTypeface plain = Face(FontWeights.Normal), bold = Face(FontWeights.SemiBold);
    static GlyphTypeface Face(FontWeight w) { GlyphTypeface g; return new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, w, FontStretches.Normal).TryGetGlyphTypeface(out g) ? g : null; }
    static double Span(GlyphTypeface g, string s, double size) { double w = 0; foreach (char ch in s) { ushort i; if (g == null || !g.CharacterToGlyphMap.TryGetValue(ch, out i)) return -1; w += g.AdvanceWidths[i] * size; } return w; }

    // Draws text centred on y, cut with … to fit. Glyphs directly, because there can be a thousand labels; scripts Segoe UI lacks take the slow way.
    void Label(DrawingContext c, string s, string right, double x, double y, double w, double size, bool strong, Brush ink)
    {
        GlyphTypeface g = strong ? bold : plain;
        if (right != null) { double rw = Span(g, right, size); if (rw >= 0 && rw + 50 < w) { Glyphs(c, g, right, x + w - rw, y, size, ink); w -= rw + 8; } }
        double full = Span(g, s, size);
        if (full < 0)
        {
#pragma warning disable 618
            FormattedText t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, ink) { MaxTextWidth = Math.Max(1, w), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
#pragma warning restore 618
            c.DrawText(t, new Point(x, y - t.Height / 2)); return;
        }
        if (full > w) { int k = (int)(s.Length * w / full); while (k > 1 && Span(g, s.Substring(0, k) + "…", size) > w) k--; if (k < 2) return; s = s.Substring(0, k) + "…"; }
        Glyphs(c, g, s, x, y, size, ink);
    }
    void Glyphs(DrawingContext c, GlyphTypeface g, string s, double x, double y, double size, Brush ink)
    {
        if (s.Length == 0) return; ushort[] gi = new ushort[s.Length]; double[] aw = new double[s.Length];
        for (int i = 0; i < s.Length; i++) { gi[i] = g.CharacterToGlyphMap[s[i]]; aw[i] = g.AdvanceWidths[gi[i]] * size; }
#pragma warning disable 618
        c.DrawGlyphRun(ink, new GlyphRun(g, 0, false, size, gi, new Point(R(x), R(y + size * .36)), aw, null, null, null, null, null, null));
#pragma warning restore 618
    }

    void Outline()
    {
        using (DrawingContext c = over.RenderOpen())
        {
            if (hover > 0 && hover < Blocks.Count) Box(c, Blocks[hover], "#b0ffffff", 1);
            int s = Index(selected); if (s > 0) { Box(c, Blocks[s], "#000000", 5); Box(c, Blocks[s], "#ffffff", 2.5); }
        }
    }
    static void Box(DrawingContext c, Block b, string color, double w) { c.DrawRectangle(null, new Pen(Paint(color), w), new Rect(b.X + w / 2, b.Y + w / 2, Math.Max(2, b.W - w - 1), Math.Max(2, b.H - w - 1))); }

    // Opening a folder grows its block to fill the map while the new view fades in.
    EventHandler frame;
    void Zoom(Drawing before, Block r)
    {
        if (frame != null) { CompositionTarget.Rendering -= frame; frame = null; }
        main.Opacity = 1; old.Transform = null; using (DrawingContext c = old.RenderOpen()) if (before != null) c.DrawDrawing(before);
        if (before == null || r.W < 1 || r.H < 1) return;
        main.Opacity = 0; DateTime t0 = DateTime.UtcNow;
        frame = delegate
        {
            double p = Math.Min(1, (DateTime.UtcNow - t0).TotalMilliseconds / 170), e = 1 - Math.Pow(1 - p, 3), sx = 1 + (ActualWidth / r.W - 1) * e, sy = 1 + (ActualHeight / r.H - 1) * e;
            old.Transform = new MatrixTransform(sx, 0, 0, sy, -r.X * sx * e, -r.Y * sy * e); main.Opacity = e;
            if (p >= 1) Zoom(null, null);
        };
        CompositionTarget.Rendering += frame;
    }

    // ---------------------------------------------------------------- pointing
    public int Index(int id) { int i; return index.TryGetValue(id, out i) ? i : -1; }
    public int Selected { set { selected = value; Outline(); } }
    public int Hover { get { return hover; } set { if (hover != value) { hover = value; Outline(); } } }
    public int At(Point p)
    {
        if (Blocks.Count == 0) return -1; int i = 0;
        while (Blocks[i].Kids != null)
        {
            int f = -1; foreach (int j in Blocks[i].Kids) { Block b = Blocks[j]; if (p.X >= b.X && p.Y >= b.Y && p.X < b.X + b.W && p.Y < b.Y + b.H) { f = j; break; } }
            if (f < 0) break; i = f;
        }
        return i;
    }
    protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.GetPosition(this)); Hover = i; if (Hovered != null) Hovered(i); }
    protected override void OnMouseLeave(MouseEventArgs e) { Hover = -1; if (Hovered != null) Hovered(-1); }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus(); e.Handled = true; int i = At(e.GetPosition(this)); while (i > 0 && Blocks[i].Id < 0) i = Blocks[i].Parent;
        if (i >= 0 && Clicked != null) Clicked(i, e.ClickCount, e.ChangedButton);
    }
}
