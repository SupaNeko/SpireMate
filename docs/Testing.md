# 尖塔搭子验证记录

## v0.7.3 · 药水偏好、组队记忆和出牌受限

仅用 Windows 无窗口副本和临时存档。联机测试在同一台电脑启动两个或三个游戏进程，真人席位由测试驱动操作。

- **药水偏好**　通过游戏设置窗口搜索并修改药水，检查「已调整」、翻页、单项恢复和二次确认重置。用真实奖励流程验证 AI 跳过污浊药水后仍能领取同页的 7 金币和格挡药水。商店中买得起的禁拿药水不会进入购买候选。强制领取、事件直接赠送和战斗内获得的禁拿药水都通过游戏动作队列丢弃。真人席位保留自己的药水，双端核对药水栏与 F8 记录。
- **开局同步**　给每名 AI 一瓶禁拿的火焰药水。曾复现房主在客机加载完第一张地图前提交丢弃，导致客机报告房间不匹配。改用地图投票的就绪检查后，在正式版经典模型和测试版团队模型上分别用两个客户端和两名 AI 复测。测试版另测三个客户端和一名 AI。所有客户端均能继续通过事件、商店与战斗，库存和日志一致。
- **保留药水和续局**　给铁甲战士 AI 药水腰带和三瓶污浊药水。在高伤害战斗中使用「保留」，第四回合开始时三瓶仍在。用「不拿」设置重新加载战斗开始时的存档，第一回合三瓶均被丢弃，F8 逐瓶记录，原有日志、模型、出手方式和本机设置保持不变。离线测试还覆盖了药水槽被替换或移除、投递失败、重复丢弃、暂停和结束回合后收到药水。
- **组队记忆**　正式版先用团队模型和三名 AI 开局。重启后在编辑前检查模型、席位顺序、职业、名字和三种出手方式。改为经典模型和两名 AI 后，准备前文件保持原样，开局后用测试版日语界面重新读取。线上新房间没有预填本地 AI，也没改写本地配置。
- **切换版本及续局**　测试版的愚者席位切回正式版时回退到铁甲战士，保留名字和出手方式。另用两名 AI 的新配置读取原来的三名 AI 存档，原队伍打到第二层，设置文件校验值不变。测试脚本通过 `--fastmp=load` 进入大厅后立即准备时，曾两次触发 Godot 句柄异常。脚本等公共资源加载完再准备后，相同存档通过检查。没有修改玩家的加载流程。
- **女王战**　常规牌组未复现玩家报告的卡死。将第一场战斗换成女王，再给 AI 三张零费「中和」，确认第二回合打出一张受缚牌后，余下两张不再可用。AI 在还剩 3 点能量时正常结束回合。
- **模拟拒绝**　仅在测试驱动中，第二回合让已进入候选列表的受缚牌在提交时被拒绝。原逻辑连续尝试 41 次仍未推进。加入保护后，经典模型和团队模型均能在同一局面下跳过已拒绝的牌，F8 逐次记录。第三回合重新出牌，战斗推进至第四回合。这个用例验证了防护效果，无法确定玩家遇到的原因相同。
- **两名智能搭子**　用 v0.7.2 的正式版游戏包对照，两名经典模型搭子分别使用全「痛击」或全「光束射线」的测试牌组，正常受缚时都能结束回合。额外模拟提交拒绝后，一名搭子尝试「痛击」44 次，另一名持续等待辅助。预览版最初只过滤了出牌者自己的候选，曾出现双方互等。现在所有搭子会按相同的可用辅助判断先后顺序。修复后两种牌组都能结束第二回合，第三回合继续出牌。离线测试还检查了手中另有普通攻击、目标部分失效以及两名搭子的检查顺序互换。
- **回合结束后**　分别验证本地送牌和双端送能量。AI 都能撤销结束回合并重新行动。离线用例另覆盖无关出牌不唤醒、同名卡、合法回手、行动被取消和单个目标失效。

## v0.7.2 · 战斗暂停、禁选和未知牌代选

Windows 上使用独立存档和无窗口游戏副本，禁用 Steam、声音和崩溃上报。线上场景由两个本机游戏进程通过 ENet 连接。测试驱动和测试卡牌仅在验证时加载，未放入发布包。

| 场景 | 检查内容 |
| --- | --- |
| `pause` | 在游戏视口内点击房主角色和气泡。第一次暂停期间真人打出一张牌，手动恢复后 AI 继续行动。第二次暂停由房主结束回合解除。两段暂停期间都没有新的 AI 动作。 |
| `pause` 联机 | 测试版 Universal，日语房主、中文客机和两名 AI。客机只看到提示，无控制按钮，两端牌组和 34 条记录一致。 |
| `unknown`、`unknownOff`、`unknownVeto` | 将另一程序集定义的卡牌放进真实奖励。验证立即代选、关窗超过 5 秒仍等待、切回自动、禁选不绕过，以及两名 AI 同时等待时客机只读。 |
| `gainChain`、`unknownChain` | 测试事件串联整组选牌、网格多选、强制选择、删除目标、镜子复制和固定奖励。外层可以跳过时不进入全禁选的强制抓牌。强制最低张数只有一张时不多拿，F8 解释原因。同页金币照常领取。 |
| `unknownShop`、`unknownTemp` | 房主代购测试卡，核对两端价格与扣款。工具箱和能力药水临时生成的 −100 模组牌可代选，正常出牌仍由模型决定。 |
| 商店回归 | 正式版相同种子和配置下，原先花 87 金币购买禁选「发现」的搭子改买 25 金币的「剑柄打击」，另外两名 AI 购买结果保持不变。 |

战斗离线检查覆盖经典和 Universal 在推理过程中暂停、等待超过 5 秒、收到新牌后重新评分和跨回合失效。实际网络延迟、第三方自绘弹窗以及 macOS 真机尚未验证。

复测前准备两份对应游戏构建的隔离目录和测试驱动。以下命令使用已打包的模组，`-GameDir` 传对应分支的游戏目录。

