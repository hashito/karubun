using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Karubun.Core;
using Karubun.UI;

namespace Karubun.Tests
{
    /// <summary>
    /// AI からの操作（プロトコル 1）の試験。画面なし（--headless と同じ）で動かす。
    /// 1) 台帳の全コマンドに args の説明がある（または引数なし）  2) AI から run してもダイアログ・メニューが出ない  3) 書く→見出し→読む→docx 保存→開き直す
    /// </summary>
    public static class AiTests
    {
        private static int _bad;
        private static void Ng(string s) { _bad++; Console.WriteLine("NG " + s); }
        private static Dictionary<string, object> Call(string m, object p = null)
        {
            var line = AiHost.HandleLine(Ai.ToJson(new Dictionary<string, object> { ["id"] = 1, ["method"] = m, ["params"] = p ?? new Dictionary<string, object>() }));
            return (Dictionary<string, object>)Ai.Json.DeserializeObject(line);
        }
        private static object Ok(string m, object p = null) { var r = Call(m, p); if (!(bool)r["ok"]) { Ng($"{m} {Ai.ToJson(p)} → {Ai.ToJson(r["error"])}"); return null; } return r["result"]; }
        private static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        public static int Go(string dir)
        {
            Directory.CreateDirectory(dir); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Ui.Init(app.Resources); Settings.Set("autosave", 60); MainWindow.Startup = null; AiHost.Init();
            app.Dispatcher.UnhandledException += (_, e) => { e.Handled = true; Ng("イベント " + e.Exception.GetType().Name + " " + e.Exception.Message); };
            E2E(dir); ChartType(); Commands(dir);
            Console.WriteLine(_bad == 0 ? "AI 試験 成功" : $"AI 試験 失敗 {_bad} 件"); return _bad == 0 ? 0 : 1;
        }

        /// <summary>選択の場所を変えながら、全コマンドの args の説明と、ダイアログが出ないことを確かめる。</summary>
        private static void Commands(string dir)
        {
            var d0 = Sample.Rich(); var f = d0.Body.Flat; string csv = Path.GetFullPath(Path.Combine(dir, "ai-merge.csv")); File.WriteAllText(csv, "name,city\r\nA,Tokyo\r\nB,Osaka\r\n", System.Text.Encoding.UTF8);
            int tp = Array.FindIndex(f, x => x.Cell != null);
            Dictionary<string, object> Obj<T>() { for (int i = 0; i < f.Length; i++) { int o = 0; foreach (var r in f[i].P.Runs) { if (r.Obj is T) return D("para", i, "start", o, "end", o + 1); o += r.Text.Length; } } return null; }
            Dictionary<string, object> Fill(string id) { var c = (Dictionary<string, object>)((object[])Ok("commands", D("id", id)))[0]; var a = new Dictionary<string, object>(); foreach (Dictionary<string, object> x in (object[])c["args"] ?? new object[0]) if ((bool)x["required"]) a[(string)x["name"]] = x.ContainsKey("choices") ? 0 : ((string)x["type"]).StartsWith("number") || (string)x["type"] == "int" ? 1 : (string)x["type"] == "bool" ? (object)true : "A"; return a; }
            var places = new List<(string Name, Action Setup)>
            {
                ("本文", () => Ok("select", D("para", 2, "start", 0, "end", 3))),
                ("編集後", () => { Ok("write", D("at", "end", "text", "x")); Ok("write", D("at", "end", "text", "y")); Ok("undo"); }),
                ("表", () => Ok("select", D("para", tp, "start", 0))),
                ("表の範囲", () => Ok("select", D("para", tp, "start", 0, "endPara", tp + 1, "end", 0))),
                ("画像", () => Ok("select", Obj<ImageObj>())),
                ("図形", () => Ok("select", Obj<ShapeObj>())),
                ("グラフ", () => { Ok("select", D("at", "end")); Ok("run", D("id", "chart", "args", Fill("chart"))); Ok("select", Obj<ChartObj>() ?? D("at", "end")); var r = (Dictionary<string, object>)Ok("read", D("find", "\uFFFC")); var m = (object[])r["matches"]; if (m.Length > 0) { var last = (Dictionary<string, object>)m[m.Length - 1]; Ok("select", D("para", last["para"], "start", last["start"], "end", last["end"])); } }),
                ("浮いた図形", () => { Ok("select", D("at", "end")); Ok("run", D("id", "shapes", "args", D("shape", "rect"))); var r = (Dictionary<string, object>)Ok("read", D("find", "\uFFFC")); var m = (object[])r["matches"]; var last = (Dictionary<string, object>)m[m.Length - 1]; Ok("select", D("para", last["para"], "start", last["start"], "end", last["end"])); }),
                ("ヘッダー", () => Ok("run", D("id", "hfgo"))),
                ("2 つ目のセクションのヘッダー", () => { Ok("select", D("at", "end")); Ok("run", D("id", "breaks", "args", D("choice", "3"))); Ok("select", D("at", "end")); Ok("run", D("id", "hfgo")); }),
                ("差し込み", () => Ok("run", D("id", "mergedata", "args", D("path", csv)))),
            };
            var schema = new Dictionary<string, object>(); var all = new List<string>(); var t = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (name, setup) in places)
            {
                AiHost.StartHeadless(d0, null); setup(); var list = (object[])Ok("commands") ?? new object[0];
                foreach (Dictionary<string, object> c in list) { string id = (string)c["id"]; if (!all.Contains(id)) all.Add(id); if (c["args"] != null && !schema.ContainsKey(id)) schema[id] = c["args"]; }
            }
            var none = all.Where(id => !schema.ContainsKey(id)).ToList();
            Console.WriteLine($"コマンド {all.Count} 件、args の説明あり {schema.Count} 件（{t.ElapsedMilliseconds} ms）");
            if (none.Count > 0) Ng("args の説明が無いコマンド: " + string.Join(" ", none));

