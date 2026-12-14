# 游戏 UI 适配标准（唯一口径）

> 目的：终结「同一界面参数散落多处、互相覆盖 → 反复调参测试」。
> 本文是**适配参数的唯一真相源**。新增/修改任何 UI，先读本文，按此念，禁止再凭手感调魔法数字。
> 涉及数值改动，先查本文，改 `GameConfig` 或指定出口，不得在业务代码里另写一份。

---

## 1. 唯一标准（数值铁律）

| 项 | 值 | 唯一出口 |
|---|---|---|
| 设计分辨率 | **720 × 1280（竖版）** | `GameConfig.DESIGN_WIDTH` / `GameConfig.DESIGN_HEIGHT` |
| Canvas 缩放模式 | `ScaleWithScreenSize` | 统一入口自动设 |
| 参考分辨率 | 720 × 1280 | `GameConfig.DESIGN_WIDTH/HEIGHT` |
| match 策略 | **动态**：瘦屏（比设计更窄）取 `0`（按宽），其余取 `1`（按高） | **`DesignAspectLetterbox.ResolveUiMatch()`（唯一出口）** |
| 默认 match | `GameConfig.UI_MATCH = 1f` | 仅作 `ResolveUiMatch` 的兜底返回值，**任何地方不得直接写死** |
| 极端宽高比 | 偏差超阈值才启用纯黑 letterbox | `DesignAspectLetterbox`（内部处理，无需业务关心） |

**一句话**：`matchWidthOrHeight` 全项目只允许来自 `DesignAspectLetterbox.ResolveUiMatch()`；分辨率只用 `GameConfig.DESIGN_WIDTH/HEIGHT` 两个常量。**除此以外，代码里出现写死的 `0.5f` / `720` / `1280` / `UI_MATCH` 都是违规。**

---

## 2. 现有出口分工（谁负责什么）

| 出口 | 适用 | 做什么 |
|---|---|---|
| `UICanvasSetup.Apply(canvas)` | 通用界面（城镇/大厅/各类页） | 相机模式 + 参考分辨率 + 动态 match + 竖屏重锚定 + 黑底 |
| `UICanvasSetup.ApplyPopup(canvas, sortOrder)` | 弹窗/浮层 | 同 Apply + `overrideSorting` + 层级 |
| `UICanvasSetup.ApplyOn(go)` | 已有节点快速套规范 | 找根 Canvas 后走 Apply |
| `BattleViewportFit.Apply(cam, canvas)` | **仅战斗界面** | 相机正交尺寸 + map 条带 + 底栏等比缩放 + map 分界重锚定 |
| `WeChatMiniGameConfig.EnsureDesignResolution()` | 启动兜底（幂等） | **只对齐分辨率**，不再写 match（本文件改动点，见下） |

**铁律**：战斗界面走 `BattleViewportFit`，非战斗走 `UICanvasSetup`。二者不要互相调用对方的 match 逻辑之外的事。

---

## 3. 本次架构治理（已拍板 2026-12-14）

根因：多真相源互相覆盖，`EnsureDesignResolution()` 启动时把所有 scaler 的 match 拍回 `1`，覆盖了 `ResolveUiMatch()` 的动态值；另有 2 处写死 `0.5f`、6 处 Editor 写死 `720×1280`。

整改后口径：
1. `EnsureDesignResolution()` **只设分辨率与缩放模式，删除 match 赋值**（match 全程交给动态出口）。
2. `BattleWaveAnnounceUI` / `MercGrowArtTool` 的 `0.5f` → 改读 `DesignAspectLetterbox.ResolveUiMatch()`。
3. 6 个 Editor `*PrefabBuilder.cs` 的 `new Vector2(720f, 1280f)` → 改读 `GameConfig.DESIGN_WIDTH/HEIGHT`（仿 `MutexChoicePopupPrefabBuilder`）。

---

## 4. 商业 UI 参考标准（视觉尺子，非引擎适配）

