using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.IO;
using Path = System.IO.Path;

namespace Karubun.UI
{
    /// <summary>
    /// AI からの操作を受ける名前付きパイプ \\.\pipe\karu.karubun.&lt;pid&gt;。1 行 1 リクエストの JSON。
    /// 接続できるのは今の Windows ユーザーだけ（DACL に自分だけを入れ、ネットワークからの接続は拒否）。設定「AI からの操作を受け付ける」がオフなら作らない。
    /// </summary>
    public static class AiPipe
    {
        public const string Prefix = "karu.karubun.";
        public static string Name => Prefix + Process.GetCurrentProcess().Id;
        private static Dispatcher _d; private static Thread _t; private static volatile bool _on; private static readonly SemaphoreSlim One = new(1, 1);

        public static void Start(Dispatcher d) { _d = d; Apply(); }
        /// <summary>設定に合わせてパイプを作る・やめる。</summary>
        public static void Apply()
        {
            if (_d == null) return; bool want = Settings.On("aipipe");
            if (want && _t == null) { _on = true; _t = new Thread(Loop) { IsBackground = true, Name = "ai" }; _t.Start(); }
            else if (!want && _t != null) { _on = false; _t = null; try { using var c = new NamedPipeClientStream(".", Name, PipeDirection.InOut); c.Connect(300); } catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { } }
        }
        public static PipeSecurity Security()
        {
            var sec = new PipeSecurity(); var me = WindowsIdentity.GetCurrent().User;
            sec.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance | PipeAccessRights.Synchronize, AccessControlType.Allow));
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            sec.SetOwner(me); return sec;
        }
        private static void Loop()
        {
            while (_on)
            {
                NamedPipeServerStream s;
                try { s = new NamedPipeServerStream(Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, Security()); }
                catch (IOException) { Thread.Sleep(500); continue; }
                try { s.WaitForConnection(); } catch (IOException) { s.Dispose(); continue; }
                if (!_on) { s.Dispose(); break; }
                new Thread(() => Serve(s)) { IsBackground = true, Name = "ai-conn" }.Start();
            }
        }
        private static void Serve(NamedPipeServerStream s)
        {
            try
            {
                using (s)
                {
                    var r = new StreamReader(s, new UTF8Encoding(false)); var w = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    string line; while (_on && (line = r.ReadLine()) != null)
                    {
                        if (line.Trim() == "") continue; string res;
                        One.Wait(); try { res = (string)_d.Invoke(new Func<string>(() => AiHost.HandleLine(line))); } finally { One.Release(); }
                        w.WriteLine(res);
                    }
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or TaskCanceledException or OperationCanceledException) { }
        }
    }

    /// <summary>karubun.exe ai … の入口（CLI）。</summary>
    public static class AiCli
    {
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindFirstFile(string name, out FindData d);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool FindNextFile(IntPtr h, out FindData d);
        [DllImport("kernel32.dll")] private static extern bool FindClose(IntPtr h);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        private struct FindData { public uint Attr; public long C, A, W; public uint SizeH, SizeL, R0, R1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt; }

        private static TextWriter _out;
        private static void Out(string s) => _out.WriteLine(s);

        /// <summary>終了コード: 0 成功、1 返事が失敗、2 使い方・接続の誤り。</summary>
        public static int Main(string[] args)
        {
            AttachConsole(-1); Encoding enc; try { int cp = Console.OutputEncoding.CodePage; enc = cp is 65001 or 0 ? new UTF8Encoding(false) : Encoding.GetEncoding(cp); } catch (IOException) { enc = new UTF8Encoding(false); }
            _out = new StreamWriter(Console.OpenStandardOutput(), enc) { AutoFlush = true, NewLine = "\n" };
            try { return Go(args); }
            catch (AiError e) { Out(AiHost.Reply(null, false, AiHost.Err(e))); return 2; }
        }
        private static int Go(string[] args)
        {
            bool launch = false, headless = false, save = false; string file = null, script = null, lang = null; int pid = 0; var rest = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--launch") launch = true;
                else if (a == "--headless") headless = true;
                else if (a == "--save") save = true;
                else if (a == "--file" && i + 1 < args.Length) file = args[++i];
                else if (a == "--script" && i + 1 < args.Length) { script = args[++i]; headless = true; }
                else if (a == "--pid" && i + 1 < args.Length) { if (!int.TryParse(args[++i], out pid)) throw new AiError("bad_request", "--pid " + args[i]); } else if (a == "--lang" && i + 1 < args.Length) lang = args[++i]; else rest.Add(a);
            }
            string method = rest.Count > 0 ? rest[0] : script != null ? null : "help"; if (lang != null) L.Init(lang);
            if (method == "help" || method == "--help" || method == "-h") { _out.Write(AiHost.HelpText()); return 0; }
            string pjson = rest.Count > 1 ? ParamsText(string.Join(" ", rest.Skip(1))) : "{}";
            if (headless) return Headless(file, script, method, pjson, save, lang);
            if (file != null) throw new AiError("bad_request", L.T("file_is_used_together_with_headless"));
            var name = FindPipe(pid);
            if (name == null && launch) name = Launch();
            if (name == null) throw new AiError("not_running", L.T("no_running_karu_bun_that_accepts"));
            using var c = new NamedPipeClientStream(".", name, PipeDirection.InOut); c.Connect(5000);
            var w = new StreamWriter(c, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" }; var r = new StreamReader(c, new UTF8Encoding(false));
            w.WriteLine("{\"id\":1,\"method\":" + Ai.ToJson(method) + ",\"params\":" + pjson + "}"); string res = r.ReadLine() ?? throw new AiError("disconnected", L.T("there_was_no_response"));
            Out(res); return res.Contains("\"ok\":true") ? 0 : 1;
        }
        /// <summary>params の JSON。@ファイル名ならその中身、- なら標準入力。</summary>
        private static string ParamsText(string s)
        {
            s = s.Trim(); if (s == "-") s = Console.In.ReadToEnd(); else if (s.StartsWith("@")) s = File.ReadAllText(s.Substring(1), Encoding.UTF8);
            try { if (Ai.Json.DeserializeObject(s) is not Dictionary<string, object>) throw new ArgumentException(L.T("not_an_object")); }
            catch (ArgumentException e) { throw new AiError("bad_request", L.T("cannot_read_the_params_json_in") + e.Message); }
            return s;
        }
        public static List<string> Pipes()
        {
            var l = new List<string>(); var h = FindFirstFile(@"\\.\pipe\*", out var d); if (h == new IntPtr(-1)) return l;
            try { do { if (d.Name != null && d.Name.StartsWith(AiPipe.Prefix)) l.Add(d.Name); } while (FindNextFile(h, out d)); } finally { FindClose(h); }
            return l;
        }
        private static string FindPipe(int pid)
        {
            var l = Pipes().Select(n => (n, ok: int.TryParse(n.Substring(AiPipe.Prefix.Length), out int p), p)).Where(x => x.ok && (pid == 0 || x.p == pid)).ToList();
            DateTime Start(int p) { try { return Process.GetProcessById(p).StartTime; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return DateTime.MinValue; } }
            return l.Where(x => Start(x.p) > DateTime.MinValue).OrderByDescending(x => Start(x.p)).Select(x => x.n).FirstOrDefault();
        }
        private static string Launch()
        {
            var exe = Process.GetCurrentProcess().MainModule.FileName; var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
            var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < 20) { Thread.Sleep(250); var n = FindPipe(0); if (n != null) return n; if (p.HasExited) break; }
            return null;
        }

        // ---- 画面なし ----
        private static int Headless(string file, string script, string method, string pjson, bool save, string lang)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Settings.Load(); L.Init(lang ?? Settings.Get("lang", "auto")); Ui.Init(app.Resources); Locked.Ask = MainWindow.AskPassword;
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; AiHost.Init(); int code = 0;
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    Doc d = Templates.Blank(); string path = null;
                    if (file != null) { path = Path.GetFullPath(file); if (File.Exists(path)) d = Files.Load(path); }
                    AiHost.StartHeadless(d, path);
                    var steps = new List<(string M, string P)>();
                    if (script != null)
                    {
                        var o = Ai.Json.DeserializeObject(File.ReadAllText(script, Encoding.UTF8)); var arr = o is Dictionary<string, object> so && so.TryGetValue("steps", out var st) ? st : o;
                        foreach (var x in (System.Collections.IEnumerable)arr) { var sd = (Dictionary<string, object>)x; steps.Add((Convert.ToString(sd["method"]), Ai.ToJson(sd.TryGetValue("params", out var pp) ? pp : new Dictionary<string, object>()))); }
                    }
                    else steps.Add((method, pjson));
                    if (save) steps.Add(("save", "{}"));
                    int n = 0;
                    foreach (var (m, pj) in steps)
                    {
                        string res = AiHost.HandleLine("{\"id\":" + ++n + ",\"method\":" + Ai.ToJson(m) + ",\"params\":" + pj + "}"); Out(res);
                        if (!res.Contains("\"ok\":true")) { code = 1; break; }
                        if (AiHost.Closed) break;
                    }
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or ArgumentException or InvalidCastException or KeyNotFoundException or InvalidOperationException) { Out(AiHost.Reply(null, false, new Dictionary<string, object> { ["code"] = "failed", ["message"] = e.Message })); code = 2; }
                catch (AiError e) { Out(AiHost.Reply(null, false, AiHost.Err(e))); code = 1; }
                finally { foreach (var w in app.Windows.OfType<MainWindow>().ToList()) { w.Ed.MarkSaved(); w.Close(); } app.Shutdown(); }
            }));
            app.Run(); return code;
        }
    }
}