```powershell
.\tests\Run-Lab.ps1 -GameDir $stable -Lane second -FromPackage -Scenario pause -Mates 2 -Human IRONCLAD -Bot IRONCLAD -Model classic -Seed MATE0450 -Floors 2 -Seconds 110
.\tests\Run-Lab.ps1 -GameDir $beta -Lane lab -FromPackage -Mode host -Scenario pause -Mates 2 -Human IRONCLAD -Bot IRONCLAD -Model universal -Languages jpn,zhs -Seed MATE0450 -Floors 2 -Seconds 140
.\tests\Run-Lab.ps1 -GameDir $beta -Lane lab -FromPackage -Scenario unknownChain -Human SILENT -Bot IRONCLAD -Model universal -Floors 2 -Seconds 100
```

## v0.7.1 预览 · 选牌代操作和平台检查

针对玩家反馈的选牌停滞问题进行测试。Windows x64，正式版 v0.111.1 和测试版 v0.115.0，无窗口隔离存档。联机使用本机 ENet，各真人席位由独立的游戏进程和测试驱动操作。禁用 Steam、声音和崩溃上报。以下结果不能替代异地 Steam 和 Mac 真机测试。

对照组使用正常推理。v0.7.0 完整包在本地与模拟联机均能完成工具箱和能力药水选牌。脑蛭的五选一和扣血后奖励也能正常推进。正式版的一局在真人进入五选一界面后出现游戏 `NCardGrid.ReallocateAbove` 越界，后来到达下一层。没有确认它与玩家的卡局相关。之后的人类席位走扣血分支，AI 仍测试两个分支。

[ChoiceProbe](../tests/Game/ChoiceProbe.cs) 在测试进程中延迟卡牌推理，触发游戏真实的选牌及同步流程。驱动点击 F8 界面中的控件，检查选牌来源、可跳过性、重复点击和过期请求。事件分支覆盖用例指定 AI 的第一步，单独的 `brainAuto` 让模型自行决定。驱动独立编译，不进入安装包。

| 场景 | 复核结果 |
| --- | --- |
| 正式版经典模型，本地 | 静默猎手的工具箱、队友给的能力药水和「生存者」弃牌分别完成一次代选。必选项没有跳过按钮，药水可跳过。进入下一层，29 条记录。 |
| 正式版经典模型，双端 2 真人 + 2 AI | 客机给 AI 用药，房主完成两次工具箱和一次药水选牌。客机只读，双方 38 条记录和角色状态一致。英文房主、日语客机续局后保留原记录，到第 3 层共 90 条。 |
| 测试版团队模型，三端 3 真人 + 1 AI | 英、中、日三个客户端。客机给 AI 用药，房主处理工具箱和药水两次等待，两个客机均只读。到第 2 层，三端各 20 条记录，角色状态一致。 |
| 测试版团队模型，双端 2 真人 + 2 AI | 两次脑蛭事件，房主完成四次代选。点击后改变抓牌偏好，旧候选失效，重选后每个请求只结算一次。两端各 18 条记录，续局后原记录逐项保留并推进至第 4 层，两端各 54 条。 |
| 测试版团队模型，自动恢复 | 两次选牌临时延迟，打开查看后让 AI 自己重试，代选记录为零。另一次正常双端对局在客机给 AI 用药后进入下一层，两端各 43 条记录。满队本地局的三名 AI 自行处理两次脑蛭。 |
| 抓牌排除对照 | 种子 `MATE0450`，真人静默猎手，2 名铁甲战士 AI。经典、团队模型分别在奖励包含 `OUTRAGE` 且偏好为 −100 时选择 `SHRUG_IT_OFF`。不能推断商店或非奖励获取也有同一规则。 |
| 离线和分发 | 32 项版本及 DLL 检查，三语 220 个文本键，338 项投票和事件检查，两版战斗检查分别 288、289 项。ZIP、工坊暂存目录中的 11 个文件内容一致，包含 7 份权重。 |

两个 DLL 通过纯托管 IL、位宽和直接本机导入检查。Windows x64 上关闭 AVX，用 913 份团队观测和参考输出对照，首选一致。关闭硬件加速另测 18 份，首选一致。这里只验证了不同向量宽度下的计算，尚未覆盖 Apple Silicon 或 Intel Mac 上的运行时加载、Harmony 补丁、字体与跨平台联机。

## v0.7.0 推理重试、抓牌和组队偏好

测试覆盖 Windows x64 正式版 v0.111.1 和测试版 v0.115.0。使用项目内的隔离游戏副本、独立临时存档、无窗口模式和静音驱动。联机走本机 ENet 回环，未通过异地 Steam 邀请。故障由独立的 [TimeoutProbe](../tests/Game/TimeoutProbe.cs) 在测试进程中注入。安装包不含这些测试代码。

| 场景 | 验证内容 |
| --- | --- |
| 真实计时超时 | 在巨大花卉阻塞推理，依次等待 2.5、5、10、20 秒。取消后故意返回一个过期结果，检查它无法提交操作。房主再等 3.5 秒，选择深入一次再领取奖励，AI 只跟随这两步。 |
| 多人分歧和续局 | 完整包在测试版运行两个客户端、两名 Universal 队友。客机和房主的个人选择及公共投票均不同。两名 AI 超时后分别跟随房主。中、日两端各显示 4 次气泡，F8 一共 28 条记录一致。保存后重新联机，原来的 4 条超时记录仍在，旧气泡弹出 0 次。续玩一层后，双方 59 条记录一致。 |
| 加载失败与重启 | 正式版经典模型连续四次载入超时。F8 和气泡显示队友名字、职业及重试次数。下一次事件成功建立新的推理状态。另一场公共事件连续计算超时，之后一场重试两次成功。 |
| 其他推理入口 | 正式版经典模型、测试版 Universal 分别联机，在商店、地图、营火、选牌、宝箱、事件和抓牌时各超时一次后恢复。战斗重试耗尽后，只回退一步，随后再次用模型出牌。双方均打开 F8 战斗页读到提示。两次测试分别有 36 和 35 条记录，双方一致。 |
| 卡牌偏好 | 从游戏卡池读取职业、多人和通用分类。检查搜索、翻页、滑杆、数字输入、必选、禁选、单张恢复和全部重置确认。完整包的正式版经典铁甲战士和测试版 Universal 愚者各完成三场战斗，核对必选牌的原始编号、整组禁选和中间值评分。 |
| 设置跨局和跨分支 | 测试版将 IRON_WAVE 调为 +100，ENCORE 调为 −100，关闭争抢，公共事件改为自主投票。换正式版开新局，显示 1 张已调整牌，保留 2 张。再回测试版开新局，2 张均恢复显示。三份配置内容一致。另在正式版日语界面实测设置菜单及 F8 回看中的语言切换。 |
| 宝箱 | 两名真人和两名 AI 的三轮联机中，AI 等待确认票并避开真人选择。单人带两名 AI、只剩一件遗物时，真人先拿则两个搭子跳过，真人跳过则两个搭子参与原版争夺。 |
| 兼容回归 | 正式版双端两名真人加两名 AI，第三方事件模拟、地图回退和下一场恢复自主投票均通过，两端 28 条记录一致。 |

