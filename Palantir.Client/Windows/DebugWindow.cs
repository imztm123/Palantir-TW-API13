#if DEBUG
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Microsoft.AspNetCore.SignalR.Client;
using static Palantir.Localization;

namespace Palantir.Windows;

public sealed class DebugWindow(Configuration config, Network network, Storage storage, DeepDungeon dungeon)
    : Window(Text("Palantir Debug##debug", "Palantir 除錯###Palantir Debug##debug"))
{
    private static string Flag(bool value) => IsChinese ? value ? "是" : "否" : value.ToString();

    private static string HubState(HubConnectionState state) => state switch
    {
        HubConnectionState.Connected => Text("Connected", "已連線"),
        HubConnectionState.Connecting => Text("Connecting", "正在連線"),
        HubConnectionState.Reconnecting => Text("Reconnecting", "正在重新連線"),
        HubConnectionState.Disconnected => Text("Disconnected", "未連線"),
        _ => state.ToString(),
    };

    public override void Draw()
    {
        var (floor, hoards, layout, pomanders) = dungeon.Instance();

        ImGui.TextUnformatted(Format("Floor {0} · hoards collected {1} · in deep dungeon {2}",
            "第 {0} 層 · 已取得寶藏 {1} 個 · 位於深層迷宮：{2}", floor, hoards, Flag(dungeon.InDeepDungeon)));
        ImGui.TextUnformatted(Format("Layout {0}", "佈局型別：{0}", layout));

        ImGui.TextUnformatted(Format("Hub {0} · storage {1}", "伺服器：{0} · 本地快取：{1}", HubState(network.State),
            storage.Available ? Text("ready", "可用") : Text("unavailable", "不可用")));
        ImGui.TextUnformatted(Format("{0} known · {1} revealed · {2} coffers", "已知標記 {0} 個 · 已顯現陷阱 {1} 個 · 寶箱 {2} 個",
            dungeon.Visible.Count, dungeon.Revealed.Count, dungeon.Coffers.Count));
        ImGui.TextUnformatted(Format("Thresholds: trap {0} · hoard {1}", "確認門檻：陷阱 {0} · 寶藏 {1}",
            config.Traps.Integrity, config.Hoards.Integrity));

        if (ImGui.Button(Text("Mark player position", "標記玩家位置")))
            dungeon.MarkPlayerPosition();

        ImGui.Separator();
        ImGui.TextUnformatted(Text("Pomander slots", "迷宮道具槽"));

        using (var table = ImRaii.Table("##pomanders", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit))
        {
            if (table.Success)
            {
                ImGui.TableSetupColumn(Text("Slot", "槽位"));
                ImGui.TableSetupColumn(Text("ItemId", "道具 ID"));
                ImGui.TableSetupColumn(Text("Count", "數量"));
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
        ImGui.TextUnformatted(Text("Nearby objects", "附近物體"));

        using (var objects = ImRaii.Table("##objects", 8,
            ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX,
            new Vector2(0, 260)))
        {
            if (!objects.Success)
                return;

            ImGui.TableSetupColumn("BaseId");
            ImGui.TableSetupColumn(Text("Kind", "型別"));
            ImGui.TableSetupColumn(Text("Model", "模型"));
            ImGui.TableSetupColumn(Text("Targ", "可選中狀態"));
            ImGui.TableSetupColumn(Text("Event", "事件狀態"));
            ImGui.TableSetupColumn(Text("Render", "渲染標誌"));
            ImGui.TableSetupColumn(Text("Name", "名稱"));
            ImGui.TableSetupColumn(Text("Distance", "距離"));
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
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.RenderFlags.ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(o.Name);
                ImGui.TableNextColumn(); ImGui.TextUnformatted($"{o.Distance:F1}");
            }

        }

        ImGui.TextUnformatted(Format("Intuition latched: {0} · Safety: {1}", "感知寶藏：{0} · 咒印解除：{1}",
            Flag(dungeon.IntuitionActive), Flag(dungeon.SafetyActive)));

        var itemActive = string.Join(", ",
            pomanders.Select((p, i) => (p, i))
                     .Where(x => x.p.Active)
                     .Select(x => Format("slot {0} (item {1})", "槽位 {0}（道具 {1}）", x.i, x.p.Item)));
        ImGui.TextUnformatted(Format("Active slots: {0}", "生效中的槽位：{0}",
            itemActive.Length == 0 ? Text("none", "無") : itemActive));
    }
}
#endif
