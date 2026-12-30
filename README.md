# Palantir｜台服繁體中文版

Palantir 是《Final Fantasy XIV》的深層迷宮外掛。探索時，你可以直接在遊戲畫面和小地圖上查看其他玩家記錄的陷阱與埋藏的寶藏，並透過怪物警戒範圍判斷行進路線。

本版本由 **LeftEarbud** 負責台服移植與繁體中文在地化，適用於 **Dalamud API 13**，已有多位台服玩家實際使用。

## 主要功能

- **陷阱與寶藏**　顯示本機快取及社群共享的歷史點位，方便避開陷阱、搜尋寶藏。
- **寶箱與設施**　標示各類寶箱、傳送及再生設施的位置。
- **怪物警戒範圍**　顯示怪物的警戒區域，方便規劃繞行路線。
- **樓層小地圖**　集中查看目前樓層的房間與標記，可自行調整顯示項目。

> 陷阱與寶藏標記代表過去曾出現的位置，每次進入迷宮時的實際配置都可能不同。

## 安裝與更新

請將下方網址加入台服 Dalamud 的自訂外掛庫。

```text
https://raw.githubusercontent.com/imztm123/Palantir-TW-API13/main/repo.json
```

1. 在遊戲內輸入 `/xlsettings`，開啟 Dalamud 設定。
2. 前往「實驗性功能」→「自訂外掛庫」（Custom Plugin Repositories）。
3. 按下 `+`，貼上網址，勾選啟用並儲存。
4. 輸入 `/xlplugins`，搜尋 **Palantir** 並安裝。

日後可直接透過外掛安裝器更新。若已安裝其他來源的 Palantir，請先停用舊版，避免重複載入。

## 使用方式

輸入 `/palantir` 開啟主視窗。在「設定」中可以調整陷阱、寶藏、寶箱及怪物警戒範圍的顯示方式，並自訂小地圖。

預設連線至 `https://palantir.puni.sh` 取得社群共享標記。也可以在「伺服器」中新增相容的自架伺服器，或離線使用本機快取。

如需備份或分享標記，可匯出為 `.orb` 檔案。從檔案匯入的標記只會保存在本機，不會上傳至共享伺服器。

<details>
<summary>從原始碼建置</summary>

準備 .NET 9 SDK 與台服 Dalamud API 13 參考組件，將 `DALAMUD_HOME` 指向包含 `Dalamud.dll` 的資料夾。

```powershell
$env:DALAMUD_HOME = 'D:\path\to\dalamud-api13-ref'
dotnet restore Palantir.Client/Palantir.csproj --force-evaluate
dotnet build Palantir.Client/Palantir.csproj -c Release --no-restore -p:Platform=x64
```

建置完成後，安裝包位於 `Palantir.Client/bin/x64/Release/win-x64/Palantir/latest.zip`。

</details>

## 原作與致謝

- **原作者**　kawaii（[PunishXIV/Palantir](https://github.com/PunishXIV/Palantir)）
- **移植基礎**　[NiGuangOwO/Palantir](https://github.com/NiGuangOwO/Palantir)
- **台服移植與繁體中文在地化**　[LeftEarbud](https://github.com/imztm123)
- **台服繪圖支援**　[ffxiv-tc-port/Pictomancy](https://github.com/ffxiv-tc-port/Pictomancy)

Palantir 延續了 Liza Carvelli 的 [PalacePal](https://github.com/PunishXIV/PalacePal)，怪物警戒範圍功能參考了 Jukka 的 Necrolens。感謝參與實測並提供回饋的台服玩家。

## 授權條款

Palantir 採用 [BSD-3-Clause](LICENSE) 授權。[Pictomancy](third_party/Pictomancy/LICENSE) 採用 AGPL-3.0-or-later 授權。
