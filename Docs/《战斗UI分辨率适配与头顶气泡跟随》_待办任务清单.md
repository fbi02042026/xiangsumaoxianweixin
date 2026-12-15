# 《战斗UI分辨率适配与头顶气泡跟随》_待办任务清单

> 创建：2026-12-14（主人真机 + 编辑器实测反馈）
> 范围：① 1080×1920 等瘦屏下，战斗场景最下面一排怪被 `BackpackPanel` 挡住 → map 按分辨率上移；
> ② 战斗单位头顶气泡（`BattleHeadTalkUI`）在引导战斗中出现「挂在画面上沿、下面没有人」→ 改为严格按单位头顶距离定位。
> 性质：主架构已完成静态定位 + **运行时实测**，本清单只给「改造点 + 验收标准」，编码交子模型 **GLM 5.3 Flash** 落地。
> 红线：
> - **禁止删除重建**，只做最小增量；不删现有 UI、不动美术排版、不改 prefab 外观与几何。
> - **不改 `BackpackPanel`**（主人已拍板「面板不动」）。
> - 不动 `AGENTS.md` / GUID 相关代码。
> - 不写「图丢了才补」的兜底代码。
> - 改完不自行 `git add/commit/push`。

---

## 一、已实测数据（照抄即可，不要重新推演）

### 1.1 map 被背包面板遮挡（1080×1920 运行时实测）

| 对象 | 关键值 |
|---|---|
| `BackpackPanel` | rect `780 × 755.1`，`localScale 0.923`，`pivot (0.5, 0)`，`localPosition.y = -640`（= −1280/2，贴画布底）；**顶边在画布中心上方 +57 逻辑px** |
| `map`（运行时） | `anchorMin (0, 0.5)` / `anchorMax (1, 0.5)`，`anchoredPosition (0, 255)`，`sizeDelta (0, 100)`，`offsetMin (0, 205)` / `offsetMax (0, 305)`，`localScale 1.4` |
| `walk`（运行时） | rect `720 × 140`，`anchoredPosition (0, -180)`，世界 y = **0.0253**；下缘在画布中心下方约 **−95 逻辑px** |

**换算链已验证**：`1 世界单位 = 画布逻辑高 ÷ (2 × ortho) = 1280 ÷ 10.8 ≈ 118.5 逻辑px`。
`walk` 高 `140 × 1.4(map scale) = 196` 画布逻辑px，半高 98 → 下缘 ≈ `3.0 − 98 = −95`。

**实验结论（已做过，可直接采信）**：把 `map.anchoredPosition.y` 由 `255 → 407`（上移 152 逻辑px）后：

| 观测点 | 调整前 | 调整后 | 位移 |
|---|---|---|---|
| `walk` 世界 y | 0.0253 | **1.3078** | **+1.2825** |
| `Front_tile1` 世界 y（视觉地面视差层） | 2.3524 | **3.6349** | **+1.2825** |

→ 站位框与视觉地面同属 `map` 子树，位移**分毫不差**，上移不会出现「怪悬空」或「人陷地」。
→ `152 = 面板顶边(+57) − walk 下缘(−95)`，公式闭环，**上移量必须现算，不可写死 152**（1080×2340 下 `walk` 世界 y 为 0.0208，值不同）。

### 1.2 头顶气泡飞到画面上沿（代码静态定位）

`Assets/Scripts/UI/BattleHeadTalkUI.cs` · `RefreshFollowPosition()`（:362-440）：

- `_root.pivot = (0.5, 0)`（:145）→ `anchoredPosition.y` 语义是**气泡底边**的 y。
- `:417-418` 头顶点算得没错：`position + (0, offY, 0)` → `WorldToScreenPoint` → `local`。
- `:431-437` **最后一步用全屏画布矩形又夹了一遍**：

```csharp
float maxY = hostRt.rect.yMax - h - 8f;      // hostRt = 全屏画布，rect.yMax = 屏幕顶端
_root.anchoredPosition = new Vector2(
    Mathf.Clamp(local.x, minX, maxX),
    Mathf.Clamp(local.y, minY, maxY));
```

人站得高、或单位滞空时，头顶投影超过 `yMax - h - 8`，气泡**底边被按到画布顶沿**，人还在下面 → 视觉「气泡挂在天上、下面没人」。
这与分辨率无因果关系；换分辨率只是改变了单位在画面里的高度，才更容易撞上该上限。

**换算漂移放大器（相关但不是主因）**：`HeadOffsetY = 1.2f` 是**世界单位**，而气泡高 `136` 是**逻辑px**，两种尺度混用：

