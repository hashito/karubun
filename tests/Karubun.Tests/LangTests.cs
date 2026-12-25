using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using Karubun.Core;
using Karubun.UI;

namespace Karubun.Tests
{
    /// <summary>多言語の試験: ja と en でキーがそろう・ソースが使うキーがある・英語の画面に日本語が残らない。</summary>
    public static class LangTests
    {
        private static int _bad;
        private static void Ng(string s) { _bad++; Console.WriteLine("NG " + s); }
        // 中黒（・）は記号として扱う
        private static readonly Regex Jp = new(@"[\u3040-\u30fa\u30fc-\u30ff\u4e00-\u9fff]");

        public static int Go(string[] args)
        {
            var ja = L.Table("ja"); var en = L.Table("en");
            foreach (var k in ja.Keys.Except(en.Keys)) Ng("en.txt に無いキー: " + k);
            foreach (var k in en.Keys.Except(ja.Keys)) Ng("ja.txt に無いキー: " + k);
            foreach (var kv in en.Where(kv => Jp.IsMatch(kv.Value))) Ng($"en.txt に日本語: {kv.Key}={kv.Value}");
            foreach (var kv in ja) { int a = Regex.Matches(kv.Value, @"\{\d").Count, b = Regex.Matches(en[kv.Key], @"\{\d").Count; if (a != b) Ng($"差し込みの数が違う: {kv.Key}"); }
            Console.WriteLine($"キー: ja {ja.Count} / en {en.Count}");

            // ソースが使うキーが表にある
            var dir = AppDomain.CurrentDomain.BaseDirectory; while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "Karubun"))) dir = Path.GetDirectoryName(dir);
            if (dir != null) { int n = 0; foreach (var f in Directory.GetFiles(Path.Combine(dir, "src", "Karubun"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("\\obj\\"))) foreach (Match m in Regex.Matches(File.ReadAllText(f), @"\bL\.(?:T|F|In\([^,]+,)\s*\(?""([a-z0-9_]+)""")) { n++; if (!en.ContainsKey(m.Groups[1].Value)) Ng($"{Path.GetFileName(f)}: 表に無いキー {m.Groups[1].Value}"); } Console.WriteLine($"ソースのキー参照 {n} 件"); }

            // commands の lang 指定は、日本語の画面のプロセスで確かめる（同じプロセスで画面の言語を切り替えると窓の作り直しが要るため、別に起動する: lang param）
            Compose(); if (args.Length > 1 && args[1] == "param") LangParam(); else English();
            Console.WriteLine(_bad == 0 ? "多言語の試験 成功" : $"多言語の試験 失敗 {_bad} 件"); return _bad == 0 ? 0 : 1;
        }

        private static void Boot() { if (Application.Current != null) return; var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Ui.Init(app.Resources); MainWindow.Startup = null; AiHost.Init(); }

        /// <summary>組み立てた文言も別の言語に置き換えられる（L.ToText）。</summary>
        private static void Compose()
        {
            foreach (var (ja, en) in new[] { ("行間 1.0", "Line spacing 1.0"), ("文字のパネル", "Text panel"), ("上揃え（セル）", "Align top (cell)"), ("「差し込み」の道具（書体・サイズ・スタイルなど）を左に並べて開きます", "Opens the \"Mail merge\" tools (font, size, style, etc.) side by side on the left") })
            { if (L.ToText("en", ja) != en) Ng($"L.ToText(en, {ja}) = {L.ToText("en", ja)}"); if (L.ToText("ja", en) != ja) Ng($"L.ToText(ja, {en}) = {L.ToText("ja", en)}"); }
            if (L.ToText("en", "かるぶんの試験") != "かるぶんの試験") Ng("分けられない文言が変わった");
        }

        /// <summary>日本語の画面で commands に lang: "en" を付けると、組み立てた名前（「行間 1.0」「文字のパネル」など）も英語で返る。</summary>
        private static void LangParam()
        {
            L.Init("ja"); Boot(); AiHost.StartHeadless(Templates.Blank(), null);
            var res = (Dictionary<string, object>)Ai.Json.DeserializeObject(AiHost.HandleLine("{\"id\":1,\"method\":\"commands\",\"params\":{\"args\":false,\"lang\":\"en\"}}"));
            int n = 0; if (!res.ContainsKey("result")) { Ng("commands lang=en が失敗: " + Ai.ToJson(res)); return; }
            foreach (Dictionary<string, object> c in (object[])res["result"]) foreach (var key in new[] { "name", "group", "tip" }) if (c.TryGetValue(key, out var v) && v is string s && Jp.IsMatch(s)) { n++; Ng($"commands lang=en に日本語（{c["id"]} の {key}）: {s}"); }
            var line1 = ((object[])res["result"]).Cast<Dictionary<string, object>>().First(c => (string)c["id"] == "line1");
            if ((string)line1["name"] != "Line spacing 1.0") Ng("commands lang=en の line1 が " + line1["name"]);
            Console.WriteLine($"commands lang=en（日本語の画面）: 日本語の名前 {n} 件");
        }

        /// <summary>英語の画面: 窓・やりたいこと検索の一覧・全ダイアログの文言に日本語が残らない（フォント名・言語名・文書の中身は除く）。</summary>
        private static void English()
        {
            L.Init("en"); Boot();
            var fonts = new HashSet<string>(System.Windows.Media.Fonts.SystemFontFamilies.SelectMany(f => f.FamilyNames.Values).Concat(new[] { "游ゴシック", "游明朝", "游ゴシック Light", "ＭＳ 明朝", "ＭＳ ゴシック", "メイリオ", "BIZ UDPゴシック", "BIZ UDP明朝" }));
            // 言語の名前と、段落番号の書式の見本（文書の書式の値）は日本語のままでよい
            var allowed = new HashSet<string>(L.Langs.Select(l => l.Name).Concat(new[] { "一、二、三、", "ア．イ．ウ．", "イ．ロ．ハ．", "第1条 第2条", "一, 二, 三", "ア, イ, ウ", "イ, ロ, ハ", "１．２．３．", "１, ２, ３", "BIZ UD 明朝・ゴシック", "游明朝・游ゴシック", "ＭＳ 明朝・ＭＳ ゴシック" }));
            var found = new Dictionary<string, string>();
            void check(string where, string s)
            {
                if (string.IsNullOrEmpty(s) || !Jp.IsMatch(s) || allowed.Contains(s)) return; string t = s; foreach (var f in fonts.Where(f => Jp.IsMatch(f)).OrderByDescending(f => f.Length)) t = t.Replace(f, ""); foreach (var a in allowed) t = t.Replace(a, "");
                if (!Jp.IsMatch(t)) return; if (!found.ContainsKey(s)) found[s] = where;
            }
            AiHost.StartHeadless(Templates.Blank(), null);
            Form.Seen = f => { foreach (var s in f.Texts()) check("dialog " + f.W.Title, s); };
            // 窓の文言（上のバー・下のバー・パネル）
            var st = (Dictionary<string, object>)((Dictionary<string, object>)Ai.Json.DeserializeObject(AiHost.HandleLine("{\"id\":1,\"method\":\"screenshot\",\"params\":{}}")))["result"];
            foreach (var w in Application.Current.Windows.OfType<MainWindow>()) foreach (var s in Ui.TextsOf(w)) check("window", s);
            // やりたいこと検索の一覧（名前・分類・説明・引数の選択肢）と、引数を調べるときに組み立てる全ダイアログ
            var res = (Dictionary<string, object>)Ai.Json.DeserializeObject(AiHost.HandleLine("{\"id\":1,\"method\":\"commands\",\"params\":{}}"));
            foreach (Dictionary<string, object> c in (object[])res["result"])
            {
                string id = (string)c["id"]; check("command " + id, (string)c["name"]); check("command " + id, (string)c["group"]); check("command " + id, (string)c["tip"]);
                if (c["args"] is object[] args) foreach (Dictionary<string, object> a in args) { check("arg " + id, (string)a["name"]); if (a.TryGetValue("choices", out var ch)) foreach (var x in (object[])ch) check("choice " + id, x as string); }
            }
            Form.Seen = null;
            foreach (var kv in found.Take(80)) Ng($"英語の画面に日本語（{kv.Value}）: {kv.Key.Replace("\n", " ")}");
            if (found.Count > 80) Ng($"ほか {found.Count - 80} 件");
            L.Init("ja");
        }
    }
}