离线运行通过 338 项设置、选路、事件与兼容检查，正式版和测试版分别通过 288 和 289 项战斗检查。212 个词条的三语基础测试通过 1,813 项断言。Universal 的 913 个已有数值样本在丢弃一次推理状态副本后，首选动作全部与参考一致，最大分数误差约为 0.000015。

抽取上述场景的 19 组测试存档，用中、英、日三种语言回放 491 条记录，包含词条检查在内共通过 5,741 项断言。续局记录包含存档中保留的历史步骤。完整包的 7 份权重、2 个 DLL、模组清单和许可声明均与工坊待上传目录逐文件一致。

自动测试检查游戏控件的可见性、边界、文字和实际状态变化。无窗口副本的日志中仍有 Godot 任务 ID 和退出时资源释放的诊断信息，旧版也有同类记录。测试不覆盖显卡渲染或所有分辨率。超时处理不限制模型正常返回的扣血选择。

## v0.6.1 多语言界面与行动日志

正式版 v0.111.1 和测试版 v0.115.0 共完成 9 组隔离测试，其中 7 组本地、2 组本机 ENet 模拟联机。测试期间禁用 Steam 和声音，使用临时存档。未验证异地 Steam 邀请。

| 场景 | 结果 |
| --- | --- |
| 不同语言的队友 | 测试版中文房主、日语客机、英语客机加 1 名 Universal 静默猎手，三端的 61 条记录一致，摘要为 `40DDF6B41754`。例如同一张牌和目标，分别显示「打出 中和 → 小啃兽」「カードを使用 無力化 → ニビット」和「Play Neutralize → Nibbit」。 |
| 双端联机 | 正式版 2 名模拟真人加 2 名 Universal 搭子，双方的 77 条记录一致。 |
| 本地和回看 | 正式版日语、经典模型、2 名 AI，以及其他本地组合。检查语言选项读写，在 F8 战斗回看中切换日、英、中和跟随游戏，已选择的 AI 和回看步骤保持不变。 |
| 离线回放 | 401 条新版和 204 条旧版记录逐条检查存取、接收和三语显示。旧记录保留原文。包含全部 169 项翻译、27 处本体词条引用和本机配置检查，共通过 6,307 项断言。 |
| 回归检查 | 正式版战斗 285 项、测试版战斗 286 项、地图投票和事件兼容 111 项通过。 |

运行 `dotnet run --project tests/Localization -c Release` 可离线检查词条、格式和配置。若要回放已有测试记录，可在命令末尾加 `--` 和一个或多个测试存档中的历史 JSON 文件路径。此命令不会启动游戏。

v0.6.1 的隔离副本启动期间，游戏在加载模组前初始化崩溃报告组件，曾触发 Windows 的 `crashpad_handler.exe` 弹窗。测试脚本随后为隔离副本设置了空的 Sentry DSN，v0.7.0 的两版游戏启动日志均确认该组件已停用。安装包不含测试脚本、测试驱动或隔离副本配置。

## v0.6.0 整局模型和智能等待

测试覆盖 Windows x64 正式版 v0.111.1（cc1f9462）和测试版 v0.115.0（5b7e59a8）。通过 22 组集成场景，其中 13 组本地、9 组模拟联机，共 32 个游戏进程。测试驱动运行在无窗口副本中，禁用 Steam 和音频，使用临时存档。多人场景在本机通过 ENet 回环连接，真人席位由独立游戏进程模拟。未验证异地 Steam 邀请、丢包和高延迟。

| 场景 | 实测结果 |
| --- | --- |
| 选角和锁定 | 新房间默认经典。在选角页来回切换模型，修改职业和名字后检查模型下拉框。房主准备后无法修改，客机没有编辑控件。检查 F8 状态、各端模型、主机实际加载的权重和存档记录。 |
| Universal 组队 | 测试版本地 1 人加 3 名 AI，含愚者和三种出手方式，进入第 3 层，117 条记录。正式版双端 2 人加 2 名 AI，进入第 3 层，双方 87 条记录一致。 |
| 5 秒等待 | 测试版 Universal 在真人一直不操作时，首次等待约 5.0 秒，随后可连续出牌。正式版经典双端 2 人加 2 名 AI，两名搭子共享同一个 5 秒截止时间。计时截止后，轮询和动作结算会影响实际出手时间。 |
| 真人出牌后重算 | 正式版双端的两名智能 AI 同时等真人。约 3.5 秒后客机打出夹击，模型重新打分，两个 AI 都解除等待。第一名 AI 出牌时夹击已经生效，两位真人均未结束。两端 24 条记录一致。测试版经典模型通过先挂易伤再打夹击的场景。 |
| 先打、后打和撤销 | 正式版三端 3 人加 1 名后打 AI，以及双端 2 人加先打、后打 AI 各一名。分别检查 24 和 48 条决策或提交记录。真人撤销结束后，后打 AI 暂停。测试版的后打愚者在真人回合内完成了队友触发的必要选牌。 |
| 接收支援 | 测试版分别检查真人给已结束的 AI 送牌、送能量，以及后打 AI 给已结束的智能 AI 送能量。均只在原生撤销生效后才重新行动。正式版最后一名真人送牌后立刻结束时，AI 没有重开已关闭的回合。 |
| 续局 | 正式版 Universal 双端从第 3 层续到第 4 层，87 条记录增至 91 条。v0.5.1 双端旧存档默认经典，从第 5 层续到第 6 层，28 条记录增至 62 条。两组都核对了角色、出手方式及每一条旧记录。 |
| 其他房间 | 安装包在测试版双端完成商店、营火、宝箱、事件和战斗，到第 6 层共 60 条一致记录。正式版 Universal 通过下文的地图和事件兼容场景。 |
| 多人宝箱 | 正式版 Universal 的 3 名 AI 分别主动参与 3 轮宝箱投票，9 次投票中 1 次获得首选，8 次按原版规则获得补偿分配。 |
| 三幕流程 | 测试版打包的 Universal 控制愚者、铁甲战士、故障机器人，依次采用智能、后打和先打。到达第 45 层胜利房，721 条记录与存档一致。测试驱动增强了模拟真人角色的生命和攻击，以便验证后期房间及换幕。此场景不用于衡量 AI 强度。 |
| 缺失权重 | 用隔离驱动指定不存在的权重目录，正式版 Universal 通过内置规则进入第 2 层。没有载入经典模型。 |

