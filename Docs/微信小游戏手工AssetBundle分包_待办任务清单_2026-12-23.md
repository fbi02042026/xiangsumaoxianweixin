# 微信小游戏手工 AssetBundle 分包 · 待办任务清单（2026-12-23 立项）

> 依据：`Docs/微信小游戏分功能分包方案_待办任务清单_2026-12-22.md`（分组清单 §三、首包口径、红线）+ 本机 SDK 源码核对（`Library/PackageCache/com.qq.weixin.minigame@71c054b05c`）+ `Assets/Scripts` 调用面实测。
> 口径：**只给改造点和验收标准，不写完整代码**；代码交给子模型落地。资源/分包边界由主人核对确认，助手不擅自删改资源。
> 决策背景（2026-12-23）：主人拍板「不用 UOS、统一走现有腾讯云 COS、不分散充值」。路线 A（AutoStreaming）经 SDK 核实绑死 UOS CDN（`IGBuildPipeline.GetInstantGameCDNRoot()` / `ASUOSHelper.AutoStreamingPath` / `UploadToUOS()`），无法干净改指自有 COS → 放弃；立项路线 2（手工 AB + 自有 COS）。

---

## 一、现状

| 项 | 当前值 | 证据 |
|---|---|---|
| 首包 data | 97,303,864 B（92.80MiB 未压）/ 85,637,397 B（81.67MiB Brotli） | `Builds/minigame/wx-game-kit/config.json`（12-20 基线，commit `3240b9db` 前） |
| 主包 + wasm 分包 | 主包 1.84 + wasm 分包 17.00 ≈ 18.84MiB；`useWasmCodeSplit: true`、`subVersion: 5` | 12-20 基线 config.json |
| 现有 CDN | `https://xiangsumaoxian-1256138835.cos.ap-guangzhou.myqcloud.com`（腾讯云 COS，`assetLoadType: 0`，首包 data 与 `StreamingAssets` 均走此桶） | `Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset:18`；`Docs/微信小游戏_上线配置一次到位清单_2026-11-27.md:113` |
| 资源总量 | `Assets/Resources` 约 253.34MiB（不含 .meta） | 12-23 磁盘实测 |
| **Resources.Load 调用面** | **423 处 / 214 个 .cs 文件**；其中 `LoadAll` **31 处 / 21 文件**；动态拼路径 **72 行** | 12-23 `Assets/Scripts` 精确扫描 |
| 加载基础设施 | **无任何 AssetBundle 加载代码/管理器**（`Assets/Scripts` 内 `AssetBundle` / `LoadAssetAsync` / `SetPreloadList` 命中 0） | 12-23 扫描 |
| SDK 预下载能力 | `WX.SetPreloadList(string[] paths)`（`WXBase.cs:879`）、`WX.PreloadConcurrent(int)`（`:116`）；**无进度回调**，仅对 `StreamingAssets` 下手动文件/AB 生效；`WXAssetBundle.jslib:57` 支持 AB 缓存保持 | `Library/PackageCache/com.qq.weixin.minigame@71c054b05c` |
| 场景 | 3 个：`Boot` / `Town` / `Battle` | `Assets/Scripts/Managers/GameSceneManager.cs:13` 等 |
| 加载条/预热入口 | `SceneLoadingCoordinator.cs`、`GameSceneManager.cs`、`StartupPreloader.cs`、`BattleLoadingOverlay` | 见 §四 T3 |
| 已完成（存档） | 路线 A T0 首包实测：装 `com.unity.instantgame@1.1.5` + 自动流标记 882 贴图/38 音频/83 动画 → 首包 data 降至 15,648,229 B（14.92MiB br，-81.7%），但 `usedAutoStreaming: false` 无下载源、不可上线。**本机现场仍保留**（`autoStreaming=1`、instantgame 1.1.5、`Assets/AutoStreamingData` 952MiB、`Library/AutoStreamingCache` 2.0G、探测脚本菜单 `Tools/分包测试/*`），**开工前须先还原**（见 §四 T0） | 2026-12-23 日志 / `Docs/微信小游戏分功能分包方案_待办任务清单_2026-12-22.md`「08:55 实测」 |

---

## 二、目标

1. 首包（冷启动必下 data，Brotli 后）从 81.67MiB 压到 **≤20MB**；首包 = 最小启动集 + 引导战斗全套（§三 0 组）。
2. 非首包资源按 §三 分组打成手工 AssetBundle，上传**现有腾讯云 COS 桶**，全链路不新增任何云服务/充值点。
3. 加载条 = 预下载窗口：进战斗/回城/切页前把目标场景所需 AB 下完再放行；空闲窗口预拉下一章与已解锁功能；点击入口未就绪走加载条/轻提示兜底，不卡死、无白框。
4. 与压缩正交叠加：构建自动 Brotli；**`.br` 对象保持不加 `Content-Encoding: br` 响应头**（§六 红线 5）。
5. 全程无新增 `DeviceParity.ReportMissing` Error，冷启动/各入口响应有前后对比数据。

