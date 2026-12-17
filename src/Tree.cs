using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;

// The whole drive as flat arrays. Node 0 is the drive root.
public sealed class Tree
{
    public const byte DIR = 1, SHARED = 2, LINK = 4, DENIED = 8, GONE = 16, CLOUD = 32, SYNTH = 64;

    public int N;
    public int[] Parent, First, Count, Kids, Files, NameOff;
    public long[] Alloc, Logical;
    public uint[] Time;          // unix seconds; for a folder, the newest file inside it
    public byte[] Flags;
    public ushort[] NameLen;
    public char[] Names;
    public string Root;          // "C:\"
    public string Mode;
    public DateTime When;
    public double ScanSeconds;

    public static Tree Make(int cap)
    {
        Tree t = new Tree();
        t.Parent = new int[cap]; t.NameOff = new int[cap]; t.NameLen = new ushort[cap];
        t.Alloc = new long[cap]; t.Logical = new long[cap]; t.Time = new uint[cap]; t.Flags = new byte[cap];
        return t;
    }

    public string Name(int i) { return i == 0 ? Root : new string(Names, NameOff[i], NameLen[i]); }
    public bool Has(int i, byte f) { return (Flags[i] & f) != 0; }

    public string PathOf(int i)
    {
        if (i == 0) return Root;
        List<int> s = new List<int>();
        for (int p = i; p > 0; p = Parent[p]) s.Add(p);
        StringBuilder b = new StringBuilder(Root.TrimEnd('\\'));
        for (int k = s.Count - 1; k >= 0; k--) { b.Append('\\'); b.Append(Names, NameOff[s[k]], NameLen[s[k]]); }
        return b.ToString();
    }

    public bool NameIs(int i, string s)
    {
        if (NameLen[i] != s.Length) return false;
        int o = NameOff[i];
        for (int k = 0; k < s.Length; k++)
        {
            char a = Names[o + k], b = s[k];
            if (a != b && char.ToUpperInvariant(a) != char.ToUpperInvariant(b)) return false;
        }
        return true;
    }

    public int Child(int d, string name)
    {
        int e = First[d] + Count[d];
        for (int k = First[d]; k < e; k++) if (NameIs(Kids[k], name) && !Has(Kids[k], GONE)) return Kids[k];
        return -1;
    }

    public int Find(string path)
    {
        if (path == null) return -1;
        path = path.Replace('/', '\\');
        if (path.Length < 2 || !path.Substring(0, 2).Equals(Root.Substring(0, 2), StringComparison.OrdinalIgnoreCase)) return -1;
        int at = 0;
        foreach (string part in path.Substring(2).Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            at = Child(at, part);
            if (at < 0) return -1;
        }
        return at;
    }

    // Links children, rolls sizes up and sorts every folder largest first.
    public void Build()
    {
        int n = N;
        First = new int[n]; Count = new int[n]; Kids = new int[n]; Files = new int[n];
        for (int i = 1; i < n; i++) if (Parent[i] >= 0) Count[Parent[i]]++;
        int sum = 0;
        for (int i = 0; i < n; i++) { First[i] = sum; sum += Count[i]; }
        int[] fill = (int[])First.Clone();
        for (int i = 1; i < n; i++) if (Parent[i] >= 0) Kids[fill[Parent[i]]++] = i;

        // Breadth first, so walking it backwards always meets children before their parent.
        int[] order = fill; int head = 0, tail = 1; order[0] = 0;
        while (head < tail)
        {
            int d = order[head++];
            int e = First[d] + Count[d];
            for (int k = First[d]; k < e; k++) order[tail++] = Kids[k];
        }
        for (int q = tail - 1; q > 0; q--)
        {
            int i = order[q], p = Parent[i];
            if ((Flags[i] & DIR) == 0) Files[i] = 1;
            Alloc[p] += Alloc[i]; Logical[p] += Logical[i]; Files[p] += Files[i];
            bool dirNoFiles = (Flags[i] & DIR) != 0 && Files[i] == 0;
            if (!dirNoFiles && (Flags[i] & SYNTH) == 0)
            {
                // A folder's own timestamp is replaced by its newest content.
                if ((Flags[p] & 128) == 0) { Flags[p] |= 128; Time[p] = Time[i]; }
                else if (Time[i] > Time[p]) Time[p] = Time[i];
            }
        }
        long[] keys = new long[n];
        Parallel.For(0, n, delegate(int k) { keys[k] = -Alloc[Kids[k]]; });
        Parallel.For(0, (n >> 12) + 1, delegate(int c)
        {
            int e = Math.Min(n, (c + 1) << 12);
            for (int d = c << 12; d < e; d++) if (Count[d] > 1) Array.Sort(keys, Kids, First[d], Count[d]);
        });
    }

    void Resort(int d)
    {
        long[] k = new long[Count[d]];
        for (int i = 0; i < k.Length; i++) k[i] = -Alloc[Kids[First[d] + i]];
        int[] v = new int[k.Length];
        Array.Copy(Kids, First[d], v, 0, v.Length);
        Array.Sort(k, v);
        Array.Copy(v, 0, Kids, First[d], v.Length);
    }

