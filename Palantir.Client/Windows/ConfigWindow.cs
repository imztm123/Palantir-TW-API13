using System.IO;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Utility.Table;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Palantir.Common;
using static Palantir.Localization;

namespace Palantir.Windows;

public sealed class ConfigWindow : Window
{
    private static readonly Vector2 WindowSize = new(720, 450);

    private readonly Configuration _config;
    private readonly Network _network;
    private readonly IFramework _framework;
    private readonly ITextureProvider _texture;
    private readonly Storage _storage;
    private readonly DeepDungeon _dungeon;

    private readonly FileDialogManager _files = new();

    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static readonly (string English, string Chinese, byte? Type)[] TypeFilters =
    [
        ("Everything", "所有標記", null),
        ("Traps only", "僅陷阱", MarkerType.Trap),
        ("Accursed Hoard only", "僅埋藏的寶藏", MarkerType.Hoard),
    ];

    private static readonly string[] Groups =
        [.. Enum.GetValues<ETerritoryType>().Select(t => t.ToString().Split('_')[0]).Distinct()];

    private static string DistanceHelp => Text("How far from you markers are drawn. Large values cost frame time.",
        "只顯示此距離內的標記。距離越大，繪製開銷越高。");

    private static string OnColumn => Text("On", "啟用");
    private static string LabelColumn => Text("Label", "名稱");
    private static string ColourColumn => Text("Colour", "顏色");
    private static string FillColumn => Text("Fill", "填滿");
    private static string IntegrityColumn => Text("Integrity", "確認次數");
    private static string DistanceColumn => Text("Render Distance", "顯示距離");
    private static string ModeColumn => Text("Mode", "繪製模式");
    private static string VfxColumn => Text("VFX Type", "特效類型");

    private static readonly RenderMode[] RenderModes = Enum.GetValues<RenderMode>();
    private static readonly VfxType[] VfxTypes = Enum.GetValues<VfxType>();

    private string _newServer = "";
    private string? _addError;
    private bool _adding;

    private readonly HashSet<string> _selected = [.. Groups];
    private int _typeFilter;
    private bool _trustImported;
    private bool _busy;
    private string? _dataMessage;
    private bool _dataFailed;

    public ConfigWindow(
        Configuration config,
        Network network,
        IFramework framework,
        ITextureProvider texture,
        Storage storage,
        DeepDungeon dungeon)
        : base(Text("Palantir Settings##config", "Palantir 設定###Palantir Settings##config"), ImGuiWindowFlags.NoResize)
    {
        _config = config;
        _network = network;
        _framework = framework;
        _texture = texture;
        _storage = storage;
        _dungeon = dungeon;

        Size = WindowSize;
        SizeCondition = ImGuiCond.Always;
    }

    public override void Draw()
    {
        using (var tabs = ImRaii.TabBar("##tabs"))
        {
            if (tabs.Success)
            {
                DrawRendering();
                DrawMinimap();
                DrawServers();
                DrawData();
            }
        }

        _files.Draw();
    }

