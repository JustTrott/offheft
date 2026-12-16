using System;
using System.Collections.Generic;

// Offheft.exe --demo: a made-up drive, for trying the app and for screenshots. Nothing here touches the real disk.
public static class Demo
{
    public static bool On;
    public const long Size = 512L << 30;
    public static long Free, Bin;
    public const string User = "C:\\Users\\Alex";
    static readonly HashSet<string> removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // folder | GB | files | days since last change | file name pattern
    const string Spec = @"
Windows\WinSxS|11.8|5200|40|component#.dll
Windows\System32\DriverStore\FileRepository|6.1|900|60|driver#.sys
Windows\System32|3.2|1600|12|system#.dll
Windows\SoftwareDistribution\Download|2.4|40|3|update#.cab
Windows\Installer|2.9|120|90|setup#.msi
Program Files\Starfall Odyssey\Content\Paks|74.5|46|143|chunk#.pak
Program Files\Starfall Odyssey\Content\Movies|14.2|60|143|cutscene#.mp4
Program Files\Starfall Odyssey\Binaries|1.1|90|143|game#.dll
Program Files\Northlight Studio|5.8|2100|9|module#.dll
Program Files\Blender Foundation|1.4|800|35|lib#.dll
Program Files (x86)\Steam\steamapps\common\Kart Kingdom\data|28.6|320|71|track#.bundle
Program Files (x86)\Steam\steamapps\common\Deepwater|12.3|210|6|level#.pak
Program Files (x86)\Steam\steamapps\common\Tiny Farm|2.2|340|210|farm#.assets
Program Files (x86)\Steam\bin|0.5|110|4|steam#.dll
ProgramData\PeripheralHub\cache|1.6|30|20|firmware#.bin
ProgramData\Package Cache|1.2|40|80|package#.msi
ProgramData\Microsoft\Windows Defender|0.8|200|1|definitions#.vdm
Users\Alex\Videos\Iceland trip\Raw footage|46.0|38|410|GX01#.MP4
Users\Alex\Videos\Iceland trip\Exports|6.4|4|395|iceland-v#.mov
Users\Alex\Videos\Screen recordings|9.7|22|55|recording-#.mkv
Users\Alex\Pictures\2023|8.8|1900|600|IMG_#.CR2
Users\Alex\Pictures\2024|7.1|1500|420|IMG_#.CR2
Users\Alex\Pictures\2025|5.3|1200|170|IMG_#.JPG
Users\Alex\Documents|1.9|620|2|document#.pdf
Users\Alex\Music|4.4|700|300|track#.flac
Users\Alex\code\shop-frontend\src|0.2|300|5|component#.tsx
Users\Alex\code\shop-frontend\node_modules|1.9|5200|48|index#.js
Users\Alex\code\old-portfolio\node_modules|1.2|3600|520|index#.js
Users\Alex\code\weather-cli\target|3.7|900|130|libcore#.rlib
Users\Alex\code\image-model\.venv\Lib|4.6|2400|95|tensor#.dll
Users\Alex\code\image-model\data|5.2|400|95|sample#.png
Users\Alex\.cache\huggingface\hub|11.4|14|88|model#.safetensors
Users\Alex\AppData\Local\Docker\wsl\disk|0.0|1|1|docker-note#.txt
Users\Alex\AppData\Local\Google\Chrome\User Data\Default\Cache|1.4|1800|0|f_#
Users\Alex\AppData\Local\Google\Chrome\User Data\Default\Code Cache|0.7|600|0|js#
Users\Alex\AppData\Local\Google\Chrome\User Data\Default|1.1|180|0|Profile#.db
Users\Alex\AppData\Local\NVIDIA\DXCache|2.1|70|2|shader#.nvph
Users\Alex\AppData\Local\CrashDumps|1.3|6|64|app#.dmp
Users\Alex\AppData\Local\Temp\installer-5f2c|2.8|20|33|payload#.cab
Users\Alex\AppData\Local\npm-cache|1.7|2600|48|content#
Users\Alex\AppData\Local\pip\cache|2.4|500|95|wheel#.whl
Users\Alex\AppData\Roaming\Chatter\Cache|0.9|700|0|f_#
Users\Alex\AppData\Roaming\Chatter|0.5|90|0|chatter#.dll
";
    static readonly object[][] Singles = new object[][]
    {
        new object[] { "pagefile.sys", 9.0, 0 }, new object[] { "hiberfil.sys", 12.6, 3 }, new object[] { "swapfile.sys", 0.02, 0 },
        new object[] { "Users\\Alex\\code\\shop-frontend\\package.json", 0.0, 5 }, new object[] { "Users\\Alex\\code\\old-portfolio\\package.json", 0.0, 520 },
        new object[] { "Users\\Alex\\code\\weather-cli\\Cargo.toml", 0.0, 130 }, new object[] { "Users\\Alex\\code\\image-model\\.venv\\pyvenv.cfg", 0.0, 95 },
        new object[] { "Users\\Alex\\AppData\\Local\\Docker\\wsl\\disk\\docker_data.vhdx", 23.5, 1 },
        new object[] { "Users\\Alex\\Downloads\\ubuntu-24.04-desktop-amd64.iso", 5.8, 240 }, new object[] { "Users\\Alex\\Downloads\\StudioSuite_Setup.exe", 3.1, 160 },
        new object[] { "Users\\Alex\\Downloads\\iceland-footage-backup.zip", 8.9, 400 }, new object[] { "Users\\Alex\\Downloads\\fonts-pack.zip", 0.4, 90 },
        new object[] { "Users\\Alex\\Downloads\\VideoTool-installer.msi", 0.6, 75 },
    };

