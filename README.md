<p align="center">
  <img width="240" src="docs/images/SpireMate.png" alt="尖塔搭子 · 静默猎手和故障机器人击掌">
</p>

<h1 align="center">SpireMate · 尖塔搭子</h1>

<p align="center">
  《杀戮尖塔 2》本地双人和线上联机的 AI 队友模组<br>
  <strong>Windows x64 · 游戏 v0.111.1 (cc1f9462) · 标准多人模式</strong>
</p>

<p align="center">
  <a href="https://steamcommunity.com/sharedfiles/filedetails/?id=3855449205">Steam 创意工坊订阅</a> ·
  <a href="https://github.com/SupaNeko/SpireMate/releases/latest">GitHub 完整包</a> ·
  <a href="docs/Play.md">安装和玩法</a> ·
  <a href="docs/Testing.md">测试记录</a> ·
  <a href="NOTICE.md">上游与致谢</a>
</p>

一个人也能开多人局。你只操控自己的角色，AI 队友有各自的手牌、金币、遗物和回合。和朋友联机时，房主可以用 AI 补齐空位。

| 真人 | 可加入的 AI | 怎么开始 |
| --- | --- | --- |
| 1 人 | 1–3 名 | 多人游戏 → **本地 AI 组队**，只用一个账号 |
| 2 人 | 1–2 名 | 房主创建标准在线房间，邀请朋友并点 **＋ 添加搭子** |
| 3 人 | 1 名 | 好友到齐后由房主补上最后一个位置 |

## 安装

**房主和好友使用同一个安装包。** 五个职业的 SpireNet 模型全部内置。房主在游戏进程内用 CPU 推理，无需另装 Python、PyTorch、.NET SDK、推理服务或其他前置模组。AI 不需要联网或密钥。在线组队仍需正常的游戏联机连接。

1. 退出游戏，从 [Releases](https://github.com/SupaNeko/SpireMate/releases/latest) 下载 **SpireMate-0.2.0-win64.zip**，约 338 MiB。
2. 把压缩包内的整个 `SpireMate` 文件夹放进游戏的 `mods` 目录。检查 `mods/SpireMate/` 里直接包含 DLL、JSON、NOTICE.txt 和 `models` 文件夹。
3. 启动游戏，启用模组，按提示重启。联机时全员使用相同的游戏版本、玩法模组及模组版本。

从 0.1.x 更新时先把旧版模组移出 `mods` 备份。手动安装和工坊订阅选择一种即可。**请勿将源代码压缩包当作安装包。**

## 玩起来

- **准备前**，房主给每位搭子起名、选职业、添加或移除席位。地图选路和公共事件可以跟随房主，也可以独立投票。
- **宝箱房**里，AI 会主动选遗物。撞选时由游戏结算，日志会分别记下想要的和最终获得的遗物。
- **战斗中**，AI 自动出牌和使用药水。它结束回合后，如果同一玩家阶段收到可用的牌或资源，会尝试撤销结束并重新评估。
- **按 F8**，任何队友都能查看 AI 的状态、牌组、遗物、金币、冒险日志和逐步战斗记录。每个人单独操作自己的只读窗口。
- **续局时**，由原房主从多人游戏菜单继续。AI 会自动归队。设置和日志保存在房主的 `%LOCALAPPDATA%\SpireMate`。

> [!IMPORTANT]
> 启用模组会在标准单人和多人选角时开放五个职业及进阶 0–10。这个功能不会补写成就、胜场或时间线进度。已有多人局会占用多人存档位，建议完局后再升级或卸载。

部分联机专属选择使用规则策略。模型损坏或超时时也可以回退到规则策略。每名 AI 每次到访商店最多做一笔交易。当前版本只适配指定游戏构建，不支持测试分支、模组职业、每日挑战和自定义规则。[完整玩法和常见问题](docs/Play.md)

## English quick start

SpireMate is an unofficial co-op teammate mod for Slay the Spire 2 on Windows x64, build v0.111.1 (cc1f9462). Every human installs the same release. Extract the `SpireMate` directory into the game's `mods` folder, enable the mod and restart. Use **Multiplayer → Local co-op** for one account, or **+ Add AI** in a standard online lobby. Up to four seats total. Press **F8** for the read-only inspector and combat log.

All five models run locally on the host CPU. No external runtime or API key is needed. This mod also makes all five characters and Ascension 0–10 available on the standard character selection screen. Finish an active multiplayer run before removing it.

## 从源码构建

以下工具只供开发者使用。准备 Windows x64、游戏 v0.111.1、.NET 9 SDK 和 64 位 Python 3.12。建议使用独立虚拟环境。构建会检查本机游戏 DLL 的 SHA-256，只在 `.work` 生成编译引用，原游戏文件保持不变。

```powershell
$game = 'D:\steam\steamapps\common\Slay the Spire 2'
python -m pip install -r engine/requirements.txt
python tools/prepare_engine.py
.\tools\Build.ps1 -GameDir $game -Package
```

`prepare_engine.py` 从上游 v2.1 下载权重并校验 `engine/models.sha256`。已有五个原始模型时可传入 `--offline --models <目录>`。导出工具将网络前向运算转换为编译期 C# 方法与只包含浮点数的数据文件。`-Package` 生成 ZIP、校验文件、创意工坊目录，并核对两个渠道的全部文件。

| 目录 | 用途 |
| --- | --- |
| `src/` | 席位、联机同步、投票、回合与房间决策、F8 窗口 |
| `src/Neural/` | 纯托管推理、观测编码与每个席位的决策历史 |
| `engine/`、`tools/managed/` | 开发期的上游参考实现、词表和静态导出器 |
| `vendor/Encoder/`、`tools/Publicizer/` | 上游观测编码器和构建时引用工具 |
| `tests/` | 离线检查、数值对照及隔离对局测试，详见[验证说明](docs/Testing.md) |

## 许可与感谢

本项目代码以 [MIT](LICENSE) 开源。特别感谢 **[YuuLuo](https://github.com/YuuLuo)** 开源的 [SpireAdvisor](https://github.com/YuuLuo/spire-advisor) 和 [SpireNet](https://github.com/YuuLuo/spirenet)。观测编码、词表、推理参考实现和[五职业预训练权重](https://github.com/YuuLuo/spirenet/releases/tag/v2.1)均受益于上游项目。SpireMate 负责多人席位接入、同步、交互和游戏内的托管推理移植。上游版本、许可证和改动说明见 [NOTICE.md](NOTICE.md)。

这是非官方模组。游戏和角色归 Mega Crit 所有。封面为 AI 辅助制作的同人插画，代码许可证不授予游戏角色或原作素材的权利。仓库不分发游戏程序集。
