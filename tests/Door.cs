using System;
using System.Collections.Generic;
using System.Threading;

// Only in the test build: Offheft with a way to delete from outside, over standard input.
// The released program has none, so tests\run.ps1 compiles this file in and talks to it.
public static class Door
{
    [STAThread]
    static void Main(string[] a)
    {
        Thread t = new Thread(delegate()
        {
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                List<string> p = new List<string>(line.Split('|')); string what = p[0]; p.RemoveAt(0);
                try
                {
                    if (what == "bin size") { Console.WriteLine(Remover.BinCapacity(Program.root)); continue; }
                    Program.StartDelete(p, what == "permanent"); Console.WriteLine("ok");
                }
                catch (Exception x) { Console.WriteLine(x.Message); }
            }
        });
        t.IsBackground = true; t.Start(); Program.Main(a);
    }
}
