# Palantir

Palantir 是《最终幻想 XIV》的深层迷宫插件。它显示本地缓存或共享服务器记录的陷阱与埋藏的宝藏，并提供宝箱、传送与再生设施、怪物警戒范围和楼层小地图提示。

支持死者宫殿、天之御柱、正统优雷卡和朝圣交错路。简体中文客户端自动使用中文界面，其他客户端使用英文。用 `/palantir` 打开主窗口，从「设置」调整标记、小地图、服务器和本地数据。

默认服务器仍为 `https://palantir.puni.sh`，可以离线使用本地缓存，也可以在「服务器」中添加兼容的自建实例。`.orb` 文件可用于备份或交换标记；导入的标记不会上传。

文件选择框的系统控件由 Dalamud 提供，可能仍显示英文。

使用 .NET SDK（支持 .NET 10）和 Dalamud API 15 构建：

```powershell
dotnet build Palantir.slnx -c Release -p:Platform=x64
```

构建默认使用本机的 XIVLauncherCN 开发 SDK（如已安装）。也可以把 `DALAMUD_HOME` 指向其他 Dalamud SDK 目录。插件文件及构建生成的 `latest.zip` 位于 [Palantir.Client/bin/x64/Release](Palantir.Client/bin/x64/Release)。

Palantir continues [PalacePal](https://github.com/PunishXIV/PalacePal) by Liza Carvelli and uses ideas from Necrolens by Jukka. It remains compatible with the upstream Palantir server and existing marker files.
