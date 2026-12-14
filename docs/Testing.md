# 尖塔搭子验证记录

## v0.3.0 通用包

在 Windows x64 上用同一份发行文件启动两个版本的游戏。每个进程使用独立临时存档、无窗口渲染和静音输出。测试驱动模拟真人，联机走本机 ENet 回环，Steam 已关闭。校验器检查加载的模组版本和程序集、房主对 AI 的控制权、角色和物品快照、日志摘要与存档。未验证真实 Steam 异地邀请、网络中断或高延迟重连。

| 测试 | 正式版 v0.111.1（cc1f9462） | 测试版 v0.115.0（5b7e59a8） |
| --- | --- | --- |
| 自动适配 | 仅初始化 SpireMate，5 个职业 | 仅初始化 SpireMateBeta，6 个职业 |
| 新存档 | 检查全部角色按钮可用、标准进阶上限 10 | 同样检查，真人席位和 AI 都成功选择愚者 |
| 本地双人 | 故障机器人和静默猎手 AI 到第 3 层，52 条日志 | 铁甲战士和愚者 AI 到第 3 层，39 条日志 |
| 模拟联机 | 双端和故障机器人 AI 到第 6 层，两端 32 条日志一致 | 双端和愚者 AI 到第 6 层，两端 30 条日志一致 |
| 联机续局 | 到第 7 层，两端 55 条日志一致 | 到第 7 层，两端 50 条日志一致 |
| 1 个真人席位和 3 名 AI | 3 轮宝箱共 9 票均先于真人，包含 7 次补偿 | 3 轮宝箱共 9 票均先于真人，包含 6 次补偿 |
| 三幕流程 | 亡灵契约师 AI 到第 45 层最终房间，228 条日志 | 愚者 AI 到第 45 层最终房间，216 条日志 |

双端房间测试固定前五层为商店、营火、宝箱、事件和战斗。两端都打开 F8 的四个页面并回看战斗。测试版愚者买入卡牌、升级愚者专属牌，争抢遗物失利后拿到游戏实际分配的另一件遗物。续局时还校验了先前日志的完整性。三幕测试仅强化模拟真人席位的起始牌组、伤害和生命，AI 保持原有决策。它用于覆盖换幕和后期房间，不能推算胜率。

### 愚者专项

- 双端的测试真人与 AI 同选愚者。测试商店只提供删牌服务，AI 主动付 75 金币删去一张打击，金币 99 → 24，牌组 10 → 9。两端 5 条日志一致。
- 给 AI 配置含不同音符的测试起始牌组，保留真实的出牌、选目标和结算。两端 F8 均显示箭矢数量和旋律进度，经过第 2 层战斗后 34 条日志一致。
- 常规本地双人及双端房间场景沿用游戏的原始起始牌组。上游 SpireNet v2.1 的训练版本为游戏 v0.114.0，本次验证接入和推理一致性，未针对 v0.115.0 重新训练。

### 构建与推理

- ZIP 与工坊目录各 10 个文件，逐个 SHA-256 一致。包括两个托管 DLL、一个清单、一份附带许可的说明和六份模型数据。两版都在仅有 Windows 系统目录的 PATH 下运行。测试驱动和游戏文件均未打包。
- 909 条观测的 11 组输入张量逐元素一致，首选动作 909/909 与 PyTorch 一致，最大绝对打分差约 0.00000954。样本按职业分为故障机器人 232、愚者 184、铁甲战士 155、亡灵契约师 81、储君 67、静默猎手 190。包含此前 608 条回归样本。
- 回合检查 75 项、投票检查 70 项均通过。后者涵盖 47 项配置及地图检查和 23 项公共事件检查。

## v0.2.0 历史记录

测试平台为 Windows x64、游戏 v0.111.1（cc1f9462）和 .NET 9。测试驱动占用玩家席位，使用独立游戏副本及临时存档。网络测试通过本机 ENet 回环连接，Steam 已关闭。这里的结果只覆盖已执行的场景，未验证异地 Steam 好友邀请、断网或高延迟重连。

### 发布检查