    public void Shrink(int node, long by, int files, bool gone)
    {
        long log = gone ? Logical[node] : 0;
        for (int p = node; p >= 0; p = p == 0 ? -1 : Parent[p])
        {
            Alloc[p] -= by; Files[p] -= files; Logical[p] -= log;
            if (p != 0) Resort(Parent[p]);
        }
        if (gone) Flags[node] |= GONE;
    }

    // ---- snapshot: used both for the cache file and to cross the pipe from the elevated reader
    static void W(Stream s, Array a, int bytes)
    {
        byte[] buf = new byte[1 << 20];
        for (int o = 0; o < bytes; ) { int c = Math.Min(buf.Length, bytes - o); Buffer.BlockCopy(a, o, buf, 0, c); s.Write(buf, 0, c); o += c; }
    }
    static void R(Stream s, Array a, int bytes)
    {
        byte[] buf = new byte[1 << 20];
        for (int o = 0; o < bytes; )
        {
            int c = s.Read(buf, 0, Math.Min(buf.Length, bytes - o));
            if (c <= 0) throw new EndOfStreamException();
            Buffer.BlockCopy(buf, 0, a, o, c); o += c;
        }
    }

    // One row per file and folder, parents first.
    public void Csv(string file)
    {
        using (StreamWriter w = new StreamWriter(file, false, new System.Text.UTF8Encoding(true), 1 << 20))
        {
            w.Write("Path,Size,Size on disk,Last change (UTC),Files\r\n");
            Stack<KeyValuePair<int, string>> todo = new Stack<KeyValuePair<int, string>>(); todo.Push(new KeyValuePair<int, string>(0, Root));
            DateTime zero = new DateTime(1970, 1, 1);
            while (todo.Count > 0)
            {
                KeyValuePair<int, string> f = todo.Pop(); int i = f.Key;
                w.Write('"'); w.Write(f.Value); w.Write("\","); w.Write(Logical[i]); w.Write(','); w.Write(Alloc[i]); w.Write(',');
                if (Time[i] > 0) w.Write(zero.AddSeconds(Time[i]).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));
                w.Write(','); if (Has(i, DIR)) w.Write(Files[i]); w.Write("\r\n");
                string at = f.Value.EndsWith("\\") ? f.Value : f.Value + "\\";
                for (int k = Count[i] - 1; k >= 0; k--) { int c = Kids[First[i] + k]; todo.Push(new KeyValuePair<int, string>(c, at + Name(c))); }
            }
        }
    }

    public void Write(Stream s, bool built)
    {
        BinaryWriter w = new BinaryWriter(s);
        w.Write(0x31464E53); w.Write(built); w.Write(N); w.Write(Names.Length); w.Write(Root); w.Write(Mode);
        w.Write(When.ToBinary()); w.Write(ScanSeconds); w.Flush();
        W(s, Parent, N * 4); W(s, NameOff, N * 4); W(s, NameLen, N * 2); W(s, Alloc, N * 8); W(s, Logical, N * 8);
        W(s, Time, N * 4); W(s, Flags, N); W(s, Names, Names.Length * 2);
        if (built) { W(s, First, N * 4); W(s, Count, N * 4); W(s, Kids, N * 4); W(s, Files, N * 4); }
        s.Flush();
    }

    public static Tree Read(Stream s)
    {
        BinaryReader r = new BinaryReader(s);
        if (r.ReadInt32() != 0x31464E53) throw new InvalidDataException("not a snapshot");
        bool built = r.ReadBoolean(); int n = r.ReadInt32(), nl = r.ReadInt32();
        Tree t = Make(n + 1); t.N = n; t.Names = new char[nl]; t.Root = r.ReadString(); t.Mode = r.ReadString();
        t.When = DateTime.FromBinary(r.ReadInt64()); t.ScanSeconds = r.ReadDouble();
        R(s, t.Parent, n * 4); R(s, t.NameOff, n * 4); R(s, t.NameLen, n * 2); R(s, t.Alloc, n * 8); R(s, t.Logical, n * 8);
        R(s, t.Time, n * 4); R(s, t.Flags, n); R(s, t.Names, nl * 2);
        if (built)
        {
            t.First = new int[n]; t.Count = new int[n]; t.Kids = new int[n]; t.Files = new int[n];
            R(s, t.First, n * 4); R(s, t.Count, n * 4); R(s, t.Kids, n * 4); R(s, t.Files, n * 4);
        }
        return t;
    }

    public void Save(string file)
    {
        string tmp = file + ".tmp";
        using (FileStream f = File.Create(tmp))
        using (DeflateStream z = new DeflateStream(f, CompressionLevel.Fastest))
        using (BufferedStream b = new BufferedStream(z, 1 << 20)) Write(b, true);
        if (File.Exists(file)) File.Delete(file);
        File.Move(tmp, file);
    }
    public static Tree Load(string file)
    {
        using (FileStream f = File.OpenRead(file))
        using (DeflateStream z = new DeflateStream(f, CompressionMode.Decompress))
        using (BufferedStream b = new BufferedStream(z, 1 << 20)) return Read(b);
    }
}
