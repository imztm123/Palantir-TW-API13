using Dalamud.Game;

namespace Palantir;

internal static class Localization
{
    internal static bool IsSimplifiedChinese { get; private set; }

    internal static void Initialize(ClientLanguage language) =>
        // The global SDK doesn't declare the Chinese enum member.
        IsSimplifiedChinese = language.ToString() == "ChineseSimplified";

    internal static string Text(string english, string simplifiedChinese) =>
        IsSimplifiedChinese ? simplifiedChinese : english;

    internal static string Format(string english, string simplifiedChinese, params object?[] args) =>
        string.Format(Text(english, simplifiedChinese), args);

    internal static string Hoard => Text("Accursed Hoard", "埋藏的宝藏");

    internal static string CofferName(CofferKind kind) => kind switch
    {
        CofferKind.Bronze => Text("Bronze Coffer", "铜宝箱"),
        CofferKind.Silver => Text("Silver Coffer", "银宝箱"),
        CofferKind.Gold => Text("Gold Coffer", "金宝箱"),
        CofferKind.Mimic => Text("Mimic", "拟态怪"),
        _ => Text("Coffer", "宝箱"),
    };

    internal static string LandmarkName(LandmarkKind kind) => kind switch
    {
        LandmarkKind.Passage => Text("Passage", "传送设施"),
        LandmarkKind.Return => Text("Return", "再生设施"),
        LandmarkKind.Votife => Text("Candelabra", "光耀烛台"),
        _ => Text("Landmark", "地标"),
    };
}
