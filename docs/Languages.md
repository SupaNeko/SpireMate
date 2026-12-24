# 尖塔搭子语言设置 · Language · 言語

## 切换语言

在主菜单或多人游戏的「尖塔搭子设置 → 组队偏好」中，或在对局中 **F8 → 窗口底部** 打开语言菜单。默认「跟随游戏」，也可以选「简体中文」「English」或「日本語」。改完立即生效，回看时会保留当前队友和步骤。每名联机玩家分别设置，无需房主修改，也不影响 AI 的行动。

| 内容 | 如何显示 |
| --- | --- |
| 大厅、F8、出手时机和日志句子 | 跟随游戏，或使用你手动选定的搭子语言。游戏使用其他语言时，模组自己的文案默认用英文。 |
| 地图图例、营火动作、结束回合等 | 跟随游戏或选择与游戏一致的语言时，优先使用游戏本体的词条。切换到其他语言时使用模组译文。 |
| 卡牌、遗物、药水、职业、敌人和事件选项 | 取自你这台电脑上的游戏，方便对照实际画面。切换模组语言不改变原版游戏语言。 |
| 自定义名称、旧版日志 | 保留原文。旧版日志只保存了房主当时看到的文字。 |

例如，中文房主和日语队友看同一条记录时，可以分别看到「打出 中和 → 小啃兽」和「カードを使用 無力化 → ニビット」。如果游戏没有对应名称、选项含动态变量或第三方内容太长，可能保留房主当时看到的部分文字。

## 本机设置和自定义译文

语言偏好保存在 `%LOCALAPPDATA%\SpireMate\settings.json` 的 `language` 字段中。可用值为 `auto`、`zh`、`en`、`ja`。没有此字段的旧配置会跟随游戏。通常用界面设置即可。如果语言选项旁出现星号，请检查此目录是否可写。

想调整某一句话时，先退出游戏。按 **Win + R**，输入 `%LOCALAPPDATA%\SpireMate` 后回车。新建 UTF-8 编码的 `translations.json`，只放要改的词条。完整键名见[统一翻译文件](../localization/translations.json)。

```json
{
  "lobby.add": { "zh": "＋ 增加 AI", "ja": "＋ 仲間を追加" },
  "log.add": { "ja": "デッキに「{0}」を追加" }
}
```

下次启动游戏时读取。可以把占位符移到句中的其他位置，但要保留相同的编号和次数。缺失的译文使用内置内容。未知键、空白值和不匹配的占位符会被忽略。若要恢复默认，将本机的 `translations.json` 改名即可，无需改动 `settings.json`、游戏文件或工坊文件。

## 日本語

メインメニューの「SpireMate 設定 → チーム設定」、またはプレイ中に **F8** を押してウィンドウ下部の「言語」を開きます。「ゲームに合わせる」「简体中文」「English」「日本語」から選べます。英語で表示されている場合は **Language → 日本語** を選んでください。変更はすぐに反映され、次回以降も引き継がれます。

言語は各プレイヤーが個別に設定できます。同じパーティーで別々の言語を使っても、AIの行動は変わりません。カード名や敵の名前は、お使いのゲームの表示に合わせます。旧バージョンで保存されたログは当時の言語のまま表示されます。

## English

Choose **Language** under **SpireMate settings → Team preferences** or at the bottom of the **F8** window. Each player can use Match game, 简体中文, English or 日本語. Your choice applies immediately on this device and persists across sessions. The mod uses the game's own names for cards, enemies and other in-game items. Older log entries retain the host's original text.

To customize wording, place only the rows you want to change in `%LOCALAPPDATA%\SpireMate\translations.json` and restart the game. Keep the numbered placeholders. The [translation catalog](../localization/translations.json) contains all keys. The optional `game` field refers to a built-in game label and cannot be overridden through this file.