| 项目 | 验证结果 |
| --- | --- |
| 安装包 | 两个渠道各 8 个文件，逐个 SHA-256 对照通过。手动版只多一层 SpireMate 文件夹 |
| 五职业推理 | 608 个真实游戏观测，11 组输入张量逐元素一致，首选动作 608/608 一致。与 PyTorch 的最大绝对打分差约 0.0000074 |
| 回合检查 | 75 项通过，覆盖给牌、延迟供能、药水、费用、升级、合法目标、撤销回合及防重复操作 |
| 投票检查 | 70 项通过，包含 47 项配置与地图测试、23 项公共事件测试 |
| 本地双人 | 新档切换静默猎手、故障机器人，再用故障机器人与静默猎手 AI 到达第 2 层 |
| 模拟线上三人 | 2 个测试端和 1 名亡灵契约师 AI 到达第 2 层，状态、物品和 18 条日志一致 |
| 满队战斗 | 1 个测试席位与 3 名 AI 到达第 3 层，记录 114 条日志 |
| 模拟线上房间交互 | 双端与故障机器人 AI 经过商店、营火、宝箱、事件及战斗到达第 6 层。两端均可查看四个页面及回看，32 条日志一致 |
| 四人宝箱 | 1 个测试席位与 3 名 AI 连续争抢 3 次。9 次 AI 投票均在玩家之前完成，含 7 次未拿到首选后的补偿分配 |

对比数据由指定游戏版本的隔离测试捕获，样本数为故障机器人 195、铁甲战士 149、亡灵契约师 81、储君 64、静默猎手 119。该对照用于核对移植精度，不能据此推算胜率。未将游戏、观察帧、测试存档、派生参考程序集或真实玩家资料收入源码。

## 离线检查

在仓库根目录执行。前两项只需要 .NET 9 SDK。安装包检查在按 [README](../README.md) 完成 `-Package` 构建后运行。

```powershell
dotnet run --project tests/Combat/TurnChecks.csproj -c Release
dotnet run --project tests/Voting/VoteChecks.csproj -c Release
python tests/smoke.py
```

## 隔离集成测试

先按[构建说明](../README.md)准备两个完整游戏副本，生成模型和发布包，再编译单独的测试驱动。两个版本分别使用 `.work/second` 和 `.work/lab`，请预留磁盘空间。以下命令运行的是 v0.3.0 测试，测试游戏默认无窗口且禁用 Steam。模拟联网场景使用同一个回环端口，应依次运行。

```powershell
$stable = 'D:\Sts2Builds\v0.111.1'
$beta = 'D:\Sts2Builds\v0.115.0'
.\tools\Build.ps1 -GameDir $stable -BetaGameDir $beta -Lab
$publicArgs = @{GameDir=$stable; Lane='second'; FromPackage=$true; Seconds=220}
$betaArgs = @{GameDir=$beta; Lane='lab'; FromPackage=$true; Seconds=220}
.\tests\Run-Lab.ps1 @publicArgs -Scenario roster -Bot SILENT -Floors 3
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -Scenario rooms -Bot DEFECT -Floors 6
.\tests\Run-Lab.ps1 @publicArgs -Scenario rolls -Bot REGENT -Mates 3 -Seed MATEROLL -Floors 4
.\tests\Run-Lab.ps1 @betaArgs -Human IRONCLAD -Bot FOOL -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario rooms -Bot FOOL -Floors 6
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario removal -Human FOOL -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario fool -Bot FOOL -Seed FOOLMELODY -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Scenario rolls -Bot FOOL -Human NECROBINDER -Mates 3 -Seed MATEROLL -Floors 4
```

`-FromPackage` 将待发布的 10 个文件复制到测试副本。启动游戏时 PATH 只保留 Windows 系统目录。结束后，开发机使用 Python 校验结果。`-ExpectFallback` 检查缺失模型时的回退策略。

`-Mode load -WithClient -ResumeProfile <前一次联机测试编号> -Floors 7` 可从第 6 层的双端存档续局。使用相同的游戏版本和 AI 数量，目标楼层应高于上次。`-Scenario journey -Seconds 960` 可做三幕流程测试，耗时取决于硬件。

## 数值对照

用 `SPIREMATE_FRAME_DIR` 指定每次测试独立的空目录。该功能只在隔离驱动中启用。同名职业的多名 AI 请分轮采样。以下示例采集一个角色，可更换角色和目录名重复执行。参考权重默认位于 `engine/models`。

```powershell
$env:SPIREMATE_FRAME_DIR = "$PWD\.work\observations\silent-1"
.\tests\Run-Lab.ps1 -GameDir $stable -Lane second -Bot SILENT -Floors 2 -Seconds 120
Remove-Item Env:\SPIREMATE_FRAME_DIR
python tests/managed_reference.py .work/observations
dotnet run --project tests/Managed/ManagedChecks.csproj -c Release
```

每条记录先由上游参考模型生成输入张量、候选得分和动作编号，再由托管版本独立编码和推理。校验器依次比较张量内容、最高分动作和数值误差。若需复现，请在空的测试目录开始，避免混入前次运行的样本。
