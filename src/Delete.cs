using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

public static class Remover
{
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRename(uint f, IntPtr i, IntPtr n);
        [PreserveSig] int PostRename(uint f, IntPtr i, IntPtr n, int hr, IntPtr o);
        [PreserveSig] int PreMove(uint f, IntPtr i, IntPtr d, IntPtr n);
        [PreserveSig] int PostMove(uint f, IntPtr i, IntPtr d, IntPtr n, int hr, IntPtr o);
        [PreserveSig] int PreCopy(uint f, IntPtr i, IntPtr d, IntPtr n);
        [PreserveSig] int PostCopy(uint f, IntPtr i, IntPtr d, IntPtr n, int hr, IntPtr o);
        [PreserveSig] int PreDelete(uint f, IntPtr i);
        [PreserveSig] int PostDelete(uint f, IntPtr i, int hr, IntPtr o);
        [PreserveSig] int PreNew(uint f, IntPtr d, IntPtr n);
        [PreserveSig] int PostNew(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int hr, IntPtr o);
        [PreserveSig] int UpdateProgress(uint t, uint s);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        uint Advise(ISink s);
        void Unadvise(uint c);
        void SetOperationFlags(uint f);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
        void SetProgressDialog(IntPtr d);
        void SetProperties(IntPtr p);
        void SetOwnerWindow(IntPtr h);
        void ApplyPropertiesToItem(IShellItem i);
        void ApplyPropertiesToItems(IntPtr i);
        void RenameItem(IShellItem i, IntPtr n, IntPtr s);
        void RenameItems(IntPtr i, IntPtr n);
        void MoveItem(IShellItem i, IShellItem d, IntPtr n, IntPtr s);
        void MoveItems(IntPtr i, IShellItem d);
        void CopyItem(IShellItem i, IShellItem d, IntPtr n, IntPtr s);
        void CopyItems(IntPtr i, IShellItem d);
        void DeleteItem(IShellItem i, ISink s);
        void DeleteItems(IntPtr i);
        void NewItem(IShellItem d, uint a, IntPtr n, IntPtr t, IntPtr s);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }
    [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] class FileOperation { }

    [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int cb; public long Size, Items; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    struct FindData
    {
        public uint Attr; public long C, A, W; public uint SizeHi, SizeLo, Tag, R1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string p, IntPtr b, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem i);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string r, ref BinInfo i);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr h, string r, uint f);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPointW(string m, System.Text.StringBuilder s, int n);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string p);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectoryW(string p);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string p);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetFileAttributesW(string p, uint a);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string p, out FindData d);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out FindData d);
    [DllImport("kernel32")] static extern bool FindClose(IntPtr h);

    // Refuses the delete if Windows would erase the item instead of putting it in the bin.
    sealed class Sink : ISink
    {
        public bool Refused; public int Hr;
        public int StartOperations() { return 0; }
        public int FinishOperations(int hr) { return 0; }
        public int PreRename(uint f, IntPtr i, IntPtr n) { return 0; }
        public int PostRename(uint f, IntPtr i, IntPtr n, int hr, IntPtr o) { return 0; }
        public int PreMove(uint f, IntPtr i, IntPtr d, IntPtr n) { return 0; }
        public int PostMove(uint f, IntPtr i, IntPtr d, IntPtr n, int hr, IntPtr o) { return 0; }
        public int PreCopy(uint f, IntPtr i, IntPtr d, IntPtr n) { return 0; }
        public int PostCopy(uint f, IntPtr i, IntPtr d, IntPtr n, int hr, IntPtr o) { return 0; }
        public int PreDelete(uint f, IntPtr i)
        {
            if ((f & 0x80) != 0) return 0;                         // TSF_DELETE_RECYCLE_IF_POSSIBLE
            Refused = true; return unchecked((int)0x80004004);
        }
        public int PostDelete(uint f, IntPtr i, int hr, IntPtr o) { if (hr < 0) Hr = hr; return 0; }
        public int PreNew(uint f, IntPtr d, IntPtr n) { return 0; }
        public int PostNew(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int hr, IntPtr o) { return 0; }
        public int UpdateProgress(uint t, uint s) { return 0; }
        public int ResetTimer() { return 0; }
        public int PauseTimer() { return 0; }
        public int ResumeTimer() { return 0; }
    }

    public static long BinSize(string root)
    {
        BinInfo b = new BinInfo(); b.cb = Marshal.SizeOf(typeof(BinInfo));
        return SHQueryRecycleBinW(root, ref b) == 0 ? b.Size : 0;
    }

    // How much the bin holds before Windows starts throwing out its oldest items. 0 = switched off, -1 = unknown.
    public static long BinCapacity(string root)
    {
        try
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder(64);
            if (!GetVolumeNameForVolumeMountPointW(root, s, 64)) return -1;
            string g = s.ToString(); g = g.Substring(g.IndexOf('{')).TrimEnd('\\');
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\BitBucket\\Volume\\" + g))
            {
                if (k == null) return -1;
                if (Convert.ToInt32(k.GetValue("NukeOnDelete", 0)) != 0) return 0;
                object m = k.GetValue("MaxCapacity");
                return m == null ? -1 : (long)(uint)Convert.ToInt32(m) << 20;
            }
        }
        catch { return -1; }
    }

    public static bool EmptyBin(string root) { return SHEmptyRecycleBinW(IntPtr.Zero, root, 0) == 0; }   // Windows asks for confirmation itself

    public static bool Exists(string p)
    {
        if (GetFileAttributesW("\\\\?\\" + p) != 0xFFFFFFFF) return true;
        int e = Marshal.GetLastWin32Error();
        return e != 2 && e != 3;
    }

    // Needs an STA thread. Returns null on success, else why not.
    public static string Recycle(string path, long size, string root)
    {
        if (Demo.On) throw new InvalidOperationException("demo");
        long cap = BinCapacity(root);
        if (cap == 0) return "The Recycle Bin is switched off for this drive, so this would be permanent. Skipped.";
        if (cap > 0 && size + BinSize(root) > cap)
            return "Does not fit in the Recycle Bin (it holds " + (cap >> 30) + " GB). Empty the bin first, or delete this one permanently.";
        Sink s = new Sink(); IFileOperation op = null;
        try
        {
            IShellItem i; SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out i);
            op = (IFileOperation)new FileOperation();
            op.SetOperationFlags(0x40 | 0x10 | 0x4 | 0x400 | 0x80000);   // undo, no prompts, silent, recycle on delete
            op.DeleteItem(i, s);
            int hr = op.PerformOperations();
            if (s.Refused) return "Windows would not put this in the Recycle Bin, so it was left alone.";
            return Exists(path) ? Why(s.Hr != 0 ? s.Hr : hr) : null;
        }
        catch (Exception x) { return x.Message; }
        finally { if (op != null) Marshal.FinalReleaseComObject(op); }
    }

    static string Why(int hr)
    {
        uint h = (uint)hr;
        if (h == 0x80070020 || h == 0x80270027) return "In use by a running program. Close it and try again.";
        if (h == 0x80070005 || h == 0x80270021 || h == 0x80270022) return "Windows denied access, or a program is using it.";
        return "Windows could not move it to the Recycle Bin (it may be in use).";
    }

    // Permanent. Links are removed, never followed.
    public static string Erase(string path)
    {
        if (Demo.On) throw new InvalidOperationException("demo");
        int fails = 0, err = 0; Rec("\\\\?\\" + path, ref fails, ref err);
        if (fails == 0) return null;
        string why = err == 32 ? "in use by a running program" : err == 5 ? "access denied or in use" : new Win32Exception(err).Message;
        return fails + (fails == 1 ? " item" : " items") + " could not be deleted (" + why + ").";
    }

    static void Rec(string p, ref int fails, ref int err)
    {
        uint a = GetFileAttributesW(p);
        if (a == 0xFFFFFFFF) { int e = Marshal.GetLastWin32Error(); if (e != 2 && e != 3) { fails++; err = e; } return; }
        if ((a & 1) != 0) SetFileAttributesW(p, a & ~1u);
        if ((a & 0x10) == 0) { if (!DeleteFileW(p)) { err = Marshal.GetLastWin32Error(); fails++; } return; }
        int before = fails;
        if ((a & 0x400) == 0)
        {
            List<string> names = new List<string>(); FindData d; IntPtr h = FindFirstFileW(p + "\\*", out d);
            if (h != new IntPtr(-1))
            {
                do { if (d.Name != "." && d.Name != "..") names.Add(d.Name); } while (FindNextFileW(h, out d));
                FindClose(h);
            }
            foreach (string n in names) Rec(p + "\\" + n, ref fails, ref err);
        }
        if (fails == before && !RemoveDirectoryW(p)) { err = Marshal.GetLastWin32Error(); fails++; }
    }
}