---

## 三、分组与资源迁移清单

> 沿用 `Docs/微信小游戏分功能分包方案_待办任务清单_2026-12-22.md` §三 表（0 / 0b / 0c / 0d / 1…10 组）作为 **AB 划分 + 预下载分组**。
> **路线 2 关键差异**：Unity 会把 `Assets/Resources/` 下所有资源无条件打进首包 data，因此 **非 0 组资源必须物理移出 `Assets/Resources/`**（建议迁到 `Assets/BundlesSrc/<组名>/`，保留目录结构与 .meta 一并迁移），再按组打 AB；0 组留在 `Assets/Resources/` 不动。

| 组 | 处置 | 磁盘量（实测/估算） | 加载时机 |
|---|---|---|---|
| 0 首包 data（最小启动集 + 引导战斗） | **留 `Assets/Resources/`**，不进 AB | 估算留 ≈48MiB 磁盘 → 进包 ≈14–19MiB | 冷启动必下 |
| 0b 第一章其余战斗 / 0c 引导后续城镇最小集 / 0d 城镇其余入口 | 移出 → 打 AB | 0c ≈35–40、0d ≈33 | 0c 引导战进行中预拉 + 战后加载条；0d 进城镇后空闲预拉 |
| 1 后续章节战斗 / 2 农场 / 3 图鉴 / 4 佣兵 / 5 技能羁绊 / 6 抽奖 / 7 剧情 / 8 竞技场 / 9 后期功能 / 10 音频余量 | 移出 → 打 AB | 见原文档 §三 表 | 按解锁条件/场景按需预下载 |

**迁移红线**
- 引导战用到的资源（VFX/Skills、VFX/Shared、bgm_battle、战斗 UI、Units 等）**必须全在 0 组**，不得移出，否则引导战未下载就露白框。
- 静态路径引用（prefab/scene/material 里的 sprite guid 引用）随资源一起迁移可保持；但运行时 `Resources.Load` 的动态路径须改走 AB 加载器（见 T2）。
- 0 组与 AB 组之间若有共享资源（如公共图集、字体、配置表），须归入 0 组或单独打「共享 AB」常驻，避免重复打包/加载时序问题。

---

## 四、任务清单

### T0 技术验证 + 还原 AutoStreaming 现场（依赖：无，最先做）
- **改现场**：
  - `ProjectSettings/ProjectSettings.asset:104` `autoStreaming: 1` → `0`；
  - `Packages/manifest.json` 去 `"com.unity.instantgame": "1.1.5"` 行（保留 `com.gamelovers.mcp-unity` 本机行），`packages-lock.json` 同步还原；
  - `ProjectSettings/AutoStreamingSettings.asset` 还原 882 条标记（git 还原或清空）；
  - 删除本机测试产物 `Assets/AutoStreamingData/`（952MiB，含 .meta）与 `Library/AutoStreamingCache/`（2.0G）；
  - 探测脚本 `Assets/Editor/__SubpackageProbe/` 与 `Tools/SubpackageProbe/`、`keep_first_pack.txt` 作为存档可留（不入库本机部分）。
- **技术验证（编辑器实测，决定后续加载器方案）**：
  1. 手工 AB 在微信小游戏真机/开发者工具能否 `AssetBundle.LoadFromFile` / `UnityWebRequest.GetAssetBundle` 从自有 COS 正常下载并加载（走 `WXAssetBundle.jslib` 与 `wx.downloadFile` 缓存）；
  2. `WX.SetPreloadList` 预下载 AB 后是否有进度/完成回调，若无则用 C# 侧 `UnityWebRequest` 自行管理下载进度与缓存（推荐后者，可控且能与加载条对接）；
  3. 首包 AB manifest（path→AB 映射表）格式与加载器缓存策略（AB 常驻内存 vs 用完 Unload，注意 `ttlAssetBundle: 5`）。
- **验收**：工程恢复可编译、`autoStreaming=0`、无 instantgame 依赖；AB 从自有 COS 下载加载在真机跑通；确定加载器 API 形态。
- **风险**：若 `SetPreloadList` 无回调且 `UnityWebRequest` 在微信端对 `.ab` 有限制，需回退到 `WX.downloadFile` JS 桥接。

