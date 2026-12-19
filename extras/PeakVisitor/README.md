# 雪灵山访客

这是独立的 BepInEx 5 插件。进入雪灵山山脚的 Peak_02 时，访客出现在长椅右侧。长椅尚未解锁时也会出现。没有碰撞、对话、存档写入或纹章要求。离开房间时移除角色并停止声音。

在 `BepInEx/config/yinch.peakvisitor.cfg` 中调整 `Audio` 下的 `Volume`。默认值为 0.65，设为 0 只保留动画。玩家离开 4 个游戏单位后音量开始衰减，18 个单位外静音。

## 合并安装包

构建含访客的版本时，在仓库根目录的 `ReleaseMedia/` 下提供三份可随模组及源码公开分发的文件。运行根目录的 `build.ps1 -GameRoot <游戏目录> -Package`。脚本把补冲音效嵌入主插件，把动画和笑声嵌入访客插件。构建和发布时都会核对包内两个 DLL 的版本和三份素材的 SHA-256。

| 文件 | 格式 |
| --- | --- |
| `Refill.wav` | 消耗丝线补冲时的音效 |
| `Visitor.rgba` | 4 帧 32 × 32 RGBA32，自下而上逐行排列，按帧连续存放，共 16384 字节，每秒 10 帧 |
| `Laugh.wav` | 循环笑声，每 0.4 秒对应一轮动画 |

两份 WAV 均使用 16 位 PCM，单声道或双声道，8–96 kHz，每份最多 8 MiB。旧版只有主插件的构建可省略整个 `ReleaseMedia/` 目录。目录存在但文件不全时，构建会中止。

合并安装包内有 `BepInEx/plugins/CelesteSilk/CelesteSilk.dll` 和 `BepInEx/plugins/PeakVisitor/PeakVisitor.dll`。新安装只需解压一次。退出游戏后移除 `PeakVisitor` 目录即可单独卸载访客。

## 本地覆盖

主插件优先读取同目录的 `DashRefill.wav`。访客优先读取 `BepInEx/plugins/PeakVisitor/Granny/` 下的同类文件。删除覆盖文件后重启游戏即可使用内置素材。

- `Laugh.rgba` 为四帧 32 × 32 的 RGBA32 原始像素，按动画顺序连续存放，每帧自下而上逐行排列。脚底居中，每秒 10 帧。
- `Laugh.wav` 为 16 位 PCM，每 0.4 秒对应一轮动画。本地版使用四次单声笑组成的 1.6 秒循环。

本机游戏目录的覆盖文件不会被发布脚本收集。
