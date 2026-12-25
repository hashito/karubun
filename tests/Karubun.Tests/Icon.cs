using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.UI;

namespace Karubun.Tests
{
    public static partial class Program
    {
        /// <summary>アプリの印（藍の角丸に白い「ぶ」、線で描いたもの）から .ico を作る。各大きさを PNG で入れる。</summary>
        public static void Icon(string path)
        {
            var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 256 }; var pngs = new List<byte[]>();
            foreach (int s in sizes)
            {
                var v = new DrawingVisual(); using (var dc = v.RenderOpen()) Badge.Draw(dc, new Rect(s * 0.03, s * 0.03, s * 0.94, s * 0.94));
                var b = new RenderTargetBitmap(s, s, 96, 96, PixelFormats.Pbgra32); b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var ms = new MemoryStream(); e.Save(ms); pngs.Add(ms.ToArray());
                if (s == 256) File.WriteAllBytes(Path.ChangeExtension(path, ".png"), ms.ToArray());
            }
            using var f = new BinaryWriter(File.Create(path)); f.Write((short)0); f.Write((short)1); f.Write((short)sizes.Length); int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); f.Write((byte)0); f.Write((byte)0); f.Write((short)1); f.Write((short)32); f.Write(pngs[i].Length); f.Write(off); off += pngs[i].Length; }
            foreach (var p in pngs) f.Write(p);
        }
    }
}