    static readonly object[][] Programs = new object[][]
    {
        new object[] { "Starfall Odyssey", "Program Files\\Starfall Odyssey", "" }, new object[] { "Northlight Studio", "Program Files\\Northlight Studio", "" },
        new object[] { "Blender", "Program Files\\Blender Foundation", "" }, new object[] { "Steam", "Program Files (x86)\\Steam", "" },
        new object[] { "Kart Kingdom", "Program Files (x86)\\Steam\\steamapps\\common\\Kart Kingdom", "Steam App 1" },
        new object[] { "Deepwater", "Program Files (x86)\\Steam\\steamapps\\common\\Deepwater", "Steam App 2" },
        new object[] { "Tiny Farm", "Program Files (x86)\\Steam\\steamapps\\common\\Tiny Farm", "Steam App 3" },
    };
    public static List<App> Apps()
    {
        List<App> l = new List<App>();
        foreach (object[] p in Programs) l.Add(new App { Key = "demo\\" + (p[2].Equals("") ? p[0] : p[2]), Name = (string)p[0], Where = "C:\\" + p[1], Command = "" });
        return l;
    }
    public static Dictionary<string, long> Played()
    {
        long now = Unix(0); Dictionary<string, long> d = new Dictionary<string, long>();
        d["Steam App 1"] = now - 71L * 86400; d["Steam App 2"] = now - 6L * 86400; d["Steam App 3"] = now - 210L * 86400; return d;
    }

    public static void Remove(string path, long size, bool forever)
    {
        removed.Add(path); if (forever) Free += size; else Bin += size;
    }
    public static void EmptyBin() { Free += Bin; Bin = 0; }

    static uint Unix(int days) { return (uint)((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - days * 86400.0); }

    sealed class B { public List<int> Parent = new List<int>(); public List<string> Name = new List<string>(); public List<long> Size = new List<long>(); public List<uint> Time = new List<uint>(); public List<bool> Dir = new List<bool>(); public Dictionary<string, int> At = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); }
    static int Add(B b, int parent, string name, long size, uint time, bool dir)
    {
        b.Parent.Add(parent); b.Name.Add(name); b.Size.Add(size); b.Time.Add(time); b.Dir.Add(dir); return b.Name.Count - 1;
    }
    static int Folder(B b, string path)
    {
        int at; if (path == "") return 0; if (b.At.TryGetValue(path, out at)) return at;
        int cut = path.LastIndexOf('\\');
        return b.At[path] = Add(b, Folder(b, cut < 0 ? "" : path.Substring(0, cut)), path.Substring(cut + 1), 0, 0, true);
    }
    static bool Gone(string p) { foreach (string r in removed) if (p.Equals(r, StringComparison.OrdinalIgnoreCase) || p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) return true; return false; }

    public static Tree Make()
    {
        Random r = new Random(7); B b = new B(); Add(b, -1, "", 0, 0, true);
        foreach (string line in Spec.Split('\n'))
        {
            string[] c = line.Trim().Split('|'); if (c.Length < 5) continue;
            double gb = double.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture); int n = int.Parse(c[2]), days = int.Parse(c[3]);
            double[] w = new double[n]; double sum = 0; for (int i = 0; i < n; i++) sum += w[i] = Math.Pow(r.NextDouble(), 3) + 0.04;
            int f = Gone("C:\\" + c[0]) ? -1 : Folder(b, c[0]);
            for (int i = 0; i < n; i++)
            {
                long size = (long)(gb * (1L << 30) * w[i] / sum) & ~4095L; uint time = Unix(days + r.Next(0, days / 3 + 1));
                string name = c[4].Replace("#", (i + 1).ToString("000"));
                if (f >= 0 && !Gone("C:\\" + c[0] + "\\" + name)) Add(b, f, name, size, time, false);
            }
        }
        foreach (object[] s in Singles)
        {
            string p = (string)s[0]; if (Gone("C:\\" + p)) continue; int cut = p.LastIndexOf('\\');
            Add(b, Folder(b, cut < 0 ? "" : p.Substring(0, cut)), p.Substring(cut + 1), (long)((double)s[1] * (1L << 30)) & ~4095L, Unix((int)s[2]), false);
        }
        int k = b.Name.Count; Tree t = Tree.Make(k + 1); t.N = k; t.Root = "C:\\"; t.Mode = "demo";
        int chars = 0; foreach (string s in b.Name) chars += s.Length;
        t.Names = new char[chars + 64]; chars = 0; long used = 0;
        for (int i = 0; i < k; i++)
        {
            t.Parent[i] = b.Parent[i]; t.Alloc[i] = t.Logical[i] = b.Size[i]; t.Time[i] = b.Time[i]; t.Flags[i] = b.Dir[i] ? Tree.DIR : (byte)0;
            t.NameOff[i] = chars; t.NameLen[i] = (ushort)b.Name[i].Length; b.Name[i].CopyTo(0, t.Names, chars, b.Name[i].Length); chars += b.Name[i].Length; used += b.Size[i];
        }
        if (Free == 0) Free = Size - used - (7L << 30);                  // leaves a believable "System and unreadable" block
        return t;
    }
}
