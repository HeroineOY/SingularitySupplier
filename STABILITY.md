# 奇点供应 1.3.3 稳定性审查与终验

2026-12-25 经 GPT 打包候选版并由 Gemini 结合本机 `Assembly-CSharp.dll` IL 复查、补修全部实证隐患后，输出正式 [1.3.3 发布包](SingularitySupplier-1.3.3.zip)（14 文件，未改游戏本体与存档）。

## 证据与处置

审查时 Local 安装版本为 1.3.1。最近一次 Player.log 记录绝热气管施工交付总量 400 kg，未取量变为 −0.000061035156 kg，调用栈关联 OrderLease.Deliver。原生 FetchOrder2.OnFetchChoreBegin 会将原始请求量减去上报量后加回未取量，越界会调用 Debug.LogError。1.3.2 已限制上报量，1.3.3 在 GPT 基础上由 Gemini 复查 IL 后补修了以下全部隐患：

| 场景 | 1.3.3 最终处理 |
| --- | --- |
| 共享仓合堆、取消施工、目标满仓或被拆 | [订单逻辑](src/Orders.cs)核对预留、实物重量和容量，超出上限时先拆分；**Gemini IL 实证补修**：原生 `StandardChoreBase.End` 在 `driver == null` 时直接返回不调 `onEnd`，交付在 `onBegin` 后中断时直接调用 `onEnd`（恢复 `FetchOrder2._UnfetchedAmount` 并重派任务），且不误杀 `SingleEntityReceptacle`/`SuitLocker`/`BottleEmptier` 等原生单次任务；同步补齐 `Empty` 空指针防护与返回值校验。 |
| 快速拖动 0–3 颗、复制设置、载重归零、满载并发 | [中子星](src/Neutrons.cs)在下次 200 ms 模拟更新合并应用数量，新增 `appliedNeutrons` 修复暂停拖滑杆时伴星角度重叠；修复零载重带货返航；[基座配置](src/Mod.cs)共享 `Storage` 上限扩至 `40,000 t`（1 主 + 3 星满载）；取货留存 `hold.Store` 合堆后的有效引用并过滤异常零重碎块。 |
| 跟随时跨星球、拆除或读档 | [基座](src/SupplyDock.cs)忽略过期镜头请求并在跨星回调内同步刷新底部按钮与侧栏；销毁时逐项隔离释放跟随、订单、渲染与世界监听；读档恢复额外核对 `originalAmount`。 |
| 背景引力透镜防重影、零滞后与概览切换 | [渲染与透镜](src/Flight.cs) / [LensWarp.cs](src/LensWarp.cs) 实证对齐原版 `HighEnergyParticle`，移至 `PlaceWithDepth` 图层由 `overlayCamera` 在 `baseCamera` 截取 `_LitTex` 之后单次绘制，并改由 `LensDriver.LateUpdate` 采样当帧相机参数与 `ShouldFlip()`，根治旧版在 `Default` 层反复回采 `_LitTex` 的自拖影/反馈涂抹及 1 帧拖拽滞后。 |
| 模拟或渲染回调异常 | 记录 `[SingularitySupplier]` 前缀警告。连续五次主模拟失败、移动异常或恢复失败会暂停该基座并释放预留。渲染异常单独停绘。 |

## 已验证

- `pwsh -NoProfile -File build.ps1 -SkipArt` 零警告零错误编译（`SingularitySupplier.dll` `81,920 B`）。
- `pwsh -NoProfile -File tools/verify.ps1` 全部通过：路径、能耗、飞碟弹簧、基座 BILD 10 / ANIM 5 与 `ui` 图标、四套图集与循环预览。
- [订单回归](tools/OrderChecks.cs) 按真实 `StandardChoreBase.End`（`driver == null` 不触发 `onEnd`）模拟：400 kg 尾差、12 种 `FetchOrder2` 中断恢复（含 `UnfetchedAmount` 守恒与防死锁）、`SingleEntityReceptacle` 与 `onBegin == null` 任务保全、`EmptyStorage` 防护、4 种非法重量及 10,000 次随机转运全部通过。
- Harmony 与反射核对通过：7 个 Harmony 补丁目标、3 个 `StandardChoreBase` 反射成员（`Succeed(String)` / `onBegin` / `onEnd`）、中英 38 键一致。
- 发布包 14 文件与磁盘目录逐项 SHA-256 100% 一致，包体积 `10.23 MB`，SHA-256：`A94D96F52C172316B0EC6581634BE15094DE0B4456C6B5D6E8A5F6ED4A21A404`。

## 实机验收关注点

用存档副本配合原有 OniMoono 等 Mod 部署测试：

1. 两台基座各开三星，反复建造 400 kg 绝热气管；途中取消蓝图、调低仓容、拆除目标，检查 `Player.log` 无错误且货物守恒。
2. 观察黑洞移动与平推镜头时的背景气体引力透镜扭曲（应无自身橙色拖影与 1 帧滞后），切换概览与分辨率验证透镜隐藏与恢复。
3. 暂停时拖动中子星 0–3 颗与复制设置（确认现有伴星保持均匀相位、恢复播放后增减生效）；载重设 0 后确认带货伴星安全返航。
4. 跨星球锁定/解除镜头、拆除跟随中的基座及运输途中存读档。
