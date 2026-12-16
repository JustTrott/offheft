using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// Scan without administrator rights: every folder listed in parallel, in big batches.
public static unsafe class Walk
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFileW(string n, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(IntPtr h, int cls, byte* buf, int size);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetCompressedFileSizeW(string n, out uint high);

    struct Dir { public string Path; public int Id; }
    sealed class Part
    {
        public int[] Id = new int[4096], Par = new int[4096], NOff = new int[4096];
        public ushort[] NLen = new ushort[4096];
        public long[] Al = new long[4096], Lo = new long[4096]; public ulong[] Fid = new ulong[4096];
        public uint[] Tm = new uint[4096]; public byte[] Fl = new byte[4096];
        public char[] Ch = new char[1 << 17];
        public int N, C;
        public List<int> Denied = new List<int>();
        public void Grow()
        {
            int c = N * 2;
            Array.Resize(ref Id, c); Array.Resize(ref Par, c); Array.Resize(ref NOff, c); Array.Resize(ref NLen, c);
            Array.Resize(ref Al, c); Array.Resize(ref Lo, c); Array.Resize(ref Fid, c); Array.Resize(ref Tm, c); Array.Resize(ref Fl, c);
        }
    }

    public static uint Unix(long ft)
    {
        long s = ft / 10000000 - 11644473600L;
        return s < 0 ? 0 : s > uint.MaxValue ? uint.MaxValue : (uint)s;
    }

    public static Tree Scan(string root, Action<long, long> progress)
    {
        int threads = Math.Max(4, Environment.ProcessorCount);
        ConcurrentBag<Dir> work = new ConcurrentBag<Dir>();
        Part[] parts = new Part[threads];
        int next = 1; int pending = 1; long bytes = 0;
        work.Add(new Dir { Path = root.TrimEnd('\\'), Id = 0 });
        Thread[] ts = new Thread[threads];
        for (int t = 0; t < threads; t++)
        {
            Part p = parts[t] = new Part();
            ts[t] = new Thread(delegate()
            {
                byte* buf = (byte*)Marshal.AllocHGlobal(1 << 17);
                int idle = 0;
                while (Volatile.Read(ref pending) > 0)
                {
                    Dir d;
                    if (!work.TryTake(out d)) { if (++idle > 50) Thread.Sleep(1); else Thread.Yield(); continue; }
                    idle = 0;
                    List(d, p, buf, work, ref next, ref pending, ref bytes);
                    Interlocked.Decrement(ref pending);
                }
                Marshal.FreeHGlobal((IntPtr)buf);
            }, 1 << 20);
            ts[t].IsBackground = true; ts[t].Start();
        }
        foreach (Thread t in ts) while (!t.Join(100)) if (progress != null) progress(Volatile.Read(ref next), Interlocked.Read(ref bytes));

        int n = next; Tree tr = Tree.Make(n + 1); tr.N = n; tr.Root = root;
        int chars = 0; int[] off = new int[threads];
        for (int t = 0; t < threads; t++) { off[t] = chars; chars += parts[t].C; }
        tr.Names = new char[chars + 64];
        ulong[] fid = new ulong[n]; int[] ids = new int[n];
        tr.Flags[0] = Tree.DIR; tr.Parent[0] = -1;
        System.Threading.Tasks.Parallel.For(0, threads, delegate(int t)
        {
            Part p = parts[t]; Array.Copy(p.Ch, 0, tr.Names, off[t], p.C);
            for (int i = 0; i < p.N; i++)
            {
                int id = p.Id[i];
                tr.Parent[id] = p.Par[i]; tr.NameOff[id] = p.NOff[i] + off[t]; tr.NameLen[id] = p.NLen[i];
                tr.Alloc[id] = p.Al[i]; tr.Logical[id] = p.Lo[i]; tr.Time[id] = p.Tm[i]; tr.Flags[id] = p.Fl[i];
                fid[id] = p.Fid[i]; ids[id] = id;
            }
        });
        for (int t = 0; t < threads; t++) foreach (int d in parts[t].Denied) tr.Flags[d] |= Tree.DENIED;

        // One file with several names (hard links) takes space once. Same id twice = same file.
        Array.Sort(fid, ids);
        for (int i = 1; i < n; i++)
            if (fid[i] == fid[i - 1] && fid[i] != 0)
            {
                tr.Flags[ids[i]] |= Tree.SHARED; tr.Flags[ids[i - 1]] |= Tree.SHARED;
                // keep whichever is non-zero moving along the run
                long a = Math.Max(tr.Alloc[ids[i]], tr.Alloc[ids[i - 1]]), l = Math.Max(tr.Logical[ids[i]], tr.Logical[ids[i - 1]]);
                tr.Alloc[ids[i - 1]] = 0; tr.Logical[ids[i - 1]] = 0; tr.Alloc[ids[i]] = a; tr.Logical[ids[i]] = l;
            }
        return tr;
    }

    static void List(Dir d, Part p, byte* buf, ConcurrentBag<Dir> work, ref int next, ref int pending, ref long bytes)
    {
        IntPtr h = CreateFileW("\\\\?\\" + d.Path + "\\", 1, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (h == new IntPtr(-1)) { p.Denied.Add(d.Id); return; }
        long sum = 0; int cls = 11;
        while (GetFileInformationByHandleEx(h, cls, buf, 1 << 17))
        {
            cls = 10;
            byte* e = buf;
            while (true)
            {
                uint nx = *(uint*)e; uint attr = *(uint*)(e + 56); int nl = (int)(*(uint*)(e + 60) >> 1);
                char* nm = (char*)(e + 104);
                if (!(nm[0] == '.' && (nl == 1 || (nl == 2 && nm[1] == '.'))))
                {
                    if (p.N == p.Id.Length) p.Grow();
                    if (p.C + nl > p.Ch.Length) Array.Resize(ref p.Ch, p.Ch.Length * 2);
                    int i = p.N++; int id = Interlocked.Increment(ref next) - 1;
                    fixed (char* c = &p.Ch[p.C]) for (int k = 0; k < nl; k++) c[k] = nm[k];
                    bool dir = (attr & 0x10) != 0; uint tag = (attr & 0x400) != 0 ? *(uint*)(e + 64) : 0;
                    bool link = (tag & 0x20000000) != 0;     // junction or symlink: never followed
                    byte fl = dir ? Tree.DIR : (byte)0;
                    if (link) fl |= Tree.LINK;
                    if ((attr & 0x441000) != 0 && !link && (attr & 0x400000) != 0) fl |= Tree.CLOUD;
                    long al = dir ? 0 : *(long*)(e + 48), lo = dir ? 0 : *(long*)(e + 40);
                    p.Id[i] = id; p.Par[i] = d.Id; p.NOff[i] = p.C; p.NLen[i] = (ushort)nl; p.Tm[i] = Unix(*(long*)(e + 24));
                    p.Fid[i] = dir ? 0 : *(ulong*)(e + 96);
                    p.C += nl;
                    if (dir && !link) { Interlocked.Increment(ref pending); work.Add(new Dir { Path = d.Path + "\\" + new string(nm, 0, nl), Id = id }); }
                    else if (!dir && al == 0 && lo > 4096 && (fl & (Tree.CLOUD | Tree.LINK)) == 0)
                    {   // Windows-compressed files report nothing here; ask properly.
                        uint hi; uint l = GetCompressedFileSizeW("\\\\?\\" + d.Path + "\\" + new string(nm, 0, nl), out hi);
                        if (l != 0xFFFFFFFF) al = ((long)hi << 32) | l;
                    }
                    p.Al[i] = al; p.Lo[i] = lo; p.Fl[i] = fl; sum += al;
                }
                if (nx == 0) break;
                e += nx;
            }
        }
        int err = Marshal.GetLastWin32Error();
        if (cls == 11 && err != 18 && err != 2) p.Denied.Add(d.Id);
        CloseHandle(h);
        Interlocked.Add(ref bytes, sum);
    }
}
