# Palantir｜台服／繁中 API 13 移植版

把本機安裝的 **國服 Palantir 0.0.0.10** 回頭移植到台服仍在使用的 **Dalamud API 13／.NET 9**。這是社群性質的相容性移植，不是上游官方發行版。

> **狀態：Release 已建置，線上資料協定已實測；尚未在台服遊戲客戶端內實機載入。** 本機只有國服 XIVLauncherCN 與 API 15 外掛，不能拿它冒充台服的遊戲內驗證。請先備份設定，並在可承受外掛風險的環境測試。

原始碼與發行包：[github.com/imztm123/Palantir-TW-API13](https://github.com/imztm123/Palantir-TW-API13)；可下載的 `Palantir-TW-API13-v0.0.0.13.zip` 放在該倉庫的 Releases。

## 衛月匯入：褲鏈（自訂插件倉庫）

複製下面這條褲鏈：

```text
https://raw.githubusercontent.com/imztm123/Palantir-TW-API13/main/repo.json
```

1. 遊戲內輸入 `/xlsettings` 開啟衛月（Dalamud）設定。
2. 切到「實驗性功能」（Experimental）→「自訂插件倉庫」（Custom Plugin Repositories）。
3. 按 `+`，貼上上面的褲鏈，勾選啟用並儲存。
4. 輸入 `/xlplugins` 開啟插件安裝器，在可用插件搜尋 **Palantir** 並安裝。

這個倉庫只收錄台服繁中 **API 13** 的 `0.0.0.13` 實驗版；褲鏈由本倉庫根目錄的 [`repo.json`](repo.json) 提供，下載地址指向本倉庫的 Release。國服或國際服的 API 15 衛月會判定版本不相容，請勿把這個套件放進 API 15 的 Dalamud；同一個設定檔也不要和其他來源的 Palantir 混裝。若曾手動放過舊版，建議先移除舊目錄再從安裝器安裝；已透過本褲鏈安裝舊版的人可直接從安裝器更新到 `0.0.0.13`。

## 來源

- 國服基底：[NiGuangOwO/Palantir](https://github.com/NiGuangOwO/Palantir) `b1557b5`（本機安裝的 `0.0.0.10`，以 API 15／.NET 10 建置）。
- 共同上游：[PunishXIV/Palantir](https://github.com/PunishXIV/Palantir) `f2b2145`。
- 台服 API 13 繪圖相依：[ffxiv-tc-port/Pictomancy](https://github.com/ffxiv-tc-port/Pictomancy) `tc-7.30`（原始碼放在 `third_party/Pictomancy`，版本字串仍為 `0.0.1`）。

## 相容性與移植內容

- `Dalamud.NET.Sdk/13.0.0`、`net9.0-windows7.0`、`win-x64`；成品 manifest 的 `DalamudApiLevel` 為 **13**。
- .NET 套件降至 9.0.23：SignalR Client、EF Core／SQLite、ProtectedData。
- API 13 的 `IClientState.TerritoryChanged` 是 `Action<ushort>`，調整領地變更處理。
- API 13 的 `ImRaii` 沒有 `Header`，設定頁四個區段標題改用同語意的 `ImRaii.TreeNode`。
- 繪圖改接台服 API 13 的 Pictomancy：`PctService` 改為 `PictoService`；DirectX／VFX 呼叫端依其實際 API 對接。
- 只存在於 `#if DEBUG` 除錯視窗的 `GameObject.Visibility` 欄位在 API 13 用戶端結構中不存在，移除該除錯欄；不影響 Release 功能。
- **台灣繁中在地化：** 玩家可見的選單、設定頁、表頭、工具提示、錯誤訊息、匯出／匯入對話框、小地圖視窗、繪圖模式與陷阱／寶箱／地標名稱均已提供台灣繁體中文。台服 `tc-7.30` 的 `ClientLanguage` 有自己的 `TraditionalChinese` 值，因此這個台服專用建置固定顯示繁中，不依賴語言探測。診斷用的開發者日誌保留英文，方便與上游對照。
- **台服缺少後期內容圖示的防護：** 朝聖者之路的光耀燭台圖示（ID `63988`）不在台服 7.30 的圖示表中。地標設定與小地圖改用 `TryGetFromGameIcon`，缺圖示時只略過裝飾圖示，不再拋出 `IconNotFoundException` 並讓設定視窗失效。
- 保留 `InternalName = Palantir`、原設定格式、`/palantir` 指令、IPC、資料庫與 `.orb` 匯入匯出。不要和同一個 Dalamud 設定檔中的其他 Palantir 建置混裝。

## 網路與資料

- 預設伺服器：`https://palantir.puni.sh`，目前公開協定 **v2**；帳號是匿名 GUID，JWT 由 `/auth` 發給。
- 2026-12-28 以移植採用的 SignalR Client 9.0.23 實測：`/metadata` 正常、`/auth` 回 HTTP 200、SignalR 協商與連線成功、可呼叫 `GetPresence` 和 `Subscribe`。
- 對 `Palantir.Common.Territories` 的全部 50 個領地逐一訂閱，**50/50 有資料，共 25,035 筆**；回傳欄位皆在合法範圍。完整數字見 `validation/live-probe-results.json`。
- 地圖標記本身由伺服器提供；寶箱、設施、怪物警戒與小地圖則由台服遊戲內資料與 API 13 用戶端結構在本機繪製。編譯通過不等於已驗證所有遊戲版本的記憶體位移與 VFX 特徵碼。

## 建置

需要 .NET 9 SDK，以及台服 API 13 的 Dalamud 參考組件目錄。本次使用 `ffxiv-tc-port/Dalamud` 的 `dalamud-pin-v13.0.0.17` 發行資產 `dalamud-api13-net9.zip`，`DALAMUD_HOME` 指向解壓後含 `Dalamud.dll` 的目錄。

```powershell
$env:DALAMUD_HOME = 'D:\path\to\dalamud-api13-ref\'
dotnet restore Palantir.Client/Palantir.csproj --force-evaluate
dotnet build Palantir.Client/Palantir.csproj -c Release --no-restore -p:Platform=x64
```

建置產物在 `Palantir.Client/bin/x64/Release/win-x64/Palantir/latest.zip`；頂層的 DLL 與 manifest 是打包輸入，真正可交付的是 `latest.zip`。

## 作者

- 原作：kawaii
- 繁體中文介面與在地化：**LeftEarbud**

插件 manifest 與褲鏈的作者欄為 `kawaii, LeftEarbud（繁體中文与在地化）`。

## 授權

Palantir 本體維持 BSD-3-Clause；`third_party/Pictomancy` 為 AGPL-3.0-or-later，附有原授權檔。原始版權與作者資訊保留在來源與 manifest。

Palantir continues [PalacePal](https://github.com/PunishXIV/PalacePal) by Liza Carvelli and uses ideas from Necrolens by Jukka.
