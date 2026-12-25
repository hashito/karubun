using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Karubun.Core;
using Karubun.UI;

namespace Karubun.Tests
{
    /// <summary>
    /// コマンド名の読み（ひらがな）を Windows の日本語 IME（MSIME.Japan の逆変換）で作り、src/Karubun/UI/Readings.Data.cs を書く。
    /// 開発時に 1 回動かすだけ。アプリ本体は IME を呼ばない。
    /// </summary>
    public static class Yomi
    {
        [ComImport, Guid("019F7152-E6DB-11d0-83C3-00C04FDDB82E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFELanguage
        {
            [PreserveSig] int Open();
            [PreserveSig] int Close();
            [PreserveSig] int GetJMorphResult(uint req, uint mode, int n, [MarshalAs(UnmanagedType.LPWStr)] string s, IntPtr info, out IntPtr res);
            [PreserveSig] int GetConversionModeCaps(ref uint caps);
            [PreserveSig] int GetPhonetic([MarshalAs(UnmanagedType.BStr)] string s, int start, int len, [MarshalAs(UnmanagedType.BStr)] out string res);
        }
        public static void Write(string path)
        {
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; Ui.Init(app.Resources); MainWindow.Startup = null;
            var w = new MainWindow(Doc.New()); var cmds = (System.Collections.IDictionary)typeof(MainWindow).GetField("_cmd", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(w);
            var ime = (IFELanguage)Activator.CreateInstance(Type.GetTypeFromProgID("MSIME.Japan")); if (ime.Open() != 0) throw new Exception("IME を開けません");
            var sb = new System.Text.StringBuilder("// tests の「Karubun.Tests.exe yomi <このファイル>」で作る。手で直してもよい。\r\nnamespace Karubun.UI\r\n{\r\n    internal static partial class Readings\r\n    {\r\n        static Readings()\r\n        {\r\n");
            foreach (System.Collections.DictionaryEntry e in cmds)
            {
                var c = (Cmd)e.Value; string t = c.Text; string r = ime.GetPhonetic(t, 1, -1, out var y) == 0 && y != null ? y : t;
                string h = MainWindow.Norm(r); if (h == MainWindow.Norm(t)) continue;
                sb.Append($"            Map[\"{c.Id.Replace("\"", "\\\"")}\"] = \"{h.Replace("\"", "\\\"")}\";\r\n");
            }
            ime.Close(); sb.Append("        }\r\n    }\r\n}\r\n"); File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
        }
    }
}
