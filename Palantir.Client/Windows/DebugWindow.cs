#if DEBUG
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Microsoft.AspNetCore.SignalR.Client;
using static Palantir.Localization;

namespace Palantir.Windows;

public sealed class DebugWindow(Configuration config, Network network, Storage storage, DeepDungeon dungeon)
    : Window(Text("Palantir Debug##debug", "Palantir 调试###Palantir Debug##debug"))
{
    private static string Flag(bool value) => IsSimplifiedChinese ? value ? "是" : "否" : value.ToString();

    private static string HubState(HubConnectionState state) => state switch
    {
        HubConnectionState.Connected => Text("Connected", "已连接"),
        HubConnectionState.Connecting => Text("Connecting", "正在连接"),
        HubConnectionState.Reconnecting => Text("Reconnecting", "正在重新连接"),
        HubConnectionState.Disconnected => Text("Disconnected", "未连接"),
        _ => state.ToString(),
    };

    public override void Draw()
    {
        var (floor, hoards, layout, pomanders) = dungeon.Instance();

        ImGui.TextUnformatted(Format("Floor {0} · hoards collected {1} · in deep dungeon {2}",
            "第 {0} 层 · 已取得宝藏 {1} 个 · 位于深层迷宫：{2}", floor, hoards, Flag(dungeon.InDeepDungeon)));
        ImGui.TextUnformatted(Format("Layout {0}", "布局类型：{0}", layout));

        ImGui.TextUnformatted(Format("Hub {0} · storage {1}", "服务器：{0} · 本地缓存：{1}", HubState(network.State),
            storage.Available ? Text("ready", "可用") : Text("unavailable", "不可用")));
        ImGui.TextUnformatted(Format("{0} known · {1} revealed · {2} coffers", "已知标记 {0} 个 · 已显现陷阱 {1} 个 · 宝箱 {2} 个",
            dungeon.Visible.Count, dungeon.Revealed.Count, dungeon.Coffers.Count));
        ImGui.TextUnformatted(Format("Thresholds: trap {0} · hoard {1}", "确认门槛：陷阱 {0} · 宝藏 {1}",
            config.Traps.Integrity, config.Hoards.Integrity));

        if (ImGui.Button(Text("Mark player position", "标记玩家位置")))
            dungeon.MarkPlayerPosition();

        ImGui.Separator();
        ImGui.TextUnformatted(Text("Pomander slots", "迷宫道具槽"));

        using (var table = ImRaii.Table("##pomanders", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit))
        {
            if (table.Success)
            {
                ImGui.TableSetupColumn(Text("Slot", "槽位"));
                ImGui.TableSetupColumn(Text("ItemId", "道具 ID"));
                ImGui.TableSetupColumn(Text("Count", "数量"));
                ImGui.TableSetupColumn(Text("Active", "生效中"));
                ImGui.TableHeadersRow();

                for (var slot = 0; slot < pomanders.Length; slot++)
                {
                    var (item, count, active) = pomanders[slot];
                    if (item == 0)
                        continue;

                    ImGui.TableNextColumn(); ImGui.TextUnformatted(slot.ToString());
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(item.ToString());
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(count.ToString());
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(active ? Text("yes", "是") : "");
                }
            }
        }

        ImGui.Separator();
        ImGui.TextUnformatted(Text("Nearby objects", "附近物体"));

        using (var objects = ImRaii.Table("##objects", 9,
            ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX,
            new Vector2(0, 260)))
        {
            if (!objects.Success)
                return;

            ImGui.TableSetupColumn("BaseId");
            ImGui.TableSetupColumn(Text("Kind", "类型"));
            ImGui.TableSetupColumn(Text("Model", "模型"));
            ImGui.TableSetupColumn(Text("Targ", "可选中状态"));
            ImGui.TableSetupColumn(Text("Event", "事件状态"));
            ImGui.TableSetupColumn(Text("Vis", "可见状态"));
            ImGui.TableSetupColumn(Text("Render", "渲染标志"));
            ImGui.TableSetupColumn(Text("Name", "名称"));
            ImGui.TableSetupColumn(Text("Distance", "距离"));
            ImGui.TableHeadersRow();

            foreach (var o in dungeon.NearbyObjects())
            {
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.BaseId.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.Kind.ToString());

                ImGui.TableNextColumn();
                if (o.HasModel) ImGui.TextUnformatted(Text("yes", "是"));
                else ImGui.TextColored(Palette.Amber, Text("no", "否"));

                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.Targetable.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.EventState.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.Visibility.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.RenderFlags.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.Name);
                ImGui.TableNextColumn(); ImGui.TextUnformatted($"{o.Distance:F1}");
            }

        }

        ImGui.TextUnformatted(Format("Intuition latched: {0} · Safety: {1}", "感知宝藏：{0} · 咒印解除：{1}",
            Flag(dungeon.IntuitionActive), Flag(dungeon.SafetyActive)));

        var itemActive = string.Join(", ",
            pomanders.Select((p, i) => (p, i))
                     .Where(x => x.p.Active)
                     .Select(x => Format("slot {0} (item {1})", "槽位 {0}（道具 {1}）", x.i, x.p.Item)));
        ImGui.TextUnformatted(Format("Active slots: {0}", "生效中的槽位：{0}",
            itemActive.Length == 0 ? Text("none", "无") : itemActive));
    }
}
#endif
