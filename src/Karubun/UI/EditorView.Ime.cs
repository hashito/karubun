using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Karubun.Core;

namespace Karubun.UI
{
    /// <summary>日本語入力（IME）。変換中の文字を本文の中に直接表示し、候補窓をカーソル位置に出す。</summary>
    public sealed partial class EditorView
    {
        [DllImport("imm32.dll")] private static extern IntPtr ImmGetContext(IntPtr h);
        [DllImport("imm32.dll")] private static extern bool ImmReleaseContext(IntPtr h, IntPtr c);
        [DllImport("imm32.dll")] private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
        [DllImport("imm32.dll")] private static extern IntPtr ImmAssociateContext(IntPtr h, IntPtr c);
        [DllImport("imm32.dll", CharSet = CharSet.Unicode)] private static extern int ImmGetCompositionStringW(IntPtr c, int idx, byte[] buf, int len);
        [DllImport("imm32.dll")] private static extern bool ImmSetCandidateWindow(IntPtr c, ref CandForm f);
        [DllImport("imm32.dll")] private static extern bool ImmSetCompositionWindow(IntPtr c, ref CompForm f);
        [DllImport("imm32.dll")] private static extern bool ImmNotifyIME(IntPtr c, int a, int i, int v);
        [DllImport("msctf.dll")] private static extern int TF_CreateThreadMgr(out ITfThreadMgr m);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr h, int m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] private struct CandForm { public int Index, Style, X, Y, L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] private struct CompForm { public int Style, X, Y, L, T, R, B; }
        [ComImport, Guid("aa80e801-2021-11d2-93e0-0060b067b86e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITfThreadMgr { void Activate(out int id); void Deactivate(); void CreateDocumentMgr(out IntPtr d); void EnumDocumentMgrs(out IntPtr e); void GetFocus(out IntPtr d); void SetFocus(IntPtr d); void AssociateFocus(IntPtr h, IntPtr n, out IntPtr p); void IsThreadFocus([MarshalAs(UnmanagedType.Bool)] out bool f); void GetFunctionProvider(ref Guid g, out IntPtr p); void EnumFunctionProviders(out IntPtr e); void GetGlobalCompartment(out IntPtr c); }

        private HwndSource _src; private bool _ime; private IntPtr _ctx, _prev, _defWnd; private static ITfThreadMgr _tf; private static bool _tfTried; private Doc _base; private Pos _basePos; private bool _composing; private CharFmt _compFmt;
        public bool Composing => _composing;

        private void Attach() { if (_src == null && PresentationSource.FromVisual(this) is HwndSource s) { _src = s; s.AddHook(Hook); if (HasFocus) ImeOn(); } }
        private void Unhook() { ImeOff(); _src?.RemoveHook(Hook); _src = null; }
        private void ImeOn()
        {
            Attach(); if (_src == null || _ime) return; _ime = true; _defWnd = ImmGetDefaultIMEWnd(IntPtr.Zero); if (_defWnd == IntPtr.Zero) return; _ctx = ImmGetContext(_defWnd); _prev = ImmAssociateContext(_src.Handle, _ctx);
            // WPF 既定の TSF 文書を外し、IMM メッセージとして受け取る
            if (!_tfTried) { _tfTried = true; TF_CreateThreadMgr(out _tf); }
            _tf?.SetFocus(IntPtr.Zero);
        }
        private void ImeOff() { if (!_ime) return; EndIme(); _ime = false; if (_src != null && _ctx != IntPtr.Zero) ImmAssociateContext(_src.Handle, _prev); if (_ctx != IntPtr.Zero) ImmReleaseContext(_defWnd, _ctx); _ctx = IntPtr.Zero; }
        /// <summary>クリックなどで入力位置が変わる前に、変換中の文字を確定する。</summary>
        public void EndIme() { if (!_composing || _ctx == IntPtr.Zero) return; var c = ImmGetContext(_src.Handle); ImmNotifyIME(c, 0x15, 1, 0); ImmReleaseContext(_src.Handle, c); if (_composing) Compose("", null, 0); }

        private IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (!HasFocus) return IntPtr.Zero;
            switch (msg)
            {
                case 0x281: handled = true; return DefWindowProcW(h, msg, w, new IntPtr(l.ToInt64() & ~0x80000000L)); // WM_IME_SETCONTEXT: 既定の変換窓を出さない
                case 0x10D: handled = true; Candidate(); return IntPtr.Zero; // WM_IME_STARTCOMPOSITION
                case 0x10E: if (_composing) Compose("", null, 0); handled = true; return IntPtr.Zero;
                case 0x10F:
                    {
                        handled = true; var c = ImmGetContext(h); if (c == IntPtr.Zero) return IntPtr.Zero; long f = l.ToInt64();
                        if ((f & 0x800) != 0) { string r = Get(c, 0x800); if (_composing) Compose("", null, 0); if (r.Length > 0) { if (!Locked) Ed.InsertText(r, "ime"); } }
                        if ((f & 0x8) != 0) { string s = Get(c, 8); byte[] at = Bytes(c, 0x10); int cur = ImmGetCompositionStringW(c, 0x80, null, 0) & 0xFFFF; if (!Locked) Compose(s, at, Math.Min(cur, s.Length)); } else if (f == 0) Compose("", null, 0);
                        ImmReleaseContext(h, c); Candidate(); return IntPtr.Zero;
                    }
                case 0x286: handled = true; return IntPtr.Zero; // WM_IME_CHAR（確定文字は上で処理済み）
                case 0x51: _ime = false; ImeOn(); break;         // 入力言語の切り替え
            }
            return IntPtr.Zero;
        }
        private static byte[] Bytes(IntPtr c, int idx) { int n = ImmGetCompositionStringW(c, idx, null, 0); if (n <= 0) return new byte[0]; var b = new byte[n]; ImmGetCompositionStringW(c, idx, b, n); return b; }
        private static string Get(IntPtr c, int idx) => Encoding.Unicode.GetString(Bytes(c, idx));

        internal void Compose(string s, byte[] attr, int cur)
        {
            if (!_composing)
            {
                if (s.Length == 0) return; if (Ed.ReadOnly || Ed.Doc.Set.Protect is "readOnly" or "comments" or "forms") return; _compFmt = Ed.TypingFmt(); if (Ed.HasSel) Ed.DeleteSel(); _base = Ed.Doc; _basePos = Ed.Caret; _composing = true;
            }
            if (s.Length == 0) { _composing = false; Ed.Preview(_base, _basePos); _base = null; return; }
            // 注目している文節は太い下線、それ以外は細い下線
            var runs = new List<Run>(); int i = 0; while (i < s.Length) { bool t = attr != null && i < attr.Length && attr[i] is 1 or 3; int j = i; while (j < s.Length && (attr != null && j < attr.Length && attr[j] is 1 or 3) == t) j++; runs.Add(new Run(s.Substring(i, j - i), _compFmt with { Underline = t ? "thick" : "dotted", Ins = null, UColor = null })); i = j; }
            var st = _base[Ed.StoryId]; Ed.Preview(_base.With(Ed.StoryId, st.SetPara(_basePos.P, st[_basePos.P].Splice(_basePos.O, _basePos.O, runs))), new Pos(_basePos.P, _basePos.O + cur));
        }
        private void Candidate()
        {
            if (_src == null || (CaretRect(_composing ? _basePos : null)) is not { } r) return; var pt = _sf.TransformToAncestor((System.Windows.Media.Visual)_src.RootVisual).Transform(r.TopLeft); var m = _src.CompositionTarget.TransformToDevice; var a = m.Transform(pt); var b = m.Transform(new Vector(Math.Max(2, r.Width), r.Height)); var c = ImmGetContext(_src.Handle); if (c == IntPtr.Zero) return;
            var f = new CandForm { Index = 0, Style = 0x80, X = (int)a.X, Y = (int)(a.Y + b.Y), L = (int)a.X, T = (int)a.Y, R = (int)(a.X + b.X), B = (int)(a.Y + b.Y + 4) }; ImmSetCandidateWindow(c, ref f); var g = new CompForm { Style = 2, X = (int)a.X, Y = (int)a.Y }; ImmSetCompositionWindow(c, ref g); ImmReleaseContext(_src.Handle, c);
        }
    }
}
