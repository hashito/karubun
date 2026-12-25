using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Karubun.UI
{
    /// <summary>
    /// 文書に入れる「アイコン」機能の絵。すべてこのアプリのために線で描いたもの（24×24 の座標）。
    /// アイコン用フォントや他社の素材集は使わない（フォントの字形を文書に書き出すと利用条件の外になるため）。
    /// </summary>
    public static class DocIcons
    {
        public static readonly (string Id, string Name, string Path)[] List =
        {
            ("home", L.T("house"), "M3,11 L12,3 L21,11 M5.5,9 V20.5 H18.5 V9 M10,20.5 V14 H14 V20.5"),
            ("person", L.T("person"), "M16,7 A4,4 0 1 1 8,7 A4,4 0 1 1 16,7 M4,21 C4,14.5 20,14.5 20,21"),
            ("people", L.T("people"), "M12.5,8 A3.5,3.5 0 1 1 5.5,8 A3.5,3.5 0 1 1 12.5,8 M2.5,20 C2.5,14 15.5,14 15.5,20 M15,4.8 A3.2,3.2 0 1 1 15,11.2 M17.5,14.2 C20,14.8 21.5,17 21.5,20"),
            ("phone", L.T("phone"), "M6,3 H9.5 L11,8 L8.6,9.6 C9.6,12.2 11.8,14.4 14.4,15.4 L16,13 L21,14.5 V18 C21,19.7 19.7,21 18,21 C10,20.4 3.6,14 3,6 C3,4.3 4.3,3 6,3 Z"),
            ("mail", L.T("mail"), "M3,6 H21 V18 H3 Z M3,6 L12,13 L21,6"),
            ("calendar", L.T("calendar"), "M4,5 H20 V20 H4 Z M4,9.5 H20 M8,3 V7 M16,3 V7 M8,13 H9 M11.5,13 H12.5 M15,13 H16 M8,16.5 H9 M11.5,16.5 H12.5"),
            ("clock", L.T("clock"), "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,7 V12 L15.5,14.5"),
            ("star", L.T("star"), "M12,3 L14.6,8.9 L21,9.5 L16.2,13.7 L17.6,20 L12,16.7 L6.4,20 L7.8,13.7 L3,9.5 L9.4,8.9 Z"),
            ("heart", L.T("heart"), "M12,20 C5,15 3,11.5 3,8.5 C3,5.5 5.3,4 7.5,4 C9.5,4 11,5.2 12,7 C13,5.2 14.5,4 16.5,4 C18.7,4 21,5.5 21,8.5 C21,11.5 19,15 12,20 Z"),
            ("check", L.T("check"), "M4,12.5 L9.5,18 L20,6"),
            ("cross", L.T("cross_mark"), "M5,5 L19,19 M19,5 L5,19"),
            ("warning", L.T("caution"), "M12,3 L22,20 H2 Z M12,9 V14 M12,17 V17.3"),
            ("info", L.T("notice"), "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 V17 M12,7.6 V7.9"),
            ("idea", L.T("light_bulb"), "M9.5,17.5 H14.5 M10.5,20.5 H13.5 M9,15 C7,13.5 5.5,11.5 5.5,9 A6.5,6.5 0 0 1 18.5,9 C18.5,11.5 17,13.5 15,15 V17.5 H9 Z"),
            ("flag", L.T("flag"), "M5,21 V3 M5,4 H18 L15,8.5 L18,13 H5"),
            ("lock", L.T("key"), "M5,11 H19 V21 H5 Z M8,11 V7.5 A4,4 0 0 1 16,7.5 V11 M12,15 V17"),
            ("sun", L.T("sunny"), "M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12 M12,2.5 V5 M12,19 V21.5 M2.5,12 H5 M19,12 H21.5 M5.3,5.3 L7,7 M17,17 L18.7,18.7 M5.3,18.7 L7,17 M17,7 L18.7,5.3"),
            ("cloud", L.T("cloudy"), "M7,18.5 H17.5 A4,4 0 0 0 17.5,10.5 A6,6 0 0 0 6,11 A3.75,3.75 0 0 0 7,18.5 Z"),
            ("arrow", L.T("arrow"), "M3,12 H20 M14,6 L20,12 L14,18"),
            ("pin", L.T("location"), "M12,21 C7,15 5,12 5,9 A7,7 0 0 1 19,9 C19,12 17,15 12,21 Z M14.5,9 A2.5,2.5 0 1 1 9.5,9 A2.5,2.5 0 1 1 14.5,9"),
            ("camera", L.T("camera"), "M3,7.5 H7.5 L9,5 H15 L16.5,7.5 H21 V19 H3 Z M15.5,13 A3.5,3.5 0 1 1 8.5,13 A3.5,3.5 0 1 1 15.5,13"),
            ("chart", L.T("chart"), "M4,3.5 V20 H20.5 M8,16.5 V12 M12,16.5 V7.5 M16,16.5 V10"),
            ("book", L.T("book"), "M12,6 C9.5,4 6,3.8 3,4.5 V19 C6,18.3 9.5,18.5 12,20.5 C14.5,18.5 18,18.3 21,19 V4.5 C18,3.8 14.5,4 12,6 V20.5"),
            ("cart", L.T("shopping"), "M2.5,4 H5.5 L8,15 H18 L20.5,7 H6.5 M10.5,19.5 A1.5,1.5 0 1 1 7.5,19.5 A1.5,1.5 0 1 1 10.5,19.5 M18.5,19.5 A1.5,1.5 0 1 1 15.5,19.5 A1.5,1.5 0 1 1 18.5,19.5"),
            ("music", L.T("music"), "M9,18 V5.5 L19,3.5 V16 M9,18 A2.5,2 0 1 1 4,18 A2.5,2 0 1 1 9,18 M19,16 A2.5,2 0 1 1 14,16 A2.5,2 0 1 1 19,16"),
            ("target", L.T("target"), "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M17,12 A5,5 0 1 1 7,12 A5,5 0 1 1 17,12 M13,12 A1,1 0 1 1 11,12 A1,1 0 1 1 13,12"),
        };

        private static readonly Dictionary<string, Geometry> Cache = new();
        public static Geometry Geo(string id)
        {
            if (Cache.TryGetValue(id, out var g)) return g;
            var e = List.FirstOrDefault(x => x.Id == id); if (e.Path == null) return null;
            g = Geometry.Parse(e.Path); g.Freeze(); return Cache[id] = g;
        }

        /// <summary>24×24 の線画を size の正方形に描く。</summary>
        public static void Draw(DrawingContext dc, string id, Rect r, Brush b, double weight = 1.8)
        {
            var g = Geo(id); if (g == null) return; double k = Math.Min(r.Width, r.Height) / 24;
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, r.X + (r.Width - 24 * k) / 2, r.Y + (r.Height - 24 * k) / 2));
            dc.DrawGeometry(null, new Pen(b, weight) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g); dc.Pop();
        }

        /// <summary>文書に入れる PNG（透明の背景）。</summary>
        public static BitmapSource Render(string id, Brush b, int px = 256)
        {
            var v = new DrawingVisual(); using (var dc = v.RenderOpen()) Draw(dc, id, new Rect(px * 0.04, px * 0.04, px * 0.92, px * 0.92), b);
            var bm = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); bm.Render(v); bm.Freeze(); return bm;
        }
    }

    /// <summary>アイコン選びの 1 マス。</summary>
    internal sealed class DocIconTile : FrameworkElement
    {
        private readonly string _id; public bool On; private bool _over;
        public DocIconTile(string id) { _id = id; Width = Height = 40; Cursor = System.Windows.Input.Cursors.Hand; }
        protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e) { _over = true; InvalidateVisual(); }
        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { _over = false; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc) { dc.DrawRoundedRectangle(On ? Ui.On : _over ? Ui.HoverB : Brushes.White, null, new Rect(1, 1, ActualWidth - 2, ActualHeight - 2), 6, 6); DocIcons.Draw(dc, _id, new Rect(8, 8, ActualWidth - 16, ActualHeight - 16), On ? Ui.Accent : Ui.Ink, 1.6); }
    }
}