            // AI から run してもダイアログ・メニューが出ない（出たら modal_blocked・固まったら時間切れ）
            var skip = new HashSet<string> { "close", "new", "newwin", "nextwin", "arrange", "copy", "cut", "paste", "pastetext", "speak", "full", "dark", "macrorec" };
            var codes = new Dictionary<string, int>(); int n = 0;
            foreach (var (name, setup) in places.Where(p => p.Name is "本文" or "表" or "画像" or "図形"))
                foreach (var id in all.Where(x => !skip.Contains(x)))
                {
                    AiHost.StartHeadless(d0, null); setup();
                    var r = Call("run", D("id", id)); n++;
                    string code = (bool)r["ok"] ? "ok" : (string)((Dictionary<string, object>)r["error"])["code"]; codes[code] = codes.TryGetValue(code, out var k) ? k + 1 : 1;
                    if (code is "modal_blocked" or "internal") Ng($"run {id}（{name}）→ {code}: {((Dictionary<string, object>)r["error"])["message"]}");
                    if (AiHost.ClosePopups() > 0) Ng($"run {id}（{name}）のあとにメニューが開いていた");
                    if (Application.Current.Windows.OfType<Window>().Any(w => w.IsVisible && w is not MainWindow)) Ng($"run {id}（{name}）のあとに窓が開いていた");
                    foreach (var w in Application.Current.Windows.OfType<MainWindow>().ToList()) { w.Ed.MarkSaved(); w.Close(); }
                }
            Console.WriteLine($"run {n} 回: " + string.Join("、", codes.Select(x => x.Key + " " + x.Value)) + $"（{t.ElapsedMilliseconds} ms）");
        }

