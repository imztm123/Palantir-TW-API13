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
        ("Everything", "所有标记", null),
        ("Traps only", "仅陷阱", MarkerType.Trap),
        ("Accursed Hoard only", "仅埋藏的宝藏", MarkerType.Hoard),
    ];

    private static readonly string[] Groups =
        [.. Enum.GetValues<ETerritoryType>().Select(t => t.ToString().Split('_')[0]).Distinct()];

    private static string DistanceHelp => Text("How far from you markers are drawn. Large values cost frame time.",
        "只显示此距离内的标记。距离越大，绘制开销越高。");

    private static string OnColumn => Text("On", "启用");
    private static string LabelColumn => Text("Label", "名称");
    private static string ColourColumn => Text("Colour", "颜色");
    private static string FillColumn => Text("Fill", "填充");
    private static string IntegrityColumn => Text("Integrity", "确认次数");
    private static string DistanceColumn => Text("Render Distance", "显示距离");
    private static string ModeColumn => Text("Mode", "绘制模式");
    private static string VfxColumn => Text("VFX Type", "特效样式");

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
        : base(Text("Palantir Settings##config", "Palantir 设置###Palantir Settings##config"), ImGuiWindowFlags.NoResize)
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
        using var tab = ImRaii.TabItem(Text("Rendering", "标记显示###Rendering"));
        if (!tab.Success)
            return;

        using (var markers = ImRaii.Header(Text("Traps / Accursed Hoard", "陷阱与埋藏的宝藏###Traps / Accursed Hoard"),
                   ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (markers.Success)
                DrawMarkerSection();
        }

        using (var coffers = ImRaii.Header(Text("Treasure Coffers", "宝箱###Treasure Coffers"), ImGuiTreeNodeFlags.None))
        {
            if (coffers.Success)
                DrawCofferSection();
        }
        using (var landmarks = ImRaii.Header(Text("Landmarks", "地标###Landmarks"), ImGuiTreeNodeFlags.None))
        {
            if (landmarks.Success)
                DrawLandMarkSection();
        }
        using (var mobs = ImRaii.Header(Text("Mob Aggro", "怪物警戒范围###Mob Aggro"), ImGuiTreeNodeFlags.None))
        {
            if (mobs.Success)
                DrawMobSelection();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        Check(Text("Draw Additional Debug Information", "在标记下显示调试信息"), _config.DrawDebugInfo,
            v => _config.DrawDebugInfo = v);

        ImGuiComponents.HelpMarker(Text(
            "Draws verbose debug information below trap markers etc. Used to report obviously fake " +
            "or incorrect trap submissions to the server administrator for investigation.",
            "在陷阱等标记下显示详细数据，方便向服务器管理员报告误报。"));
    }

    private void DrawMarkerSection()
    {
        var markerColumn = Text("Marker", "标记");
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
                    "用半透明颜色填充标记。关闭后只显示外圈，方便看清地面。\n\n仅适用于 DirectX。VFX 使用游戏内自带填充的特效。"));
                Header(IntegrityColumn, Text(
                    "How many players have to confirm the same spot before Palantir shows it to you.\n\n" +
                    "Traps and hoards you find yourself always show up, however low the number.\n\n" +
                    "0 shows everything, even a spot only one person has ever reported, mistakes " +
                    "included.\n\nHigher numbers are more trustworthy, but markers take longer to appear " +
                    "and rarely discovered ones may never show up at all.\n\n" +
                    "Recommended: 4 for traps, 2 for the Accursed Hoard. Traps are in nearly every " +
                    "room, so they reach 4 confirmations quickly. There is only one potential hoard per floor, so these " +
                    "accumulate confirmations much less quickly.",
                    "同一位置达到此确认次数后才会显示。自己发现的陷阱和宝藏始终显示。\n\n" +
                    "设为 0 会显示所有记录，包括仅有一次确认的标记。数值越高，标记通常越可靠，但罕见标记可能一直达不到门槛。\n\n" +
                    "建议陷阱设为 4，埋藏的宝藏设为 2；每层最多只有一处宝藏，累积确认较慢。"));
                Header(DistanceColumn, DistanceHelp);
                Header(ModeColumn, Text(
                    "DirectX is the default. Markers are drawn over the game, so they stay visible " +
                    "through walls, enemies and other players.\n\n" +
                    "VFX uses the game's own omen effects. They look native and sit on the ground, but " +
                    "anything in front of them hides them, and they are easy to mistake for an enemy's " +
                    "attack telegraph.",
                    "DirectX（默认）：在游戏画面上叠加标记，墙壁、怪物和玩家不会遮挡。\n\n" +
                    "VFX：使用贴在地面上的游戏特效，可能被遮挡，也容易与敌方攻击范围混淆。"));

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
                    "仅适用于 DirectX。VFX 使用游戏内自带填充的特效。"));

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

        EnumCombo("##Mode", category.Mode, RenderModes, v => category.Mode = v);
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
        EnumCombo("##mode", category.Mode, RenderModes, v => category.Mode = v);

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
                "同时启用陷阱和埋藏的宝藏后才能合并。"),
            _ when traps.Mode != RenderMode.DirectX || hoards.Mode != RenderMode.DirectX =>
                Text("Both categories must use the DirectX render mode. VFX omens are separate game " +
                     "objects and cannot be blended into one marker.", "两类标记都必须使用 DirectX。VFX 特效无法合并。"),
            _ when !traps.Fill => Text("Traps must be filled to merge. The merged marker uses the trap " +
                "colour as its body and the hoard colour as its outline.",
                "请先启用陷阱的填充。合并后的标记以内圈表示陷阱颜色，外圈表示宝藏颜色。"),
            _ => null,
        };

        using (ImRaii.Disabled(blocker is not null))
            Check(Text("Merge Trap / Accursed Hoard Markers", "合并重叠的陷阱与宝藏标记"), _config.MergeTrapHoard,
                v => _config.MergeTrapHoard = v);

        if (blocker is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(blocker);
        else
            ImGuiComponents.HelpMarker(Text(
                "A trap and a hoard can share the same spot. Rather than draw two rings fighting " +
                "over the same ground, draw one with the trap's body colour and the hoard's outline.",
                "陷阱与宝藏在同一位置时，只画一个标记：填充用陷阱的颜色，外圈用宝藏的颜色。"));
    }

    private void DrawCofferSection()
    {
        using var table = ImRaii.Table("##coffers", 5, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var cofferColumn = Text("Coffer", "宝箱");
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
            "只标记伪装成铜宝箱的拟态怪：死者宫殿第 49 层及以下，其余深层迷宫第 29 层及以下。" +
            "使用陷阱的颜色和显示距离，固定以 DirectX 绘制。"),
            GameIcon.ChestBronze);

        ImGui.TableNextColumn();
        Check("##on", _config.MimicCoffers, v => _config.MimicCoffers = v);

        using var disabled = ImRaii.Disabled(!_config.MimicCoffers);

        ImGui.TableNextColumn();
        Check("##label", _config.MimicLabel, v => _config.MimicLabel = v);
        
        ImGui.TableNextColumn();

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(Text("Uses trap display settings", "沿用陷阱的显示设置"));
    }
    private void DrawMobSelection()
    {
        using var table = ImRaii.Table("##mobInfo", 7, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var typeColumn = Text("Type", "警戒类型");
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
            "DirectX（默认）：在画面上叠加警戒范围。可以同时显示巡逻怪物的朝向箭头和警戒范围。\n\n" +
            "VFX：使用贴在地面上的游戏特效，可能被遮挡，也容易与敌方攻击范围混淆。"));
        Header(VfxColumn, Text(
            "Applies to circular VFX only. Pulse is the default. Soft pulse has a raised ring and a gentler pulse. " +
            "Static is a plain circle.",
            "只用于圆形 VFX 特效。脉冲（默认）的闪动较明显；柔和脉冲带有略高于地面的外圈；静态只显示圆圈。"));

        DrawRow(Text("Sight", "视觉警戒"), _config.SightMobs, true, false, 240201);
        DrawRow(Text("Proximity", "接近警戒"), _config.ProximityMobs, true, true, 240212);
        DrawRow(Text("Sound", "听觉警戒"), _config.SoundMobs, true, true, 230426);
        DrawRow(Text("Patrol", "巡逻怪物"), _config.PatrolMobs, false, false, 240213);
    }
    private void DrawLandMarkSection()
    {
        using var table = ImRaii.Table("##landmarks", 5, ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        var landmarkColumn = Text("Landmark", "地标");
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
            ImGui.Image(_texture.GetFromGameIcon(new GameIconLookup(id)).GetWrapOrEmpty().Handle, new Vector2(size));
            ImGui.SameLine();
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
        VfxType.Pulse => Text("Pulse", "脉冲"),
        VfxType.Light_Pulse => Text("Soft pulse", "柔和脉冲"),
        VfxType.Static => Text("Static", "静态"),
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
        using var tab = ImRaii.TabItem(Text("Minimap", "小地图###Minimap"));
        if (!tab.Success)
            return;

        var minimap = _config.Minimap;

        Check(Text("Show minimap", "显示小地图"), minimap.Enabled, v => minimap.Enabled = v);

        using var disabled = ImRaii.Disabled(!minimap.Enabled);

        Check(Text("Show party members", "显示小队成员"), minimap.Party, v => minimap.Party = v);
        Check(Text("Only show active rooms", "裁去外围空白房间"), minimap.ActiveOnly, v => minimap.ActiveOnly = v);
        Check(Text("Detach into its own window", "在独立窗口显示"), minimap.Detached, v => minimap.Detached = v);

        using (ImRaii.Disabled(!minimap.Detached))
        using (ImRaii.PushIndent())
        {
            var scale = minimap.Scale;
            ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
            if (ImGui.SliderFloat(Text("Scale", "缩放倍率"), ref scale, 0.5f, 3f, "%.2fx"))
                minimap.Scale = scale;
            SaveOnRelease();

            var opacity = minimap.Opacity;
            ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
            if (ImGui.SliderFloat(Text("Background opacity", "背景不透明度"), ref opacity, 0f, 1f, "%.2f"))
                minimap.Opacity = opacity;
            SaveOnRelease();

            Check(Text("Lock position", "锁定窗口位置"), minimap.Locked, v => minimap.Locked = v);
            Check(Text("Click-through", "鼠标点击穿透"), minimap.ClickThrough, v => minimap.ClickThrough = v);
        }
    }

    private void DrawServers()
    {
        using var tab = ImRaii.TabItem(Text("Servers", "服务器###Servers"));
        if (!tab.Success)
            return;

        using (ImRaii.Disabled(_network.IsEnabled))
        {
            Field(Text("Server", "服务器地址"));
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
            var add = Text("Add", "添加");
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
                if (ImGui.Button(Text("Remove selected", "移除所选服务器")))
                    Remove(_config.SelectedServer);
            }

            if (pinned && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Text("Built-in servers cannot be removed.", "内置服务器无法移除。"));
        }

        Check(Text("Connect on startup", "插件启动时自动连接"), _config.AutoConnect, v => _config.AutoConnect = v);

        if (_network.IsEnabled)
            ImGui.TextDisabled(Text("Disconnect to change servers.", "请先断开连接，再更换服务器。"));

        if (_addError is { } error)
            Palette.TextWrapped(Palette.Red, Format("Could not add the server: {0}", "无法添加服务器：{0}", error));
    }

    private void DrawData()
    {
        using var tab = ImRaii.TabItem(Text("Data", "本地数据###Data"));
        if (!tab.Success)
            return;

        if (!_storage.Available)
        {
            Palette.TextWrapped(Palette.Red, Text("No local cache. Palantir could not open its database.",
                "本地缓存不可用：无法打开 Palantir 数据库。"));
            return;
        }

        ImGui.TextWrapped(Text(
            "You can export your local cache to share them with another player. An export is a " +
            "JSON file with a .orb extension, so you can open it and see exactly what you are " +
            "sending. Useful for periods of server downtime or in the case your chosen server " +
            "is shut down permanently.",
            "可以将本地标记导出为 .orb 文件，与其他玩家共享或离线备份。文件采用 JSON 格式，可以用文本编辑器查看。"));

        ImGui.TextWrapped(Text("Imported markers are never uploaded to a Palantir server.",
            "导入的标记不会上传到 Palantir 服务器。"));

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(Text("Export", "导出"));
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
            if (ImGui.Button(Text("Export...", "导出…")))
                _files.SaveFileDialog(Text("Export markers", "导出标记"), Text("Palantir Orb{.orb}", "Palantir 标记文件{.orb}"),
                    $"palantir-export-{DateTime.Now:yyyyMMdd-HHmmss}.orb", ".orb",
                    (ok, path) => { if (ok) _ = ExportAsync(Orb(path)); });
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(Text("Import", "导入"));
        ImGui.Checkbox(Text("Trust imported markers as my own discoveries", "将导入的标记视为自己发现"), ref _trustImported);

        ImGuiComponents.HelpMarker(Text(
            "Imported markers arrive with only a single confirmation, so they stay hidden until other players " +
            "confirm them or you lower your integrity threshold. Tick this to show them straight away, as though you " +
            "had found them yourself.\n\n" +
            "Imported markers are never uploaded to a Palantir server either way.",
            "导入的标记默认只有一次确认，达到确认门槛才会显示。勾选此项后，导入的标记会像自己发现的一样显示。" +
            "\n\n无论是否勾选，导入的标记都不会上传到服务器。"));

        var blocker = _dungeon.InDeepDungeon
            ? Text("Must not be already in a deep dungeon to import. Imported markers only load when you enter a floorset.",
                "请离开深层迷宫后再导入。进入新的楼层组时才会加载导入的标记。")
            : null;

        using (ImRaii.Disabled(_busy || blocker is not null))
        {
            if (ImGui.Button(Text("Import...", "导入…")))
                _files.OpenFileDialog(Text("Import markers", "导入标记"), Text("Palantir Orb{.orb},.*", "Palantir 标记文件{.orb},.*"),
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
        "Palace" => Text("Palace of the Dead", "死者宫殿"),
        "HeavenOnHigh" => Text("Heaven-on-High", "天之御柱"),
        "EurekaOrthos" => Text("Eureka Orthos", "正统优雷卡"),
        "PilgrimsTraverse" => Text("Pilgrim's Traverse", "朝圣交错路"),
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

            message = Format("Exported {0} marker(s).", "已导出 {0} 个标记。", markers.Length);
        }
        catch (Exception ex)
        {
            message = Format("Export failed: {0}", "导出失败：{0}", ex.Message);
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
                         ?? throw new InvalidOperationException(Text("That file is empty.", "标记文件为空。"));

            if (export.Version != Storage.ExportVersion)
                throw new InvalidOperationException(Format(
                    "That file is export v{0}; this plugin reads v{1}.",
                    "文件格式版本为 v{0}，当前插件只支持 v{1}。", export.Version, Storage.ExportVersion));

            var markers = (export.Markers ?? [])
                .Where(m => Territories.IsDeepDungeon(m.Territory)
                            && MarkerType.IsPersistable(m.Type)
                            && MarkerId.IsValid(m.X, m.Y, m.Z))
                .Select(m => m with { Id = MarkerId.For(m.Territory, m.Type, m.X, m.Y, m.Z) })
                .DistinctBy(m => m.Id)
                .ToArray();

            var (added, known) = await _storage.Import(markers, _trustImported);

            message = Format("{0} imported, {1} already known, {2} rejected.",
                "已导入 {0} 个，已有 {1} 个，已跳过 {2} 条无效或重复记录。",
                added, known, (export.Markers?.Length ?? 0) - markers.Length);
        }
        catch (Exception ex)
        {
            message = Format("Import failed: {0}", "导入失败：{0}", ex.Message);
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
