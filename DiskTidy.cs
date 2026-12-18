// DiskTidy - a friendly cleaner for the Windows system drive.
// Built with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace DiskTidy
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--make-icon")
            {
                Art.WriteIco(args[1]);
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ReportCrash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportCrash(e.ExceptionObject as Exception);
            string shot = null; bool shotBig = false;
            if (args.Length == 2 && (args[0] == "--screenshot" || args[0] == "--screenshot-big"))
            {
                shot = args[1]; shotBig = args[0] == "--screenshot-big";
            }
            Application.Run(new MainForm(shot, shotBig));
            return 0;
        }

        static void ReportCrash(Exception ex)
        {
            string log = Path.Combine(Path.GetTempPath(), "DiskTidy-error.log");
            try { File.AppendAllText(log, DateTime.Now + "\r\n" + ex + "\r\n\r\n"); } catch { }
            MessageBox.Show("Sorry, DiskTidy hit an unexpected problem:\n\n" + (ex == null ? "unknown error" : ex.Message) +
                "\n\nDetails were saved to " + log, "DiskTidy", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ------------------------------------------------------------------ helpers
    static class Theme
    {
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color Header = Color.FromArgb(15, 23, 42);
        public static readonly Color HeaderSoft = Color.FromArgb(30, 41, 59);
        public static readonly Color Bg = Color.FromArgb(241, 245, 249);
        public static readonly Color Text = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Green = Color.FromArgb(21, 128, 61);
        public static readonly Color GreenSoft = Color.FromArgb(220, 252, 231);
        public static readonly Color Amber = Color.FromArgb(180, 83, 9);
        public static readonly Color AmberSoft = Color.FromArgb(254, 243, 199);
        public static readonly Color Red = Color.FromArgb(220, 38, 38);
        public static readonly Color Slate = Color.FromArgb(71, 85, 105);
        public static readonly Color SlateSoft = Color.FromArgb(226, 232, 240);
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static Font F(float size) { return new Font("Segoe UI", size); }
        public static Font Semi(float size) { return new Font("Segoe UI Semibold", size); }
    }

    static class Util
    {
        public static string Size(long b)
        {
            if (b < 0) return "-";
            if (b < 1024) return b + " B";
            double v = b; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00") + " " + u[i];
        }

        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        public static bool IsReparse(FileSystemInfo fi)
        {
            try { return (fi.Attributes & FileAttributes.ReparsePoint) != 0; } catch { return true; }
        }

        public static void OpenInExplorer(string path, bool select)
        {
            try
            {
                if (path.StartsWith("shell:")) Process.Start("explorer.exe", path);
                else if (select) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch { }
        }

        public static string Shorten(string p, int max)
        {
            if (p.Length <= max) return p;
            return p.Substring(0, 12) + "..." + p.Substring(p.Length - (max - 15));
        }
    }

    static class RecycleBin
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        public static long Size(string root)
        {
            var i = new SHQUERYRBINFO(); i.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
            return SHQueryRecycleBin(root, ref i) == 0 ? i.i64Size : 0;
        }

        public static CleanResult Empty(string root)
        {
            long before = Size(root);
            SHEmptyRecycleBin(IntPtr.Zero, root, 1 | 2 | 4); // no confirm, no progress, no sound
            long after = Size(root);
            var r = new CleanResult(); r.Freed = Math.Max(0, before - after); r.Deleted = r.Freed > 0 ? 1 : 0;
            return r;
        }
    }

    // ------------------------------------------------------------------ cleanup model
    enum Level { Safe, Review }

    class CleanResult { public long Freed; public int Deleted; public int Skipped; }

    class Category
    {
        public string Title, Description, OpenPath;
        public Level Level = Level.Safe;
        public bool DefaultOn = true, NeedsAdmin, RemoveRoot, IsBrowser;
        public bool Available = true;
        public List<string> Targets = new List<string>();
        public string Pattern = "*";
        public int MinAgeHours;
        public Func<long> SizeFn;
        public Func<CleanResult> CleanFn;
        public long Size = -1;
        public CategoryCard Card;

        public void AddIfExists(params string[] paths)
        {
            foreach (var p in paths)
                if ((Directory.Exists(p) || File.Exists(p)) && !Targets.Contains(p)) Targets.Add(p);
        }
    }

    static class Walker
    {
        public static IEnumerable<FileInfo> Files(string root, string pattern)
        {
            if (File.Exists(root))
            {
                FileInfo one = null;
                try { one = new FileInfo(root); } catch { }
                if (one != null) yield return one;
                yield break;
            }
            if (!Directory.Exists(root)) yield break;
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                FileInfo[] files = null; DirectoryInfo[] subs = null;
                try { files = d.GetFiles(pattern); } catch { }
                try { subs = d.GetDirectories(); } catch { }
                if (files != null) foreach (var f in files) yield return f;
                if (subs != null) foreach (var s in subs) if (!Util.IsReparse(s)) stack.Push(s);
            }
        }

        public static long Measure(Category c)
        {
            if (c.SizeFn != null) { try { return c.SizeFn(); } catch { return 0; } }
            long total = 0; DateTime cutoff = DateTime.Now.AddHours(-c.MinAgeHours);
            foreach (var t in c.Targets)
                foreach (var f in Files(t, c.Pattern))
                {
                    try
                    {
                        if (c.MinAgeHours > 0 && f.LastWriteTime > cutoff) continue;
                        total += f.Length;
                    }
                    catch { }
                }
            return total;
        }

        public static CleanResult Clean(Category c)
        {
            if (c.CleanFn != null) return c.CleanFn();
            var r = new CleanResult(); DateTime cutoff = DateTime.Now.AddHours(-c.MinAgeHours);
            foreach (var t in c.Targets)
            {
                foreach (var f in Files(t, c.Pattern))
                {
                    long len = 0;
                    try
                    {
                        if (c.MinAgeHours > 0 && f.LastWriteTime > cutoff) continue;
                        len = f.Length;
                        if ((f.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                            f.Attributes = FileAttributes.Normal;
                        f.Delete();
                        r.Freed += len; r.Deleted++;
                    }
                    catch { r.Skipped++; }
                }
                if (Directory.Exists(t)) RemoveEmptyDirs(t, c.RemoveRoot);
            }
            return r;
        }

        static void RemoveEmptyDirs(string dir, bool removeSelf)
        {
            try
            {
                var di = new DirectoryInfo(dir);
                foreach (var sub in di.GetDirectories())
                    if (!Util.IsReparse(sub)) RemoveEmptyDirs(sub.FullName, true);
                if (removeSelf && di.GetFileSystemInfos().Length == 0)
                {
                    di.Attributes = FileAttributes.Directory;
                    di.Delete();
                }
            }
            catch { }
        }
    }

    static class Catalog
    {
        public static List<Category> Build(bool admin, string driveRoot)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var list = new List<Category>();
            Category c;

            c = new Category();
            c.Title = "Recycle Bin";
            c.Description = "Files you already deleted in Windows. Emptying the bin removes them for good.";
            c.OpenPath = "shell:RecycleBinFolder";
            c.SizeFn = delegate { return RecycleBin.Size(driveRoot); };
            c.CleanFn = delegate { return RecycleBin.Empty(driveRoot); };
            list.Add(c);

            c = new Category();
            c.Title = "Temporary files";
            c.Description = "Leftovers from apps and installers, older than 24 hours. Files that are in use are skipped.";
            c.MinAgeHours = 24;
            c.AddIfExists(Path.GetTempPath().TrimEnd('\\'));
            c.OpenPath = Path.GetTempPath();
            list.Add(c);

            var trash = new List<string>();
            try { trash.AddRange(Directory.GetDirectories(driveRoot, ".Trash-*")); } catch { }
            if (trash.Count > 0)
            {
                c = new Category();
                c.Title = "Linux trash folders";
                c.Description = "Files deleted from Linux (dual boot or WSL) go to " +
                    string.Join(", ", trash.Select(t => Path.GetFileName(t)).ToArray()) + ". Windows never empties these.";
                c.RemoveRoot = true;
                c.Targets.AddRange(trash);
                c.OpenPath = trash[0];
                list.Add(c);
            }

            c = new Category();
            c.Title = "Graphics shader caches";
            c.Description = "NVIDIA, AMD and DirectX shader caches. They rebuild automatically; games may stutter briefly on their next launch.";
            c.AddIfExists(local + @"\NVIDIA\DXCache", local + @"\NVIDIA\GLCache", local + @"\NVIDIA\OptixCache",
                local + @"\AMD\DxCache", local + @"\AMD\DxcCache", local + @"\AMD\GLCache", local + @"\AMD\VkCache",
                local + @"\D3DSCache", local + @"\Intel\ShaderCache");
            if (c.Targets.Count > 0) { c.OpenPath = c.Targets[0]; list.Add(c); }

            c = new Category();
            c.Title = "Web browser caches";
            c.Description = "Cached pictures and scripts from Chrome, Edge, Brave, Vivaldi and Firefox. Logins, history and bookmarks are kept.";
            c.IsBrowser = true;
            foreach (var b in new[] { local + @"\Google\Chrome\User Data", local + @"\Microsoft\Edge\User Data",
                                      local + @"\BraveSoftware\Brave-Browser\User Data", local + @"\Vivaldi\User Data" })
            {
                if (!Directory.Exists(b)) continue;
                c.AddIfExists(b + @"\ShaderCache", b + @"\GrShaderCache", b + @"\GraphiteDawnCache");
                string[] profiles = new string[0];
                try { profiles = Directory.GetDirectories(b); } catch { }
                foreach (var p in profiles)
                {
                    string n = Path.GetFileName(p);
                    if (n == "Default" || n.StartsWith("Profile ") || n == "Guest Profile")
                        c.AddIfExists(p + @"\Cache", p + @"\Code Cache", p + @"\GPUCache", p + @"\DawnGraphiteCache", p + @"\DawnWebGPUCache");
                }
            }
            string ff = local + @"\Mozilla\Firefox\Profiles";
            if (Directory.Exists(ff))
            {
                try { foreach (var p in Directory.GetDirectories(ff)) c.AddIfExists(p + @"\cache2"); } catch { }
            }
            if (c.Targets.Count > 0) { c.OpenPath = null; list.Add(c); }

            c = new Category();
            c.Title = "Crash dumps & error reports";
            c.Description = "Memory dumps and reports saved when apps crashed. Only useful to developers for debugging.";
            c.AddIfExists(local + @"\CrashDumps", local + @"\Microsoft\Windows\WER\ReportArchive",
                local + @"\Microsoft\Windows\WER\ReportQueue", progData + @"\Microsoft\Windows\WER\ReportArchive",
                progData + @"\Microsoft\Windows\WER\ReportQueue");
            if (c.Targets.Count > 0) { c.OpenPath = c.Targets[0]; list.Add(c); }

            c = new Category();
            c.Title = "Thumbnail cache";
            c.Description = "Picture previews saved by File Explorer. Windows rebuilds them as you browse folders.";
            c.Pattern = "thumbcache_*.db";
            c.AddIfExists(local + @"\Microsoft\Windows\Explorer");
            if (c.Targets.Count > 0) { c.OpenPath = c.Targets[0]; list.Add(c); }

            c = new Category();
            c.Title = "Developer download caches";
            c.Description = "Package copies kept by npm, pip and Yarn. They are downloaded again only if a project needs them.";
            c.AddIfExists(local + @"\npm-cache", roaming + @"\npm-cache", local + @"\pip\Cache", local + @"\Yarn\Cache");
            if (c.Targets.Count > 0) { c.OpenPath = c.Targets[0]; list.Add(c); }

            c = new Category();
            c.Title = "Gradle & Android build caches";
            c.Description = "Gradle caches and downloaded Gradle versions. Your next Android or Flutter build will re-download them and be slower.";
            c.Level = Level.Review; c.DefaultOn = false;
            c.AddIfExists(user + @"\.gradle\caches", user + @"\.gradle\wrapper\dists", user + @"\.gradle\daemon");
            if (c.Targets.Count > 0) { c.OpenPath = user + @"\.gradle"; list.Add(c); }

            c = new Category();
            c.Title = "NuGet package cache";
            c.Description = "Packages downloaded for .NET projects. They come back on the next build.";
            c.Level = Level.Review; c.DefaultOn = false;
            c.AddIfExists(user + @"\.nuget\packages");
            if (c.Targets.Count > 0) { c.OpenPath = c.Targets[0]; list.Add(c); }

            c = new Category();
            c.Title = "Windows temporary files";
            c.Description = "System temp files older than 24 hours.";
            c.NeedsAdmin = true; c.MinAgeHours = 24;
            c.AddIfExists(win + @"\Temp");
            c.OpenPath = win + @"\Temp";
            list.Add(c);

            c = new Category();
            c.Title = "Windows Update leftovers";
            c.Description = "Update files Windows has already installed, plus the Delivery Optimization download cache.";
            c.NeedsAdmin = true;
            c.AddIfExists(win + @"\SoftwareDistribution\Download",
                win + @"\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache");
            c.OpenPath = win + @"\SoftwareDistribution\Download";
            list.Add(c);

            c = new Category();
            c.Title = "System crash dumps";
            c.Description = "Memory dumps Windows saved after blue screens or driver crashes.";
            c.NeedsAdmin = true;
            c.AddIfExists(win + @"\Minidump", win + @"\MEMORY.DMP", win + @"\LiveKernelReports");
            if (c.Targets.Count > 0) { c.OpenPath = win + @"\Minidump"; list.Add(c); }

            string hib = driveRoot + "hiberfil.sys";
            if (File.Exists(hib))
            {
                c = new Category();
                c.Title = "Hibernation file";
                c.Description = "Turns off Hibernate and Fast Startup to delete hiberfil.sys. Turn it back on anytime with: powercfg /h on";
                c.Level = Level.Review; c.DefaultOn = false; c.NeedsAdmin = true;
                c.SizeFn = delegate { try { return File.Exists(hib) ? new FileInfo(hib).Length : 0; } catch { return 0; } };
                c.CleanFn = delegate
                {
                    var r = new CleanResult();
                    long before = File.Exists(hib) ? new FileInfo(hib).Length : 0;
                    var psi = new ProcessStartInfo("powercfg.exe", "/hibernate off");
                    psi.CreateNoWindow = true; psi.UseShellExecute = false;
                    using (var p = Process.Start(psi)) p.WaitForExit(30000);
                    if (!File.Exists(hib)) { r.Freed = before; r.Deleted = 1; } else r.Skipped = 1;
                    return r;
                };
                list.Add(c);
            }

            foreach (var x in list) x.Available = !x.NeedsAdmin || admin;
            return list;
        }
    }

    // ------------------------------------------------------------------ big-stuff model
    class DirNode
    {
        public string Path, Name; public long Size, FileBytes; public DirNode Parent;
        public List<DirNode> Kids = new List<DirNode>();
    }

    class BigFile { public string Path; public long Size; public DateTime Modified; public bool AppFile; }

    // ------------------------------------------------------------------ drawing
    static class Art
    {
        public static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        public static Bitmap Logo(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
                using (var path = Rounded(new RectangleF(0, 0, px - 1, px - 1), px * 0.24f))
                using (var br = new LinearGradientBrush(new Rectangle(0, 0, px, px), Color.FromArgb(96, 165, 250), Color.FromArgb(29, 78, 216), 45f))
                    g.FillPath(br, path);
                float m = px * 0.24f, w = Math.Max(1.5f, px * 0.12f);
                var rc = new RectangleF(m, m, px - 2 * m, px - 2 * m);
                using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), w)) g.DrawEllipse(pen, rc);
                using (var pen = new Pen(Color.White, w)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; g.DrawArc(pen, rc, -90, 235); }
            }
            return bmp;
        }

        public static Bitmap FolderGlyph(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float u = px / 16f;
                using (var b = new SolidBrush(Color.FromArgb(234, 179, 8)))
                using (var p = Rounded(new RectangleF(1 * u, 2.5f * u, 6 * u, 4 * u), u)) g.FillPath(b, p);
                using (var b = new SolidBrush(Color.FromArgb(250, 204, 21)))
                using (var p = Rounded(new RectangleF(1 * u, 4 * u, 14 * u, 10 * u), 1.3f * u)) g.FillPath(b, p);
            }
            return bmp;
        }

        public static void WriteIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            var pngs = new List<byte[]>();
            foreach (int s in sizes)
                using (var bmp = Logo(s)) using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset); offset += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
            }
        }
    }

    // ------------------------------------------------------------------ controls
    class FlatButton : Button
    {
        public FlatButton(string text, bool primary)
        {
            Text = text; FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
            Font = Theme.Semi(10f);
            if (primary)
            {
                BackColor = Theme.Accent; ForeColor = Color.White; FlatAppearance.BorderSize = 0;
                FlatAppearance.MouseOverBackColor = Theme.AccentDark; FlatAppearance.MouseDownBackColor = Theme.AccentDark;
            }
            else
            {
                BackColor = Color.White; ForeColor = Theme.Text; FlatAppearance.BorderSize = 1;
                FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 250, 252); FlatAppearance.MouseDownBackColor = Theme.Border;
            }
        }
    }

    class UsageBar : Control
    {
        double value;
        public double Value { get { return value; } set { this.value = value; Invalidate(); } }
        public UsageBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            float r = Height / 2f;
            using (var p = Art.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), r))
            using (var b = new SolidBrush(Color.FromArgb(51, 65, 85))) g.FillPath(b, p);
            double v = double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value));
            float w = (float)(Width * v);
            Color fill = v > 0.9 ? Color.FromArgb(239, 68, 68) : v > 0.8 ? Color.FromArgb(245, 158, 11) : Color.FromArgb(59, 130, 246);
            if (w > 0)
            {
                // Draw a full pill at least as wide as it is tall, clipped to the filled width, so small values still show.
                var clip = g.Clip; g.SetClip(new RectangleF(0, 0, w, Height));
                using (var p = Art.Rounded(new RectangleF(0, 0, Math.Max(w, Height) - 1, Height - 1), r))
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                g.Clip = clip;
            }
        }
    }

    // Two page tabs drawn along the bottom edge of the dark header. The active tab is filled with the
    // page colour so it visibly joins the page below it; the other tab stays dim until hovered.
    class PageTabs : Control
    {
        static readonly string[] Titles = { "Clean up junk", "Find big files" };
        static readonly string[] Subs = { "Safe cache and temp files", "Your largest folders and files" };
        static readonly string[] Shortcuts = { "Ctrl+1", "Ctrl+2" };
        int selected, hover = -1;
        readonly ToolTip tip = new ToolTip();
        public event EventHandler TabClicked;
        public int Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
        public int Clicked = -1;
        public static string TitleOf(int i) { return Titles[i]; }

        static int S(int v) { return Theme.S(v); }

        public PageTabs()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Header;
            SetStyle(ControlStyles.Selectable, true); TabStop = true;
            AccessibleRole = AccessibleRole.PageTabList; AccessibleName = "Pages";
        }

        void Activate(int i)
        {
            if (i < 0 || i >= Titles.Length) return;
            Clicked = i;
            if (TabClicked != null) TabClicked(this, EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int target = -1;
            if (e.KeyCode == Keys.Left) target = Math.Max(0, selected - 1);
            else if (e.KeyCode == Keys.Right) target = Math.Min(Titles.Length - 1, selected + 1);
            else if (e.KeyCode == Keys.Home) target = 0;
            else if (e.KeyCode == Keys.End) target = Titles.Length - 1;
            if (target >= 0) { e.Handled = true; if (target != selected) Activate(target); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        Rectangle TabRect(int i)
        {
            int w = S(270), gap = S(6), x = S(24) + i * (w + gap);
            return new Rectangle(x, S(6), w, Height - S(6));
        }

        int HitTest(Point p) { for (int i = 0; i < Titles.Length; i++) if (TabRect(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h == hover) return;
            hover = h; Invalidate();
            tip.SetToolTip(this, h >= 0 ? (h == selected ? "You are here: " : "Go to ") + Titles[h] + "  (" + Shortcuts[h] + " or Ctrl+Tab)" : "");
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Activate(HitTest(e.Location));
        }

        static GraphicsPath TopRounded(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            p.AddLine(r.X, r.Bottom + 1, r.X, r.Y + rad);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Y + rad, r.Right, r.Bottom + 1);
            p.CloseFigure(); return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Header);
            for (int i = 0; i < Titles.Length; i++)
            {
                var r = TabRect(i); bool sel = i == selected, hot = i == hover && !sel;
                using (var path = TopRounded(r, S(10)))
                {
                    if (sel)
                    {
                        using (var b = new SolidBrush(Theme.Bg)) g.FillPath(b, path);
                        var clip = g.Clip; g.SetClip(path);
                        using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X, r.Y, r.Width, S(4));
                        g.Clip = clip;
                    }
                    else if (hot) using (var b = new SolidBrush(Color.FromArgb(39, 51, 71))) g.FillPath(b, path);
                }
                Color iconC = sel ? Theme.Accent : hot ? Color.White : Color.FromArgb(148, 163, 184);
                Color titleC = sel ? Theme.Text : hot ? Color.White : Color.FromArgb(203, 213, 225);
                Color subC = sel ? Theme.Muted : Color.FromArgb(148, 163, 184);
                int isz = S(24);
                DrawGlyph(g, i, new Rectangle(r.X + S(18), r.Y + (r.Height - isz) / 2 + S(1), isz, isz), iconC);
                using (var f = sel ? new Font("Segoe UI", 11f, FontStyle.Bold) : Theme.Semi(11f))
                using (var b = new SolidBrush(titleC)) g.DrawString(Titles[i], f, b, r.X + S(54), r.Y + S(8));
                using (var f = Theme.F(8.5f)) using (var b = new SolidBrush(subC)) g.DrawString(Subs[i], f, b, r.X + S(55), r.Y + S(31));
                if (sel && Focused && ShowFocusCues)
                {
                    var fr = r; fr.Inflate(-S(6), -S(6)); fr.Y += S(2);
                    ControlPaint.DrawFocusRectangle(g, fr, Theme.Muted, Theme.Bg);
                }
            }
        }

        static void DrawGlyph(Graphics g, int i, Rectangle r, Color c)
        {
            float u = r.Width / 24f;
            if (i == 0)
            {   // sparkles
                using (var b = new SolidBrush(c))
                {
                    g.FillPolygon(b, Star(r.X + 10 * u, r.Y + 13 * u, 9 * u, 2.6f * u));
                    g.FillPolygon(b, Star(r.X + 19 * u, r.Y + 5 * u, 4.5f * u, 1.4f * u));
                    g.FillPolygon(b, Star(r.X + 19.5f * u, r.Y + 19.5f * u, 3.5f * u, 1.1f * u));
                }
            }
            else
            {   // magnifier
                using (var pen = new Pen(c, 2.6f * u)) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawEllipse(pen, r.X + 2 * u, r.Y + 2 * u, 14 * u, 14 * u); g.DrawLine(pen, r.X + 14.5f * u, r.Y + 14.5f * u, r.X + 21.5f * u, r.Y + 21.5f * u); }
            }
        }

        static PointF[] Star(float cx, float cy, float outer, float inner)
        {
            var pts = new PointF[8];
            for (int k = 0; k < 8; k++)
            {
                double a = Math.PI / 4 * k - Math.PI / 2; float rad = k % 2 == 0 ? outer : inner;
                pts[k] = new PointF(cx + (float)(Math.Cos(a) * rad), cy + (float)(Math.Sin(a) * rad));
            }
            return pts;
        }
    }

    class CategoryCard : Panel
    {
        public readonly Category Cat;
        public readonly CheckBox Check;
        readonly Label title, desc, size, badge;
        readonly LinkLabel open;
        public event EventHandler SelectionChanged;

        static int S(int v) { return Theme.S(v); }

        public CategoryCard(Category c)
        {
            Cat = c; c.Card = this;
            Dock = DockStyle.Top; Height = S(96); BackColor = Theme.Bg; DoubleBuffered = true;
            Cursor = c.Available ? Cursors.Hand : Cursors.Default;

            Check = new CheckBox();
            Check.AutoSize = true; Check.BackColor = Color.White; Check.Location = new Point(S(20), S(30));
            Check.Checked = c.DefaultOn && c.Available; Check.Enabled = c.Available; Check.Cursor = Cursors.Hand;
            Check.CheckedChanged += delegate { Invalidate(); if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); };

            title = new Label();
            title.UseMnemonic = false; title.Text = c.Title; title.Font = Theme.Semi(11.5f); title.ForeColor = c.Available ? Theme.Text : Theme.Muted;
            title.AutoSize = true; title.BackColor = Color.White; title.Location = new Point(S(50), S(14));

            desc = new Label();
            desc.Text = c.Available ? c.Description : c.Description + " Needs administrator rights: use \"Run as administrator\" at the top.";
            desc.Font = Theme.F(9f); desc.ForeColor = Theme.Muted; desc.BackColor = Color.White; desc.AutoEllipsis = true;

            size = new Label();
            size.Font = BigFont; size.TextAlign = ContentAlignment.MiddleRight; size.BackColor = Color.White;
            size.ForeColor = Theme.Muted; size.Text = "...";

            badge = new Label();
            badge.AutoSize = true; badge.Font = Theme.Semi(8.5f); badge.Padding = new Padding(S(6), S(2), S(6), S(2));
            if (!c.Available) { badge.Text = "Needs admin"; badge.ForeColor = Theme.Slate; badge.BackColor = Theme.SlateSoft; }
            else if (c.Level == Level.Safe) { badge.Text = "Safe to clean"; badge.ForeColor = Theme.Green; badge.BackColor = Theme.GreenSoft; }
            else { badge.Text = "Check first"; badge.ForeColor = Theme.Amber; badge.BackColor = Theme.AmberSoft; }

            open = new LinkLabel();
            open.Text = "Open folder"; open.AutoSize = true; open.Font = Theme.F(9f); open.BackColor = Color.White;
            open.LinkColor = Theme.Accent; open.ActiveLinkColor = Theme.AccentDark; open.LinkBehavior = LinkBehavior.HoverUnderline;
            open.Visible = c.OpenPath != null;
            open.LinkClicked += delegate { Util.OpenInExplorer(c.OpenPath, false); };

            Controls.AddRange(new Control[] { Check, title, desc, size, badge, open });
            EventHandler toggle = delegate { if (Check.Enabled) Check.Checked = !Check.Checked; };
            Click += toggle; title.Click += toggle; desc.Click += toggle; size.Click += toggle;
            title.Cursor = desc.Cursor = size.Cursor = Cursor;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); Invalidate(); }

        void DoLayout()
        {
            if (size == null || badge == null || open == null || desc == null) return;
            int right = Width - S(20);
            size.SetBounds(right - S(170), S(12), S(170), S(32));
            badge.Location = new Point(right - badge.PreferredSize.Width, S(50));
            open.Location = new Point(badge.Left - open.PreferredWidth - S(14), S(52));
            int descRight = (open.Visible ? open.Left : badge.Left) - S(16);
            desc.SetBounds(S(50), S(40), Math.Max(S(80), descRight - S(50)), S(38));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - S(10) - 1f);
            bool on = Check.Checked && Check.Enabled;
            using (var p = Art.Rounded(r, S(10)))
            {
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
                using (var pen = new Pen(on ? Color.FromArgb(147, 197, 253) : Theme.Border, on ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
        }

        // Shared by every card so repeated scans don't allocate a new GDI font each time.
        static readonly Font SmallFont = Theme.Semi(10f), BigFont = Theme.Semi(13f);

        public void ShowScanning() { size.Font = SmallFont; size.ForeColor = Theme.Muted; size.Text = "Measuring..."; }
        public void ShowWorking() { size.Font = SmallFont; size.ForeColor = Theme.Accent; size.Text = "Cleaning..."; }

        public void ShowSize()
        {
            long s = Cat.Size;
            if (s < 0) { size.Font = SmallFont; size.ForeColor = Theme.Muted; size.Text = "Admin only"; }
            else if (s == 0) { size.Font = SmallFont; size.ForeColor = Theme.Muted; size.Text = "Already clean"; }
            else { size.Font = BigFont; size.ForeColor = Theme.Text; size.Text = Util.Size(s); }
        }
    }

    // ------------------------------------------------------------------ main window
    class MainForm : Form
    {
        static int S(int v) { return Theme.S(v); }

        readonly string driveRoot, winDir;
        readonly bool isAdmin;
        readonly string screenshotPath; readonly bool screenshotBig;
        List<Category> cats;
        bool busy, bigScannedOnce, cleanStale;

        // header
        Label driveLabel; UsageBar usage; PageTabs tabs;
        // status
        Label status; ProgressBar progress;
        // clean page
        Panel cleanPage, cardList; Label sumTitle, sumSub; FlatButton scanBtn, cleanBtn;
        // big page
        Panel bigPage; Label bigSub, pathLabel, filesTitle, tickLabel;
        readonly HashSet<string> tickedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool fillingFileList, blockDoubleClickTick, bigScanning; FlatButton bigScanBtn, upBtn, openFolderBtn, showFileBtn, recycleBtn, deleteBtn;
        ListView folderList, fileList; ComboBox thresholdBox; SplitContainer split;
        DirNode root, current; List<BigFile> bigFiles = new List<BigFile>();
        static readonly long[] Thresholds = { 100L << 20, 500L << 20, 1L << 30, 5L << 30 };

        public MainForm(string shot, bool shotBig)
        {
            screenshotPath = shot; screenshotBig = shotBig;
            using (var g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;
            winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            driveRoot = Path.GetPathRoot(winDir);
            isAdmin = Util.IsAdmin();

            Font =Theme.F(9.5f); BackColor = Theme.Bg; StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(S(1080), S(780)); MinimumSize = new Size(S(860), S(600));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildCleanPage();
            BuildBigPage();
            Controls.Add(cleanPage);
            Controls.Add(bigPage);
            Controls.Add(BuildStatus());
            Controls.Add(BuildHeader());
            ShowPage(false);
            RefreshDrive();

            Shown += delegate
            {
                split.SplitterDistance = split.Width * 42 / 100;
                StartCleanScan();
                if (screenshotBig) { ShowPage(true); }
            };
        }

        // ---------------------------------------------------------- layout
        Control BuildHeader()
        {
            var header = new Panel(); header.Dock = DockStyle.Top; header.Height = S(166); header.BackColor = Theme.Header;

            var logo = new PictureBox(); logo.Image = Art.Logo(S(44)); logo.SizeMode = PictureBoxSizeMode.AutoSize;
            logo.Location = new Point(S(24), S(22)); logo.BackColor = Theme.Header;

            var name = new Label(); name.Text = "DiskTidy"; name.Font = Theme.Semi(18f); name.ForeColor = Color.White;
            name.AutoSize = true; name.Location = new Point(S(80), S(14));

            driveLabel = new Label(); driveLabel.Font = Theme.F(10f); driveLabel.ForeColor = Color.FromArgb(203, 213, 225);
            driveLabel.AutoSize = true; driveLabel.Location = new Point(S(82), S(52));

            usage = new UsageBar(); usage.Location = new Point(S(84), S(82)); usage.Size = new Size(S(380), S(10));

            tabs = new PageTabs(); tabs.Dock = DockStyle.Bottom; tabs.Height = S(62);
            tabs.TabClicked += delegate { ShowPage(tabs.Clicked == 1); };

            Control adminCtl;
            if (isAdmin)
            {
                var l = new Label(); l.Text = "Administrator mode: everything can be cleaned"; l.AutoSize = true;
                l.Font = Theme.F(9f); l.ForeColor = Color.FromArgb(134, 239, 172); adminCtl = l;
            }
            else
            {
                var b = new Button(); b.Text = "Run as administrator"; b.FlatStyle = FlatStyle.Flat; b.Font = Theme.Semi(9f);
                b.ForeColor = Color.White; b.BackColor = Theme.HeaderSoft; b.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(51, 65, 85); b.Cursor = Cursors.Hand;
                b.Size = new Size(S(180), S(30)); b.Click += delegate { RelaunchAsAdmin(); };
                new ToolTip().SetToolTip(b, "Unlocks Windows Update leftovers, system temp files, crash dumps and the hibernation file.");
                adminCtl = b;
            }

            header.Controls.AddRange(new Control[] { logo, name, driveLabel, usage, tabs, adminCtl });
            header.Resize += delegate { adminCtl.Location = new Point(header.Width - S(24) - adminCtl.Width, S(20)); };
            return header;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D1) || keyData == (Keys.Control | Keys.NumPad1)) { ShowPage(false); return true; }
            if (keyData == (Keys.Control | Keys.D2) || keyData == (Keys.Control | Keys.NumPad2)) { ShowPage(true); return true; }
            if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab)) { ShowPage(!bigPage.Visible); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Control BuildStatus()
        {
            var bar = new Panel(); bar.Dock = DockStyle.Bottom; bar.Height = S(38); bar.BackColor = Color.White;
            bar.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, bar.Width, 0); };
            status = new Label(); status.AutoSize = false; status.Font = Theme.F(9f); status.ForeColor = Theme.Muted;
            status.TextAlign = ContentAlignment.MiddleLeft; status.Text = "Ready.";
            progress = new ProgressBar(); progress.Style = ProgressBarStyle.Marquee; progress.MarqueeAnimationSpeed = 30;
            progress.Visible = false; progress.Size = new Size(S(180), S(12));
            bar.Controls.Add(status); bar.Controls.Add(progress);
            bar.Resize += delegate
            {
                progress.Location = new Point(bar.Width - progress.Width - S(24), (bar.Height - progress.Height) / 2);
                status.SetBounds(S(24), 1, progress.Left - S(40), bar.Height - 2);
            };
            return bar;
        }

        void BuildCleanPage()
        {
            cleanPage = new Panel(); cleanPage.Dock = DockStyle.Fill; cleanPage.BackColor = Theme.Bg;
            cleanPage.Padding = new Padding(S(24), S(8), S(24), S(4));

            var top = new Panel(); top.Dock = DockStyle.Top; top.Height = S(92);
            sumTitle = new Label(); sumTitle.Font = Theme.Semi(18f); sumTitle.ForeColor = Theme.Text; sumTitle.AutoSize = true;
            sumTitle.Location = new Point(0, S(10)); sumTitle.Text = "Looking for junk files...";
            sumSub = new Label(); sumSub.Font = Theme.F(10f); sumSub.ForeColor = Theme.Muted; sumSub.AutoSize = true;
            sumSub.Location = new Point(S(2), S(54)); sumSub.Text = "This only takes a few seconds.";
            scanBtn = new FlatButton("Scan again", false); scanBtn.Size = new Size(S(120), S(44));
            scanBtn.Click += delegate { StartCleanScan(); };
            cleanBtn = new FlatButton("Clean up", true); cleanBtn.Size = new Size(S(200), S(44)); cleanBtn.Font = Theme.Semi(11f);
            cleanBtn.Click += delegate { StartClean(); };
            top.Controls.AddRange(new Control[] { sumTitle, sumSub, scanBtn, cleanBtn });
            top.Resize += delegate
            {
                cleanBtn.Location = new Point(top.Width - cleanBtn.Width, S(18));
                scanBtn.Location = new Point(cleanBtn.Left - scanBtn.Width - S(10), S(18));
            };

            cardList = new Panel(); cardList.Dock = DockStyle.Fill; cardList.AutoScroll = true; cardList.BackColor = Theme.Bg;
            cardList.Padding = new Padding(0, S(4), S(4), 0);
            cats = Catalog.Build(isAdmin, driveRoot);
            for (int i = cats.Count - 1; i >= 0; i--)
            {
                var card = new CategoryCard(cats[i]);
                card.SelectionChanged += delegate { UpdateSummary(); };
                cardList.Controls.Add(card);
            }
            cleanPage.Controls.Add(cardList);
            cleanPage.Controls.Add(top);
        }

        void BuildBigPage()
        {
            bigPage = new Panel(); bigPage.Dock = DockStyle.Fill; bigPage.BackColor = Theme.Bg;
            bigPage.Padding = new Padding(S(24), S(8), S(24), S(8));

            var top = new Panel(); top.Dock = DockStyle.Top; top.Height = S(92);
            var t = new Label(); t.Text = "What is using your space?"; t.Font = Theme.Semi(18f); t.ForeColor = Theme.Text;
            t.AutoSize = true; t.Location = new Point(0, S(10));
            bigSub = new Label(); bigSub.Font = Theme.F(10f); bigSub.ForeColor = Theme.Muted; bigSub.AutoSize = true;
            bigSub.Location = new Point(S(2), S(54));
            bigSub.Text = "Scans every folder on " + driveRoot.TrimEnd('\\') + " and lists the biggest folders and files. It usually takes under 30 seconds.";
            bigScanBtn = new FlatButton("Scan drive", true); bigScanBtn.Size = new Size(S(160), S(44)); bigScanBtn.Font = Theme.Semi(11f);
            bigScanBtn.Click += delegate { StartBigScan(); };
            top.Controls.AddRange(new Control[] { t, bigSub, bigScanBtn });
            top.Resize += delegate { bigScanBtn.Location = new Point(top.Width - bigScanBtn.Width, S(18)); };

            // tip bar
            var tip = new Panel(); tip.Dock = DockStyle.Bottom; tip.Height = S(52); tip.Padding = new Padding(0, S(10), 0, 0);
            var tipInner = new Panel(); tipInner.Dock = DockStyle.Fill; tipInner.BackColor = Theme.AmberSoft;
            var tipText = new Label(); tipText.AutoSize = true; tipText.Font = Theme.F(9.5f); tipText.ForeColor = Theme.Amber;
            tipText.BackColor = Theme.AmberSoft; tipText.Location = new Point(S(12), S(10));
            tipText.Text = "Tip: to remove a game or program, uninstall it in Apps instead of deleting its files. Space moves to the Recycle Bin until you empty it.";
            var appsLink = new LinkLabel(); appsLink.Text = "Open installed apps"; appsLink.AutoSize = true; appsLink.Font = Theme.Semi(9.5f);
            appsLink.BackColor = Theme.AmberSoft; appsLink.LinkColor = Theme.Accent; appsLink.LinkBehavior = LinkBehavior.HoverUnderline;
            appsLink.LinkClicked += delegate { try { Process.Start("ms-settings:appsfeatures"); } catch { } };
            tipInner.Controls.Add(tipText); tipInner.Controls.Add(appsLink);
            tipInner.Resize += delegate { appsLink.Location = new Point(tipInner.Width - appsLink.Width - S(12), S(10)); };
            tip.Controls.Add(tipInner);

            split = new SplitContainer(); split.Dock = DockStyle.Fill; split.BackColor = Theme.Bg; split.SplitterWidth = S(14);
            split.Panel1.BackColor = Theme.Bg; split.Panel2.BackColor = Theme.Bg;

            // left: folders
            folderList = MakeList();
            folderList.Columns.Add("Folder", S(230)); folderList.Columns.Add("Size", S(80), HorizontalAlignment.Right);
            folderList.Columns.Add("Share", S(70), HorizontalAlignment.Right);
            var il = new ImageList(); il.ColorDepth = ColorDepth.Depth32Bit; il.ImageSize = new Size(S(16), S(16));
            il.Images.Add(Art.FolderGlyph(S(16))); folderList.SmallImageList = il;
            folderList.MultiSelect = false;
            folderList.DoubleClick += delegate { DrillDown(); };
            folderList.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) DrillDown(); else if (e.KeyCode == Keys.Back) GoUp(); };
            upBtn = new FlatButton("Up one level", false); upBtn.Size = new Size(S(120), S(32)); upBtn.Font = Theme.Semi(9f);
            upBtn.Click += delegate { GoUp(); };
            openFolderBtn = new FlatButton("Open in Explorer", false); openFolderBtn.Size = new Size(S(140), S(32)); openFolderBtn.Font = Theme.Semi(9f);
            openFolderBtn.Click += delegate
            {
                if (current == null) return;
                DirNode n = folderList.SelectedItems.Count > 0 ? folderList.SelectedItems[0].Tag as DirNode : null;
                Util.OpenInExplorer((n ?? current).Path, false);
            };
            pathLabel = new Label(); pathLabel.Font = Theme.F(9f); pathLabel.ForeColor = Theme.Muted; pathLabel.AutoEllipsis = true;
            pathLabel.Text = "Double-click a folder to look inside it.";
            split.Panel1.Controls.Add(MakeSection("Biggest folders", pathLabel, folderList, new Control[] { upBtn, openFolderBtn }));

            // right: files
            fileList = MakeList();
            fileList.CheckBoxes = true;
            fileList.Columns.Add("File", S(230)); fileList.Columns.Add("Size", S(75), HorizontalAlignment.Right);
            fileList.Columns.Add("Type", S(150)); fileList.Columns.Add("Modified", S(95)); fileList.Columns.Add("Folder", S(320));
            // A ListView with checkboxes toggles the tick on double-click; we use double-click for "Show in Explorer",
            // so a double-click must not change the tick.
            fileList.MouseDown += (s, e) => { blockDoubleClickTick = e.Clicks > 1; };
            fileList.MouseUp += delegate { blockDoubleClickTick = false; };
            fileList.ItemCheck += (s, e) => { if (blockDoubleClickTick) e.NewValue = e.CurrentValue; };
            fileList.ItemChecked += (s, e) =>
            {
                if (fillingFileList) return;
                var f = (BigFile)e.Item.Tag;
                if (e.Item.Checked) tickedPaths.Add(f.Path); else tickedPaths.Remove(f.Path);
                UpdateTicks();
            };
            fileList.DoubleClick += delegate { ShowSelectedFile(); };
            fileList.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete) DeleteFiles(e.Shift);
                else if (e.KeyCode == Keys.A && e.Control) { TickAll(true); e.Handled = true; e.SuppressKeyPress = true; }
            };
            showFileBtn = new FlatButton("Show in Explorer", false); showFileBtn.Size = new Size(S(140), S(32)); showFileBtn.Font = Theme.Semi(9f);
            showFileBtn.Click += delegate { ShowSelectedFile(); };
            recycleBtn = new FlatButton("Move to Recycle Bin", false); recycleBtn.Size = new Size(S(170), S(32)); recycleBtn.Font = Theme.Semi(9f);
            recycleBtn.Click += delegate { DeleteFiles(false); };
            deleteBtn = new FlatButton("Delete permanently", false); deleteBtn.Size = new Size(S(170), S(32)); deleteBtn.Font = Theme.Semi(9f);
            deleteBtn.ForeColor = Theme.Red; deleteBtn.Click += delegate { DeleteFiles(true); };
            new ToolTip().SetToolTip(recycleBtn, "Moves the ticked files to the Recycle Bin. You can still restore them from there.");
            new ToolTip().SetToolTip(deleteBtn, "Deletes the ticked files for good, right away. (Shift+Delete)");

            thresholdBox = new ComboBox(); thresholdBox.DropDownStyle = ComboBoxStyle.DropDownList; thresholdBox.Font = Theme.F(9f);
            thresholdBox.Items.AddRange(new object[] { "Bigger than 100 MB", "Bigger than 500 MB", "Bigger than 1 GB", "Bigger than 5 GB" });
            thresholdBox.SelectedIndex = 1; thresholdBox.Width = S(160);
            thresholdBox.SelectedIndexChanged += delegate { ShowFiles(); };
            var selectAll = MakeLink("Tick all"); selectAll.LinkClicked += delegate { TickAll(true); };
            var clearAll = MakeLink("Clear ticks"); clearAll.LinkClicked += delegate { TickAll(false); };
            var filesBar = new FlowLayoutPanel(); filesBar.AutoSize = true; filesBar.WrapContents = false; filesBar.Margin = Padding.Empty;
            thresholdBox.Margin = new Padding(0, 0, S(16), 0);
            selectAll.Margin = new Padding(0, S(4), S(12), 0); clearAll.Margin = new Padding(0, S(4), 0, 0);
            filesBar.Controls.AddRange(new Control[] { thresholdBox, selectAll, clearAll });

            tickLabel = new Label(); tickLabel.AutoSize = true; tickLabel.Font = Theme.Semi(9.5f); tickLabel.ForeColor = Theme.Muted;
            tickLabel.Text = "Tick the files you want to remove.";
            split.Panel2.Controls.Add(MakeSection("Largest files", filesBar, fileList, new Control[] { showFileBtn, recycleBtn, deleteBtn }, tickLabel));
            UpdateTicks();

            bigPage.Controls.Add(split);
            bigPage.Controls.Add(tip);
            bigPage.Controls.Add(top);
        }

        ListView MakeList()
        {
            var lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.None; lv.Font = Theme.F(9.5f); lv.Dock = DockStyle.Fill;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable; lv.ForeColor = Theme.Text;
            return lv;
        }

        LinkLabel MakeLink(string text)
        {
            var l = new LinkLabel(); l.Text = text; l.AutoSize = true; l.Font = Theme.Semi(9f);
            l.LinkColor = Theme.Accent; l.ActiveLinkColor = Theme.AccentDark; l.LinkBehavior = LinkBehavior.HoverUnderline;
            return l;
        }

        // A white "card" with a title row, a sub-row control, a list, an optional summary line and a button row.
        Control MakeSection(string titleText, Control subControl, ListView list, Control[] buttons)
        {
            return MakeSection(titleText, subControl, list, buttons, null);
        }

        Control MakeSection(string titleText, Control subControl, ListView list, Control[] buttons, Label summary)
        {
            var outer = new Panel(); outer.Dock = DockStyle.Fill; outer.BackColor = Color.White;
            outer.Padding = new Padding(S(14), S(10), S(14), S(10));
            outer.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, outer.Width - 1, outer.Height - 1); };

            var head = new Panel(); head.Dock = DockStyle.Top; head.Height = S(64);
            var t = new Label(); t.Text = titleText; t.Font = Theme.Semi(12f); t.ForeColor = Theme.Text; t.AutoSize = true; t.Location = new Point(0, 0);
            if (titleText == "Largest files") filesTitle = t;
            head.Controls.Add(t); head.Controls.Add(subControl);
            if (!(subControl is Label)) subControl.Location = new Point(0, S(30));
            head.Resize += delegate
            {
                if (subControl is Label) subControl.SetBounds(0, S(32), head.Width, S(22));
            };

            int top = summary == null ? S(10) : S(34);
            var foot = new Panel(); foot.Dock = DockStyle.Bottom; foot.Height = top + S(34);
            if (summary != null) { summary.Location = new Point(0, S(8)); foot.Controls.Add(summary); }
            int x = 0;
            foreach (var b in buttons) { b.Location = new Point(x, top); x += b.Width + S(8); foot.Controls.Add(b); }

            var line = new Panel(); line.Dock = DockStyle.Top; line.Height = 1; line.BackColor = Theme.Border;

            outer.Controls.Add(list);
            outer.Controls.Add(line);
            outer.Controls.Add(foot);
            outer.Controls.Add(head);
            return outer;
        }

        // ---------------------------------------------------------- shared helpers
        void ShowPage(bool big)
        {
            cleanPage.Visible = !big; bigPage.Visible = big;
            tabs.Selected = big ? 1 : 0;
            Text = "DiskTidy \u2013 " + PageTabs.TitleOf(tabs.Selected) + " (" + driveRoot.TrimEnd('\\') + ")";
            if (big && !bigScannedOnce)
            {
                if (!busy) StartBigScan();
                else pathLabel.Text = "Waiting for the junk scan to finish - the drive scan starts right after.";
            }
            if (!big && cleanStale)
            {
                if (!busy) StartCleanScan();
                else sumSub.Text = "Sizes will be re-measured when the drive scan finishes.";
            }
        }

        void RefreshDrive()
        {
            try
            {
                var d = new DriveInfo(driveRoot);
                long total = d.TotalSize, free = d.AvailableFreeSpace;
                if (total <= 0) { driveLabel.Text = "Drive " + driveRoot; usage.Value = 0; return; }
                driveLabel.Text = string.Format("Drive {0}   {1} free of {2}   ({3:0}% used)",
                    driveRoot.TrimEnd('\\'), Util.Size(free), Util.Size(total), 100.0 * (total - free) / total);
                usage.Value = (double)(total - free) / total;
            }
            catch { driveLabel.Text = "Drive " + driveRoot; }
        }

        long FreeSpace() { try { return new DriveInfo(driveRoot).AvailableFreeSpace; } catch { return 0; } }

        void SetBusy(bool on, string text)
        {
            busy = on;
            if (!on) bigScanning = false;
            progress.Visible = on;
            status.Text = text;
            scanBtn.Enabled = !on; bigScanBtn.Enabled = !on;
            UpdateTicks();
            UpdateSummary();
            if (!on) // start whatever the visible page is still waiting for
            {
                if (bigPage.Visible && !bigScannedOnce) BeginInvoke(new Action(StartBigScan));
                else if (cleanPage.Visible && cleanStale) BeginInvoke(new Action(StartCleanScan));
            }
        }

        void Ui(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        void RunBg(Action work)
        {
            var th = new Thread(() =>
            {
                try { work(); }
                catch (Exception ex)
                {
                    Ui(() =>
                    {
                        if (bigScanning) pathLabel.Text = "The scan stopped with an error. Press Scan drive to try again.";
                        SetBusy(false, "Something went wrong: " + ex.Message);
                    });
                }
            }, 64 * 1024 * 1024);
            th.IsBackground = true; th.Start();
        }

        void RelaunchAsAdmin()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath); psi.UseShellExecute = true; psi.Verb = "runas";
                Process.Start(psi);
                Application.Exit();
            }
            catch (Win32Exception) { status.Text = "Administrator mode was cancelled."; }
        }

        void SaveScreenshot()
        {
            if (screenshotPath == null) return;
            var tmr = new System.Windows.Forms.Timer(); tmr.Interval = 600;
            tmr.Tick += delegate
            {
                tmr.Stop();
                using (var bmp = new Bitmap(Width, Height)) { DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height)); bmp.Save(screenshotPath, ImageFormat.Png); }
                Close();
            };
            tmr.Start();
        }

        // ---------------------------------------------------------- clean page logic
        void StartCleanScan()
        {
            if (busy) return;
            cleanStale = false;
            sumTitle.Text = "Looking for junk files..."; sumSub.Text = "This only takes a few seconds.";
            foreach (var c in cats) c.Card.ShowScanning();
            SetBusy(true, "Measuring junk files...");
            RunBg(() =>
            {
                foreach (var c in cats)
                {
                    var cc = c;
                    long s = (c.Available || c.SizeFn != null) ? Walker.Measure(c) : -1;
                    c.Size = s;
                    Ui(() => cc.Card.ShowSize());
                }
                Ui(() =>
                {
                    SetBusy(false, "Scan finished. Pick what to clean, then press the blue button.");
                    if (screenshotPath != null && !screenshotBig) SaveScreenshot();
                });
            });
        }

        void UpdateSummary()
        {
            if (cats == null || cleanBtn == null) return;
            bool scanned = cats.All(c => c.Size != -1 || !c.Available);
            var chosen = cats.Where(c => c.Available && c.Card.Check.Checked && c.Size > 0).ToList();
            long sel = chosen.Sum(c => c.Size);
            long total = cats.Where(c => c.Available && c.Size > 0).Sum(c => c.Size);
            cleanBtn.Enabled = !busy && sel > 0;
            cleanBtn.Text = sel > 0 ? "Clean up " + Util.Size(sel) : "Clean up";
            if (busy || !scanned) return;
            if (total == 0) { sumTitle.Text = "Your drive is already tidy"; sumSub.Text = "No junk files were found. Try \"Find big files\" to see what takes up space."; }
            else
            {
                sumTitle.Text = sel > 0 ? "You can free up " + Util.Size(sel) : "Nothing selected";
                sumSub.Text = string.Format("{0} of {1} items selected   |   {2} of junk found in total", chosen.Count,
                    cats.Count(c => c.Available && c.Size > 0), Util.Size(total));
            }
        }

        void StartClean()
        {
            if (busy) return;
            var sel = cats.Where(c => c.Available && c.Card.Check.Checked && c.Size > 0).ToList();
            if (sel.Count == 0) return;
            long est = sel.Sum(c => c.Size);
            string msg = "DiskTidy will permanently delete about " + Util.Size(est) + " from:\n\n" +
                string.Join("\n", sel.Select(c => "    -  " + c.Title + "  (" + Util.Size(c.Size) + ")").ToArray()) +
                "\n\nFiles that are in use will be skipped.";
            if (sel.Any(c => c.IsBrowser))
            {
                var running = new[] { "chrome", "msedge", "brave", "firefox", "vivaldi" }.Where(IsRunning).ToList();
                if (running.Count > 0) msg += "\n\nTip: a web browser is open. Close it first so its cache can be fully cleared.";
            }
            if (MessageBox.Show(this, msg + "\n\nDo you want to continue?", "Clean up", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SetBusy(true, "Cleaning...");
            sumTitle.Text = "Cleaning..."; sumSub.Text = "Please wait. You can keep using your PC.";
            RunBg(() =>
            {
                var total = new CleanResult(); int i = 0;
                foreach (var c in sel)
                {
                    var cc = c; int n = ++i;
                    Ui(() => { status.Text = string.Format("Cleaning {0}...  ({1} of {2})", cc.Title, n, sel.Count); cc.Card.ShowWorking(); });
                    // One failing category must not stop the others or leave its card stuck on "Cleaning...".
                    try
                    {
                        var r = Walker.Clean(c);
                        total.Freed += r.Freed; total.Deleted += r.Deleted; total.Skipped += r.Skipped;
                    }
                    catch { total.Skipped++; }
                    try { c.Size = Walker.Measure(c); } catch { }
                    Ui(() => cc.Card.ShowSize());
                }
                Ui(() =>
                {
                    SetBusy(false, "Done.");
                    RefreshDrive();
                    sumTitle.Text = "Done! You freed " + Util.Size(total.Freed);
                    sumSub.Text = string.Format("{0:N0} files removed   |   {1:N0} were in use and skipped   |   {2} free now",
                        total.Deleted, total.Skipped, Util.Size(FreeSpace()));
                    status.Text = total.Skipped > 0 ? "Some files were in use. Close open apps and clean again to remove them." : "All selected junk was removed.";
                });
            });
        }

        // ---------------------------------------------------------- big page logic
        void StartBigScan()
        {
            if (busy) return;
            bigScannedOnce = true;
            folderList.Items.Clear(); fileList.Items.Clear();
            pathLabel.Text = "Scanning...";
            SetBusy(true, "Scanning " + driveRoot + " ...");
            tickedPaths.Clear();
            bigScanning = true;
            var watch = Stopwatch.StartNew();
            RunBg(() =>
            {
                var files = new List<BigFile>(); scanDirs = 0; scanLastReport = Environment.TickCount;
                var r = ScanTree(new DirectoryInfo(driveRoot), null, files, 0);
                Ui(() =>
                {
                    root = r; current = r; bigFiles = files; bigScanning = false;
                    ShowFolder(); ShowFiles();
                    SetBusy(false, string.Format("Scanned {0:N0} folders in {1:0} seconds.{2}", scanDirs, watch.Elapsed.TotalSeconds,
                        isAdmin ? "" : " Some system folders can only be measured in administrator mode."));
                    if (screenshotPath != null && screenshotBig) SaveScreenshot();
                });
            });
        }

        int scanDirs, scanLastReport;
        const int ParallelDepth = 3; // folders this close to the drive root are scanned side by side

        DirNode ScanTree(DirectoryInfo d, DirNode parent, List<BigFile> big, int depth)
        {
            var n = new DirNode(); n.Path = d.FullName; n.Name = parent == null ? d.FullName : d.Name; n.Parent = parent;
            int dirsNow = Interlocked.Increment(ref scanDirs);
            int now = Environment.TickCount, last = scanLastReport;
            if (now - last > 250 && Interlocked.CompareExchange(ref scanLastReport, now, last) == last)
            {
                string p = d.FullName;
                Ui(() => { status.Text = string.Format("Scanning...  {0:N0} folders   {1}", dirsNow, Util.Shorten(p, 90)); });
            }
            FileInfo[] fs = null;
            try { fs = d.GetFiles(); } catch { }
            if (fs != null)
                foreach (var f in fs)
                {
                    long len;
                    try { len = f.Length; } catch { continue; }
                    n.FileBytes += len;
                    if (len >= Thresholds[0] && !Excluded(f.FullName))
                    {
                        var b = new BigFile(); b.Path = f.FullName; b.Size = len; b.AppFile = IsAppPath(f.FullName);
                        try { b.Modified = f.LastWriteTime; } catch { }
                        lock (big) big.Add(b);
                    }
                }
            long sum = n.FileBytes;
            DirectoryInfo[] ds = null;
            try { ds = d.GetDirectories().Where(s => !Util.IsReparse(s)).ToArray(); } catch { }
            if (ds != null && ds.Length > 0)
            {
                var kids = new DirNode[ds.Length];
                if (depth < ParallelDepth && ds.Length > 1)
                    System.Threading.Tasks.Parallel.For(0, ds.Length, i => { kids[i] = ScanTree(ds[i], n, big, depth + 1); });
                else
                    for (int i = 0; i < ds.Length; i++) kids[i] = ScanTree(ds[i], n, big, depth + 1);
                foreach (var k in kids)
                {
                    sum += k.Size;
                    if (k.Size >= (1L << 20)) n.Kids.Add(k);
                }
            }
            n.Size = sum;
            n.Kids.Sort((a, b) => b.Size.CompareTo(a.Size));
            return n;
        }

        bool Excluded(string path)
        {
            string p = path.ToLowerInvariant();
            if (p.StartsWith(winDir.ToLowerInvariant() + "\\")) return true;
            if (p.Contains("\\$recycle.bin\\") || p.Contains("\\system volume information\\")) return true;
            string dir = Path.GetDirectoryName(p);
            if (dir != null && dir.TrimEnd('\\') == driveRoot.ToLowerInvariant().TrimEnd('\\'))
            {
                string n = Path.GetFileName(p);
                if (n == "pagefile.sys" || n == "hiberfil.sys" || n == "swapfile.sys" || n.StartsWith("dumpstack")) return true;
            }
            return false;
        }

        static bool IsAppPath(string path)
        {
            string p = path.ToLowerInvariant();
            foreach (var k in new[] { "\\program files", "\\programdata\\", "\\appdata\\local\\programs\\", "\\steamapps\\",
                                      "\\epic games\\", "\\games\\", "\\xboxgames\\", "\\windowsapps\\", "\\riot games\\",
                                      "\\ubisoft\\", "\\ea games\\", "\\appdata\\local\\android\\", "\\android\\sdk\\" })
                if (p.Contains(k)) return true;
            return false;
        }

        static string Kind(BigFile f)
        {
            if (f.AppFile) return "Part of an app or game";
            switch (Path.GetExtension(f.Path).ToLowerInvariant())
            {
                case ".mkv": case ".mp4": case ".avi": case ".mov": case ".wmv": case ".webm": case ".m4v": case ".ts": return "Video";
                case ".iso": case ".img": return "Disc image";
                case ".vhd": case ".vhdx": case ".vmdk": case ".vdi": return "Virtual disk";
                case ".zip": case ".rar": case ".7z": case ".tar": case ".gz": return "Archive";
                case ".exe": case ".msi": return "Installer / program";
                case ".wav": case ".flac": case ".mp3": return "Audio";
                case ".psd": case ".jpg": case ".png": case ".raw": return "Picture";
                case ".bak": case ".tmp": case ".log": return "Backup / temp / log";
                default: return "File";
            }
        }

        void ShowFolder()
        {
            if (current == null) return;
            folderList.BeginUpdate(); folderList.Items.Clear();
            foreach (var k in current.Kids)
            {
                var it = new ListViewItem(new[] { k.Name, Util.Size(k.Size), Pct(k.Size, current.Size) }, 0); it.Tag = k;
                folderList.Items.Add(it);
            }
            if (current.FileBytes > (1L << 20))
            {
                var it = new ListViewItem(new[] { "(files directly in this folder)", Util.Size(current.FileBytes), Pct(current.FileBytes, current.Size) });
                it.ForeColor = Theme.Muted; folderList.Items.Add(it);
            }
            folderList.EndUpdate();
            pathLabel.Text = current.Path + "   (" + Util.Size(current.Size) + ")   Double-click a folder to look inside.";
            upBtn.Enabled = current.Parent != null;
        }

        static string Pct(long part, long whole) { return whole <= 0 ? "" : (100.0 * part / whole).ToString("0") + " %"; }

        void DrillDown()
        {
            if (folderList.SelectedItems.Count == 0) return;
            var n = folderList.SelectedItems[0].Tag as DirNode;
            if (n == null) return;
            current = n; ShowFolder();
        }

        void GoUp()
        {
            if (current == null || current.Parent == null) return;
            var child = current; current = current.Parent; ShowFolder();
            foreach (ListViewItem it in folderList.Items) if (it.Tag == child) { it.Selected = true; it.EnsureVisible(); break; }
        }

        void ShowFiles()
        {
            long th = Thresholds[Math.Max(0, thresholdBox.SelectedIndex)];
            var list = bigFiles.Where(f => f.Size >= th).OrderByDescending(f => f.Size).Take(1000).ToList();
            fillingFileList = true;
            fileList.BeginUpdate(); fileList.Items.Clear();
            foreach (var f in list)
            {
                var it = new ListViewItem(new[] { Path.GetFileName(f.Path), Util.Size(f.Size), Kind(f),
                    f.Modified == DateTime.MinValue ? "" : f.Modified.ToString("d MMM yyyy"), Path.GetDirectoryName(f.Path) });
                it.Tag = f; if (f.AppFile) it.ForeColor = Theme.Amber;
                it.Checked = tickedPaths.Contains(f.Path);
                fileList.Items.Add(it);
            }
            fileList.EndUpdate();
            fillingFileList = false;
            if (filesTitle != null) filesTitle.Text = string.Format("Largest files ({0}, {1} in total)", list.Count, Util.Size(list.Sum(f => f.Size)));
            UpdateTicks();
        }

        // Files that are ticked and visible with the current "Bigger than" filter.
        List<BigFile> TickedFiles()
        {
            return fileList.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (BigFile)i.Tag).ToList();
        }

        void TickAll(bool on)
        {
            fillingFileList = true;
            fileList.BeginUpdate();
            foreach (ListViewItem it in fileList.Items)
            {
                it.Checked = on;
                var f = (BigFile)it.Tag;
                if (on) tickedPaths.Add(f.Path); else tickedPaths.Remove(f.Path);
            }
            fileList.EndUpdate();
            fillingFileList = false;
            UpdateTicks();
        }

        void UpdateTicks()
        {
            if (tickLabel == null || fileList == null) return;
            var t = TickedFiles();
            long size = t.Sum(f => f.Size);
            bool any = t.Count > 0;
            recycleBtn.Enabled = deleteBtn.Enabled = any && !bigScanning;
            recycleBtn.Text = any ? string.Format("Recycle {0} ({1})", Plural(t.Count, "file"), Util.Size(size)) : "Move to Recycle Bin";
            deleteBtn.Text = any ? string.Format("Delete {0} ({1})", Plural(t.Count, "file"), Util.Size(size)) : "Delete permanently";
            foreach (var b in new[] { recycleBtn, deleteBtn }) b.Width = Math.Max(S(170), TextRenderer.MeasureText(b.Text, b.Font).Width + S(28));
            deleteBtn.Left = recycleBtn.Right + S(8);
            if (!any) { tickLabel.ForeColor = Theme.Muted; tickLabel.Text = fileList.Items.Count == 0 ? "" : "Tick the files you want to remove. Double-click a file to see it in Explorer."; }
            else
            {
                int apps = t.Count(f => f.AppFile);
                tickLabel.ForeColor = apps > 0 ? Theme.Amber : Theme.Accent;
                tickLabel.Text = string.Format("{0} ticked, {1} in total{2}", Plural(t.Count, "file"), Util.Size(size),
                    apps > 0 ? string.Format("  (careful: {0} {1} to an app or game)", apps, apps == 1 ? "belongs" : "belong") : "");
            }
        }

        static string Plural(int n, string word) { return n + " " + word + (n == 1 ? "" : "s"); }

        // Keep the folder sizes on the left in step after files are removed.
        void SubtractFromTree(string filePath, long size)
        {
            if (root == null) return;
            var node = root;
            string dir = Path.GetDirectoryName(filePath);
            if (dir == null || !dir.StartsWith(root.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            var chain = new List<DirNode> { root };
            foreach (var part in dir.Substring(root.Path.TrimEnd('\\').Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                node = node.Kids.FirstOrDefault(k => string.Equals(k.Name, part, StringComparison.OrdinalIgnoreCase));
                if (node == null) break;
                chain.Add(node);
            }
            if (node != null) node.FileBytes -= size;
            foreach (var n in chain) n.Size -= size;
            foreach (var n in chain) n.Kids.Sort((a, b) => b.Size.CompareTo(a.Size));
        }

        static bool IsRunning(string processName)
        {
            Process[] ps = null;
            try { ps = Process.GetProcessesByName(processName); return ps.Length > 0; }
            catch { return false; }
            finally { if (ps != null) foreach (var p in ps) p.Dispose(); }
        }

        void ShowSelectedFile()
        {
            if (fileList.SelectedItems.Count == 0) return;
            Util.OpenInExplorer(((BigFile)fileList.SelectedItems[0].Tag).Path, true);
        }

        void DeleteFiles(bool permanent)
        {
            if (bigScanning) return;
            var sel = TickedFiles();
            if (sel.Count == 0) { MessageBox.Show(this, "Tick one or more files in the list first.", "DiskTidy", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            long tot = sel.Sum(f => f.Size);
            string list = string.Join("\n", sel.Take(8).Select(f => "    -  " + Path.GetFileName(f.Path) + "  (" + Util.Size(f.Size) + ")").ToArray());
            if (sel.Count > 8) list += "\n    ... and " + Plural(sel.Count - 8, "more file");
            string msg = permanent
                ? "Permanently delete " + Plural(sel.Count, "file") + " (" + Util.Size(tot) + ")?\n\n" + list + "\n\nThis cannot be undone."
                : "Move " + Plural(sel.Count, "file") + " (" + Util.Size(tot) + ") to the Recycle Bin?\n\n" + list +
                  "\n\nThe space is freed once you empty the Recycle Bin (on the \"Clean up junk\" page).";
            var apps = sel.Where(f => f.AppFile).ToList();
            if (apps.Count > 0)
                msg += "\n\nWarning: these belong to an installed app or game and deleting them can break it. Uninstall the app instead:\n" +
                       string.Join("\n", apps.Take(5).Select(f => "    -  " + f.Path).ToArray());
            if (MessageBox.Show(this, msg, permanent ? "Delete permanently" : "Move to Recycle Bin", MessageBoxButtons.YesNo,
                    permanent || apps.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            int ok = 0; long freed = 0; var errors = new List<string>();
            Cursor = Cursors.WaitCursor;
            foreach (var f in sel)
            {
                try
                {
                    if (permanent) { File.SetAttributes(f.Path, FileAttributes.Normal); File.Delete(f.Path); }
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    if (!File.Exists(f.Path))
                    {
                        bigFiles.Remove(f); tickedPaths.Remove(f.Path); SubtractFromTree(f.Path, f.Size);
                        ok++; freed += f.Size;
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { errors.Add(Path.GetFileName(f.Path) + ": " + ex.Message); }
            }
            Cursor = Cursors.Default;
            ShowFiles(); ShowFolder(); RefreshDrive(); cleanStale = true;
            status.Text = permanent
                ? string.Format("Deleted {0}, {1} freed.", Plural(ok, "file"), Util.Size(freed))
                : string.Format("Moved {0} ({1}) to the Recycle Bin. Empty it on the \"Clean up junk\" page to free the space.", Plural(ok, "file"), Util.Size(freed));
            if (errors.Count > 0)
                MessageBox.Show(this, "Some files could not be removed (they may be in use):\n\n" + string.Join("\n", errors.Take(10).ToArray()),
                    "DiskTidy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