### T1 构建管线：AB 分组打包 + 上传 COS（依赖：T0）
- **新增 Editor 工具**（建议 `Assets/Editor/BuildAssetBundlesTool.cs`）：
  1. 按 §三 组给 `Assets/BundlesSrc/<组名>/` 下资源设 `AssetBundle` 名（如 `0c.bundle` / `farm.bundle`），**同组可再按目录/大小切分**（单 AB 建议 ≤2–4MiB，避免下载粒度太粗）；
  2. `BuildPipeline.BuildAssetBundles` 目标 `BuildTarget.WeixinMiniGame`，输出 `Builds/AssetBundles/`，生成 manifest JSON（资源相对路径 → `{ab, asset, hash, size}`，0 组不进 manifest）；
  3. 上传脚本：把 AB 文件 + manifest 传到现有 COS 桶子目录（如 `https://xiangsumaoxian-1256138835.cos.ap-guangzhou.myqcloud.com/ab/<version>/`），version 随构建号递增便于回滚；**`.br` 不加 `Content-Encoding: br` 头**（红线 5）。
- **验收**：打出的首包 data（br 后）≤20MB；manifest 覆盖全部非 0 组资源路径；AB 总数/总大小记录；上传后 COS 上随机取 3 个 AB 可公网下载。
- **依赖**：T0 资源迁移物理位置定稿；§三 分组边界经主人核对。
- **风险**：资源物理移出 `Resources/` 后，任何遗漏改动的 `Resources.Load` 会在运行时静默返回 null → T2 必须全量覆盖 + T4 真机全入口回归。

### T2 加载层：423 处 Resources.Load 改造（依赖：T1，最大工作量）
- **推荐降风险策略（同步缓存读，避免把 423 处全改成异步）**：
  1. 新增统一加载器 `Assets/Scripts/Core/BundleResLoader.cs`（名称可定）：
     - 启动时加载 manifest（可放 0 组 Resources 或 StreamingAssets），得 path→AB 映射；
     - `EnsureGroupLoaded(group)` 异步下载并 `AssetBundle.LoadAsset` 把该组资源预热进字典缓存；
     - 提供 `Get<T>(path)` 同步接口：命中缓存直接返回；**未命中时降级 `Resources.Load<T>(path)` 并打告警**（过渡期兜底，避免整片白框）；
  2. 423 处 `Resources.Load` 全量替换为 `BundleResLoader.Get`（路径字符串沿用原相对路径作 key，无需改路径）；31 处 `LoadAll` 用 `GetAll<T>(dirPrefix)` 对齐；
  3. **72 行动态拼路径**（`SkillRegistry.cs:243,251`、`TalentIcons.cs:128-131`、`EquipIcons.cs:36,40,52`、`GameBgm.cs:457` 等）逐条核对 manifest 覆盖，确保拼出的每个可能路径都能命中。
- **重点文件（Top 调用量，优先改）**：`UI/EndlessRunGame.World.cs`(9)、`Core/StartupPreloader.cs`(7)、`Systems/BattleVFXSystem.cs`(7)、`Systems/MercenaryManager.cs`(7)、`UI/BattleStageMapUI.cs`(7)、`UI/AdventureLogPhase3Panel.cs`(7)、`UI/EndlessRunGame.Hud.cs`(6)、`UI/MailDetailUI.cs`(6)、`UI/ArenaPopupUI.cs`(6)、`UI/BattleResultScreen.cs`(6)、`UI/TownHubController.cs`(6)。
- **验收**：`Assets/Scripts` 内 `Resources.Load` 命中（除 0 组与兜底分支）为 0；编译通过；0 组首包资源读法不变。
- **风险**：同步改缓存读若预热时机不对 → 首次进页缺资源；须靠 T3 预下载窗口覆盖 + 兜底告警定位漏网路径。

### T3 预下载/加载条调度（依赖：T2）
- **做法**：
  1. 加载条入口 `SceneLoadingCoordinator.cs`（`Begin` / `Finish`）、`GameSceneManager.cs`（`LoadTownAsync:78`、`LoadBattleAsync:164`）：在 `Begin` 后 `yield` 等待目标场景所需 AB 组下载+预热完成再放行，进度写入现有 `BattleLoadingOverlay.SetProgress`；
  2. `StartupPreloader.cs` 扩展：登录后→引导战（0 组，不下载）；**引导战进行中后台预拉 0c**；引导战结束后的加载条等 0c 就绪再进城镇；
  3. 空闲窗口（回主界面/结算间隙）预拉下一章与已解锁功能分组，复用现有解锁判据（`SaveData`/`StoryProgress`/各入口 `IsUnlocked`），不新造一套；
  4. 下载失败/断网重试与轻提示；切后台 5s 会断下载（11-02 移植清单），恢复后重新发起；缓存策略沿用 SDK 默认 `maxStorage: 200MB`。