两版离线战斗检查分别通过 285 项和 286 项。投票和兼容处理检查共 111 项。联合作战用例覆盖真人动作分最高、不可行动或已断线的席位、相同位置换牌、三名 AI 共享计时、等待中真人结束、队列变化、撤销和拒绝超员。

| 与上游 PyTorch 对照 | 样本来源 | 首选动作一致 | 分数最大绝对误差 |
| --- | --- | --- | --- |
| 经典 SpireNet | 六职业历史观测 | 909 / 909 | 约 0.00000954 |
| 团队 Universal | 本次隔离对局 872 份，另有 41 份由相同局面的记录合并的四席位观测 | 913 / 913 | 约 0.00001478 |

逐份检查 11 组输入张量、候选动作分数和筛选前的首选动作。Universal 的第一选择可能属于真人，最终可提交的 AI 动作由独立的席位检查验证。数值对照只用于检查推理移植，不能推算胜率。

手动包和工坊内容目录的 11 个文件逐个验证一致。六份经典权重与 v0.5.1 相同，新增 Universal 权重。独立测试驱动和测试存档均未打包。

## v0.5.1 地图和事件兼容处理

本轮使用独立测试模组 [EventProbe](../tests/Game/EventProbe.cs)，在游戏内给已有事件替换按钮、改变排列和模拟延迟。实际选择由尖塔搭子提交，投票、消息收发、房间转换和事件结算均由游戏执行。测试没有安装玩家反馈中未指明的第三方地图模组，也未通过异地 Steam 邀请验证。

| 位置 | 测试条件 | 通过条件 |
| --- | --- | --- |
| 第 1 层个人事件 | AI 的按钮顺序和房主相反。第二页提前显示，上一页延迟约 1.1 秒才完成。房主的第二个选择对 AI 有致死警告。 | 先匹配正确的效果，结算完再随机选唯一安全的另一个按钮。 |
| 第 2 层公共事件 | 连续两页投票。第二页真人有两个按钮，AI 只有一个。 | 只投所有席位都能执行的选项，每页收到一次结果。 |
| 第 3 层个人事件和地图 | 真人暂不操作，等所有 AI 选完。地图提供有效目标，但标准接口返回零个可走节点。 | 每名 AI 独立随机选一次，之后跟随房主在当前地图的有效投票。 |
| 第 4 层原版公共事件 | 模型开始思考后，替换一个同位置、同效果的按钮，选项总数保持不变。 | 丢弃旧答案并重新推理。各 AI 恢复自主投票，进入第 5 层。 |

校验器逐个对照各端的实际事件效果、角色状态、物品和 F8 日志摘要，检查没有重复选择或丢失页面。初测遇到客机尚未加载起点就收到 AI 票的同步错误。修正后，起点票会等在线客机打开地图或投出自己的起点票。

同一个 Windows x64 完整包通过了下列测试。每组使用临时存档，真人席位由独立测试驱动操作。双端和三端通过本机回环联机，表中的日志数为每端的 F8 记录数。

| 游戏版本 | 地图和事件兼容场景 | 原版流程回归 |
| --- | --- | --- |
| 正式版 v0.111.1 | 本地 1 人和 1 名 AI、双端 2 人和 2 名 AI 均到达第 5 层，分别有 14 和 28 条记录。 | 本地通过丛林迷宫和水晶球，双端走完商店、营火、宝箱、事件和战斗，进入第 6 层。两端 34 条记录一致。 |
| 测试版 v0.115.0 | 本地 1 人和 3 名 AI、三端 3 人和 1 名 AI 均到达第 5 层，分别有 42 和 14 条记录，均包含愚者 AI。 | 本地带 2 名 AI 通过同样的两个事件，双端带愚者走完相同类型的房间，进入第 6 层。两端 30 条记录一致。 |

从兼容场景的第 5 层续局，正式版双端经过战斗进入第 6 层，日志从 28 条增至 63 条。测试版本地在奶酪事件中，模拟真人和 3 名 AI 各从 8 张牌中选了 2 张，进入第 6 层，日志从 42 条增至 57 条。校验器核对了每一条旧记录、搭子名称和出手模式。初次测试遗漏了模拟真人的选牌操作，补齐测试驱动后使用同一份存档和模组复测通过。

离线投票检查共 111 项，包含 41 项兼容处理检查。覆盖房主连续翻页、多个搭子分别跟随、按钮重名、致死判定异常、独立决策超时、共享选项越界、未确认消息和地图重绘。两版离线战斗回归分别为 257 项和 258 项。手动包和工坊目录的 10 个文件逐个比对，六个模型的 SHA-256 与 v0.5.0 一致。

## v0.5.0 智能配合