        /// <summary>選択肢の項目（run chart の type）を args で渡すと、その値が入る。選べない値は invalid_args（以前は NullReferenceException で internal になった）。</summary>
        private static void ChartType()
        {
            AiHost.StartHeadless(Templates.Blank(), null);
            var c = (Dictionary<string, object>)((object[])Ok("commands", D("id", "chart")))[0];
            var type = ((object[])c["args"]).Cast<Dictionary<string, object>>().First(a => (string)a["name"] == "type"); var choices = ((object[])type["choices"]).Cast<string>().ToArray();
            foreach (var v in new object[] { choices[2], 1, "Line", "横棒" })
            {
                var r = Call("run", D("id", "chart", "args", D("type", v)));
                if (!(bool)r["ok"]) { Ng($"run chart type={v} → {Ai.ToJson(r["error"])}"); continue; }
                var got = (string)((Dictionary<string, object>)((Dictionary<string, object>)((object[])((Dictionary<string, object>)r["result"])["dialogs"])[0])["fields"])["type"];
                string want = v is int i ? choices[i] : v as string == "Line" ? choices[2] : v as string == "横棒" ? choices[1] : (string)v;
                if (got != want) Ng($"run chart type={v} で種類が {got}（{want} のはず）");
            }
            var bad = Call("run", D("id", "chart", "args", D("type", "nope")));
            if ((bool)bad["ok"] || (string)((Dictionary<string, object>)bad["error"])["code"] != "invalid_args") Ng("run chart type=nope が invalid_args にならない: " + Ai.ToJson(bad));
            Ok("close", D("discard", true));
            Console.WriteLine("グラフの種類（選択肢の args）済み");
        }

        /// <summary>段落を書く → 見出しにする → 読む → docx に保存 → 開き直して読む。</summary>
        private static void E2E(string dir)
        {
            AiHost.StartHeadless(Templates.Blank(), null); string path = Path.GetFullPath(Path.Combine(dir, "ai-e2e.docx")); if (File.Exists(path)) File.Delete(path);
            Ok("write", D("at", "end", "text", "AI の見出し")); Ok("write", D("para", 0, "style", "h1"));
            Ok("write", D("at", "end", "text", "本文の段落です。", "char", D("bold", true)));
            var r = (Dictionary<string, object>)Ok("read", D("runs", true)); var ps = (object[])r["paragraphs"]; var p0 = (Dictionary<string, object>)ps[0]; var p1 = (Dictionary<string, object>)ps[1];
            if ((string)p0["text"] != "AI の見出し" || !Equals(p0["outline"], 1)) Ng("見出しが読めない: " + Ai.ToJson(p0));
            if ((string)p1["text"] != "本文の段落です。" || p1.ContainsKey("outline")) Ng("本文が読めない: " + Ai.ToJson(p1));
            // 1 回の write は 1 回の「元に戻す」
            Ok("undo"); var r2 = (Dictionary<string, object>)Ok("read"); if ((int)r2["total"] != 1) Ng("write 1 回が 1 回の元に戻すで戻らない: " + Ai.ToJson(r2)); Ok("redo");
            var miss = Call("saveAs"); if ((bool)miss["ok"] || (string)((Dictionary<string, object>)miss["error"])["code"] != "missing_args") Ng("path なしの saveAs が missing_args にならない");
            Ok("saveAs", D("path", path)); if (!File.Exists(path)) Ng("docx が保存されない");
            var ex = Call("saveAs", D("path", path)); if ((bool)ex["ok"]) Ng("overwrite なしで上書きできてしまう");
            AiHost.StartHeadless(Templates.Blank(), null); Ok("open", D("path", path));
            var r3 = (Dictionary<string, object>)Ok("read"); var q = ((object[])r3["paragraphs"]).Cast<Dictionary<string, object>>().ToList();
            if (q.Count < 2 || (string)q[0]["text"] != "AI の見出し" || !Equals(q[0]["outline"], 1) || (string)q[1]["text"] != "本文の段落です。") Ng("開き直した中身が違う: " + Ai.ToJson(r3));
            var st = (Dictionary<string, object>)Ok("state"); if ((bool)st["dirty"]) Ng("開き直した直後に dirty");
            var cl = Call("write", D("at", "end", "text", "x")); var c2 = Call("close"); if ((bool)c2["ok"]) Ng("未保存で close できてしまう"); Ok("close", D("discard", true));
            Console.WriteLine("E2E: 書く→見出し→読む→docx→開き直す 済み");
        }
    }
}