| 分辨率 | 画布逻辑高 | ortho | 1 世界单位 | `1.2` 折算 |
|---|---|---|---|---|
| 1080×1920 | 1280 | 5.4 | 118.5 px | 142 px |
| 1080×2340 | 1560 | **5.4（实测未跟随，`ResolveOrthoSize()` 应给 6.583）** | 144.4 px | **173 px** |

→ 同一句气泡离头顶的视觉距离会漂 +22%。

**口径不一致（顺带查实，勿一并改）**：
- 人型/怪：`HeadOffsetY = 1.2f` 写死世界单位。
- 宠物：`GetHeadTalkOffsetY() = 身高 × 1.05`（`Unit/Pet.cs:115`），主人 11-24 / 11-28 单独调过（`UiAnchorLiftPx`、`liftExtra = -50`），**本次不动**。

---

## 二、任务 A：map 按分辨率上移

> **⚠️ 2026-12-14 17:35 落地修正（本清单 A1/A2 的落点已作废，实际实现见下）**
>
> 原方案「在 `UiLayoutStretch.ApplyBattleMapWidth` 末尾抬升 map」**实测完全无效**，两个原因：
> 1. **`BattleEntryDraftPanel.WriteMapTransform`（`BattleEntryDraftPanel.Flow.cs:677-702`）是 map 位置的唯一出口**，
>    `LateUpdate → ApplyMapState(1f)` 每帧按「目标 − 当前」把 map 拽回 220/255。在别处写，下一帧就被抹掉
>    （实测 `offsetMin/offsetMax` 一直是 205/305 纹丝不动）。
> 2. **`BattleUI`（map 的父级）的 `RectTransform.rect` 是 0×0**，`GetWorldCorners` 在早期布局还返回全 0，
>    `walkBot` 被算成 0，抬升量从 152 翻成 **709**。所有基于 `parent.rect` / 世界坐标的写法都失效。
>
> **实际实现**：
> - 抬升量计算 → `UiLayoutStretch.ResolveMapLiftAboveBackpack(mapRt)`（纯 `localPosition` / `rect` / `localScale`，不碰 rect 尺寸与世界坐标）。
> - 落笔 → `BattleEntryDraftPanel.ApplyMapState`：`Mathf.Lerp(MapCollapsedPosY, MapExpandedPosY, k) * f + liftY * k`。
> - 切分辨率重算 → `BattleEntryDraftPanel.RefreshMapPlacement()`，由 `ViewportFitDriver` 调用。
>
> **实测结果**：1080×1920 → lift **164**（`anchoredPosition.y` 255→**419**，`walk.position.y` 0.0253→**1.4092**，
> 位移 1.3839 世界单位 = 164×0.008438，分毫不差）；1080×2340 → lift **24**（`anchoredPosition.y`=**279**）。
>
> 🔴 **2026-12-15 修反馈震荡（覆盖上面 §实际实现第 1 条）**：原 `ResolveMapLiftAboveBackpack(mapRt)` 读
> `mapRt.localPosition.y`（**当前位**）算 lift，而 `ApplyMapState` 每帧把 lift 写回 map —— 形成负反馈：
> `lift = 419 − 当前Y`，map 在 255↔419 每帧来回弹，walk 连带全场单位瞬移（引导第一次抽奖面板 Build 后最明显）。
> 修法：`ResolveMapLiftAboveBackpack(mapRt, mapBaseCenterY)` 增参，walk 下缘改用**基准中心 Y**（不含 lift）算；
> `ApplyMapState` 传 `baseY = Lerp(220,255,k)*f`。lift 从此恒定（1920=164 / 2340=24），与帧序无关。
> 这正是 A2「必须从基准重算，不能在当前值上累加」警告的同类问题——只是换了出口又踩了一次。
> 该 bug 与分辨率无关，凡 lift>0 的屏都会弹；修一处即全覆盖。

