<p align="center">
  <img width="240" src="docs/images/SpireMate.png" alt="尖塔搭子 · 静默猎手和故障机器人击掌">
</p>

<h1 align="center">SpireMate · 尖塔搭子</h1>

<p align="center">
  《杀戮尖塔 2》本地双人和线上联机的 AI 队友模组<br>
  <strong>Windows x64 · 正式版 v0.111.1 / 测试版 v0.115.0 · 标准多人模式</strong>
</p>

<p align="center">
  <a href="https://steamcommunity.com/sharedfiles/filedetails/?id=3855449205">Steam 创意工坊订阅</a> ·
  <a href="https://github.com/SupaNeko/SpireMate/releases/latest">GitHub 完整包</a> ·
  <a href="docs/Play.md">安装和玩法</a> ·
  <a href="docs/Languages.md">语言 · Language · 日本語</a> ·
  <a href="docs/Testing.md">测试记录</a> ·
  <a href="NOTICE.md">上游与致谢</a>
</p>

一个人也能开多人局。你只操控自己的角色，AI 队友有各自的手牌、金币、遗物和回合。和朋友联机时，房主可以用 AI 补齐空位。

| 真人 | 可加入的 AI | 怎么开始 |
| --- | --- | --- |
| 1 人 | 1–3 名 | 多人游戏 → **本地 AI 组队**，只用一个账号 |
| 2 人 | 1–2 名 | 房主创建标准在线房间，邀请朋友并点 **＋ 添加搭子** |
| 3 人 | 1 名 | 好友到齐后由房主补上最后一个位置 |

