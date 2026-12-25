using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.Core;
using Karubun.IO;
using Karubun.Layout;

namespace Karubun.Tests
{
    /// <summary>外部ライブラリを使わない小さなテスト実行器。public static void のメソッドを順に実行する。</summary>
    public static partial class Program
    {
        [STAThread]
        public static int Main(string[] a)
        {
            // 無限ループを見つけるため、60 秒で打ち切って止まっていた場所を表示する
            int code = 2; var t = new System.Threading.Thread(() => { try { code = Go(a); } catch (Exception e) { Console.WriteLine(e.GetType() + " " + e.Message + Environment.NewLine + e.StackTrace); } }, 16 << 20); t.SetApartmentState(System.Threading.ApartmentState.STA); t.IsBackground = true; t.Start();
            if (!t.Join(Debugger.IsAttached ? -1 : a.Length > 0 && a[0] is "ui" or "ai" or "lang" ? 1200000 : 90000))
            {
                Console.WriteLine("時間切れ");
#pragma warning disable CS0618
                t.Suspend(); var st = new StackTrace(t, false); t.Resume(); Console.WriteLine(GC.GetTotalMemory(false) >> 20); Console.WriteLine(string.Join(Environment.NewLine, st.ToString().Split((char)10).Take(25))); Environment.Exit(3);
            }
            return code;
        }
        private static int Go(string[] a)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8; Environment.SetEnvironmentVariable("KARUBUN_HOME", Path.Combine(Path.GetTempPath(), a.Length > 0 && a[0] == "lang" ? "karubun-test-lang-" + System.Diagnostics.Process.GetCurrentProcess().Id : "karubun-test")); L.Init(a.Length > 0 && a[0] == "lang" ? "en" : "ja");
            if (a.Length > 0 && a[0] == "lang") return LangTests.Go(a);
            if (a.Length > 1 && a[0] == "render") { Render(DocxReader.Load(a[1]), a.Length > 2 ? a[2] : "out", a.Length > 3 ? int.Parse(a[3]) : 5); return 0; }
            if (a.Length > 2 && a[0] == "pdf") { var d = DocxReader.Load(a[1]); var r = Paginate(d, out var e); Karubun.IO.Pdf.Save(d, r, e, a[2]); return 0; }
            if (a.Length > 3 && a[0] == "rawenc") { Locked.Save(a[2], File.ReadAllBytes(a[1]), a[3]); return 0; }
            if (a.Length > 3 && a[0] == "encrypt") { DocxWriter.Save(DocxReader.Load(a[1]), a[2], false, a[3]); return 0; }
            if (a.Length > 2 && a[0] == "decrypt") { Locked.Ask = _ => a[2]; var dd = DocxReader.Load(a[1]); Console.WriteLine($"{dd.Body.Flat.Length} 段落: " + string.Concat(dd.Body.Flat.Take(3).Select(f => f.P.PlainText + " / "))); return 0; }
            if (a.Length > 1 && a[0] == "sample") { DocxWriter.Save(Sample.Rich(), a[1]); return 0; }
            if (a.Length > 0 && a[0] == "startup") { UiRun.Startup(a.Length > 1); return 0; }
            if (a.Length > 0 && a[0] == "prof") { Prof(); return 0; }
            if (a.Length > 1 && a[0] == "icon") { Icon(a[1]); return 0; }
            if (a.Length > 1 && a[0] == "yomi") { Yomi.Write(a[1]); return 0; }
            if (a.Length > 2 && a[0] == "ui") return UiRun.Go(a);
            if (a.Length > 1 && a[0] == "ai") return AiTests.Go(a[1]);
            int ok = 0, ng = 0; var sw = Stopwatch.StartNew(); string only = a.FirstOrDefault();
            foreach (var t in typeof(Program).Assembly.GetTypes().Where(t => t.Name.EndsWith("Tests")))
                foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(m => m.GetParameters().Length == 0))
                {
                    if (only != null && !(t.Name + "." + m.Name).Contains(only)) continue;
                    try { m.Invoke(null, null); ok++; }
                    catch (TargetInvocationException e) { ng++; Console.WriteLine($"NG {t.Name}.{m.Name}: {e.InnerException.GetType().Name} {e.InnerException.Message}\n{string.Join("\n", e.InnerException.StackTrace.Split('\n').Take(6))}"); }
                }
            Console.WriteLine($"{ok} 件成功 / {ng} 件失敗 ({sw.ElapsedMilliseconds} ms)"); return ng == 0 ? 0 : 1;
        }

        private static void Prof()
        {
            void t(string n, Action f) { var w = Stopwatch.StartNew(); f(); Console.WriteLine($"{n}: {w.ElapsedMilliseconds} ms"); }
            t("游明朝", () => Karubun.Layout.Fonts.Get("游明朝", false, false).Glyph('あ')); t("游ゴシック Light", () => Karubun.Layout.Fonts.Get("游ゴシック Light", false, false).Glyph('あ')); t("Segoe UI Symbol", () => Karubun.Layout.Fonts.Get("Segoe UI Symbol", false, false).Glyph('a'));
            var d = Doc.New(); t("空の文書", () => Paginate(d, out _)); Doc s = null; t("サンプル作成", () => s = Sample.Rich()); t("サンプル組版", () => Paginate(s, out _)); var ms = new MemoryStream(); t("保存", () => DocxWriter.Save(s, ms)); ms.Position = 0; t("読込", () => s = DocxReader.Load(ms)); t("組版", () => Paginate(s, out _));
            var big = d.With(Doc.Main, new Story(Enumerable.Range(0, 10000).Select(i => (Block)new Paragraph(i + string.Concat(Enumerable.Repeat("吾輩は猫である。名前はまだ無い。", 6)))).ToArray())); Engine.Result r = null; Engine e = null; t("1万段落の組版", () => r = Paginate(big, out e)); Console.WriteLine(r.Pages.Count + " ページ");
            var ed = new Editor(big); ed.Select(new Pos(5000, 3), new Pos(5000, 3)); t("1文字入力", () => ed.InsertText("あ")); t("差分の組版", () => { var r2 = new Engine.Result(); foreach (var _ in e.Run(ed.Doc, r, r2)) { } r = r2; }); t("1文字入力2", () => ed.InsertText("い")); t("差分の組版2", () => { var r2 = new Engine.Result(); foreach (var _ in e.Run(ed.Doc, r, r2)) { } });
        }
        public static Engine.Result Paginate(Doc d, out Engine e, Engine.Result old = null) { e = new Engine(); var r = new Engine.Result(); foreach (var _ in e.Run(d, old, r)) { } return r; }
        public static void Render(Doc d, string prefix, int max)
        {
            var r = Paginate(d, out var e); var rd = new Renderer { E = e, ForPrint = false }; Console.WriteLine($"{r.Pages.Count} ページ");
            foreach (var p in r.Pages.Take(max)) { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.PushTransform(new ScaleTransform(1.5, 1.5)); rd.Page(dc, p, r.Pages.Count); } var b = new RenderTargetBitmap((int)(p.W * 1.5), (int)(p.H * 1.5), 96, 96, PixelFormats.Pbgra32); b.Render(v); var en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(b)); using var fs = File.Create($"{prefix}{p.Index + 1}.png"); en.Save(fs); }
        }
    }
    public static class Check
    {
        public static void Eq<T>(T want, T got, string what = "") { if (!EqualityComparer<T>.Default.Equals(want, got)) throw new Exception($"{what} 期待 [{want}] 実際 [{got}]"); }
        public static void True(bool b, string what = "") { if (!b) throw new Exception(what + " が偽"); }
    }
}