### A1. 在 `ApplyBattleMapWidth` 末尾加「纵向抬升」
- **文件**：`Assets/Scripts/UI/UiLayoutStretch.cs` · `ApplyBattleMapWidth()`（:259-313）
- **改造点**：
  1. 在该方法**两个出口都经过的位置**统一收尾（`top == null && backpack == null` 的早退分支、`:298` 回退分支、正常分支三者之后），调用新增的私有方法 `LiftBattleMapAboveBackpack(mapRt, backpack, parent)`。
  2. `LiftBattleMapAboveBackpack` 内部：
     - 先 `RestoreBattleMapBase(mapRt)`（见 A2），把 map 复位到基准；
     - `float panelTopY = GetWorldRectTopInParent(backpack, parent);`
     - `float walkBottomY = GetWorldRectBottomInParent(walkRt, parent);`（`walk` 用 `mapRt.Find("walk")` 取；取不到直接 return，不兜底）
     - `float lift = (panelTopY - walkBottomY) + 12f;`（12 为间隙余量，逻辑px）
     - `if (lift <= 0f) return;`
     - `mapRt.anchoredPosition = new Vector2(mapRt.anchoredPosition.x, mapRt.anchoredPosition.y + lift);`
     - 把本次 `lift` 记入基准字典（供 A2 复位用）。
  3. **不做上限钳制**：主人已拍板「map 往上可出屏」，只需保证不影响顶栏绘制顺序。
- **验收**：
  - 1080×1920：最下面一排怪完整露出在 `BackpackPanel` 上沿之上；`walk` 与 `Front_tile1` 的世界 y 位移量相等（漂移 = 0）。
  - 720×1280、1080×1920、1080×2340 三档自动给出不同 `lift`，代码内**无硬编码 152**。
  - `BackpackPanel` 的 rect / localPosition / localScale **一个数都没变**。
- **风险**：`ApplyVerticalSplitByMap`（:319-343）用 `map` 中心 y 作分界，map 上移会让分界上移。`ApplyVerticalSplitCore` 里 `BackpackPanel`（`anchorMin.y == anchorMax.y == 0`）走「已贴底 continue」、`TopBar`（`== 1`）走「已贴顶 continue」，理论上都不会被搬动 —— **必须实测确认这两个节点零位移**，否则 A1 回退。

### A2. 幂等：必须从基准重算，不能在当前值上累加
- **为什么必须有这一条**：`ApplyStretchHorizontal()`（:208-238）是「读当前 `anchoredPosition.y` / `offsetMin.y` / `offsetMax.y` 再写回」，**它不恢复预制体基准值**。若直接在末尾 `+= lift`，每次 `Apply` 都会在已抬升的位置上再抬一次，分辨率来回切会越飘越高。
- **改造点**：**照抄本项目既有模式** —— `ApplyVerticalSplitCore`（:437-448）的 `VerticalSplitBase` + `_verticalSplitBase` 字典捕获方式，新增：
  ```csharp
  struct BattleMapBase { public Vector2 anchoredPos; public Vector2 offsetMin; public Vector2 offsetMax; public float appliedLift; }
  static readonly Dictionary<int, BattleMapBase> _battleMapBase = new(...);
  ```
  - `CaptureBattleMapBase(mapRt)`：仅当字典无该 `instanceID` **且** `parent.rect.height > 0f` 且 `mapRt.anchoredPosition.y != 0f` 时捕获当前三个值（`appliedLift = 0f`）。
  - `RestoreBattleMapBase(mapRt)`：把三个值写回，`appliedLift = 0f`。
  - 场景切换 / `enableVerticalSplit` 关闭时清理该字典（与 `_verticalSplitBase` 同生命周期）。
- **验收**：同一分辨率下连续触发 `BattleViewportFit.Apply` 10 次，`map.anchoredPosition.y` 不变；1080×1920 → 1080×2340 → 1080×1920 来回切 3 轮，回到 1080×1920 时数值与首次完全一致。
- **风险**：若首次捕获发生在 `SafeAreaFitter` 之前，基准会被锁成偏值。捕获条件里加 `anchoredPosition.y != 0f` 是最低防线；实现时请在 `Debug.Log` 里打首次捕获值，便于主人核。

---

## 三、任务 B：头顶气泡严格按单位头顶距离

### B1. 单位身高口径提到 `UnitBase`
- **文件**：`Assets/Scripts/Unit/UnitBase.cs`、`Assets/Scripts/Unit/Pet.cs`（:322-345）
- **改造点**：
  1. 把 `Pet.cs:322` 的 `static bool MeasureBodyHeight(UnitBase unit, out float height)` **逐字搬**到 `UnitBase`，改为 `public static bool MeasureBodyHeight(UnitBase unit, out float height)`，判据一个字都别改（排除 `Shadow` / 名字含 shadow / 排除 `inactiveInHierarchy` 的帧 / `height = b.size.y`）。
  2. `unit is Pet` 这一句**不要留在 UnitBase 里**（会造成基类反向依赖子类）。改为在 `UnitBase` 加：
     ```csharp
     /// <summary>量身高时是否只算 activeInHierarchy 的帧（宠物 prefab 有 m_IsActive=0 但尺寸偏大的动画帧）。</summary>
     protected virtual bool CountActiveFramesOnly => false;
     ```
     `Pet` 内 `protected override bool CountActiveFramesOnly => true;`，`MeasureBodyHeight` 里用 `if (unit.CountActiveFramesOnly && !r.gameObject.activeInHierarchy) continue;`。
  3. `Pet` 里所有 `MeasureBodyHeight(this/hero, out h)` 调用改为 `UnitBase.MeasureBodyHeight(...)`；`Pet.TryGetBodyHeight`、`ConfigureHitFirePoints`、`Pet.cs:302/349/467/494` 全部跟着改。
