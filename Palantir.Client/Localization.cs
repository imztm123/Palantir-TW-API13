using Dalamud.Game;

namespace Palantir;

internal static class Localization
{
    internal static bool IsChinese { get; private set; }

    internal static void Initialize(ClientLanguage language) =>
        IsChinese = language is ClientLanguage.ChineseSimplified or ClientLanguage.ChineseTraditional;

    internal static string Text(string english, string chinese) =>
        IsChinese ? chinese : english;

    internal static string Format(string english, string chinese, params object?[] args) =>
        string.Format(Text(english, chinese), args);

    internal static string Hoard => Text("Accursed Hoard", "埋藏的寶藏");

    internal static string CofferName(CofferKind kind) => kind switch
    {
        CofferKind.Bronze => Text("Bronze Coffer", "銅寶箱"),
        CofferKind.Silver => Text("Silver Coffer", "銀寶箱"),
        CofferKind.Gold => Text("Gold Coffer", "金寶箱"),
        CofferKind.Mimic => Text("Mimic", "擬態怪"),
        _ => Text("Coffer", "寶箱"),
    };

    internal static string RenderModeName(RenderMode mode) => mode switch
    {
        RenderMode.DirectX => "DirectX",
        RenderMode.VFX => Text("VFX", "VFX 特效"),
        _ => mode.ToString(),
    };

    internal static string LandmarkName(LandmarkKind kind) => kind switch
    {
        LandmarkKind.Passage => Text("Passage", "傳送設施"),
        LandmarkKind.Return => Text("Return", "再生設施"),
        LandmarkKind.Votife => Text("Candelabra", "光耀燭台"),
        _ => Text("Landmark", "地標"),
    };
}