    private void DrawRendering()
    {
        using var tab = ImRaii.TabItem(Text("Rendering", "標記顯示###Rendering"));
        if (!tab.Success)
            return;

        using (var markers = ImRaii.TreeNode(Text("Traps / Accursed Hoard", "陷阱與埋藏的寶藏###Traps / Accursed Hoard"),
                   ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (markers.Success)
                DrawMarkerSection();
        }

        using (var coffers = ImRaii.TreeNode(Text("Treasure Coffers", "寶箱###Treasure Coffers"), ImGuiTreeNodeFlags.None))
        {
            if (coffers.Success)
                DrawCofferSection();
        }
        using (var landmarks = ImRaii.TreeNode(Text("Landmarks", "地標###Landmarks"), ImGuiTreeNodeFlags.None))
        {
            if (landmarks.Success)
                DrawLandMarkSection();
        }
        using (var mobs = ImRaii.TreeNode(Text("Mob Aggro", "怪物警戒範圍###Mob Aggro"), ImGuiTreeNodeFlags.None))
        {
            if (mobs.Success)
                DrawMobSelection();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        Check(Text("Draw Additional Debug Information", "在標記下顯示除錯資訊"), _config.DrawDebugInfo,
            v => _config.DrawDebugInfo = v);

        ImGuiComponents.HelpMarker(Text(
            "Draws verbose debug information below trap markers etc. Used to report obviously fake " +
            "or incorrect trap submissions to the server administrator for investigation.",
            "在陷阱等標記下顯示詳細資料，方便向伺服器管理員報告誤報。"));
    }

    private void DrawMarkerSection()
    {
        var markerColumn = Text("Marker", "標記");
        using (var table = ImRaii.Table("##markers", 8, ImGuiTableFlags.SizingFixedFit))
        {
            if (table.Success)
            {
                ImGui.TableSetupColumn(markerColumn, ImGuiTableColumnFlags.WidthFixed, NameWidth);
                ImGui.TableSetupColumn(OnColumn, ImGuiTableColumnFlags.WidthFixed, Fit(OnColumn));
                ImGui.TableSetupColumn(LabelColumn, ImGuiTableColumnFlags.WidthFixed, Fit(LabelColumn));
                ImGui.TableSetupColumn(ColourColumn, ImGuiTableColumnFlags.WidthFixed, Fit(ColourColumn));
                ImGui.TableSetupColumn(FillColumn, ImGuiTableColumnFlags.WidthFixed, Fit(FillColumn, icon: true));
                ImGui.TableSetupColumn(IntegrityColumn, ImGuiTableColumnFlags.WidthFixed,
                    Math.Max(Fit(IntegrityColumn, icon: true), 100 * ImGuiHelpers.GlobalScale));

                ImGui.TableSetupColumn(DistanceColumn, ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(ModeColumn, ImGuiTableColumnFlags.WidthFixed,
                    Math.Max(Fit(ModeColumn, icon: true), 90 * ImGuiHelpers.GlobalScale));

                ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
                Header(markerColumn);
                Header(OnColumn);
                Header(LabelColumn);
                Header(ColourColumn);
                Header(FillColumn, Text(
                    "Fills the marker with a faded version of its colour. Off leaves the outer ring " +
                    "only, so you can still see the ground underneath.\n\n" +
                    "DirectX render mode only. VFX omens are the game's own filled effects.",
                    "以半透明顏色填滿標記。關閉後只顯示外圈，方便看清地面。\n\n僅適用於 DirectX。VFX 使用遊戲內建的填滿特效。"));
                Header(IntegrityColumn, Text(
                    "How many players have to confirm the same spot before Palantir shows it to you.\n\n" +
                    "Traps and hoards you find yourself always show up, however low the number.\n\n" +
                    "0 shows everything, even a spot only one person has ever reported, mistakes " +
                    "included.\n\nHigher numbers are more trustworthy, but markers take longer to appear " +
                    "and rarely discovered ones may never show up at all.\n\n" +
                    "Recommended: 4 for traps, 2 for the Accursed Hoard. Traps are in nearly every " +
                    "room, so they reach 4 confirmations quickly. There is only one potential hoard per floor, so these " +
                    "accumulate confirmations much less quickly.",
                    "同一位置達到此確認次數後才會顯示。自己發現的陷阱和寶藏一律會顯示。\n\n" +
                    "設為 0 會顯示所有紀錄，包括只有一人回報過的標記（含誤報）。數值越高通常越可靠，但標記需要更久才會出現，冷門點位可能永遠達不到門檻。\n\n" +
                    "建議陷阱設為 4，埋藏的寶藏設為 2；每層最多只有一處寶藏，累積確認較慢。"));
                Header(DistanceColumn, DistanceHelp);
                Header(ModeColumn, Text(
                    "DirectX is the default. Markers are drawn over the game, so they stay visible " +
                    "through walls, enemies and other players.\n\n" +
                    "VFX uses the game's own omen effects. They look native and sit on the ground, but " +
                    "anything in front of them hides them, and they are easy to mistake for an enemy's " +
                    "attack telegraph.",
                    "DirectX（預設）：將標記疊加在遊戲畫面上，牆壁、怪物和其他玩家都不會遮住。\n\n" +
                    "VFX：使用遊戲內建的地面特效，外觀較自然，但會被前方物件遮住，也容易和敵人的攻擊範圍提示混淆。"));

                DrawRow(Text("Traps", "陷阱"), _config.Traps, crowdSourced: true);
                DrawRow(Hoard, _config.Hoards, crowdSourced: true);
            }
        }

        ImGui.Spacing();
        DrawMergeToggle();
    }

    private void DrawRow(string label, RenderCategory category, bool crowdSourced, uint? icon = null)
    {
        using var _ = ImRaii.PushId(label);

        NameCell(label, icon: icon);

        ImGui.TableNextColumn();
        Check("##on", category.Enabled, v => category.Enabled = v);

        using var disabled = ImRaii.Disabled(!category.Enabled);

        ImGui.TableNextColumn();
        Check("##label", category.Label, v => category.Label = v);

        ImGui.TableNextColumn();
        DrawColour(category);

        if (crowdSourced)
        {
            ImGui.TableNextColumn();
            using (ImRaii.Disabled(category.Mode != RenderMode.DirectX))
                Check("##fill", category.Fill, v => category.Fill = v);

            if (category.Mode != RenderMode.DirectX && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Text("Only applies to the DirectX render mode. VFX omens are the game's own filled effects.",
                    "僅適用於 DirectX 模式。VFX 是遊戲內建的填滿特效。"));

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            var integrity = category.Integrity;
            if (ImGui.SliderInt("##integrity", ref integrity, 0, 10))
                category.Integrity = integrity;
            SaveOnRelease();
        }

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        DistanceSlider(category);

        if (!crowdSourced)
            return;

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);

        EnumCombo("##Mode", category.Mode, RenderModes, v => category.Mode = v, RenderModeName);
    }
    private void DrawRow(string label, MobCategory category, bool vfxOption, bool customVfx, uint? icon = null)
    {
        using var _ = ImRaii.PushId(label);

        NameCell(label, icon: icon);

        ImGui.TableNextColumn();
        Check("##on", category.Enabled, v => category.Enabled = v);

        using var disabled = ImRaii.Disabled(!category.Enabled);

        ImGui.TableNextColumn();
        Check("##label", category.Label, v => category.Label = v);

        ImGui.TableNextColumn();
        DrawColour(category);

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        DistanceSlider(category);

        if (!vfxOption)
            return;

        ImGui.TableNextColumn();
        EnumCombo("##mode", category.Mode, RenderModes, v => category.Mode = v, RenderModeName);

        if (!customVfx)
            return;

        ImGui.TableNextColumn();
        using var customDisabled = ImRaii.Disabled(category.Mode == RenderMode.DirectX);
        EnumCombo("##Type", category.Type, VfxTypes, v => category.Type = v, VfxName);
    }
    private void DrawMergeToggle()
    {
        var traps = _config.Traps;
        var hoards = _config.Hoards;

        var blocker = (traps.Enabled, hoards.Enabled) switch
        {
            (false, _) or (_, false) => Text("Enable both traps and the Accursed Hoard to merge them.",
                "需同時啟用陷阱和埋藏的寶藏才能合併。"),
            _ when traps.Mode != RenderMode.DirectX || hoards.Mode != RenderMode.DirectX =>
                Text("Both categories must use the DirectX render mode. VFX omens are separate game " +
                     "objects and cannot be blended into one marker.",
                    "兩類標記都必須使用 DirectX 模式；VFX 是分開的遊戲物件，無法合併成同一個標記。"),
            _ when !traps.Fill => Text("Traps must be filled to merge. The merged marker uses the trap " +
                "colour as its body and the hoard colour as its outline.",
                "必須先啟用陷阱的填滿。合併後以陷阱顏色作為內圈、寶藏顏色作為外圈。"),
            _ => null,
        };

        using (ImRaii.Disabled(blocker is not null))
            Check(Text("Merge Trap / Accursed Hoard Markers", "合併重疊的陷阱與寶藏標記"), _config.MergeTrapHoard,
                v => _config.MergeTrapHoard = v);

        if (blocker is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(blocker);
        else
            ImGuiComponents.HelpMarker(Text(
                "A trap and a hoard can share the same spot. Rather than draw two rings fighting " +
                "over the same ground, draw one with the trap's body colour and the hoard's outline.",
                "陷阱與寶藏在同一位置時，只畫一個標記：填滿用陷阱的顏色，外圈用寶藏的顏色。"));
    }

    private void DrawCofferSection()
    {
        using var table = ImRaii.Table("##coffers", 5, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var cofferColumn = Text("Coffer", "寶箱");
        ImGui.TableSetupColumn(cofferColumn, ImGuiTableColumnFlags.WidthFixed, NameWidth);
        SetupCommonColumns();

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        Header(cofferColumn);
        DrawCommonHeaders();

        DrawRow(CofferName(CofferKind.Bronze), _config.BronzeCoffers, crowdSourced: false, GameIcon.ChestBronze);
        DrawRow(CofferName(CofferKind.Silver), _config.SilverCoffers, crowdSourced: false, GameIcon.ChestSilver);
        DrawRow(CofferName(CofferKind.Gold), _config.GoldCoffers, crowdSourced: false, GameIcon.ChestGold);
        DrawMimicRow();
    }

    private void DrawMimicRow()
    {
        using var _ = ImRaii.PushId("Mimic");

        NameCell(CofferName(CofferKind.Mimic), Text(
            "Only detects mimics disguised as bronze coffers: up to floor 49 in Palace of the Dead, " +
            "and up to floor 29 in other deep dungeons. Uses the trap colour and draw distance, in DirectX mode.",
            "只標記偽裝成銅寶箱的擬態怪：死者宮殿第 49 層以下，其他深層迷宮第 29 層以下。" +
            "使用陷阱的顏色和顯示距離，固定以 DirectX 繪製。"),
            GameIcon.ChestBronze);

        ImGui.TableNextColumn();
        Check("##on", _config.MimicCoffers, v => _config.MimicCoffers = v);

        using var disabled = ImRaii.Disabled(!_config.MimicCoffers);

        ImGui.TableNextColumn();
        Check("##label", _config.MimicLabel, v => _config.MimicLabel = v);
        
        ImGui.TableNextColumn();

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(Text("Uses trap display settings", "沿用陷阱的顯示設定"));
    }
    private void DrawMobSelection()
    {
        using var table = ImRaii.Table("##mobInfo", 7, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var typeColumn = Text("Type", "警戒類型");
        ImGui.TableSetupColumn(typeColumn, ImGuiTableColumnFlags.WidthFixed, NameWidth);
        SetupCommonColumns();
        ImGui.TableSetupColumn(ModeColumn, ImGuiTableColumnFlags.WidthFixed, Math.Max(Fit(ModeColumn, icon: true), 90 * ImGuiHelpers.GlobalScale));
        ImGui.TableSetupColumn(VfxColumn, ImGuiTableColumnFlags.WidthFixed, Math.Max(Fit(VfxColumn, icon: true), 90 * ImGuiHelpers.GlobalScale));
        

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        Header(typeColumn);
        DrawCommonHeaders();
        Header(ModeColumn, Text(
            "DirectX overlays aggro ranges. Patrols can show both a facing arrow and their aggro range.\n\n" +
            "VFX uses the game's own ground effects, which can be obscured and mistaken for enemy attack telegraphs.",
            "DirectX（預設）：在畫面上疊加警戒範圍。巡邏怪物可以同時顯示朝向箭頭和警戒範圍。\n\n" +
            "VFX：使用遊戲內建的地面特效，可能會被遮住，也容易和敵人的攻擊範圍提示混淆。"));
        Header(VfxColumn, Text(
            "Applies to circular VFX only. Pulse is the default. Soft pulse has a raised ring and a gentler pulse. " +
            "Static is a plain circle.",
            "僅套用於圓形 VFX。脈衝（預設）是明顯的閃動效果；柔和脈衝有稍微浮起的圓環，閃動較柔和；靜態則是固定圓圈。"));

        DrawRow(Text("Sight", "視覺警戒"), _config.SightMobs, true, false, 240201);
        DrawRow(Text("Proximity", "接近警戒"), _config.ProximityMobs, true, true, 240212);
        DrawRow(Text("Sound", "聽覺警戒"), _config.SoundMobs, true, true, 230426);
        DrawRow(Text("Patrol", "巡邏怪物"), _config.PatrolMobs, false, false, 240213);
    }
    private void DrawLandMarkSection()
    {
        using var table = ImRaii.Table("##landmarks", 5, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var landmarkColumn = Text("Landmark", "地標");
        ImGui.TableSetupColumn(landmarkColumn, ImGuiTableColumnFlags.WidthFixed, NameWidth);
        SetupCommonColumns();

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        Header(landmarkColumn);
        DrawCommonHeaders();

        DrawRow(LandmarkName(LandmarkKind.Passage), _config.Passage, crowdSourced: false, GameIcon.PassageOpen);
        DrawRow(LandmarkName(LandmarkKind.Return), _config.Return, crowdSourced: false, GameIcon.ReturnOpen);
        DrawRow(LandmarkName(LandmarkKind.Votife), _config.Votife, crowdSourced: false, GameIcon.Votive);
    }

    private static void SetupCommonColumns()
    {
        ImGui.TableSetupColumn(OnColumn, ImGuiTableColumnFlags.WidthFixed, Fit(OnColumn));
        ImGui.TableSetupColumn(LabelColumn, ImGuiTableColumnFlags.WidthFixed, Fit(LabelColumn));
        ImGui.TableSetupColumn(ColourColumn, ImGuiTableColumnFlags.WidthFixed, Fit(ColourColumn));
        ImGui.TableSetupColumn(DistanceColumn, ImGuiTableColumnFlags.WidthStretch);
    }

    private static void DrawCommonHeaders()
    {
        Header(OnColumn);
        Header(LabelColumn);
        Header(ColourColumn);
        Header(DistanceColumn, DistanceHelp);
    }
    
    private static float Fit(string header, bool icon = false) =>
        Math.Max(
            ImGui.CalcTextSize(header).X + (icon ? ImGui.GetStyle().ItemSpacing.X + ImGui.GetFrameHeight() : 0),
            ImGui.GetFrameHeight());

    private static float IconSpace => ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;

    private static float NameWidth => Math.Max(
        Fit(Hoard),
        IconSpace + Math.Max(Fit(CofferName(CofferKind.Bronze)), Fit(CofferName(CofferKind.Mimic), icon: true)));
    
    private static void Header(string label, string? help = null)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(label);

        if (help is not null)
            ImGuiComponents.HelpMarker(help);
    }

    private void NameCell(string label, string? help = null, uint? icon = null)
    {
        ImGui.TableNextRow();
        ImGui.TableSetColumnIndex(0);
        ImGui.AlignTextToFramePadding();

        if (icon is { } id)
        {
            var size = ImGui.GetFrameHeight();
            // Votive candles are from a later deep dungeon and have no icon in the TW 7.30 client.
            // TryGetFromGameIcon returns false instead of throwing IconNotFoundException.
            if (_texture.TryGetFromGameIcon(new GameIconLookup(id), out var texture))
            {
                ImGui.Image(texture.GetWrapOrEmpty().Handle, new Vector2(size));
                ImGui.SameLine();
            }
        }

        ImGui.TextUnformatted(label);

        if (help is not null)
            ImGuiComponents.HelpMarker(help);
    }

    private void Check(string id, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(id, ref value))
            return;

        set(value);
        _config.Save();
    }
    private static string VfxName(VfxType type) => type switch
    {
        VfxType.Pulse => Text("Pulse", "脈衝"),
        VfxType.Light_Pulse => Text("Soft pulse", "柔和脈衝"),
        VfxType.Static => Text("Static", "靜態"),
        _ => type.ToString(),
    };

    private void EnumCombo<T>(string id, T current, IEnumerable<T> options, Action<T> set, Func<T, string>? name = null)
        where T : struct, Enum
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);

        string Label(T value) => name is null ? value.ToString() : name(value);
        using var combo = ImRaii.Combo(id, Label(current));
        if (!combo.Success)
            return;

        foreach (var option in options)
        {
            if (!ImGui.Selectable(Label(option), EqualityComparer<T>.Default.Equals(current, option)))
                continue;

            set(option);
            _config.Save();
        }
    }

    private void DistanceSlider(RenderCategory category)
    {
        var distance = category.Distance;
        if (ImGui.SliderInt("##distance", ref distance, 20, 250))
            category.Distance = distance;
        SaveOnRelease();
    }
    private void DistanceSlider(MobCategory category)
    {
        var distance = category.Distance;
        if (ImGui.SliderInt("##distance", ref distance, 20, 150))
            category.Distance = distance;
        SaveOnRelease();
    }

    private void DrawColour(RenderCategory category)
    {
        var colour = category.Colour;
        if (ImGui.ColorEdit3("##colour", ref colour, ImGuiColorEditFlags.NoInputs))
            category.Colour = colour;
        SaveOnRelease();
    }

    private void DrawColour(MobCategory category)
    {
        var colour = category.Colour;
        if (ImGui.ColorEdit4("##colour", ref colour, ImGuiColorEditFlags.NoInputs))
            category.Colour = colour;
        SaveOnRelease();
    }

    private void DrawMinimap()
    {
        using var tab = ImRaii.TabItem(Text("Minimap", "小地圖###Minimap"));
        if (!tab.Success)
            return;

        var minimap = _config.Minimap;

        Check(Text("Show minimap", "顯示小地圖"), minimap.Enabled, v => minimap.Enabled = v);

        using var disabled = ImRaii.Disabled(!minimap.Enabled);

        Check(Text("Show party members", "顯示小隊成員"), minimap.Party, v => minimap.Party = v);
        Check(Text("Only show active rooms", "裁掉外圍空白房間"), minimap.ActiveOnly, v => minimap.ActiveOnly = v);
        Check(Text("Detach into its own window", "在獨立視窗顯示"), minimap.Detached, v => minimap.Detached = v);

        using (ImRaii.Disabled(!minimap.Detached))
        using (ImRaii.PushIndent())
        {
            var scale = minimap.Scale;
            ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
            if (ImGui.SliderFloat(Text("Scale", "縮放倍率"), ref scale, 0.5f, 3f, "%.2fx"))
                minimap.Scale = scale;
            SaveOnRelease();

            var opacity = minimap.Opacity;
            ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
            if (ImGui.SliderFloat(Text("Background opacity", "背景不透明度"), ref opacity, 0f, 1f, "%.2f"))
                minimap.Opacity = opacity;
            SaveOnRelease();

            Check(Text("Lock position", "鎖定視窗位置"), minimap.Locked, v => minimap.Locked = v);
            Check(Text("Click-through", "滑鼠點擊穿透"), minimap.ClickThrough, v => minimap.ClickThrough = v);
        }
    }

    private void DrawServers()
    {
        using var tab = ImRaii.TabItem(Text("Servers", "伺服器###Servers"));
        if (!tab.Success)
            return;

        using (ImRaii.Disabled(_network.IsEnabled))
        {
            Field(Text("Server", "伺服器位址"));
            using (var combo = ImRaii.Combo("##server", _config.SelectedServer))
            {
                if (combo.Success)
                {
                    foreach (var server in _config.AllServers)
                    {
                        if (!ImGui.Selectable(server, server == _config.SelectedServer))
                            continue;

                        _config.SelectedServer = server;
                        _config.Save();
                    }
                }
            }

            ImGui.Spacing();

            var style = ImGui.GetStyle();
            var add = Text("Add", "新增");
            var button = ImGui.CalcTextSize(add).X + (style.FramePadding.X * 2);
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - button - style.ItemSpacing.X);
            ImGui.InputText("##newServer", ref _newServer, 512);
            ImGui.SameLine();

            using (ImRaii.Disabled(_adding || _newServer.Length == 0))
            {
                if (ImGui.Button(add))
                    _ = AddAsync(_newServer.Trim());
            }

            var pinned = Configuration.Pinned.Contains(_config.SelectedServer);
            using (ImRaii.Disabled(pinned))
            {
                if (ImGui.Button(Text("Remove selected", "移除所選伺服器")))
                    Remove(_config.SelectedServer);
            }

            if (pinned && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Text("Built-in servers cannot be removed.", "內建伺服器無法移除。"));
        }

        Check(Text("Connect on startup", "外掛啟動時自動連線"), _config.AutoConnect, v => _config.AutoConnect = v);

        if (_network.IsEnabled)
            ImGui.TextDisabled(Text("Disconnect to change servers.", "請先中斷連線，再更換伺服器。"));

        if (_addError is { } error)
            Palette.TextWrapped(Palette.Red, Format("Could not add the server: {0}", "無法新增伺服器：{0}", error));
    }

    private void DrawData()
    {
        using var tab = ImRaii.TabItem(Text("Data", "本機資料###Data"));
        if (!tab.Success)
            return;

        if (!_storage.Available)
        {
            Palette.TextWrapped(Palette.Red, Text("No local cache. Palantir could not open its database.",
                "本機快取不可用：無法開啟 Palantir 資料庫。"));
            return;
        }

        ImGui.TextWrapped(Text(
            "You can export your local cache to share them with another player. An export is a " +
            "JSON file with a .orb extension, so you can open it and see exactly what you are " +
            "sending. Useful for periods of server downtime or in the case your chosen server " +
            "is shut down permanently.",
            "可以將本機標記匯出成 .orb 檔案，與其他玩家分享或用於離線備份。檔案採用 JSON 格式，可以用文字編輯器開啟，確認實際分享的內容。伺服器停機，或你選用的伺服器永久關閉時特別有用。"));

        ImGui.TextWrapped(Text("Imported markers are never uploaded to a Palantir server.",
            "匯入的標記不會上傳到 Palantir 伺服器。"));

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(Text("Export", "匯出"));
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);

        using (var combo = ImRaii.Combo("##exportType", TypeFilterName(_typeFilter)))
        {
            if (combo.Success)
            {
                for (var i = 0; i < TypeFilters.Length; i++)
                    if (ImGui.Selectable(TypeFilterName(i), i == _typeFilter))
                        _typeFilter = i;
            }
        }

        foreach (var group in Groups)
        {
            var on = _selected.Contains(group);
            if (ImGui.Checkbox(GroupName(group), ref on))
                _ = on ? _selected.Add(group) : _selected.Remove(group);
        }

        using (ImRaii.Disabled(_busy || _selected.Count == 0))
        {
            if (ImGui.Button(Text("Export...", "匯出…")))
                _files.SaveFileDialog(Text("Export markers", "匯出標記"), Text("Palantir Orb{.orb}", "Palantir 標記檔案{.orb}"),
                    $"palantir-export-{DateTime.Now:yyyyMMdd-HHmmss}.orb", ".orb",
                    (ok, path) => { if (ok) _ = ExportAsync(Orb(path)); });
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(Text("Import", "匯入"));
        ImGui.Checkbox(Text("Trust imported markers as my own discoveries", "將匯入的標記視為自己發現"), ref _trustImported);

        ImGuiComponents.HelpMarker(Text(
            "Imported markers arrive with only a single confirmation, so they stay hidden until other players " +
            "confirm them or you lower your integrity threshold. Tick this to show them straight away, as though you " +
            "had found them yourself.\n\n" +
            "Imported markers are never uploaded to a Palantir server either way.",
            "匯入的標記只有一次確認，因此會保持隱藏，直到其他玩家確認或你降低確認門檻。" +
            "勾選此項可立即顯示，視同你自己找到的標記。\n\n無論是否勾選，匯入的標記都不會上傳到伺服器。"));

        var blocker = _dungeon.InDeepDungeon
            ? Text("Must not be already in a deep dungeon to import. Imported markers only load when you enter a floorset.",
                "必須先離開深層迷宮才能匯入。匯入的標記只會在進入新的樓層組時載入。")
            : null;

        using (ImRaii.Disabled(_busy || blocker is not null))
        {
            if (ImGui.Button(Text("Import...", "匯入…")))
                _files.OpenFileDialog(Text("Import markers", "匯入標記"), Text("Palantir Orb{.orb},.*", "Palantir 標記檔案{.orb},.*"),
                    (ok, paths) => { if (ok && paths.Count > 0) _ = ImportAsync(paths[0]); }, 1);
        }

        if (blocker is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(blocker);

        if (_dataMessage is { } message)
            Palette.TextWrapped(_dataFailed ? Palette.Red : Palette.Green, message);
    }

    private static string TypeFilterName(int index) => Text(TypeFilters[index].English, TypeFilters[index].Chinese);

    private static string GroupName(string group) => group switch
    {
        "Palace" => Text("Palace of the Dead", "死者宮殿"),
        "HeavenOnHigh" => Text("Heaven-on-High", "天之御柱"),
        "EurekaOrthos" => Text("Eureka Orthos", "正統優雷卡"),
        "PilgrimsTraverse" => Text("Pilgrim's Traverse", "朝聖者之路"),
        _ => group,
    };

    private static string Orb(string path) =>
        path.EndsWith(".orb", StringComparison.OrdinalIgnoreCase) ? path : path + ".orb";

    private async Task ExportAsync(string path)
    {
        _busy = true;

        string message;
        var failed = false;
        try
        {
            var type = TypeFilters[_typeFilter].Type;
            var markers = (await _storage.All())
                .Where(r => (type is null || r.Type == type)
                            && _selected.Contains(Group(r.Territory))
                            && MarkerId.IsValid(r.X, r.Y, r.Z))
                .Select(r => r.ToMarker())
                .ToArray();

            var export = new MarkerExport(Storage.ExportVersion, DateTime.UtcNow, markers);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(export, Json));

            message = Format("Exported {0} marker(s).", "已匯出 {0} 個標記。", markers.Length);
        }
        catch (Exception ex)
        {
            message = Format("Export failed: {0}", "匯出失敗：{0}", ex.Message);
            failed = true;
        }

        await _framework.RunOnTick(() => Done(message, failed));
    }

    private async Task ImportAsync(string path)
    {
        _busy = true;

        string message;
        var failed = false;
        try
        {
            var export = JsonSerializer.Deserialize<MarkerExport>(await File.ReadAllTextAsync(path), Json)
                         ?? throw new InvalidOperationException(Text("That file is empty.", "標記檔案為空。"));

            if (export.Version != Storage.ExportVersion)
                throw new InvalidOperationException(Format(
                    "That file is export v{0}; this plugin reads v{1}.",
                    "檔案格式版本為 v{0}，目前外掛只支援 v{1}。", export.Version, Storage.ExportVersion));

            var markers = (export.Markers ?? [])
                .Where(m => Territories.IsDeepDungeon(m.Territory)
                            && MarkerType.IsPersistable(m.Type)
                            && MarkerId.IsValid(m.X, m.Y, m.Z))
                .Select(m => m with { Id = MarkerId.For(m.Territory, m.Type, m.X, m.Y, m.Z) })
                .DistinctBy(m => m.Id)
                .ToArray();

            var (added, known) = await _storage.Import(markers, _trustImported);

            message = Format("{0} imported, {1} already known, {2} rejected.",
                "已匯入 {0} 個，已有 {1} 個，已略過 {2} 筆無效或重複的紀錄。",
                added, known, (export.Markers?.Length ?? 0) - markers.Length);
        }
        catch (Exception ex)
        {
            message = Format("Import failed: {0}", "匯入失敗：{0}", ex.Message);
            failed = true;
        }

        await _framework.RunOnTick(() => Done(message, failed));
    }

    private void Done(string message, bool failed)
    {
        _busy = false;
        _dataMessage = message;
        _dataFailed = failed;
    }

    private static string Group(ushort territory) =>
        Enum.GetName((ETerritoryType)territory)?.Split('_')[0] ?? "";

    private static void Field(string label)
    {
        ImGui.Spacing();
        ImGui.TextUnformatted(label);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
    }

    private void SaveOnRelease()
    {
        if (ImGui.IsItemDeactivatedAfterEdit())
            _config.Save();
    }

    private async Task AddAsync(string url)
    {
        _adding = true;

        string? error = null;
        try
        {
            await _network.MetadataAsync(url);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        
        await _framework.RunOnTick(() =>
        {
            _adding = false;
            _addError = error;

            if (error is not null)
                return;

            var server = url.TrimEnd('/');
            if (!_config.AllServers.Contains(server))
                _config.Servers.Add(server);

            _config.SelectedServer = server;
            _config.Save();
            _newServer = "";
        });
    }

    private void Remove(string server)
    {
        if (Configuration.Pinned.Contains(server))
            return;

        _config.Servers.Remove(server);
        _config.Accounts.Remove(server);
        _config.SelectedServer = Configuration.DefaultServer;
        _config.Save();
    }
}
