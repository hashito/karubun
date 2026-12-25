using System.IO;
using System.IO.Pipes;
using System.Runtime;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Karubun.UI
{
    public static class Program
    {
        // KARUBUN_HOME を指定すると設定と控えをそこに置く（USB メモリでの持ち運びと試験用）
        private static readonly string Home = Environment.GetEnvironmentVariable("KARUBUN_HOME"); public static readonly string Data = string.IsNullOrEmpty(Home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Karubun") : Home, Local = string.IsNullOrEmpty(Home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Karubun") : Path.Combine(Home, "local");
        private static readonly string Pipe = "Karubun-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        public static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "ai") { Environment.Exit(AiCli.Main(args.Skip(1).ToArray())); return; }
            // 2 つ目以降の起動は、動いているプロセスに窓を開いてもらう（メモリと起動時間の節約）
            bool alone = args.Contains("--new-process"); args = args.Where(a => a != "--new-process").ToArray(); using var mx = new Mutex(true, "Local\\" + Pipe + (alone ? Guid.NewGuid().ToString() : ""), out bool first); if (!first && Forward(args)) return;
            try { Directory.CreateDirectory(Local); Directory.CreateDirectory(Data); ProfileOptimization.SetProfileRoot(Local); ProfileOptimization.StartProfile("startup.jit"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose }; Settings.Load(); L.Init(Settings.Get("lang", "auto")); Ui.Init(app.Resources); IO.Locked.Ask = MainWindow.AskPassword;
            // 文字と線だけなら CPU で描いても速い。GPU を初期化しない分、メモリが 35 MB ほど減る
            if (!Settings.On("gpu", false)) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Crash(e.Exception); }; AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
            var files = args.Where(a => !a.StartsWith("--")).ToList(); if (files.Count == 0) new MainWindow().Show(); else foreach (var f in files) MainWindow.Open(f); if (app.Windows.Count == 0) new MainWindow().Show();
            if (!alone) { var t = new Thread(Serve) { IsBackground = true, Name = "open" }; t.SetApartmentState(ApartmentState.MTA); t.Start(app.Dispatcher); }
            AiHost.Init(); AiPipe.Start(app.Dispatcher);
            app.Run(); Settings.Save();
        }
        private static bool Forward(string[] args)
        {
            try { using var c = new NamedPipeClientStream(".", Pipe, PipeDirection.Out); c.Connect(1500); var b = Encoding.UTF8.GetBytes(string.Join("\n", args.Select(a => a.StartsWith("--") ? a : Path.GetFullPath(a)))); c.Write(b, 0, b.Length); c.Flush(); return true; } catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or ArgumentException) { return false; }
        }
        private static void Serve(object d)
        {
            // 同じ Windows ユーザーだけが書き込めるようにする（既定では同じ PC のほかの利用者も接続できる）
            var sec = new PipeSecurity(); sec.AddAccessRule(new PipeAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            while (true) try { using var s = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, sec); s.WaitForConnection(); using var r = new StreamReader(s, Encoding.UTF8); var buf = new char[32768]; int got = r.ReadBlock(buf, 0, buf.Length); var l = new string(buf, 0, got).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(x => !x.StartsWith("--")).ToList(); ((Dispatcher)d).BeginInvoke(new Action(() => { if (l.Count == 0) { var w = new MainWindow(); w.Show(); w.Activate(); } else foreach (var f in l) MainWindow.Open(f); })); } catch (IOException) { Thread.Sleep(200); }
        }
        private static int _crash;
        private static void Crash(Exception e)
        {
            Log(e); foreach (var w in Application.Current.Windows.OfType<MainWindow>()) w.Recover(true); if (++_crash > 5) Environment.Exit(1); MessageBox.Show(L.T("a_problem_occurred_your_work_in") + e.Message, L.T("karu_bun"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        public static void Log(Exception e) { try { File.AppendAllText(Path.Combine(Local, "error.log"), DateTime.Now + "\r\n" + e + "\r\n\r\n"); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>利用者ごとの設定。key=value の平文 1 ファイル。</summary>
    public static class Settings
    {
        private static readonly Dictionary<string, string> D = new(); private static string F => Path.Combine(Program.Data, "settings.txt");
        public static string Get(string k, string def = "") => D.TryGetValue(k, out var v) ? v : def; public static bool On(string k, bool def = true) => Get(k, def ? "1" : "0") == "1"; public static double Num(string k, double def) => double.TryParse(Get(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : def;
        public static void Set(string k, object v) => D[k] = Convert.ToString(v is bool b ? b ? "1" : "0" : v, System.Globalization.CultureInfo.InvariantCulture); public static string[] List(string k) => Get(k).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); public static void SetList(string k, IEnumerable<string> l) => Set(k, string.Join("|", l));
        public static void Load() { try { if (File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { int i = l.IndexOf('='); if (i > 0) D[l.Substring(0, i)] = l.Substring(i + 1).Replace("\\n", "\n"); } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        public static void Save() { try { Directory.CreateDirectory(Program.Data); File.WriteAllLines(F, D.Select(k => k.Key + "=" + k.Value.Replace("\r", "").Replace("\n", "\\n"))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        internal static Dictionary<string, string> Snapshot() => new(D);
        internal static void Restore(Dictionary<string, string> s) { D.Clear(); foreach (var k in s) D[k.Key] = k.Value; }
        public static void Recent(string path) => SetList("recent", List("recent").Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).Prepend(path).Take(25));
    }
}