使用同一份 Windows x64 安装包检查正式版 v0.111.1（cc1f9462）和测试版 v0.115.0（5b7e59a8）。独立测试驱动在无窗口游戏副本内操作模拟真人，使用临时存档、静音和本机 ENet 回环，关闭 Steam。AI 调用打包的 SpireNet，驱动只观察它的决策和动作。最终验证清单共通过 30 个场景，17 次本地和 13 次模拟联机共启动 44 个游戏进程。没有通过异地 Steam 邀请、真实断网或高延迟验证。

| 场景 | 核对结果 |
| --- | --- |
| 已生效的增伤 | 本地挂易伤或夹击后，模型在真人未结束时开始决策。测试版双端、正式版三端均由客机先施加易伤再施加夹击，AI 等到夹击生效才开始决策，各端都看到了 F8 等待状态。 |
| 没打出增伤 | 两名模拟真人和两名智能搭子中，唯一持有夹击的真人结束后，两名搭子开始出牌。另一名真人仍在行动。 |
| 真人撤销 | 真人第一次结束后 AI 出了一张牌，真人撤销后 AI 再次等待。第二次等待期间无模型调用和主动动作，夹击生效后才恢复。 |
| 多个 AI | 三名智能搭子持有痛击、击倒、击倒。两名有击倒的依席位顺序先后决策，随后轮到有痛击的搭子。测试版还完成了智能、后打、先打同场，含愚者真人和愚者 AI。 |
| 必须回答的选择 | 等待中的愚者完成「指导」要求的选牌，之后继续等待真人。后打模式另测真人撤销和强制选牌。 |
| 送牌和能量 | 真人送牌、真人送能量、后打 AI 向已结束的智能 AI 送能量，均有原生撤销及后续决策。真人送牌后马上结束时，AI 没有尝试重开已关闭的回合。 |
| 单独追加增伤 | 正式版双端第 6 层第 4 回合，故障机器人剩 2 点能量及 4 张手牌时主动结束。房主只使用易伤药水，AI 撤销一次、打出打击并再次结束。双方续到第 7 层，共 54 条一致记录。 |
| 续局和席位 | 测试版智能与后打混合局的 33 条记录完整续至 68 条。正式版与测试版 v0.4.0 旧档保留设置。正式版 v0.3.0 旧档默认先打，原 32 条记录完整续至 55 条。移除再添加的同一席位恢复先打。 |
| 模型输入 | 固定同一种子、无增伤牌的牌组及模拟真人出手顺序，仅切换先打与智能。两个游戏构建各 13 次决策的输入逐字节相同，比较时只排除编码用时。两种模式在各自构建中日志一致。 |

离线战斗检查分别通过 257 项和 258 项。两套用例大部分相同，测试版额外检查游戏禁止撤销。另有 70 项投票检查通过。覆盖不同真人手牌和相同公开牌组、费用不足、无效目标、同名牌和重放、增伤来源、优先级、离线或倒下的真人、额外回合、撤销失败和模型选择非增伤目标等。智能规则不会改变输入候选的顺序或排除动作。实战中先后顺序改变时，模型收到的场面及选择也可能改变。

首批纯增伤用例中，模型已耗尽能量或没有剩余攻击，无法验证有可用攻击时的撤销。最终改用自然保留攻击牌的续局。模拟真人使用「生存者」需要选择弃牌，驱动现已处理此单选。无窗口 Godot 仍偶见资源预载、无效任务及渲染资源释放诊断。检查时单独核对模组异常、未识别的选择、推理回退、联机校验和及各端日志。测试结果不代表实际对局胜率。

## v0.4.0 出手顺序

Windows x64 正式版 v0.111.1（cc1f9462）和测试版 v0.115.0（5b7e59a8）使用同一安装包。测试在无窗口副本内进行，使用临时存档、静音和本机 ENet 回环，关闭 Steam。下文中的真人席位由测试驱动模拟。未进行异地 Steam 邀请、真实断网重连或高延迟测试。

本轮在开发构建和最终安装包上共完成 15 次本地、10 次模拟联机，共 36 个游戏进程。下表日志数来自单次样例，不同局的行动数会变化。校验目标为同一局各端一致，检测到模组异常、校验和分歧或错误行动时用例不能通过。

无窗口运行时，Godot 资源预载偶有任务或纹理诊断，退出时报告部分渲染资源未释放。v0.3.0 的同类测试也有这些现象。未发现它们与战斗等待或撤销有关。两次「送牌后立即结束」均正常切入下一回合，送牌至换回合期间没有出现报错。

| 场景 | 已核对的行为 |
| --- | --- |
| 本地先后手 | 默认先打可正常战斗。后打搭子等真人结束后才调用战斗决策。真人撤销结束后暂停下一步，再次结束时重新判断。 |
| 多名 AI | 同队可以一先一后或全部后打。测试版一名真人和三名后打 AI 完成战斗，未互相等待。 |
| 模拟联机 | 正式版三名真人与一名后打 AI 的三个进程均能看到 F8 等待进度，17 条日志一致。正式版双后打与测试版混合先后手的四人队分别有 34、33 条一致记录。 |
| 恢复 v0.4.0 的四人局 | 保留每名 AI 的名字、顺序及之前的每一条记录，正式版与测试版分别续到 74、70 条。 |
| 升级 v0.3.0 旧档 | 使用不含顺序字段的两个版本的双端旧档，从第 6 层续到第 7 层。旧 AI 默认先打。正式版 32 条旧记录全部保留，共 55 条。测试版保留 30 条，共 50 条。 |
| 赠牌及能量 | 两个版本中，真人在 AI 结束后用「刀刃交响曲」或「相信着你」，AI 成功撤销并重新判断。正式版还验证了后打故障机器人给已结束的铁甲战士 AI 能量，后者恢复行动。 |
| 撤销窗口关闭 | 真人送牌后立即结束，AI 不强制重开，无撤销异常或虚假撤销记录，正常进入下一回合。 |

先后手测试在模型调用和动作提交处分别记录未结束的真人数，检查后打 AI 每次主动行动时此数均为零。正式版故障机器人和测试版愚者均能在真人尚未结束时完成「指导」触发的必要选牌，等真人结束后才开始主动出牌。赠牌用例调整模拟真人牌组，AI 互助用例调整提供能量的 AI 的起始牌组，保留模型对出牌和目标的选择。结果不能推算实战出牌偏好或胜率。