**v0.7.3** · 房主可以在[药水偏好](docs/Play.md#药水偏好)中决定搭子要不要拿药、用药。例如把「污浊药水」设为「保留」，搭子就不会主动使用它。选「不拿」还会跳过领取和购买，并在允许时丢弃已有的同种药水。

[本地 AI 组队](docs/Play.md#一个人和-ai-玩)会记住上次实际开局的模型和队伍。战斗中如果某张牌提交后被游戏拒绝，搭子会重新选择，其他智能搭子也不会一直等这张牌。

## 安装

**两个游戏版本共用一个安装包。** 房主和好友安装同一份，启动时自动匹配。切换游戏分支后不用重装模组。联机全员仍须使用相同的游戏版本。

同一份包也可用于 [macOS 试用](docs/Play.md#macos-试用)。目前只在 Windows 上跑过游戏，Mac 真机加载和跨平台联机待验证。

| Windows x64 游戏版本 | 真人和 AI 都能选择的职业 |
| --- | --- |
| 正式版 v0.111.1（cc1f9462） | 铁甲战士、静默猎手、故障机器人、储君、亡灵契约师 |
| 测试版 v0.115.0（5b7e59a8） | 上述五个职业和愚者 |

[创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3855449205)订阅和手动安装只选一种。请在模组列表核对实际版本。**「尖塔搭子设置」、抓牌权重和自动重试需要 v0.7.0 或更高版本。**

安装包内置六个职业的 SpireNet 模型和一套 SpireNet-Universal 团队模型。房主在游戏进程内用 CPU 推理，无需另装 Python、PyTorch、.NET SDK、推理服务或其他前置模组。AI 不需要联网或密钥。在线组队仍需正常的游戏联机连接。

1. 退出游戏，下载完整包 [**SpireMate-0.7.3.zip**](https://github.com/SupaNeko/SpireMate/releases/download/v0.7.3/SpireMate-0.7.3.zip)，约 476 MiB。
2. 把压缩包内的整个 `SpireMate` 文件夹放进游戏的 `mods` 目录。检查 `mods/SpireMate/` 里直接包含 `SpireMate.dll`、`SpireMateBeta.dll`、`SpireMate.json`、`NOTICE.txt` 和 `models` 文件夹。两个 DLL 都要保留。
3. 启动游戏，启用模组，按提示重启。联机时全员使用相同的游戏版本、玩法模组及模组版本。

手动更新时先把旧版模组移出 `mods` 备份。**请勿将源代码压缩包当作安装包。**

## 语言 · Language · 日本語

在主菜单的「尖塔搭子设置 → 组队偏好」或 **F8 窗口底部**选择跟随游戏、简体中文、英语或日语。每位玩家可以使用不同的语言。卡牌、遗物和敌人的名称直接跟随本机游戏。[语言设置与自定义译文](docs/Languages.md)

Choose **Language** in **SpireMate settings → Team preferences** or at the bottom of the F8 window. Each player can read the same AI actions in their own language.

日本語に対応しました。メインメニューの「SpireMate 設定 → チーム設定」、または **F8** ウィンドウ下部の **Language → 日本語** で切り替えられます。[日本語ガイド](docs/Languages.md#日本語)

## 玩起来

- **尖塔搭子设置**可从主菜单、多人菜单或房主大厅打开。组队偏好、抓牌权重和药水偏好自动保存在房主电脑上，所有 AI 共用，开新局也会保留。
- **抓牌权重**按多人牌、通用牌和职业查找。0 保持原评分，+100 用于奖励必选。−100 会过滤可自主选择的永久入牌，包括购买、复制和能预先看见赠牌的选项。战斗临时牌不受 −100 影响。[抓牌规则和强制选牌的例外](docs/Play.md#抓牌权重)
- **推理超时**最多重试三次。仍超时会弹出气泡并写入 F8。事件跟随房主，其他场景只在这一步用内置策略。下次需要决策会重新启动推理。[超时和扣血事件](docs/Play.md#推理超时和扣血事件)
- **本局模型**在添加第一名 AI 后出现。房主选「经典 SpireNet」（默认）或「团队 Universal」。前者按职业独立决策，后者在战斗中结合全队手牌给动作打分，协调多个 AI 的出手顺序。全队共用一项设置，开局后锁定，续局沿用。旧存档默认经典。
- **准备前**，房主给每位搭子起名、选职业、添加或移除席位。地图选路和公共事件可以跟随房主，也可以独立投票。
- **地图与事件模组**从 v0.5.1 起有实验性兼容处理。遇到沿用游戏事件按钮的模组时，搭子会尝试跟随房主，匹配失败时从可用选项中随机选。自定义弹窗和独立联机协议仍可能卡住。[适用范围](docs/Play.md#地图和事件模组)
- **宝箱房**里，AI 默认主动选遗物。关闭「AI 与玩家争抢遗物」后，会等真人选完或跳过，再挑剩下的遗物。撞选时由游戏结算，日志会分别记下想要的和最终获得的遗物。
- **出手顺序**在每名 AI 的职业旁单独设置。默认「AI 先打」会与真人同时行动。「AI 后打」会等本回合所有真人结束并结算完动作再出手。后打搭子之间互不等待。
- **战斗中暂停**。房主左键点自己的战斗角色，选「AI 停止出牌」。打完关键牌后再次点自己，选「AI 开始出牌」。房主结束回合也会自动恢复，其他玩家只能查看状态。
- **智能配合**会根据真人当前能打的手牌和场面，决定是否等真人先动。全队智能搭子共享最多 5 秒的等待时间。真人打完一张牌后重新判断。程序只控制 AI 的出手时机，不替真人操作。[查看两套模型的判断方式](docs/Play.md#智能配合)
- **战斗中**，真人撤销结束时，后打 AI 会暂停下一步。已结束的 AI 收到可用的牌或资源时，会尝试撤销自己的结束。游戏允许并确认后才重新决策。
- **按 F8**，任何队友都能查看 AI 的状态、牌组、遗物、金币、冒险日志和逐步战斗记录。愚者的战斗概览还显示箭矢和旋律。
- **未知卡牌（含 Mod）**默认由 AI 自行选择。在「组队偏好」里切换为「房主手动代选」，候选中有未知牌时立即显示「待选 · F8」，搭子会等房主选择。普通战斗出牌仍由 AI 决定。
- **房主临时代选**。工具箱、能力药水等单选卡住约 5 秒时，房主点右上角「代选 · F8」，只帮这一次。AI 会继续尝试，先完成的一方生效。队友可在记录里看到「房主代选」。
- **续局时**，由原房主从多人游戏菜单继续。AI 会自动归队。设置和日志保存在房主的 `%LOCALAPPDATA%\SpireMate`。

> [!IMPORTANT]
> 启用模组会在标准单人和多人选角时开放对应版本的全部原版职业及进阶 0–10。这个功能不会补写成就、胜场或时间线进度。已有多人局会占用多人存档位，建议完局后再升级或卸载。

部分联机专属选择使用规则策略。模型文件损坏时可以回退到规则策略，不自动切换到另一套模型。每名 AI 每次到访商店最多做一笔交易。只适配表中的两个构建。仅支持标准模式，不支持突破四人上限、模组职业、每日挑战和自定义规则。上游训练版本与当前游戏有差异，新卡与平衡调整可能影响判断。[完整玩法和常见问题](docs/Play.md)

## English quick start

SpireMate is an unofficial co-op teammate mod for Slay the Spire 2 on Windows x64, supporting stable v0.111.1 (cc1f9462) and public-beta v0.115.0 (5b7e59a8). Both builds use the same package. Keep both DLLs. All players in a lobby must use the same game build and mod version. Extract the `SpireMate` directory into the game's `mods` folder, enable the mod and restart. Use **Multiplayer → Local co-op** for one account, or **+ Add AI** in a standard online lobby. Up to four seats total.

During combat, the host can click their own character and select **Pause AI**. Click again and select **Resume AI** after playing a key card. Ending the host’s turn also releases all AI teammates. Their individual timing settings still apply.

In v0.7.3, open **SpireMate settings → Potions**. Choose **Keep · No combat use** to let AI pick up a potion without actively using or discarding it. Passive effects still trigger. **Reject · Discard** skips optional rewards and purchases, and discards bottles already held or received directly when allowed. The host’s choices apply to all AI. Local co-op also remembers the model and teammates from the last run you started.

A weight of −100 also excludes optional purchases, copies and other identifiable permanent deck gains. Temporary combat cards are unaffected. Choose **Team preferences → Unknown cards and mod cards → Host chooses** to require a host pick in F8 whenever a prompt includes an unfamiliar card. Closing F8 leaves the decision pending. Ordinary delayed single-card prompts still offer optional help after five seconds. macOS support remains experimental and untested on Apple hardware.

After adding an AI, the host chooses one **Run model** for all bots. **Classic** (default for new and legacy runs) uses character specialists. **Universal** scores legal actions across the party, including human hands. Only AI actions can be submitted. The choice persists on resume. Each bot can use **Act now** (default), **After humans** or **Smart**. After humans waits for all active humans to finish. Smart can wait up to five seconds for a playable human card. All Smart bots share this timer and reassess after a human play. Press **F8** for live status and the read-only combat log.

Open **SpireMate settings** on the main menu or in the host lobby. **Team preferences** controls route votes, shared events and whether AI can contest relics. **Card weights** adjusts reward picks for all AI across runs. +100 gives a card priority over every unforced choice, −100 excludes it when the game allows, and 0 restores the original score. Timeouts trigger up to three retries. If all fail, a bubble and F8 entry identify the AI. It follows the host for that event and tries the model again on its next decision.

Experimental support for modded events uses the game's standard event buttons. AI seats try to match the host's choice or pick a permitted alternative. Custom minigames, dialogs and networking may still need dedicated support.

The six specialists and the Universal model run on the host CPU. No external runtime or API key is needed. Both humans and AI can use five characters on stable and six on beta, including the Fool. Ascension 0–10 is available in standard play. Finish an active multiplayer run before removing the mod.

## 日本語で始める

Windows x64 の通常版 v0.111.1 とベータ版 v0.115.0 に対応しています。全員が同じゲームバージョンと同じ Mod を使ってください。[Steam ワークショップ](https://steamcommunity.com/sharedfiles/filedetails/?id=3855449205) でサブスクライブするか、手動で ZIP 内の SpireMate フォルダーをゲームの mods フォルダーに入れます。両方を同時に使うと重複します。

1. 一人で遊ぶ場合はマルチプレイから「AIとローカル協力プレイ」を選びます。フレンドと遊ぶ場合はホストが通常の部屋を作り、キャラクター選択画面で「＋ AIを追加」を押します。AIを含めて最大4人です。
2. ホストがパーティー全体のモデルを選びます。AIごとに「すぐに行動」「全員の後」「連携」を設定できます。「連携」は試験機能で、全員で最大5秒待ち、プレイヤーがカードを使うたびに再判定します。
3. 「SpireMate 設定」でルート投票、共通イベント、宝箱の優先順、カード報酬の優先度を変更できます。+100 は必ず取る、−100 は除外、0 は初期値です。ホストの設定は全AIに適用され、次のプレイでも引き継がれます。
4. AIがタイムアウトすると最大3回再試行します。再試行に失敗すると吹き出しとログでお知らせします。そのイベントではホストに従い、次の判断ではモデルを再起動します。
5. **F8** でAIのデッキ、レリック、冒険ログ、戦闘ログを確認できます。通常版では5人、ベータ版では6人のキャラクターから選べます。

戦闘中、ホストが自分のキャラクターをクリックして「AI の行動を一時停止」を選ぶと、全AIが待機します。もう一度クリックして「AI の行動を再開」を選ぶか、ホストがターンを終了すると、元の行動順設定で再開します。

v0.7.3 では「SpireMate 設定 → ポーション設定」から種類ごとに設定できます。「保持・使用しない」なら入手しても戦闘中に自分から使ったり捨てたりしません。自動効果は発動します。「拒否・入手時に破棄」なら報酬と購入を見送り、所持済みの分や直接受け取った分も、操作できるようになり次第捨てます。ホストの設定が全AIに適用されます。ローカル協力プレイでは、前回開始時のモデルとチーム編成を記憶します。

−100で購入や複製など任意のデッキ追加も除外できます。戦闘中の一時カードは除外しません。「チーム設定 → 未知のカード（Modを含む） → ホストが選択」を選ぶと、候補に未知のカードがあれば、ホストがF8で選ぶまで待機します。通常の単一カード選択が約5秒止まった場合は、任意で代行できます。macOSへの対応は試験段階で、実機での動作は未確認です。

## 从源码构建

以下工具只供开发者使用。准备 Windows x64、.NET 9 SDK、64 位 Python 3.12，以及自己安装的两个游戏构建。可以先为每个构建分别保存根目录的 `release_info.json` 和 `data_sts2_windows_x86_64` 下的 `sts2.dll`、`GodotSharp.dll`、`0Harmony.dll`，保持目录结构。运行隔离测试需要完整副本。建议使用独立虚拟环境。构建会检查本机游戏 DLL 的 SHA-256，只在 `.work` 生成编译引用，原游戏文件保持不变。

```powershell
$stable = 'D:\Sts2Builds\v0.111.1'
$beta = 'D:\Sts2Builds\v0.115.0'
python -m pip install -r engine/requirements.txt
python tools/prepare_engine.py
.\tools\Build.ps1 -GameDir $stable -BetaGameDir $beta -Package
```

`prepare_engine.py` 下载 SpireNet v2.1 职业权重和固定版本的 SpireNet-Universal 权重，并校验 `engine/models.sha256`。已有七个原始模型时可传入 `--offline --models <目录>`。导出工具将网络前向运算转换为编译期 C# 方法与只包含浮点数的数据文件。`-Package` 生成 ZIP、校验文件、创意工坊目录，并核对两个渠道的全部文件。

| 目录 | 用途 |
| --- | --- |
| `src/` | 席位、联机同步、投票、回合与房间决策、F8 窗口 |
| `localization/translations.json` | 中英日界面、日志模板与原版词条引用，打包时嵌入两份 DLL |
| `src/Neural/` | 纯托管推理、观测编码与每个席位的决策历史 |
| `engine/`、`tools/managed/` | 开发期的上游参考实现、词表和静态导出器 |
| `vendor/Encoder/`、`tools/Publicizer/` | 上游观测编码器和构建时引用工具 |
| `tests/` | 离线检查、数值对照及隔离对局测试，详见[验证说明](docs/Testing.md) |

## 许可与感谢

本项目代码以 [MIT](LICENSE) 开源。特别感谢 **[YuuLuo](https://github.com/YuuLuo)** 开源的 [SpireAdvisor](https://github.com/YuuLuo/spire-advisor)、[SpireNet](https://github.com/YuuLuo/spirenet) 和[六职业预训练权重](https://github.com/YuuLuo/spirenet/releases/tag/v2.1)，以及 **[plebrother](https://github.com/plebrother)** 在此基础上蒸馏、训练并开源的 [SpireNet-Universal 团队模型](https://github.com/plebrother/spirenet-universal)。SpireMate 负责多人席位接入、同步、交互和游戏内的托管推理移植。上游版本、许可证和改动说明见 [NOTICE.md](NOTICE.md)。

这是非官方模组。游戏和角色归 Mega Crit 所有。封面为 AI 辅助制作的同人插画，代码许可证不授予游戏角色或原作素材的权利。仓库不分发游戏程序集。
