namespace Karubun.UI
{
    /// <summary>やりたいこと検索で、コマンド名を読み（ひらがな）でも探せるようにする表。tools で作り直せる。</summary>
    internal static partial class Readings
    {
        private static readonly Dictionary<string, string> Map = new();
        public static string Of(string id, string text) => Map.TryGetValue(id, out var r) ? r : MainWindow.Norm(text);
    }
}
