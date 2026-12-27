# 奇点供应 · Singularity Supplier 1.6.5

[最新正式发布包（GitHub Releases）](https://github.com/HeroineOY/SingularitySupplier/releases/latest) · [稳定性审查与实机清单](STABILITY.md) · [开源协议 (MIT)](LICENSE)

### v1.6.5 黑洞光丝衔接

- 坍缩时，四对长短交错的光丝绕黑洞中心成对旋入。同一对同步收拢，各对依次加速，亮点沿光丝滑向中心。
- 光丝根部顺着光子环弯入，随视界一起浮动、收缩。白洞展开、整件取货、中子星和传送时长保持不变。

### v1.6.4 坍缩与磁极光效

- 黑洞传送起点先轻微扩张，金紫色光丝与细小亮点加速卷向视界，吸积盘压成短亮线后收于一点。目标端保留原有白洞展开和黑洞复原。光丝只在传送起点出现，普通取货仍整件吸入。
- 去掉中子星外围光圈与无线接单连线。接单时只有磁极短暂增亮，传送沿北极方向留下渐隐短尾，取送货时用移动脉冲和落点星芒反馈。
- 沿用独立传送按钮、自转、任务计时、能耗、存档字段和原图集。主黑洞与中子星传送时长仍为 0.84 和 0.60 个模拟秒。

### v1.6.3 整件吸收、自转与可选传送

- 黑洞成功取货后，完整物品图标沿弧线靠近盘沿，等比缩小后隐去。同格取货会抬起图标，多堆收货共用一次亮环。中子星会自转，磁极与表面亮纹独立运动，接单和送达时各有磁场反馈。
- 基座的「供应子项」增加独立「传送模式」按钮，默认关闭，随基座存档并可复制。每段任务连续飞行满 2 个模拟秒且仍较远时，黑洞收缩并在目标展开白洞，中子星以北极对准目标后化为流光。近距离继续飞行，满 3 秒仍未抵达则再次判断。返航、吐料与环绕不传送。
- 按剩余有效航路和原载重倍率计费。起跳与落地前核对任务、路径、世界和电量。关闭模式会中断尚未完成的传送。旧档仅新增一个开关字段，途中动画不存档。建议先在存档副本试用。

### v1.6.2 派单与飞行修复

- [主舰和中子星共用选料逻辑](src/Sources.cs)。耗尽扫描预算后轮换到下一种材料，并按订单和材料记录物堆进度。同格同成本时优先选实际能运得更多的堆，仍可接尾单。清扫列表每轮只查一次。
- 集货、附近批吸、在途换绑与需求求和均核对来源等级。联仓物资仍可用于合规的机器供应。
- [共享仓](src/VoidHold.cs) 按实物用双精度累计公斤，避免原版整数克换算在大容量时越界。[飞行](src/Movement.cs) 对实际跨格步、回拉和停靠检查封角，保留惯性转弯。
- 保留原有建筑 ID、21 个存档字段、计费与画面。新增游标和质量缓存仅在运行时存在。安装前请备份存档，旧档可直接使用。

### v1.6.1 审查热修

- **集货在途无缝换绑**（[SupplyDock.cs](src/SupplyDock.cs) / [Orders.cs](src/Orders.cs)）：`Leg.Gather` 原种子订单被自家中子星或小人抢先认领/完成时，`ValidGather` 自动在活跃订单中换绑另一条满足来源优先级与权限的需求单（新增 `OrderLease.MatchesSource` 兼容己方预留 `UnreservedFetchAmount == 0`），仅在全图确无有效需求时才中止，杜绝母舰集货半路误取消；同时在直供与中子星世界回退取货前预检 `SourcePriorityRank <= destMaxRank`，消除联仓网络源入仓后 `ReserveStock` 失败隐患。
- **消除热路径 `GetComponent` 开销**（[Orders.cs](src/Orders.cs)）：`OrderLease.Manual(Storage)` 对无 `storage.automatable` 的普通容器改用 `ConditionalWeakTable` 弱引用缓存，保留缺组件装载器安全拒单语义的同时，将每轮派单数千次原生 `GetComponent` 降至每建筑生命周期一次。

### v1.6.0 性能优化

- [需求索引](src/DemandIndex.cs) 在一次派单中复用订单和候选物资的匹配结果。不同货堆仍分别检查来源优先级、物资标签和任务限制。实际取送前再次核对人工权限。
- [虚空仓](src/VoidHold.cs) 在库存变化后按需重建物资索引，存档前统一写入优先级与清扫记录。批量取送通过原版空间分区查询附近物资和目标。
- 同一世界的基座共享寻路缓存，各自保存航线。[黑洞和中子星](src/Movement.cs) 共用飞行与绕障逻辑。暂停时复用静止的传输光束网格，减少电网查询触发的组件查找。

### v1.5.3 稳定性修复

- 主黑洞和中子星仅接原版复制人的供应、搬运和指定清空任务。取货与送货均遵循人工操作权限，运输装载器关闭“允许人力操控”时拒绝配送。保留奇点穿越人造结构的能力，不检查复制人步行路径。
- 订单取消或筛选条件改变时重新核对需求。按来源优先级和清扫状态独立预留存货，读档与实际交付前重新校验。旧存档缺少在途物品信息时，仓内物资重新参与正常派单。
- 地形改变后检查剩余整条路径。后续拐点封闭时绕路，无路时释放任务和预留。

v1.5.2 根治黑洞“移动一下停顿一下”鬼畜抖动并全面升级飞行控制算法：
- **根治自预留自取消死循环（最直接根因）**（[Orders.cs](src/Orders.cs) / [SupplyDock.cs](src/SupplyDock.cs) / [Neutrons.cs](src/Neutrons.cs)）：此前黑洞/中子星调用 `source.Reserve()` 预留整堆物资后，原版 `UnreservedFetchAmount` 立即归零，0.2 秒后 `ValidGather()` / `ValidJob()` 调用 `EligibleSource()` 误判为“已被他人占满”而反复 `Abort()`，造成“飞 0.2 s → 急停 → 0.5 s 后重接同一堆 → 再急停”的鬼畜死循环；现为己方已预留物品增加 `alreadyReserved` 校验分支（在途检查 `FetchTotalAmount > 0`，到点先 `Unreserve()` 再校验 `UnreservedFetchAmount`），彻底消除自冲突。
- **60 sim Hz `ISimEveryTick` + 实时临界阻尼视觉跟随（`SmoothDamp2D`）**：取代原 `Sim33ms` + `Clamp01(age * 30f)` 插值（在 2×/3× 速或高刷屏下每帧饱和停顿），全帧率全倍速丝滑无顿挫，光束特效直接锚定渲染核心。
- **Pure-Pursuit 前瞻过弯 + C¹ 平滑减速 + 飞掠无缝衔接**：删除终点 `dist < 0.25` 处 `dist / dt` 速度跳变毛刺，过弯按转向余弦平滑控速并防卡墙；到点当拍立即结算并保留动量无缝衔接下一任务；短暂空闲悬停 `1.2 s` 再返航，返航途中可随时拦截新单；仅地形 `Revision` 变化时重算路径；加入连续逐拍充电与施密特滞回电量缓冲，消除低电 5 Hz 走走停停；吸积盘倾角改用限幅转向加速度驱动，杜绝急停甩尾抖动。

v1.5.1 严格对齐复制人可执行任务边界，根治绕过“允许人力操控”等越权供料 Bug：
- **严守 `Automatable` 允许人力操控门禁**（[Orders.cs](src/Orders.cs) / [WorldIndex.cs](src/WorldIndex.cs)）：核验目标建筑 `FetchChore.automatable`、`destination.automatable` 与 `IsAllowedByAutomation` 前置条件（`AllowedByAutomation(false)`），未开启 **“允许人力操控”** 的**运输装载器 (`SolidConduitInbox`)** 等仅自动化建筑绝不再被直供；同步校验来源仓库 `Storage.automatable.GetAutomationOnly()`（对齐原生 `Pickupable.CouldBePickedUpByMinion`），未开启人力操控的**运输轨道存放器 (`SolidConduitOutbox`)** 亦绝不被偷取；飞行途中取消“允许人力操控”将在下一拍立即中止。
- **对齐全局任务池与物品权限**：`OrderLease.Live` 限定 `GlobalChoreProvider`，拒绝私有/非全局任务；`OrderLease.Matches` 补齐 `Pickupable.isChoreAllowedToPickup` 校验。
- **共享虚空仓来源优先级分桶账本**（[SupplyDock.cs](src/SupplyDock.cs) / [Neutrons.cs](src/Neutrons.cs)）：按来源优先级（地面/忽略来源优先级为 `0`，基础优先级 `1–9`，黄警/联仓为 `10`）分桶记账并持久化，杜绝借共享仓将高优存储箱物料误送入同级或低优存储箱。

v1.5.0 新增 **「存储材料」独立开关** 与 **黑洞/中子星独立多目标并发收供特效**：
- **存储材料 (`StorageFetch`) 可选项**：侧栏新增“存储材料”（16 项正好排满 8×2 网格），支持向存储箱、智能存储箱、运输装载器、存储砖等直接补货；勾选“仅限清扫”的箱子仍归“搬运”控制，未勾存储材料时“搬运”仍照常清扫带清扫标记的杂物，并严格遵循原版优先级防同级箱乒乓。
- **黑洞多目标引力虹吸与直供**：黑洞到点集货时向周围 **`6.5` 格** 最多额外并发吸入 **`12` 堆**所需物资入仓供给中子星（直供模式下可同步向 `6.5` 格内最多 `10` 个建筑并发交付），专属**深紫-琥珀金弯曲引力虹吸弧 + 流动白金光点 + 视界波纹环**特效（[TransferFx.cs](src/TransferFx.cs)）。
- **中子星多目标脉冲星齐射**：中子星到点交付时同步向周围 **`5.5` 格** 内最多 **`8` 个**目标并发无线交付（世界回退取货时可额外吸入 `4.0` 格内最多 `4` 堆），专属**深蓝-冰青高速脉冲星光束 + 白热脉冲弹 + 十字星爆闪光**特效；全模组共用 1 个 Draw Call 与 16 KB 程序化图集，空闲零开销、概览自动隐藏。

v1.4.1 依实机截图收紧并根治 [LensWarp.cs](src/LensWarp.cs) 三处视觉瑕疵：外缘从 `0.58` 格收缩至紧贴光子环的 **`0.40` 格**（光子环外仅留 `0.114` 格单层窄环）；将 `EinsteinR` 调回光子环内（`0.256 < 0.286`）消除中间黑边断层；材质切换为原生不透明 `Unlit/Texture`（`renderQueue = 2990`、顺时针正面绕序）并改用 `overlayCamera.WorldToViewportPoint` 对齐屏幕 UV，彻底消除外缘暗色切边。

v1.4.0 全面升级为 **母舰黑洞集货仓 + 中子星无线配送车队** 架构，并彻底解决多星饿死问题：
- **轮询并发派单**：中子星每拍轮转起手编号、单拍并发新派上限扩至 3 颗、激活 0.05 s 即刻响应，并为每条订单独立限制扫物预算（256），杜绝缺料高优单饿死后续订单或高编号伴星。
- **黑洞按需批量集货**：默认模式下黑洞专职汇总活跃供应单总缺口，一趟按载重上限批量吸入内部虚空仓并立即唤醒全部绕行中子星；侧栏可开关 **“主黑洞配送”**（0 颗中子星时自动兜底启用），并支持原版复制设置。
- **中子星优先无线提取 + 缺料回退**：仓内有匹配余料时中子星通过实时虚拟预留账本直接无线飞往目标交付（仅计飞行+交付耗电，无需取货往返）；仓内无货时自动回退去世界取货；清扫与普通存货分账防误送。
- **15 s 热缓存 + 手动吐出**：余料保留 15 秒供后续同类订单秒发，持续空闲则黑洞自动回座吐出未预留存货；侧栏实时显示仓内总重并提供 **“吐出仓料”** 按钮（载重设 0 或拆基座立即全吐）。

v1.3.4 依据真实施瓦西引力透镜光学重设计 [LensWarp.cs](src/LensWarp.cs)：范围从旧版过大的 `0.46–1.68` 格收缩至紧贴光子环外一圈（`0.19–0.58` 格，面积减少 **88%**，完全收在吸积盘 `0.75` 格翼展内）；修正反号凹透镜偏折为真实外凸施瓦西偏折（`r_src = r - (rE^2/r)*((R_out-r)/(R_out-rE))^2`，`rE = 0.305` 格紧贴 `0.286` 格光子环外缘）；改为 `100%` 不透明替换消除半透重影与人工漩涡，以 `64×16` 预计算 `C¹` 零接缝极坐标网格 + 静止脏检查实现 `< 0.01 ms`/帧超低开销。

v1.3.3 经 IL 深度复查并补修多项核心隐患：交付中断时直接回调 `StandardChoreBase.onEnd`（修复 `driver == null` 下 `FetchOrder2` 潜在死锁）并保全 `SingleEntityReceptacle`/`SuitLocker`/`BottleEmptier` 等单次任务；黑洞、中子星与背景引力透镜迁至 `PlaceWithDepth` 图层由 `overlayCamera` + `LateUpdate` 渲染，彻底消除 `_LitTex` 自反馈拖影与 1 帧镜头滞后；同步修复 `Empty` 空引用防护、暂停调星重叠、跨星锚定按钮刷新、取货合堆引用及 40,000 t 共享仓上限。

v1.3.2 根治日志定位的浮点交付崩溃（`FetchOrder error: _UnfetchedAmount >= 0`）、拆分 `216 × 216` 独立建造菜单 `ui` 图标修复溢出、修复搬运重量 `{10:0} kg` 格式错误、新增零额外显存背景引力透镜（[LensWarp.cs](src/LensWarp.cs)）并合入蓝白脉冲中子星 16 帧图集。

[基座合成](preview/docked.png) · [水平姿态](preview/level.png) · [转向对照](preview/bank.png) · [中子星母图](source/neutron_pulsar.png) · [可部署目录](SingularitySupplier/)

![基座与奇点](preview/docked.png)

## 本版画面

- 蓝白中子星沿用黑洞的深紫描边和弧形高光。星核、磁场弧和双极喷流在 16 帧内分别明灭。[单星](preview/companion.png) · [三星](preview/companion_three.png) · [停靠](preview/companion_docked.png) · [两圈环绕视频](preview/companion.mp4) · [透明贴图](textures/ink/neutron.png) · [美术包](preview/Neutron-Art.zip) · [制作记录](source/ART.md)。运行 `pwsh -NoProfile -File tools/verify.ps1 -Companion` 可重建离线预览。
- 参考 [NASA 的吸积盘模拟](https://science.nasa.gov/svs/black-hole-accretion-disk-visualization/)，把远侧盘面向上弯曲、下方形成压缩亮弧的视觉关系用于[新盘面](source/singularity_flow.png)。保留弧面亮斑、细流线与最外侧手绘描边，去掉内外弧之间的深色隔线。图集仍使用左右对称的美术设计。
- 以黑色视界直径为 1，水平姿态下主体宽 729 px（占 1.5 格），[视界](source/horizon_121.png)直径 202 px，单侧约 263.5 px，比例 **1.304**，顶部外半径约为视界半径的 **1.376** 倍。
- 后盘与透镜弧 [lens](textures/ink/lens.png)、独立直立视界 [horizon](textures/ink/horizon.png)、前盘 [disk](textures/ink/disk.png) 各自拥有独立 Unity 子对象和 SpriteRenderer，原始分件合图误差为 **0**，运行时 `HorizonScale = 0.966`。前后盘随飞碟物理倾角（最大 ±30°）共轴倾斜与动态伸缩，视界保持直立纯黑并独立做光子环明暗变化，遮挡区由无遮挡上弧镜像补齐。
- [Bake.cs](tools/Bake.cs) 复用 2A 的 Orbit 和 Sprite，循环流光预烘焙为 4 列 × 8 行直通 Alpha 图集，共享内置 `Sprites/Default` 材质。单帧后盘 752 × 288、视界 240 × 240、前盘 752 × 112；运行时流光随飞行速度在 14–28 fps 间动态响应。
- [基座母图](source/dock.png) 保持 3 × 3 后期克莱手绘风格；[生成记录](source/ART.md) 与 [早期阶段记录](HISTORY.md) 保留存档。

## 构建与自检

在项目根目录运行以下命令。构建使用 Windows .NET Framework 的 csc.exe，只读引用 `..\..\OxygenNotIncluded_Data\Managed`。首条命令生成 DLL、KAnim 和图集，第二条读回产物并输出校验图。第三条包含相同的测试，并通过 FFmpeg 重建 MP4。

```powershell
pwsh -NoProfile -File build.ps1
pwsh -NoProfile -File tools/verify.ps1
pwsh -NoProfile -File tools/verify.ps1 -Video
```

只改逻辑时可给构建命令加 `-SkipArt`。输出目录 [SingularitySupplier/](SingularitySupplier/) 含 DLL、两份 YAML、基座资源、图集、宽度和中英文文本。压缩包顶层为同名文件夹，部署位置为 `%USERPROFILE%\Documents\Klei\OxygenNotIncluded\mods\Local\SingularitySupplier\`。安装时应让 mod.yaml 位于该文件夹的第一层。

本轮编译 0 错误。校验读回 BILD 10 与 ANIM 5 的 2 个符号和 8 个片段，三套图集各 32 帧透明度稳定，边界留白通过。按 1° 间隔检查 −30° 至 +30°，另按 5° 间隔测试 7 种加速伸缩、升降偏移和视界呼吸状态，中心半径 118 px 内最小 Alpha 为 **255**。16 秒离线视频沿用固定的演示轨迹与流光速度，首尾主体重合。游戏内倾角与流光速度由飞行状态控制。离线用例另覆盖世界边界、直线飞行、路径拉直、障碍绕行、斜角封堵、缓存失效、载重倍率与飞碟弹簧收敛。

## 玩法与接口

- [建筑与科技](src/Mod.cs) 位于运输菜单自动化分组，紧邻自动清扫器。科技按 RoboticTools、ArtificialFriends、SolidManagement 顺序取第一个存在项。占地 3 × 3，底部中央接电。钢、铌、导热质、钨、铱任选一种 1000 kg，另需塑料和深渊晶石各 1000 kg。无过热阈值，主动与排气产热均为 0。
- [独立设置](src/Settings.cs) 显示支持的原版搬运任务和“存储材料”，每台可多选、全选或全不选；滑杆支持调节单次载重（0–10000 t）、最大充电功率（0–10000 W）与 **中子星数量（0–3 颗，默认 1 颗）**；原版复制设置同步全部参数。
- [视角定位](src/SupplyDock.cs) 同时提供建筑底部操作栏（`"action_follow_cam"`）与侧栏快捷按钮，支持同星/跨星一键锁定镜头跟随黑洞飞行，再次点击或手动移动镜头即解除。
- [中子星伴星](src/Neutrons.cs) 均匀相位绕黑洞 2.5D 公转（1/2/3 颗分别 0°/180°/120° 分布），共享基座储能池、`RouteField` 与 `OrderLease` 门禁，支持独立抢单、链式就近接单与安全分堆交付；调减数量时先安全送回货物再退场，严格质量守恒。
- [供应实时反馈](src/Feedback.cs) 交付/取货/清空时在活跃星球弹出原版风格 `PopFX`（物品原版图标与着色 + 质量文字），同步刷新建筑 `StatusItem` 正在进行的任务与侧栏最近完成记录。
- [性能优化](src/WorldIndex.cs) 同星球共享订单、按需更新的物资快照和寻路数据。中子星图集约占 1.56 MB 显存，全模组共享的纹理总计约 52.31 MB RGBA32。
- [派单](src/SupplyDock.cs) 支持一次集货多堆物资和向附近目标批量配送，按出发时设定计费。运输途中货物由隐藏的原生 Storage 保存。重新读档按目标格、任务类型及物料重新核对。订单取消或目标失效时释放预留，仓内余料可供其他合规任务使用，空闲后回座吐料。断电且储能耗尽时等待充电，持续 5 秒无法充电会解除占用。
- [订单](src/Orders.cs) 仅处理允许人工操作且属于支持列表的原版任务。搬运通过 StorageFetch 配对已标记清扫的物品。清空储存限原版 DropAllWorkable、DropToUserCapacity、Dumpable。共用任务编号的剧情交互、技能管道操作及依赖工人的特殊工作不接管。排除生物、装备中的物品、私人存储和指定移动物品。任务认领使用订单前置条件和物品预留。
- [世界索引](src/WorldIndex.cs) 在同一世界共享订单和物资快照。按固体、可见性、建筑和物品事件更新缓存。[寻路](src/RouteField.cs) 优先走直线，受阻时复用按需展开的八向广度优先树。限已揭示的本世界格，允许气体、液体、人造砖、门和建筑，禁止自然实心格及斜穿封闭角。未挂接 ReachabilityMonitor，不依赖 OniMoono 或棱镜。

## 电量依据

本机只读核对 Steam 模组 3851965190 的 `OmniProbe.dll` 1.1，采用普通模式、倍率 1。棱镜储能 1,000,000 J，奇点与基座共用 **3,000,000 J**，在外可直接充电。功率默认 1000 W，可设 0–10000 W。0 W 只用已有储能。载重默认 10 t，可设 0–10000 t，0 t 停止接单并回座。大额扣费先消耗储能，再等待补足差额。

| 计费项 | 棱镜基准，单位 J | 本机程序集依据 |
| --- | --- | --- |
| 单堆取货 | clamp(180 + 0.2 × 实取 kg, 300, 14000) | SupplyTaskHandler.TryBuildGatherTask |
| 单堆交付 | 220 + 160 = 380 | SupplyTaskHandler 的交付任务 |
| 飞行 | 12 × 实际路程格数 | OmniProbeController.StepFlight |
| 清空储存 | 240 | 没有同构的取送对，采用 SupplyTaskHandler.WorkEnergyCost 通用值 |

各项乘以 `(设定吨数 / 10) / 3`，回程按实际路程另计。棱镜 BeginWorkingOnCurrentTask 优先使用任务覆盖值。以 10 t 设置、实运 10,000 kg、取送合计 20 格为例，棱镜基准 2800 J，奇点约 933.33 J。此换算不含棱镜的多堆合单与牵引附加项。

## 待入游验收

1. 在本体及 DLC 检查解锁、材料、图标和落地位置。切换缩放与星球，观察三层遮挡和货物隐藏。
2. 检查 0、1000、10000 W 电网读数及充满停充。断电后观察共享储能，测试 0、10、10000 t 和超出单次储能的任务。
3. 两台基座并行派单，切换单项与全选，复制设置。检查普通供应、清扫、清空、材料不足、部分交付与复制人抢单。
4. 放置自然格及人造砖，动态堵路和拆除。运送途中取消、拆基座、存读档，确认质量守恒及预留释放。与 OniMoono 同时启用检查兼容性和帧率。

## Git 自动化开发与发布

本仓库遵循精简源码规范（仅追踪 C# 源码、工具脚本、元数据、核心美术母图与本页预览图；编译产物 `.dll`、烘焙图集、预览视频与发行 `.zip` 均由脚本生成或通过 GitHub Releases 分发）。

```powershell
# 首次克隆后启用仓库内 Git Hooks（校验大文件/敏感信息与 Conventional Commits）
pwsh -NoProfile -File tools/setup-git.ps1

# 改完代码后一键：编译 -> 回归验证 -> 规范提交 -> 推送远端（纯代码改动可加 -SkipArt）
pwsh -NoProfile -File tools/ship.ps1 -Message "fix(lens): tighten photon ring warp" -SkipArt

# 仅改文档或配置时（跳过游戏 DLL 编译，仍执行本地检查与推送）
pwsh -NoProfile -File tools/ship.ps1 -Message "docs(readme): update install guide" -SkipBuild

# 打包发布并自动创建 GitHub Release（自动核对 mod_info.yaml 版本号并上传 zip）
pwsh -NoProfile -File tools/ship.ps1 -Message "chore(release): v1.4.2" -Tag v1.4.2 -Release
```

常用回滚命令：

```powershell
git log --oneline -n 10        # 查看已验证的提交历史
git revert <commit-sha>        # 安全回滚某次已推送提交（不改写远端历史）
git switch -c fix/rollback v1.4.1  # 基于某个已发布 Tag 新建回退分支
```

## License

本项目以 [MIT License](LICENSE) 开源；《缺氧》(Oxygen Not Included) 游戏本体及相关程序集版权归 Klei Entertainment 所有，本仓库不包含任何游戏本体文件。
