using Microsoft.AspNetCore.Html;

namespace PolicyTreeSample;

/// <summary>
/// アイコン（Material Symbols Rounded）。同梱のフォントは使う字形だけに絞っている（tools/make-icon-font.py）。
/// 名前から文字コードへ対応付ける。新しいアイコンを使うときは、ここと tools/make-icon-font.py の両方へ足す。
/// 読み上げさせない（aria-hidden）。意味は、隣の文言で伝える。
/// </summary>
public static class Icons
{
    public static readonly IReadOnlyDictionary<string, int> Codepoints = new Dictionary<string, int>
    {
        ["account_tree"] = 0xe97a,
        ["domain"] = 0xe7ee,
        ["apartment"] = 0xea40,
        ["group"] = 0xea21,
        ["person"] = 0xf0d3,
        ["check_circle"] = 0xf0be,
        ["block"] = 0xf08c,
        ["remove"] = 0xe15b,
        ["delete"] = 0xe92e,
        ["add"] = 0xe145,
        ["save"] = 0xe161,
        ["login"] = 0xea77,
        ["logout"] = 0xe9ba,
        ["info"] = 0xe88e,
        ["error"] = 0xf8b6,
        ["lock_open"] = 0xe898,
        ["lock"] = 0xe899,
        ["help"] = 0xe8fd,
        ["badge"] = 0xea67,
        ["shield"] = 0xe9e0
    };

    public static IHtmlContent Of(string name) =>
        new HtmlString($"<span class=\"ms\" aria-hidden=\"true\">&#x{Codepoints[name]:x};</span>");
}