- 正式版 112 项、测试版 113 项离线回合检查通过。两者大量重合，测试版额外检查游戏禁止撤销的情况。覆盖撤销被取消、被拒绝、请求异常、无新机会、状态过期、临时断线、额外回合与多个 AI。另有 70 项投票检查通过。
- 压缩包和工坊目录的 10 个文件逐个校验一致，六个模型与 v0.3.0 的文件哈希相同。没有用测试驱动替代正式模组，也没有打包测试驱动。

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

在仓库根目录执行。前四项只需要 .NET 9 SDK。平台与安装包检查在按 [README](../README.md) 完成 `-Package` 构建后运行。

```powershell
dotnet run --project tests/Combat/TurnChecks.csproj -c Release
dotnet run --project tests/Combat/TurnChecks.csproj -c Release -p:Beta=true
dotnet run --project tests/Voting/VoteChecks.csproj -c Release
dotnet run --project tests/Localization/LocaleChecks.csproj -c Release
dotnet run --project tests/Compatibility/BuildChecks.csproj -c Release
python tests/smoke.py
```

## 隔离集成测试

先按[构建说明](../README.md)准备两个完整游戏副本，生成模型和发布包，再编译单独的测试驱动。两个版本分别使用 `.work/second` 和 `.work/lab`，请预留磁盘空间。以下命令使用当前工作区的安装包和驱动，测试游戏默认无窗口且禁用 Steam。模拟联网场景使用同一个回环端口，应依次运行。

```powershell
$stable = 'D:\Sts2Builds\v0.111.1'
$beta = 'D:\Sts2Builds\v0.115.0'
.\tools\Build.ps1 -GameDir $stable -BetaGameDir $beta -Lab
$publicArgs = @{GameDir=$stable; Lane='second'; FromPackage=$true; Seconds=220}
$betaArgs = @{GameDir=$beta; Lane='lab'; FromPackage=$true; Seconds=220}
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario potions -Mates 2 -Model classic -Timing smart -Bot DEFECT -Human IRONCLAD -Seed MATE0450 -Floors 4 -Languages zhs,jpn
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario potions -Mates 2 -Model universal -Timing smart -Bot DEFECT -Human IRONCLAD -Seed MATE0450 -Floors 4 -Languages jpn,eng
$potionSettings = (Get-Content .\.work\current -Raw).Trim()
.\tests\Run-Lab.ps1 @publicArgs -Scenario potionKeep -Model classic -ExpectFallback -Timing now -Bot IRONCLAD -Human IRONCLAD -Seed MATE0450 -Floors 1
.\tests\Run-Lab.ps1 @betaArgs -Scenario potionKeep -Model universal -Timing after -Bot IRONCLAD -Human IRONCLAD -Seed MATE0450 -Floors 1
$potionSave = (Get-Content .\.work\current -Raw).Trim()
.\tests\Run-Lab.ps1 @betaArgs -Mode load -Scenario potionResume -Model universal -Timing after -Bot IRONCLAD -Human IRONCLAD -Seed MATE0450 -Floors 1 -SettingsProfile $potionSettings -ResumeProfile $potionSave
.\tests\Run-Lab.ps1 @betaArgs -Mode host -TwoGuests -Scenario potions -Mates 1 -Model universal -Timing smart -Bot DEFECT -Human IRONCLAD -Seed MATE0450 -Floors 4 -Languages zhs,jpn,eng
.\tests\Run-Lab.ps1 @publicArgs -Scenario choiceAssist -Bot SILENT -Timing after -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario choiceAssist -Mates 2 -Bot DEFECT -Timing mixed -Languages zhs,eng -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -TwoGuests -Scenario choiceAssist -Mates 1 -Bot IRONCLAD -Timing smart -Model universal -Languages eng,zhs,jpn -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario choiceAuto -Bot FOOL -Mates 2 -Timing mixed -Model universal -Languages jpn,eng -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario choiceRecover -Bot FOOL -Timing smart -Model universal -Languages eng -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario brainAssist -Bot FOOL -Mates 2 -Model universal -Languages jpn,zhs -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Scenario brainAuto -Bot FOOL -Mates 3 -Model universal -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Scenario veto -Seed MATE0450 -Human SILENT -Bot IRONCLAD -Mates 2 -Timing smart -Model classic -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario veto -Seed MATE0450 -Human SILENT -Bot IRONCLAD -Mates 2 -Timing smart -Model universal -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario roster -Bot SILENT -Floors 3
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -Scenario rooms -Bot DEFECT -Floors 6
.\tests\Run-Lab.ps1 @publicArgs -Scenario rolls -Bot REGENT -Mates 3 -Seed MATEROLL -Floors 4
.\tests\Run-Lab.ps1 @betaArgs -Human IRONCLAD -Bot FOOL -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario rooms -Bot FOOL -Floors 6
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario removal -Human FOOL -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario fool -Bot FOOL -Seed FOOLMELODY -Floors 3
.\tests\Run-Lab.ps1 @betaArgs -Scenario rolls -Bot FOOL -Human NECROBINDER -Mates 3 -Seed MATEROLL -Floors 4
```

### 复测推理重试和偏好

沿用上面的 PowerShell 参数。每次运行使用新的测试存档。下方的「上一次编号」指脚本最先打印的 Lab 编号。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Scenario timeoutLoad -Bot SILENT -Floors 5 -Languages eng
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario timeout -Model universal -Bot FOOL -Mates 2 -Floors 5 -Languages zhs,jpn
.\tests\Run-Lab.ps1 @betaArgs -Mode load -WithClient -Scenario resumeAlerts -ResumeProfile <上一次编号> -Model universal -Mates 2 -Floors 6 -Languages zhs,jpn
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario retryRooms -Model universal -Bot FOOL -Floors 6 -Languages zhs,jpn
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario retryRooms -Model classic -Bot SILENT -Floors 6 -Languages zhs,eng
.\tests\Run-Lab.ps1 @publicArgs -Scenario weights -Bot IRONCLAD -Floors 4
.\tests\Run-Lab.ps1 @betaArgs -Scenario weights -Model universal -Bot FOOL -Languages jpn -Floors 4
.\tests\Run-Lab.ps1 @betaArgs -Scenario settings -Bot FOOL -Languages jpn -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario courtesy -Mates 2 -Model universal -Bot FOOL -Floors 4
.\tests\Run-Lab.ps1 @publicArgs -Scenario yield -Bot SILENT -Mates 2 -Floors 4
.\tests\Run-Lab.ps1 @betaArgs -Scenario remember -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario reopen -SettingsProfile <上一次编号> -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario reopen -SettingsProfile <上一次编号> -Floors 2
~~~

