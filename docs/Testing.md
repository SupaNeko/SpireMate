# 0.2.0 验证记录

测试平台为 Windows x64、游戏 v0.111.1（cc1f9462）和 .NET 9。测试驱动占用玩家席位，使用独立游戏副本及临时存档。网络测试通过本机 ENet 回环连接，Steam 已关闭。这里的结果只覆盖已执行的场景，未验证异地 Steam 好友邀请、断网或高延迟重连。

## 发布检查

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

先按构建说明生成模型和发布包，再编译独立测试驱动。请预留游戏副本所需的磁盘空间。运行目录在 `.work/lab`，测试驱动单独加载。测试窗口默认无图形输出，`-Capture` 只为本地测试保存视口，`-Record` 用于额外记录带时间戳的演示帧。

```powershell
$game = 'D:\steam\steamapps\common\Slay the Spire 2'
.\tools\Build.ps1 -GameDir $game -Lab
.\tests\Run-Lab.ps1 -GameDir $game -FromPackage -Scenario roster -Bot SILENT -Floors 2 -Seconds 120
.\tests\Run-Lab.ps1 -GameDir $game -FromPackage -Mode host -WithClient -Bot NECROBINDER -Floors 2 -Seconds 145
.\tests\Run-Lab.ps1 -GameDir $game -FromPackage -Scenario rolls -Bot REGENT -Mates 3 -Seed MATEROLL -Floors 4 -Seconds 135
.\tests\Run-Lab.ps1 -GameDir $game -FromPackage -Bot SILENT -Mates 3 -Floors 3 -Seconds 180
```

`-FromPackage` 将工坊待发目录中的 8 个文件复制到测试副本。启动测试游戏时 PATH 只保留 Windows 系统目录。测试结束后，开发机使用 Python 核对各端的游戏状态、日志、持久化快照和宝箱最终分配。缺失模型的回退路径可用 `-ExpectFallback` 单独检查。

`-Mode host -WithClient -Scenario rooms -Floors 6` 覆盖商店、营火、宝箱和 F8 查看器。加入 `-TwoGuests` 可启动两个客机。`-Mode load -ResumeProfile <前次测试编号>` 用于验证续局，需指定相同的 AI 数量和更高的目标楼层。重载联机存档时加 `-WithClient`。

## 数值对照

用 `SPIREMATE_FRAME_DIR` 指定每次测试独立的空目录。该功能只在隔离驱动中启用。同名职业的多名 AI 请分轮采样。以下示例采集一个角色，可更换角色和目录名重复执行。参考权重默认位于 `engine/models`。

```powershell
$env:SPIREMATE_FRAME_DIR = "$PWD\.work\observations\silent-1"
.\tests\Run-Lab.ps1 -GameDir $game -Bot SILENT -Floors 2 -Seconds 120
Remove-Item Env:\SPIREMATE_FRAME_DIR
python tests/managed_reference.py .work/observations
dotnet run --project tests/Managed/ManagedChecks.csproj -c Release
```

每条记录先由上游参考模型生成输入张量、候选得分和动作编号，再由托管版本独立编码和推理。校验器依次比较张量内容、最高分动作和数值误差。若需复现，请在空的测试目录开始，避免混入前次运行的样本。