- **验收**：宠物相关旧逻辑（体型缩放、血条贴合、hit/fire 点）观感与数值**零变化**；编译无 warning 级新增。
- **风险**：`CountActiveFramesOnly` 是新增虚属性，注意 `Pet` 之外不要误 override。

### B2. 战斗跟随分支改取「单位头顶 + 身高比例间隙」
- **文件**：`Assets/Scripts/UI/BattleHeadTalkUI.cs` · `RefreshFollowPosition()`（:412-425，`else` 分支）
- **改造点**：
  1. 删掉 `float offY = (_follow is Pet ...) ? ... : HeadOffsetY;` 这行对**人型/怪的硬编码**，改为：
     ```csharp
     if (_follow == null) { RevealBubble(); return; }
     float bodyH = 0f;
     bool hasH = UnitBase.MeasureBodyHeight(_follow, out bodyH) && bodyH > 0.01f;
     float offY;
     if (_follow is Pet petTalker)          // 宠物保留主人已调口径，不走 B1 身高公式
         offY = petTalker.GetHeadTalkOffsetY();
     else if (hasH)
         offY = bodyH * 0.62f;              // 0.5 = 身高一半（头顶），0.12 = 间隙占比
     else
         offY = HeadOffsetY;                // 量不到身高才退回旧常数，并 Debug.LogWarning 一次
     Vector3 headWorld = _follow.transform.position + new Vector3(0f, offY, 0f);
     ```
     （注意：变量名用 `bodyH`，**不要用 `h`** —— 下方 `:430` 已有 `float h = _root.rect.height;`）
  2. 删掉 `screen.z <= 0f` 分支里把 `screen.y` 钉到 `Screen.height * 0.55f`、以及 `screen.x` 钳到 `0.2/0.8 屏宽` 的两行 —— 这是纯屏幕像素兜底，与「按头顶距离」冲突。
- **验收**：玩家、怪、救场友军、助阵友军的气泡底边都贴在各自头顶，间距按体型等比（大体型远一点、小体型近一点）；`Body` 高 2.0 与 1.0 的两个单位，气泡离头顶的**视觉**间距比例一致。
- **风险**：`bodyH * 0.62f` 只是新口径的起点值，具体观感需主人看完截图再微调 0.12 这个系数，**不要顺手改 `BaseBubbleSize`**。

### B3. 删掉 clamp（世界跟随分支横向+纵向全删）
- **文件**：同上，`:427-437`
- **改造点**：世界跟随分支只保留 `ScreenPointToLocalPointInRectangle` 的结果，直接赋值：
  ```csharp
  _root.anchoredPosition = local;    // pivot.x = 0.5 → 气泡水平中心恒等于单位 x
  ```
  `halfW` / `h` / `minX` / `maxX` / `minY` / `maxY` 全部删除（避免留下未使用变量）。
- **重要：UI 锚点分支（`_uiAnchor != null`）保留原 clamp**。原因：该分支的锚点是画布内 UI 元素（`MercBattleBanter.cs:118` 佣兵升级台词挂在**顶部头像槽**、`PetFeatureGuide.cs:223` 宠物界面叫两声），锚点本身永远在画布内、且本来就在屏幕顶部，全部删掉会让升级台词气泡顶出屏幕上沿看不见。**两种模式在此处必须分流**，实现方式建议：`bool followMode = _uiAnchor == null;` 仅 `followMode` 时跳过 clamp 段。
- **验收**：
  - 把单位挪到画面最上/最左/最右边缘，气泡底边（或中心）始终贴在单位头顶，**允许气泡被屏幕边缘切掉一半**；单位离开画面时不再出现「气泡被钉在画布顶沿」。
  - 佣兵升级台词、宠物界面叫两声的位置与现在**完全一致**。