`timeoutFast` 使用可控的超时异常，适合快速复查。`timeout` 第一场会实际等待到超时。`-SettingsProfile` 只复制所选测试目录中房主的设置，用于验证新开局和切换游戏分支时的保留行为。

### 复测整局模型

沿用上面的 PowerShell 变量。`-Model classic` 为默认值。`-Model universal` 通过房主的真实选角控件选择团队模型。续局参数只用于核对读出的结果，不能覆盖存档。

~~~powershell
.\tests\Run-Lab.ps1 @betaArgs -Model universal -Scenario wait -Timing smart -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Model universal -Scenario replan -Timing smart -Mates 2 -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Model classic -Scenario wait -Timing smart -Mates 2 -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Model universal -Scenario timing -Timing mixed -Mates 2 -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Model universal -Scenario relay -Timing lateSmart -Mates 2 -Bot DEFECT -Human SILENT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Model universal -Timing varied -Mates 2 -Bot DEFECT -Floors 3
.\tests\Run-Lab.ps1 @publicArgs -Mode load -WithClient -ResumeProfile <上行的编号> -Model universal -Timing varied -Mates 2 -Floors 4
~~~

### 复测地图和事件

沿用上面的 PowerShell 变量。每次使用新的隔离存档，模拟联机走本机回环。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Scenario eventcompat -Bot REGENT -Floors 5
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario eventcompat -Bot SILENT -Mates 2 -Timing mixed -Floors 5
.\tests\Run-Lab.ps1 @betaArgs -Scenario eventcompat -Bot FOOL -Mates 3 -Timing varied -Floors 5
.\tests\Run-Lab.ps1 @betaArgs -Mode host -TwoGuests -Scenario eventcompat -Bot FOOL -Timing smart -Floors 5
~~~

可用第二行和第三行测试生成的编号分别检查双端和本地续局。将下面的占位文字换成对应的 `Lab` 编号。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Mode load -WithClient -ResumeProfile <正式版双端编号> -Mates 2 -Timing mixed -Floors 6
.\tests\Run-Lab.ps1 @betaArgs -Mode load -ResumeProfile <测试版本地编号> -Mates 3 -Timing varied -Floors 6
~~~

### 复测开局记忆和女王战

使用上面的 `$publicArgs`、`$betaArgs`，每次运行时只复制指定的设置或存档。`queenSupport` 给每名搭子三张零费「光束射线」，同时检查受缚和辅助等待。`queenReject` 和 `queenSupportReject` 只在测试驱动中模拟第二回合提交时拒绝出牌。女王用例的通过条件是正确结束回合并推进到第四回合，无需击败首领。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Scenario partySave -Human IRONCLAD -Bot SILENT -Model universal -Mates 3 -Timing varied -Floors 1 -Seed MATE0450
$original = (Get-Content -LiteralPath .work/current -Raw).Trim()
.\tests\Run-Lab.ps1 @publicArgs -Scenario partyRestore -SettingsProfile $original -Human IRONCLAD -Bot SILENT -Model universal -Mates 3 -Timing varied -Floors 1
.\tests\Run-Lab.ps1 @publicArgs -Scenario partyEdit -SettingsProfile $original -Human IRONCLAD -Bot DEFECT -Model classic -Mates 2 -Timing smart -Floors 1
$edited = (Get-Content -LiteralPath .work/current -Raw).Trim()
.\tests\Run-Lab.ps1 @betaArgs -Scenario partyRestore -SettingsProfile $edited -Human IRONCLAD -Bot DEFECT -Model classic -Mates 2 -Timing smart -Floors 1 -Languages jpn
.\tests\Run-Lab.ps1 @publicArgs -Mode load -ResumeProfile $original -SettingsProfile $edited -Human IRONCLAD -Model universal -Mates 3 -Timing varied -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario partyOnline -SettingsProfile $original -Human IRONCLAD -Bot DEFECT -Model classic -Mates 1 -Floors 1
.\tests\Run-Lab.ps1 @betaArgs -Scenario partySave -Human IRONCLAD -Bot FOOL -Model universal -Mates 2 -Timing smart -Floors 1
$withFool = (Get-Content -LiteralPath .work/current -Raw).Trim()
.\tests\Run-Lab.ps1 @publicArgs -Scenario partyFallback -SettingsProfile $withFool -Human IRONCLAD -Bot IRONCLAD -Model universal -Mates 2 -Timing smart -Floors 1
.\tests\Run-Lab.ps1 @publicArgs -Mode host -Scenario queen -Human IRONCLAD -Bot NECROBINDER -Model universal -Mates 2 -Timing smart -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @betaArgs -Scenario queenLocked -Human IRONCLAD -Bot SILENT -Model universal -Timing after -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @publicArgs -Scenario queenReject -Human IRONCLAD -Bot SILENT -Model classic -Timing after -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario queenReject -Human IRONCLAD -Bot SILENT -Model universal -Mates 2 -Timing varied -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @publicArgs -Scenario queenSupport -Human IRONCLAD -Bot DEFECT -Model classic -Mates 2 -Timing smart -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @publicArgs -Scenario queenSupportReject -Human IRONCLAD -Bot DEFECT -Model classic -Mates 2 -Timing smart -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @betaArgs -Mode host -Scenario queenSupportReject -Human IRONCLAD -Bot DEFECT -Model classic -Mates 2 -Timing smart -Floors 1 -Seed MATE0450
.\tests\Run-Lab.ps1 @betaArgs -Scenario queenSupportReject -Human IRONCLAD -Bot DEFECT -Model universal -Mates 2 -Timing smart -Floors 1 -Seed MATE0450
~~~