> 来源：游戏无障碍指南、UT 游戏美术贴图规格、Apple HIG、从真实游戏逆向的 design token。
> 本项目为竖版 720×1280，下列值为**参考基准**，落地时按项目实际素材微调。

- **基础网格**：4px 基准；间距一律 4 的倍数（4/8/12/16/24/32）。
- **触控**：可点元素 ≥ 48dp（iOS 44pt）；相邻按钮间距 ≥ 8dp。
- **字号**：正文 ≥ 16px；HUD/标题加粗（≥ 500/700）；小屏取字号上限而非缩小。
- **按钮主体尺寸（参考）**：小 220×72 / 中 280×92 / 大 312×100。
- **九宫格**：拉伸区预留 8px；九宫格资源 ≤ 256×256；贴图尺寸能被 4 整除。
- **适配基准**：设计稿 1334×750 或 720×1280（本项目取后者）；锚点分段，不整体缩放；避开刘海、圆角、Home Indicator 安全区。
- **对比度**：正文 ≥ 4.5:1；大字号 ≥ 3:1。

---

## 5. 自检清单（改 UI 前后必过）

- [ ] 是否走了正确出口（战斗→`BattleViewportFit`，其余→`UICanvasSetup`）？
- [ ] 代码里是否出现写死的 `0.5f` / `720` / `1280` / `GameConfig.UI_MATCH` 直接赋值？→ 有即违规，改走 `ResolveUiMatch()` / 常量。
- [ ] Editor 预制体是否写死分辨率？→ 改 `GameConfig.DESIGN_WIDTH/HEIGHT`。
- [ ] 多机型（瘦屏/宽屏/常规）同一界面表现是否一致？
- [ ] 跑 `Tools/Guardrails.py`，**G10 必须无 ERROR**（这是唯一真正盯 match 的闸门）。

> ⚠️ **别再拿 Editor 那两个自检当本次验收依据（2026-12-14 实测）**：
> `UiLayoutInvariantSelfCheck` 的 5 组断言只覆盖 prefab 几何/字体与特定脚本关键字；
> `UiCanvasAuditTool` 只扫 `ScreenSpaceOverlay` 字符串。**二者都完全不碰 `matchWidthOrHeight` / 分辨率**，
> 改完它们「全绿」是必然结果、零信息量，拦不住 match 被改回去。唯一有效验收是 `Guardrails.py` 的 G10。

### 5.1 G10 闸门规则（2026-12-14 建，ERROR 级）

`Tools/Guardrails.py` → `check_g10_ui_match_single_source`：

| 级别 | 规则 |
|---|---|
| **ERROR** | `Assets/Scripts/**` 出现 `matchWidthOrHeight = <非 ResolveUiMatch()>`（注释行不算） |
| **ERROR** | `EnsureDesignResolution()` 方法体内再出现 `matchWidthOrHeight` 赋值 |
| **WARN** | `Assets/Editor/**` 出现 `matchWidthOrHeight = 0.5f`（半匹配＝凭手感调参气味） |

**合法写法只有一种**：`scaler.matchWidthOrHeight = DesignAspectLetterbox.ResolveUiMatch();`

**豁免写法**（仅限确属故意的特例，如全屏盖板/闪屏必须恒按宽铺满）：
在该行或**上一行**写注释 `// fit-exempt: <理由>`，G10 放行。
现有两处合法豁免：`BattleScreenFlash.cs`（战斗闪屏）、`ChapterSplashOverlay.cs`（章节黑盖）。
豁免必须带理由——`fit-exempt` 不是免死金牌，是「我知道我在破例」的签名。

---

## 6. 施工红线

- **不删任何现有 UI**，只做参数收敛与自适应优化。
- 不动美术排版、不新建资源、不改 prefab 外观。
- 不改 AGENTS.md；不改 GUID / 资源编码相关代码。
- 出问题只报位置（路径+行号+原文+判断），等确认再动手。