- **风险**：横向删掉后，长句气泡（`SpeechBubbleFit` 放大到 500+px）在单位贴边时会缺一半，属**主人已明确接受的**行为，不要私自加回 clamp。

### B4. 出画判断（B3 的前置必需项）
- **文件**：同上，放在 `B2` 算出 `headWorld` 之后、`B3` 赋值之前
- **改造点**：
  ```csharp
  if (_uiAnchor == null)   // 只对世界跟随分支
  {
      var vp = uiCam.WorldToViewportPoint(headWorld);
      bool off = vp.z <= 0f || vp.y < -0.02f || vp.y > 1.02f;
      if (off)
      {
          if (_pendingShow) return;                 // pending 期间保持不显形，等回画面
          if (_group != null) _group.alpha = 0f;    // 已在显示则隐去，但不清状态（点击推进不受影响）
          return;
      }
      if (_group != null && _group.alpha < 1f) _group.alpha = 1f;
  }
  ```
  位置必须在 `Mathf`/赋值之前 `return`，否则 B3 删掉 clamp 后无任何兜底。
- **验收**：单位被击飞、精英滞空、救场友军抛物线入场期间，出画时**不出现**孤儿气泡；落回画面后气泡立刻贴回头顶；台词进度（打字机/点击推进）不受隐藏影响。
- **风险**：`_group.alpha` 归零后 `IsShowing` 仍为 true（`_root.activeSelf` 未变），`MercBattleBanter`/`MonsterAffixBanter` 靠 `IsShowing` 错峰 —— 这是**期望行为**（气泡仍占着话权，不抢话），不要改成 `SetActive(false)`。

### B5. `_pendingShow` 等待逻辑保留、注释改口径
- **文件**：同上，`:378-382`
- **改造点**：逻辑一行不动；把注释里的「否则 clamp 的四个边界全塌在原点附近」改为「否则 `CanvasScaler` 尚未应用，`ScreenPointToLocalPointInRectangle` 得到的 local 会偏」。
- **验收**：连播气泡时不出现一帧闪到下沿。
- **风险**：只改注释，别动 `_pendingShowFrames++ < 10`。

### B6. 宠物分支冻结
- **范围**：`_follow is Pet` 一切相关路径
- **要求**：`GetHeadTalkOffsetY()`、`UiAnchorLiftPx`、`_uiAnchorLiftExtra`、`SpeechBubbleFit` 全部**不得修改**。
- **验收**：城镇喂养叫声框、遛狗气泡位置与本次改动前逐像素一致。

---

## 四、明确排除项（禁止再往这些方向改）

| 方向 | 为什么排除 |
|---|---|
| 调 `Clamp` 的四个边界数值（如 `yMax` 减更多像素） | 病根是「用屏幕矩形夹取」这件事本身，调数值只能把飞天推迟到更极端的站位 |
| 给气泡加「跟随出屏」的偏移 | 会让气泡与头顶脱钩，违反主人「按头顶距离」的口径 |
| 改 `BaseBubbleSize (260×136)` / `SpeechBubbleFit` 排版规则 | 与本次问题无关，动它会连带影响所有气泡观感 |
| 改 `BackpackPanel` 或 prefab 几何 | 主人已拍板面板不动、不碰 prefab |
| 让气泡走 `World Space Canvas` | 会打破现有层级（`BattleHeadTalk` 899 低于一切弹窗）与点击穿透设计 |
| 一并修 `ortho` 未跟随分辨率（5.4 vs 6.583） | **单独一件事**，需真实战斗复核，不要塞进本次改动 |

---

## 五、自检与验收

1. `python Tools/Guardrails.py` → 退出码 0，ERROR 必须为 0（重点 G10：`Assets/Scripts/**` 不得出现 `matchWidthOrHeight = <非 ResolveUiMatch()>`）。
2. `git status --short` 只应出现本清单涉及的文件，**不得**包含 `ProjectSettings/GvhProjectSettings.xml`、`Packages/manifest.json`、`packages-lock.json`、`activeSubplatform` 等本机字段。
3. 编辑器内三档分辨率各跑一遍（`Tools/_归档/分辨率测试/切换到 720x1280 / 1080x1920 / 1080x2340`）：
   - A：最下排怪露出面板上沿；
   - B：气泡贴头顶、越界不飞天、出画不留孤儿。
4. 回来向主人报：改了哪几个文件、每处改动的行号、三档实测数值（`map.anchoredPosition.y`、`walk` 世界 y、气泡底边与头顶的差值）。