### 复测战斗配合

沿用上面的 PowerShell 变量。先构建安装包和驱动。以下用例会分别新建临时存档。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Scenario timing -Timing after -Human IRONCLAD -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -TwoGuests -Scenario timing -Timing after -Human IRONCLAD -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -Scenario timing -Timing after -Mates 2 -Human IRONCLAD -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario timing -Timing mixed -Mates 2 -Human IRONCLAD -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario timing -Timing after -Mates 3 -Human IRONCLAD -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario tutor -Timing after -Human IRONCLAD -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario gift -Human DEFECT -Bot IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario energy -Human DEFECT -Bot IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario closing -Human DEFECT -Bot IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario relay -Timing mixed -Mates 2 -Human IRONCLAD -Bot DEFECT -Floors 2
~~~

测试驱动的 `-Timing now` 代表默认先打，`after` 表示全员后打，`mixed` 表示第一名 AI 后打，其余先打。`smart` 表示全员智能，`varied` 依次为智能、后打、先打，`lateSmart` 表示第一名后打、其余智能。续局时指定与原局相同的 `-Timing` 作为预期值，测试不会替存档重设顺序。可用上面测试版四人联机的编号运行 `.\tests\Run-Lab.ps1 @betaArgs -Mode load -WithClient -ResumeProfile <编号> -Mates 2 -Timing mixed -Floors 3`。

`-FromPackage` 将待发布的 10 个文件复制到测试副本。启动游戏时 PATH 只保留 Windows 系统目录。结束后，开发机使用 Python 校验结果。`-ExpectFallback` 检查缺失模型时的回退策略。

`-Mode load -WithClient -ResumeProfile <前一次联机测试编号> -Floors 7` 可从第 6 层的双端存档续局。使用相同的游戏版本和 AI 数量，目标楼层应高于上次。`-Scenario journey -Seconds 960` 可做三幕流程测试，耗时取决于硬件。

### 复测智能配合

使用前面的 `$publicArgs` 和 `$betaArgs`。固定场景通过手工设置测试牌组提供可比较的开局。模拟真人在需要时采用正常的出牌、撤销和结束动作。游戏驱动与正常模组分开构建，发布包不包含驱动。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Scenario boost -Timing smart -Human IRONCLAD -Bot IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario vuln -Timing smart -Human IRONCLAD -Bot DEFECT -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Scenario priority -Timing smart -Human IRONCLAD -Bot SILENT -Mates 3 -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -Scenario retake -Timing smart -Bot IRONCLAD -Human IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -TwoGuests -Scenario combo -Timing smart -Bot SILENT -Human DEFECT -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario combo -Timing smart -Bot FOOL -Human IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Mode host -WithClient -Scenario miss -Timing smart -Bot DEFECT -Mates 2 -Human IRONCLAD -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario tutor -Timing smart -Human IRONCLAD -Bot FOOL -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Scenario relay -Timing lateSmart -Mates 2 -Bot DEFECT -Human SILENT -Floors 2
.\tests\Run-Lab.ps1 @betaArgs -Timing varied -Mates 3 -Bot FOOL -Human FOOL -Floors 3
~~~

单独复测结束回合后追加增伤时，请按顺序运行下面两条测试。第二条使用刚生成的第 6 层存档，测试驱动在加载的模拟房主身上放入一瓶易伤药水。撤销的前提是模型主动留下可用的攻击，换角色、种子或游戏版本可能无法触发。

~~~powershell
.\tests\Run-Lab.ps1 @publicArgs -Mode host -WithClient -Scenario rooms -Timing smart -Mates 1 -Bot DEFECT -Floors 6
$id = (Get-Content -LiteralPath .work/current -Raw).Trim()
.\tests\Run-Lab.ps1 @publicArgs -Mode load -WithClient -ResumeProfile $id -Scenario lateboost -Timing smart -Mates 1 -Floors 7
~~~

以下命令对比同一场面的模型输入。模拟真人在每回合等 AI 结束后才行动，避免真人抢先出牌使场面改变。可将 `@publicArgs` 替换为 `@betaArgs` 检查另一构建。

~~~powershell
$pair = Join-Path $PWD ('.work/timing-' + [guid]::NewGuid())
$previous = $env:SPIREMATE_FRAME_DIR
try {
    foreach ($mode in 'now', 'smart') {
        $env:SPIREMATE_FRAME_DIR = Join-Path $pair $mode
        .\tests\Run-Lab.ps1 @publicArgs -Scenario plain -Timing $mode -Human DEFECT -Bot IRONCLAD -Floors 2
    }
    python tests/compare_timing.py "$pair/now" "$pair/smart"
} finally {
    $env:SPIREMATE_FRAME_DIR = $previous
}
~~~

## 数值对照

测试驱动的 `-Frames` 会把观测保存到 `.work/logs/<编号>/frames`。Universal 将战斗和各席位的独立决策分目录保存，避免重名覆盖。可将该目录传给 `tests/managed_reference.py`。如果使用了 `--out`，执行托管检查时把环境变量 `SPIREMATE_CASE_DIR` 指向同一个目录。

用 `SPIREMATE_FRAME_DIR` 指定每次测试独立的空目录。该功能只在隔离驱动中启用。同名职业的多名 AI 请分轮采样。以下示例采集一个角色，可更换角色和目录名重复执行。参考权重默认位于 `engine/models`。

```powershell
$env:SPIREMATE_FRAME_DIR = "$PWD\.work\observations\silent-1"
.\tests\Run-Lab.ps1 -GameDir $stable -Lane second -Bot SILENT -Floors 2 -Seconds 120
Remove-Item Env:\SPIREMATE_FRAME_DIR
python tests/managed_reference.py .work/observations
dotnet run --project tests/Managed/ManagedChecks.csproj -c Release
```

每条记录先由上游参考模型生成输入张量、候选得分和动作编号，再由托管版本独立编码和推理。校验器依次比较张量内容、最高分动作和数值误差。若需复现，请在空的测试目录开始，避免混入前次运行的样本。