- **验收**：过章后回主界面静默下完；点按钮秒进；引导战→城镇无额外长等；弱网有提示不卡死；无新增 `DeviceParity.ReportMissing` Error。
- **风险**：预下载时机/阈值需真机调优；AB 缓存膨胀与清理策略需真机观察。

### T4 真机全流程验收（依赖：T1–T3）
- 验收：冷启动时间对比（口径：首启下载耗时 vs 二次启动；12-20 云测总启动均值 ≈2.0s 作参照）；各玩法入口响应；预下载流量占用；内存峰值不升；引导战→城镇衔接无额外等待；缺资源白框/`DeviceParity.ReportMissing` 新增 Error = 0；4G 关 WiFi 真机拉 AB 成功。

### T5 wasm 分包联动（依赖：**T2 代码定稿后**，不与 T1–T2 同时动）
- ⚠️ T2 新增 C# 代码 → wasm 变化 → 旧 wasm 分包产物失效。正确顺序：T2 定稿 → 先关代码分包重打一次 → 对新 wasm 重走收集→分包（真机安卓/iOS + 迭代≥3 次 + 切 Release）→ 再开分包出最终包。
- 验收：新产物 wasm 分包生效，「未使用 wasm 分包」提示消失；`useWasmCodeSplit: true`。

---

## 五、待确认项

| # | 事项 | 影响 |
|---|---|---|
| 1 | **T0 真机验证 AB 加载路径**：手工 AB 在微信小游戏从自有 COS 下载加载（LoadFromFile / UnityWebRequest / wx.downloadFile）是否全部可用、有无进度回调 | 决定加载器 API 形态，T2 前置 |
| 2 | **§三 分组边界与资源迁移清单**：0 组（首包）精确清单、0c/0d 拆分、引导战资源是否齐全，由主人核对确认后才物理迁移 | 首包体积 / 引导战白框 |
| 3 | **COS 上传目录与版本策略**：是否用 `/ab/<version>/` 子目录、是否压缩 AB（压则同样不加 `Content-Encoding: br` 头）、旧版本何时清理 | 流量 / 回滚 / 存储费 |
| 4 | **共享资源归属**：0 组与 AB 组共用的图集/字体/配置表归 0 组还是单独共享 AB | 重复打包 / 加载时序 |
| 5 | 本地存储清理策略（旧 AB 缓存何时清）：先沿用 SDK 默认 `maxStorage: 200MB`，真机验收再定 | 微信文件系统占用 |

---

## 六、施工红线

1. 资源迁移/分包边界**只列清单，主人核对确认**，助手不擅自删改资源；迁移走「移出到 `Assets/BundlesSrc/` + 保留 .meta」，不做破坏性删除。
2. 本机设置不入库：`MiniGameConfig.asset` 的 `DST/relativeDST` 等本机路径提交前还原；`autoStreaming`、`instantgame`、探测脚本本机部分不入库。
3. 提交前跑 `Tools/EnsureMeta.py` + `Tools/Guardrails.py`；新拖/迁移的图连同 `.meta` 一起提交。
4. **资源分包（AB）与 wasm 分包两条线不同时动**：先 AB 构建稳定 + T2 代码定稿，再重做 wasm 分包（T5）。
5. **`.br` 对象不得设置 `Content-Encoding: br` 响应头**（11-27 上线清单:153 实测：SDK 本地解压，重复解压会失败）；AB 若压 br 同样不加头。
6. **首包 data 只能继续走 CDN**（`assetLoadType: 0`）：主包+wasm ≈18.84MiB 离 30MB 上限只剩约 10–11MiB，放不下首包 data；AB 放同一 COS 桶。
7. 未真机验证不宣称完成；冷启动时间、玩法入口响应必须有前后对比数据；缺资源白框/`DeviceParity.ReportMissing` 新增 Error 视为不通过。
8. 引导战全套资源（VFX/Skills、Units、bgm_battle、战斗 UI 等）必须留 0 组首包，不得移出打 AB。
9. 56 字符 GUID 口径不变（团结原生合法格式，不扫描不修不换发）；运行时资源继续走路径加载，AB manifest 以资源相对路径为 key，不依赖 prefab 里的 sprite guid。
10. 不基于未验证假设写 T2：先完成 T0 技术验证（AB 加载路径 / 预下载回调 / manifest 格式），再动 423 处改造。

---

银橙AI出品，官网 https://yinchengai.cn/，反馈邮箱：yincheng@yinchengai.cn，微信公众号：银橙AI。
