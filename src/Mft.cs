using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

// Fast scan: reads the NTFS master file table straight off the volume. Needs administrator, so it runs
// in a short-lived elevated copy of this exe that only reads, sends the result down a pipe, and exits.
public static unsafe class Mft
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFileW(string n, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool ReadFile(IntPtr h, byte* buf, int n, out int got, NativeOverlapped* ov);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] static extern byte* VirtualAlloc(IntPtr a, UIntPtr n, uint type, uint prot);
    [DllImport("kernel32")] static extern bool VirtualFree(byte* a, UIntPtr n, uint type);

    struct Run { public long Vcn, Lcn, Len; }
    sealed class Links
    {
        public int[] Rec = new int[1 << 16], Par = new int[1 << 16], Off = new int[1 << 16]; public ushort[] Len = new ushort[1 << 16];
        public char[] Ch = new char[1 << 20]; public int N, C;
    }

    static void ReadAt(IntPtr h, long off, byte* buf, int n)
    {
        NativeOverlapped ov = new NativeOverlapped(); ov.OffsetLow = (int)off; ov.OffsetHigh = (int)(off >> 32);
        int got; if (!ReadFile(h, buf, n, out got, &ov) || got != n) throw new Win32Exception();
    }

    static bool Fix(byte* r, int size)
    {
        if (*(uint*)r != 0x454C4946) return false;                       // "FILE"
        int uo = *(ushort*)(r + 4), uc = *(ushort*)(r + 6); if (uo + uc * 2 > size) return false;
        ushort usn = *(ushort*)(r + uo);
        for (int i = 1; i < uc; i++)
        {
            ushort* end = (ushort*)(r + i * 512 - 2); if (i * 512 > size || *end != usn) return false;
            *end = *(ushort*)(r + uo + i * 2);
        }
        return true;
    }

    static void Runs(byte* a, List<Run> into)
    {
        long vcn = *(long*)(a + 16), lcn = 0; byte* p = a + *(ushort*)(a + 32), end = a + *(uint*)(a + 4);
        while (p < end && *p != 0)
        {
            int ls = *p & 15, os = *p >> 4; p++;
            long len = 0, off = 0;
            for (int i = 0; i < ls; i++) len |= (long)p[i] << (8 * i); p += ls;
            for (int i = 0; i < os; i++) off |= (long)p[i] << (8 * i);
            if (os > 0 && os < 8 && (p[os - 1] & 0x80) != 0) off |= -1L << (8 * os);
            p += os; lcn += off;
            into.Add(new Run { Vcn = vcn, Lcn = lcn, Len = len }); vcn += len;
        }
    }

    public static Tree Scan(string root, Action<long, long> progress)
    {
        string dev = "\\\\.\\" + root.Substring(0, 2);
        IntPtr h = CreateFileW(dev, 0x80000000, 7, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero);
        if (h == new IntPtr(-1)) throw new Win32Exception();
        const int CH = 4 << 20;
        byte* b = VirtualAlloc(IntPtr.Zero, (UIntPtr)CH, 0x3000, 4);
        ReadAt(h, 0, b, 4096);
        if (*(uint*)(b + 3) != 0x5346544E) throw new InvalidDataException("This drive is not NTFS.");
        int bps = *(ushort*)(b + 11); int spc = b[13]; if (spc > 128) spc = 1 << (256 - spc);
        int clus = bps * spc; long mftLcn = *(long*)(b + 48); sbyte rs = *(sbyte*)(b + 64);
        int rec = rs > 0 ? rs * clus : 1 << -rs;

        // Record 0 describes the table itself; a fragmented table continues in extension records.
        List<Run> runs = new List<Run>(); List<long> ext = new List<long>(); long size = 0;
        int rd = Math.Max(rec, 4096);
        ReadAt(h, mftLcn * clus, b, rd);
        if (!Fix(b, rec)) throw new InvalidDataException("The file table could not be read.");
        for (byte* a = b + *(ushort*)(b + 20); *(uint*)a != 0xFFFFFFFF; a += *(uint*)(a + 4))
        {
            if (*(uint*)a == 0x80 && a[8] == 1 && a[9] == 0) { Runs(a, runs); size = *(long*)(a + 48); }
            if (*(uint*)a == 0x20)
            {
                byte* l; int ln; byte* extra = null;
                if (a[8] == 0) { l = a + *(ushort*)(a + 20); ln = *(int*)(a + 16); }
                else
                {
                    List<Run> lr = new List<Run>(); Runs(a, lr); ln = (int)*(long*)(a + 48);
                    extra = VirtualAlloc(IntPtr.Zero, (UIntPtr)(1 << 20), 0x3000, 4); int o = 0;
                    foreach (Run r in lr) { ReadAt(h, r.Lcn * clus, extra + o, (int)r.Len * clus); o += (int)r.Len * clus; }
                    l = extra;
                }
                for (int o = 0; o + 26 <= ln && *(ushort*)(l + o + 4) != 0; o += *(ushort*)(l + o + 4))
                {
                    long who = *(long*)(l + o + 16) & 0xFFFFFFFFFFFF;
                    if (*(uint*)(l + o) == 0x80 && who != 0 && !ext.Contains(who)) ext.Add(who);
                }
                if (extra != null) VirtualFree(extra, UIntPtr.Zero, 0x8000);
            }
        }
        foreach (long who in ext)
        {
            long byteOff = who * rec, v = byteOff / clus, disk = -1;
            foreach (Run r in runs) if (v >= r.Vcn && v < r.Vcn + r.Len) disk = (r.Lcn + v - r.Vcn) * clus + byteOff % clus;
            if (disk < 0) throw new InvalidDataException("The file table is fragmented in a way this reader does not follow.");
            long al = disk & ~4095L; ReadAt(h, al, b, 8192); byte* e = b + (disk - al);
            if (!Fix(e, rec)) continue;
            for (byte* a = e + *(ushort*)(e + 20); *(uint*)a != 0xFFFFFFFF; a += *(uint*)(a + 4))
                if (*(uint*)a == 0x80 && a[8] == 1 && a[9] == 0) Runs(a, runs);
        }
        runs.Sort(delegate(Run x, Run y) { return x.Vcn.CompareTo(y.Vcn); });
        long have = 0; foreach (Run r in runs) have += r.Len * clus;
        if (have < size) throw new InvalidDataException("Part of the file table was not found.");
        VirtualFree(b, UIntPtr.Zero, 0x8000); CloseHandle(h);

        int total = (int)(size / rec);
        List<long[]> jobs = new List<long[]>();                             // disk offset, first record, bytes
        foreach (Run r in runs)
            for (long o = 0; o < r.Len * clus; o += CH)
                jobs.Add(new long[] { r.Lcn * clus + o, (r.Vcn * clus + o) / rec, Math.Min(CH, r.Len * clus - o) });

        long[] alloc = new long[total], logical = new long[total]; uint[] time = new uint[total]; byte[] flags = new byte[total];
        int nt = Environment.ProcessorCount; Links[] parts = new Links[nt]; Thread[] ts = new Thread[nt];
        int job = -1; long done = 0; Exception fail = null;
        for (int t = 0; t < nt; t++)
        {
            Links p = parts[t] = new Links();
            ts[t] = new Thread(delegate()
            {
                IntPtr v = CreateFileW(dev, 0x80000000, 7, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero);
                byte* buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)CH, 0x3000, 4);
                try
                {
                    for (int j; fail == null && (j = Interlocked.Increment(ref job)) < jobs.Count; )
                    {
                        long[] w = jobs[j]; ReadAt(v, w[0], buf, (int)w[2]);
                        int n = (int)(w[2] / rec);
                        for (int i = 0; i < n && w[1] + i < total; i++) One(buf + (long)i * rec, rec, (int)w[1] + i, p, alloc, logical, time, flags);
                        Interlocked.Add(ref done, n);
                    }
                }
                catch (Exception x) { fail = x; }
                VirtualFree(buf, UIntPtr.Zero, 0x8000); CloseHandle(v);
            });
            ts[t].IsBackground = true; ts[t].Start();
        }
        foreach (Thread t in ts) while (!t.Join(60)) if (progress != null) progress(Interlocked.Read(ref done), total);
        if (fail != null) throw new Exception("Reading the file table failed: " + fail.Message);

        int links = 1, chars = 0; foreach (Links p in parts) { links += p.N; chars += p.C; }
        Tree tr = Tree.Make(links + 1); tr.Root = root; tr.N = links; tr.Names = new char[chars + 64];
        int[] node = new int[total]; for (int i = 0; i < total; i++) node[i] = -1;
        node[5] = 0; tr.Parent[0] = -1; tr.Flags[0] = Tree.DIR;
        int id = 1, c0 = 0;
        foreach (Links p in parts)
        {
            Array.Copy(p.Ch, 0, tr.Names, c0, p.C);
            for (int i = 0; i < p.N; i++, id++)
            {
                int r = p.Rec[i]; tr.NameOff[id] = p.Off[i] + c0; tr.NameLen[id] = p.Len[i];
                tr.Parent[id] = p.Par[i]; tr.Time[id] = time[r]; tr.Flags[id] = (byte)(flags[r] & 63);
                if (node[r] < 0) { node[r] = id; tr.Alloc[id] = alloc[r]; tr.Logical[id] = logical[r]; }
                else { tr.Flags[id] |= Tree.SHARED; tr.Flags[node[r]] |= Tree.SHARED; }
            }
            c0 += p.C;
        }
        for (int i = 1; i < links; i++) { int q = tr.Parent[i]; tr.Parent[i] = q < total && (flags[q] & Tree.DIR) != 0 ? node[q] : -1; }
        return tr;
    }

    static void One(byte* r, int size, int no, Links p, long[] alloc, long[] logical, uint[] time, byte[] flags)
    {
        if (!Fix(r, size)) return;
        ushort fl = *(ushort*)(r + 22); if ((fl & 1) == 0) return;
        long bref = *(long*)(r + 32) & 0xFFFFFFFFFFFF; int me = bref == 0 ? no : (int)bref;
        if (me >= alloc.Length || me == 8) return;                              // 8 = bad-cluster map, claims the whole disk
        if (bref == 0 && (fl & 2) != 0) flags[me] |= Tree.DIR;
        long sum = 0; byte* end = r + Math.Min(size, *(int*)(r + 24));
        for (byte* a = r + *(ushort*)(r + 20); a + 16 < end; )
        {
            uint type = *(uint*)a; int len = *(int*)(a + 4); if (type == 0xFFFFFFFF || len <= 0 || a + len > end) break;
            if (a[8] == 1)
            {
                if (*(long*)(a + 16) == 0)
                {
                    sum += (*(ushort*)(a + 12) & 0x80FF) != 0 && *(ushort*)(a + 32) >= 72 ? *(long*)(a + 64) : *(long*)(a + 40);
                    if (type == 0x80 && a[9] == 0) logical[me] = *(long*)(a + 48);
                }
            }
            else
            {
                byte* v = a + *(ushort*)(a + 20);
                if (type == 0x10)
                {
                    time[me] = Walk.Unix(*(long*)(v + 8));
                    if ((*(uint*)(v + 32) & 0x400000) != 0) flags[me] |= Tree.CLOUD;
                }
                else if (type == 0x80 && a[9] == 0) logical[me] = *(uint*)(a + 16);
                else if (type == 0xC0) { if ((*(uint*)v & 0x20000000) != 0) flags[me] |= Tree.LINK; }
                else if (type == 0x30 && v[65] != 2 && me != 5)                 // skip 8.3 aliases
                {
                    int nl = v[64];
                    if (p.N == p.Rec.Length) { int c = p.N * 2; Array.Resize(ref p.Rec, c); Array.Resize(ref p.Par, c); Array.Resize(ref p.Off, c); Array.Resize(ref p.Len, c); }
                    if (p.C + nl > p.Ch.Length) Array.Resize(ref p.Ch, p.Ch.Length * 2);
                    char* nm = (char*)(v + 66); for (int k = 0; k < nl; k++) p.Ch[p.C + k] = nm[k];
                    p.Rec[p.N] = me; p.Par[p.N] = (int)(*(long*)v & 0xFFFFFFFFFFFF); p.Off[p.N] = p.C; p.Len[p.N] = (ushort)nl; p.N++; p.C += nl;
                }
            }
            a += len;
        }
        if (sum != 0) Interlocked.Add(ref alloc[me], sum);
    }

    // ---- elevated side
    public static void Child(string root, string pipe)
    {
        using (NamedPipeClientStream c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous))
        {
            c.Connect(10000);
            BinaryWriter w = new BinaryWriter(c);
            try
            {
                Tree t = Scan(root, delegate(long d, long n) { w.Write((byte)1); w.Write(d); w.Write(n); });
                t.Mode = "fast";
                w.Write((byte)3); w.Flush(); t.Write(c, false); c.WaitForPipeDrain();
            }
            catch (Exception x) { w.Write((byte)2); w.Write(x.Message); w.Flush(); c.WaitForPipeDrain(); }
        }
    }

    // ---- normal side
    public static Tree ViaHelper(string root, Action<long, long> progress, Action approved)
    {
        string name = "offheft-" + Guid.NewGuid().ToString("N");
        using (NamedPipeServerStream s = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 1 << 20, 1 << 20))
        {
            ProcessStartInfo i = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--mft " + root.Substring(0, 2) + " " + name);
            i.Verb = "runas"; i.UseShellExecute = true; i.WindowStyle = ProcessWindowStyle.Hidden;
            Process p;
            try { p = Process.Start(i); }
            catch (Win32Exception x) { if (x.NativeErrorCode == 1223) throw new OperationCanceledException(); throw; }
            approved();
            IAsyncResult ar = s.BeginWaitForConnection(null, null);
            if (!ar.AsyncWaitHandle.WaitOne(15000)) throw new Exception("The elevated reader did not answer.");
            s.EndWaitForConnection(ar);
            BufferedStream b = new BufferedStream(s, 1 << 20); BinaryReader r = new BinaryReader(b);
            while (true)
            {
                byte k = r.ReadByte();
                if (k == 1) { long d = r.ReadInt64(), n = r.ReadInt64(); progress(d, n); }
                else if (k == 2) throw new Exception(r.ReadString());
                else return Tree.Read(b);
            }
        }
    }
}
