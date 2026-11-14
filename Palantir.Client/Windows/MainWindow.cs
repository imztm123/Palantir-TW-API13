using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using static Palantir.Localization;

namespace Palantir.Windows;

internal static class Palette
{
    public static readonly Vector4 Green = new(0.2f, 0.85f, 0.2f, 1f);
    public static readonly Vector4 Amber = new(1f, 0.8f, 0f, 1f);
    public static readonly Vector4 Red = new(1f, 0.4f, 0.4f, 1f);

    public static void TextWrapped(Vector4 colour, string text)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, colour))
            ImGui.TextWrapped(text);
    }
}

internal static class GameIcon
{
    public const uint ReturnClosed = 60905;
    public const uint ReturnOpen = 60906;
    public const uint PassageClosed = 60907;
    public const uint PassageOpen = 60908;
    public const uint ChestBronze = 60911; // also the mimic
    public const uint ChestSilver = 60912;
    public const uint ChestGold = 60913;
    public const uint Votive = 63988;
}

public sealed class MainWindow : Window
{
    private const float Width = 350;

    private readonly Configuration _config;
    private readonly Network _network;
    private readonly Storage _storage;
    private readonly DeepDungeon _dungeon;
    private readonly ConfigWindow _settings;
    private readonly MinimapWindow _minimap;
#if DEBUG
    private readonly DebugWindow _debug;
#endif

    private volatile bool _busy;

    public MainWindow(
        Configuration config,
        Network network,
        Storage storage,
        DeepDungeon dungeon,
        ConfigWindow settings,
        MinimapWindow minimap
#if DEBUG
        , DebugWindow debug
#endif
    ) : base("Palantir##main", ImGuiWindowFlags.AlwaysAutoResize)
    {
        _config = config;
        _network = network;
        _storage = storage;
        _dungeon = dungeon;
        _settings = settings;
        _minimap = minimap;
#if DEBUG
        _debug = debug;
#endif
        
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(Width, 0),
            MaximumSize = new Vector2(Width, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var connected = _network.IsConnected;
        var enabled = _network.IsEnabled;

        using (ImRaii.Disabled(_busy || _config.SelectedServer.Length == 0))
        {
            if (ImGui.Button(enabled ? Text("Disconnect", "断开连接") : Text("Connect", "连接服务器"),
                    new Vector2(110, 0)))
                _ = ToggleAsync(enabled);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        DrawStatus(connected, enabled);

        if (!connected && _network.LastError is { } error)
            Palette.TextWrapped(Palette.Red, Format("Connection failed: {0}", "连接失败：{0}", error));

        ImGui.Separator();

        var presence = _network.Presence;
        ImGui.TextUnformatted(Format("{0} online, {1} in a deep dungeon", "在线 {0} 人，深层迷宫内 {1} 人",
            presence.Online, presence.InDungeon));

        if (_dungeon.InDeepDungeon)
        {
            ImGui.TextUnformatted(Format("Floor {0} - {1} markers known", "第 {0} 层 · {1} 个已知标记",
                _dungeon.Floor, _dungeon.Visible.Count));

            if (!connected)
                Palette.TextWrapped(Palette.Amber, _storage.Available
                    ? Text("Discoveries are saved locally and upload when you reconnect.",
                        "发现的标记会保存在本地，重新连接后上传。")
                    : Text("Discoveries upload only if you reconnect before leaving this floorset.",
                        "在离开当前楼层组前重新连接，才能上传发现的标记。"));
        }

        if (!_config.Minimap.Detached && _minimap.Current() is { } map)
        {
            ImGui.Separator();
            _minimap.DrawMap(map, ImGui.GetContentRegionAvail().X / MinimapWindow.Columns, centre: true);
        }

        ImGui.Separator();

        if (ImGui.Button(Text("Settings", "设置")))
            _settings.Toggle();

#if DEBUG
        ImGui.SameLine();
        if (ImGui.Button(Text("Debug", "调试")))
            _debug.Toggle();
#endif
    }

    private void DrawStatus(bool connected, bool enabled)
    {
        var cache = _storage.Available;

        var (wifi, wifiTip) = connected
            ? (Palette.Green, Format("Connected to {0}!", "已连接到 {0}", _config.SelectedServer))
            : enabled
                ? (Palette.Amber, _network.IsRetrying
                    ? Text("Reconnecting...", "正在重新连接……")
                    : Text("Connecting...", "正在连接……"))
                : (Palette.Red, Text("Not connected. Only markers already in your local cache will be displayed.",
                    "未连接服务器。只显示本地缓存中的已记录标记。"));

        var (database, databaseTip) = cache
            ? (Palette.Green, Text("Local cache active.", "本地缓存可用。"))
            : connected
                ? (Palette.Amber, Text("No local cache. Discoveries upload as you find them, but are lost " +
                    "if the connection drops and you leave the floorset.",
                    "本地缓存不可用。发现的标记会立即上传；如果断开连接并离开当前楼层组，未上传的标记会丢失。"))
                : (Palette.Red, Text("No local cache and no server. Discoveries are lost when you leave this floorset.",
                    "本地缓存不可用，也未连接服务器。离开当前楼层组时，发现的标记会丢失。"));

        var (hook, hookTip) = _dungeon.HookActive
            ? (Palette.Green, Text("ActionEffectHandler hook initialized.", "技能效果监听已启用。"))
            : cache || connected
                ? (Palette.Amber, Text("ActionEffectHandler hook failed. Accursed Hoard and cached markers " +
                    "still work, but detecting triggered traps and the effects of Sight or Safety may fail.",
                    "技能效果监听未启用。仍可识别埋藏的宝藏和显示缓存标记；可能无法记录已触发的陷阱，或识别全景、咒印解除效果。"))
                : (Palette.Red, Text("ActionEffectHandler hook failed, with no local cache and no server to fall back on.",
                    "技能效果监听未启用，本地缓存和服务器连接也不可用。"));

        Icon(FontAwesomeIcon.Wifi, wifi, wifiTip);
        ImGui.SameLine();
        Icon(FontAwesomeIcon.Database, database, databaseTip);
        ImGui.SameLine();
        Icon(FontAwesomeIcon.PuzzlePiece, hook, hookTip);
    }

    private static void Icon(FontAwesomeIcon icon, Vector4 colour, string tooltip)
    {
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.TextColored(colour, icon.ToIconString());

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    private async Task ToggleAsync(bool enabled)
    {
        _busy = true;
        try
        {
            if (enabled)
                await _network.DisableAsync();
            else
                await _network.EnableAsync(_config.SelectedServer);
        }
        finally
        {
            _busy = false;
        }
    }
}
