using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

// Drives the real window far outside the screen and writes what it shows as PNG files.
// tools\shots.ps1 builds and runs it to make the README images from the demo drive.
public static class Shots
{
    static Application app; static Shell w; static string dir; static System.Windows.Shapes.Path cursor; static double cx = 600, cy = 640;

    [STAThread]
    static void Main(string[] a)
    {
        try { Run(a); } catch (Exception x) { Console.Error.WriteLine(x); Environment.ExitCode = 1; }
        Environment.Exit(Environment.ExitCode);
    }

    static void Run(string[] a)
    {
        dir = a[1]; Directory.CreateDirectory(dir); Demo.On = a[0] != "time"; app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Program.UseData(dir, "C:\\"); Program.Begin();
        if (a[0] == "look") Look();
        else if (a[0] == "time") Time();
        else if (a[0] == "map") { Open(1360, 800); Click(Cat("uninstall")); Wait(300); Png("map.png", 1.5); }
        else if (a[0] == "social") Social(a[2]);
        else { Open(1200, 700); Cursor(); if (a[0] == "demo") PlayDemo(); else if (a[0] == "explore") PlayExplore(); else PlayAssistant(); }
    }

    // ---------------------------------------------------------------- the window
    static void Open(double width, double height)
    {
        w = new Shell { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false };
        w.Show(); DateTime t = DateTime.UtcNow; while (Program.phase != "ready" && (DateTime.UtcNow - t).TotalSeconds < 20) Wait(50);
        w.Tick(); Wait(900);
    }
    static void Wait(int ms)
    {
        DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
    }
    static void Png(string name, double scale)
    {
        FrameworkElement ui = (FrameworkElement)w.Content; ui.UpdateLayout(); Save(ui, name, ui.ActualWidth, ui.ActualHeight, scale);
    }
    static void Save(Visual v, string name, double width, double height, double scale)
    {
        RenderTargetBitmap b = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(v);
        PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(System.IO.Path.Combine(dir, name))) e.Save(f);
    }
    static T Get<T>(string n) where T : class { return (T)((FrameworkElement)w.Content).FindName(n); }
    static Map TheMap { get { return Get<Grid>("Stage").Children.OfType<Map>().First(); } }

    // ---------------------------------------------------------------- finding and clicking things
    static string Words(DependencyObject d) { return string.Join(" ", d.Under<TextBlock>().Select(delegate(TextBlock t) { return t.Text; })); }
    static Button Cat(string v) { return w.Under<Button>().First(delegate(Button b) { return (b.Tag as string) == "cat " + v; }); }
    static ButtonBase Button(string text) { return w.Under<ButtonBase>().First(delegate(ButtonBase b) { return b.IsVisible && Words(b).StartsWith(text); }); }
    static ButtonBase Inspector(string text) { return Get<WrapPanel>("InspButtons").Children.OfType<ButtonBase>().First(delegate(ButtonBase b) { return Words(b).StartsWith(text); }); }
    static Border Row(string text) { return w.Under<Border>().First(delegate(Border b) { return b.Tag is Item && b.IsVisible && Words(b).Contains(text); }); }
    static CheckBox Box(string text) { return Row(text).Under<CheckBox>().First(); }
    static void Click(UIElement e)
    {
        ToggleButton t = e as ToggleButton; if (t != null) t.IsChecked = e is RadioButton || t.IsChecked != true;
        if (e is ButtonBase) e.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        else e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    }
    static int Tile(string name) { return TheMap.Blocks.FindIndex(delegate(Block b) { return b.Name == name; }); }

    // How long the window takes with a real scan: put a copy of data\last.snap in the output folder first.
    static void Time()
    {
        Open(1500, 940); System.Diagnostics.Stopwatch s = new System.Diagnostics.Stopwatch();
        foreach (string step in new string[] { "draw", "open", "back", "largest", "find" })
        {
            s.Restart(); if (step == "draw") TheMap.Draw(); else if (step == "open") w.Open(TheMap.Blocks[1].Id, null); else if (step == "back") w.Open(0, null); else if (step == "largest") w.ShowTab("top"); else Get<TextBox>("Find").Text = "cache";
            if (step == "find") Wait(200); w.UpdateLayout(); Console.WriteLine(step + " " + s.ElapsedMilliseconds + " ms, " + TheMap.Blocks.Count + " blocks");
        }
        Wait(3000); System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess(); Console.WriteLine("memory " + p.PrivateMemorySize64 / 1048576 + " MB, of which " + GC.GetTotalMemory(true) / 1048576 + " MB for the scan and window");
    }

    // ---------------------------------------------------------------- every state, to check by eye
    static void Look()
    {
        Open(1360, 800); Png("01-tips.png", 1.25);
        Click(Cat("review")); Wait(200); Click(Row("")); Wait(400); Png("02-review.png", 1.25);
        Click(Cat("uninstall")); Wait(200); Click(Row("")); Wait(400); Png("03-apps.png", 1.25);
        Click(Button("Largest")); Wait(300); Png("04-largest.png", 1.25);
        Click(Button("Age")); Wait(200); Png("05-age.png", 1.25);
        Click(Button("Type")); Wait(200); Png("06-type.png", 1.25); Click(Button("Suggestions"));
        TheMap.Hover = Tile("Alex"); w.Clicked(Tile("Alex"), 2, MouseButton.Left); Wait(60); Png("07-zooming.png", 1.25); Wait(500); Png("08-zoomed.png", 1.25);
        Get<TextBox>("Find").Text = "cache"; Wait(500); Png("09-find.png", 1.25); Get<TextBox>("Find").Text = ""; Wait(400);
        Click(Cat("safe")); Wait(200); Click(Button("Tick all")); Wait(400); Png("10-marked.png", 1.25);
        Click(Button("Review and delete")); Wait(300); Png("11-sheet.png", 1.25);
        Click(Button("Delete permanently")); Wait(300); Png("12-forever.png", 1.25);
        Click(Button("Move to the")); Wait(200); Click(Button("Move ")); Wait(250); Png("13-working.png", 1.25); Wait(6000); Png("14-done.png", 1.25);
        Click(Button("Done")); Wait(300); Click(Button("Rescan")); Wait(500); Png("15-scanning.png", 1.25); Wait(4000); w.Width = 900; w.Height = 560; Wait(600); Png("16-small.png", 1.25);
    }

    // ---------------------------------------------------------------- the loops in the README
    static void Cursor()
    {
        FrameworkElement ui = (FrameworkElement)w.Content; cursor = new System.Windows.Shapes.Path { Data = Geometry.Parse("M3,2 L17,11 L10.5,12.2 L7,18 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.3 };
        Canvas c = new Canvas { IsHitTestVisible = false }; Panel.SetZIndex(c, 99); Grid.SetRowSpan(c, 2); c.Children.Add(cursor); ((Grid)ui).Children.Add(c); Canvas.SetLeft(cursor, cx); Canvas.SetTop(cursor, cy);
    }
    static int frame; static DispatcherTimer film; static DateTime began; static List<string> times = new List<string>();
    static void Record()
    {
        began = DateTime.UtcNow; film = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(66) };
        film.Tick += delegate { times.Add((DateTime.UtcNow - began).TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)); Png(frame++.ToString("0000") + ".png", 1); }; film.Start();
    }
    static void Cut()
    {
        film.Stop(); List<string> l = new List<string>(); System.Globalization.CultureInfo en = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < frame; i++) { l.Add("file '" + i.ToString("0000") + ".png'"); l.Add("duration " + (i + 1 < frame ? double.Parse(times[i + 1], en) - double.Parse(times[i], en) : .07).ToString("0.000", en)); }
        File.WriteAllLines(System.IO.Path.Combine(dir, "list.txt"), l);
    }
    static void Move(double x, double y)
    {
        double sx = cx, sy = cy; DateTime t = DateTime.UtcNow;
        while (true) { double p = Math.Min(1, (DateTime.UtcNow - t).TotalMilliseconds / 500), e = p < .5 ? 2 * p * p : 1 - Math.Pow(-2 * p + 2, 2) / 2; cx = sx + (x - sx) * e; cy = sy + (y - sy) * e; Canvas.SetLeft(cursor, cx); Canvas.SetTop(cursor, cy); if (p >= 1) break; Wait(15); }
        Wait(150);
    }
    static void Go(UIElement e, int pause) { Point p = e.TranslatePoint(new Point(e.RenderSize.Width / 2, e.RenderSize.Height / 2), (UIElement)w.Content); Move(p.X, p.Y); Click(e); Wait(pause); }
    static void GoTile(string name, int clicks, int pause)
    {
        int i = Tile(name); Block b = TheMap.Blocks[i]; Point p = TheMap.TranslatePoint(new Point(b.X + b.W * .45, b.Y + 9), (UIElement)w.Content); Move(p.X, p.Y); TheMap.Hover = i; w.Clicked(i, 1, MouseButton.Left); if (clicks > 1) w.Clicked(i, 2, MouseButton.Left); Wait(pause);
    }

    static void PlayDemo()
    {
        w.Category("uninstall"); Wait(300); Record(); Wait(900);
        GoTile("Starfall Odyssey", 1, 1300); Go(Inspector("Uninstall"), 4300); w.Select(0);
        Go(Cat("safe"), 700); Go(Button("Tick all"), 1300); Go(Button("Review and delete"), 1400);
        Go(Button("Delete permanently"), 400); Go(Button("I understand"), 400); Go(Button("Delete "), 6200); Go(Button("Done"), 2600); Cut();
    }
    static void PlayExplore()
    {
        w.Category(""); Wait(300); Record(); Wait(900);
        GoTile("AppData", 2, 1500); GoTile("Docker", 1, 1200); Go(Get<StackPanel>("Crumbs").Children[0], 900); Go(Button("Age"), 1700); Go(Button("Type"), 1700);
        Go(Button("Largest"), 1000); Go(w.Under<Border>().Where(delegate(Border b) { return b.Tag is Item; }).ElementAt(2), 1500); Go(Button("Suggestions"), 1300); Cut();
    }
    static void PlayAssistant()
    {
        string a = "C:\\Users\\Alex\\"; w.Category("review"); Wait(300); Record(); Wait(900);
        Program.Suggest(a + "Videos\\Screen recordings", "review", "22 screen recordings", "Unedited recordings from two months ago, about 450 MB each."); Wait(1600);
        Program.Suggest(a + "Downloads\\iceland-footage-backup.zip", "review", "Backup of footage you still have", "The same clips are in Videos\\Iceland trip."); Wait(1600);
        Program.Suggest(a + "code\\old-portfolio", "review", "Project untouched for over a year", "Almost all of it is node_modules. If it is on GitHub, clone it again."); Wait(1600);
        Go(Row("22 screen"), 1700); Go(Inspector("Mark for deletion"), 1300); Go(Get<Button>("InspClose"), 1800); Cut();
    }

    // The picture link previews show: the map with the name beside it.
    static void Social(string map)
    {
        Func<string, BitmapImage> load = delegate(string f) { BitmapImage i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.UriSource = new Uri(System.IO.Path.GetFullPath(f)); i.EndInit(); return i; };
        Canvas c = new Canvas { Width = 1280, Height = 640, Background = Map.Paint("#141516"), ClipToBounds = true };
        Border shot = new Border { Width = 1080, Height = 635, CornerRadius = new CornerRadius(12), BorderBrush = Map.Paint("#303336"), BorderThickness = new Thickness(1), Background = new ImageBrush(load(map)) { Stretch = Stretch.UniformToFill } }; Canvas.SetLeft(shot, 560); Canvas.SetTop(shot, 96); c.Children.Add(shot);
        StackPanel s = new StackPanel { Width = 440 }; Canvas.SetLeft(s, 72); Canvas.SetTop(s, 150); c.Children.Add(s);
        s.Children.Add(new Image { Source = load("ui\\icon.png"), Width = 104, HorizontalAlignment = HorizontalAlignment.Left });
        s.Children.Add(new TextBlock { Text = "Offheft", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeight = FontWeights.SemiBold, FontSize = 76, Foreground = Map.Paint("#efefef"), Margin = new Thickness(0, 12, 0, 0) });
        s.Children.Add(new TextBlock { Text = "See what’s weighing your Windows drive down, and take it off.", TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Segoe UI"), FontSize = 30, LineHeight = 40, Foreground = Map.Paint("#b9bcc0"), Margin = new Thickness(0, 6, 0, 0) });
        RenderOptions.SetBitmapScalingMode(c, BitmapScalingMode.HighQuality); c.Measure(new Size(1280, 640)); c.Arrange(new Rect(0, 0, 1280, 640)); Save(c, "social.png", 1280, 640, 1);
    }
}
