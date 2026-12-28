using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 冒险界面 partial —— 2026-10-22 新增：大关内小关宝箱节点
//
// 【2026-10-22 主人拍板 + 预制体现状】
// · 主人已在预制体建好节点树：RightContent/关卡 下 4 个窗口节点（1-1…1-4），
//   每个含 bg(编号牌)/Text(编号)/宝箱(Image)/岛(Image)；位置、缩放、排版全以预制体为准，代码不碰。
// · 宝箱/岛的 sprite 因 56 字符 guid 拖不进 prefab（Inspector 里是空的）→
//   由代码按 Resources 路径填图（铁律 24/30 口径：路径加载，不走 prefab 引用）。
// · 【2026-10-23 批 B1】规则改为每**大关** 5 小关（1-1 … 1-5，下一大关变 2-1 …，章身份未动）：
//   第 3 关银箱、第 5 关（Boss）金箱、其余木箱；
//   已通关 → 开启；当前进度（下一关）→ 关闭；还没打到 → 未解锁；
//   一屏 4~5 个槽位（瘦屏自动补），按 y 从低到高 = 关卡从早到晚，窗口随进度自动定位（不许手动滑动）；
//   【2026-10-23 主人「最下面的层级在最上面，现在被上面那个岛挡住了」】槽位兄弟序反转：
//   下面的岛画在上面（当前关 ×1.35 放大后压住上方岛，而不是被压）—— ApplySlotZOrder，只调层级不动位置。
// · 【2026-10-26 主人「1-5 后面就不显示了，后面应该接上 2-1 并能滑动」】关卡列改跨章连续：
//   【2026-11-29 主人「第二章不能回到第一章了，应该从第一关到第 80 关都有」】铺列起点固定
//   第 1 章第 1 关（不看选中章），一路铺到末章，共 80 槽 = 全局关号 1~80；各章按各自的
//   通关/领取进度显示状态、未解锁章按难度整章灰锁；铺出的槽位向上堆（瘦屏 Fit 重排基准），
//   超出视口的部分成为滚动余量，窗口定位 ScrollChestToCurrent 真正生效（点头像回位同理）。
// · 【2026-10-29 主人拍板「打过一次后关卡变灰然后往下移 上面的关卡从锁定变成关闭的状态」】
//   通关的关不再让位消失：以「领取后」灰图留在列里（列序底→顶=早→晚，灰关天然在未打关下方）；
//   还没打到的关一律改「关闭」图，「未解锁」图只留给难度未开启的灰锁章。
public partial class AdventureUI
{
    /// <summary>预制体节点容器 RightContent/关卡。</summary>
    Transform _guankaRoot;

    /// <summary>窗口槽位（按 y 升序 = 底→顶 = 关卡从早到晚；渲染层级反转：底槽画在最上）。</summary>
    readonly List<RectTransform> _slotNodes = new List<RectTransform>(4);
    readonly List<Image> _slotChestImgs = new List<Image>(4);
    readonly List<Image> _slotIslandImgs = new List<Image>(4);
    readonly List<Text> _slotLabels = new List<Text>(4);
    bool _guankaMissingReported;

    /// <summary>宝箱/岛图 Resources 目录。</summary>
    const string ChestResDir = "UI/Art/Adventure/宝箱/";

    /// <summary>关卡滑动列表视口名（2026-10-24 主人拍板「关卡列改滑动列表」；运行时生成挂主线节点下，翻章手势让路要按名字找，别改）。</summary>
    const string ChestViewportName = "关卡Viewport";
    /// <summary>滑动列表视口横向裁切外扩（左右各加的逻辑像素）。
    /// 【2026-10-24 主人拍板「滑动列表左右两边裁切宽度改大点，以后还会有支线」】
    /// 「主线」容器只是 100×100 占位框，视口若只撑满它，RectMask2D 可见带仅 ~100 宽，
    /// 岛图/支线节点（示例支线 x≈105、岛半宽≈115 → 右缘 ~220）左右都被裁；
    /// 左右各外扩 200 → 可见带约 [-250,+250]（rel 列中心），支线完整可见，
    /// 且视口左缘（屏 x≈221）不越 LeftSidebar（右缘 182），透明拖拽面不挡侧栏按钮。</summary>
    const float ChestClipExtraWidthX = 200f;
    /// <summary>当前关标识节点名（2026-10-24 主人在 AdventureUI 根下摆好的「头像指示」，代码只挪位置不改样式）。</summary>
    const string StageMarkerNodeName = "头像指示";
    /// <summary>标识里箭头节点名（灰锁章只隐它、头像保留）。</summary>
    const string StageMarkerArrowNodeName = "箭头";
    /// <summary>标识里头像节点名（点击回位挂在它上面）。</summary>
    const string StageMarkerAvatarNodeName = "头像";
    /// <summary>标识与槽顶的间隙（箭头尖到当前关槽顶；嫌贴太紧只改这一个数）。</summary>
    const float StageMarkerGap = 6f;

    /// <summary>三种材质的 sprite 路径（注意：木箱锁图叫「未解锁」，银/金叫「未开启」，素材名如此）。
    /// 【2026-10-26】加第 4 态「领取后」：胜利奖励已在战斗结果界面直接发放，已通关的宝箱直接显示领取后图。</summary>
    static readonly string[] ChestWoodPaths   = { ChestResDir + "木箱开启",   ChestResDir + "木箱关闭",   ChestResDir + "木箱未解锁", ChestResDir + "木箱领取后" };
    static readonly string[] ChestSilverPaths = { ChestResDir + "银箱开启",   ChestResDir + "银箱关闭",   ChestResDir + "银箱未开启", ChestResDir + "银箱领取后" };
    static readonly string[] ChestGoldPaths   = { ChestResDir + "金箱开启",   ChestResDir + "金箱关闭",   ChestResDir + "金箱未开启", ChestResDir + "金箱领取后" };
    static readonly string[] IslandPaths      = { ChestResDir + "岛1",       ChestResDir + "岛2",       ChestResDir + "岛3" };

    /// <summary>状态下标：0=开启（已通关）1=关闭（当前进度）2=未解锁 3=领取后（已通关，奖励战斗里已发）。</summary>
    const int ChestStateOpen = 0;
    const int ChestStateClosed = 1;
    const int ChestStateLocked = 2;
    const int ChestStateClaimed = 3;

    /// <summary>银箱小关号（2026-10-23 批 B1：5 关制下金箱占第 5 关，银箱移到第 3 关）。
    /// 【路线 B】起宝箱档改走 <see cref="ActProgressionDefs.TypeOfStage"/> 真源（关 3/8 精英→银箱），本常量保留兼容。</summary>
    const int ChestSilverStage = 3;

    /// <summary>窗口首尾槽位（底/顶）的透明度（2026-10-22 主人拍板：0.7）。</summary>
    const float ChestEdgeAlpha = 0.7f;

    /// <summary>已通关（奖已领）宝箱的灰度（2026-10-23 主人拍板「领取后的宝箱就还用关闭灰掉就行」）。</summary>
    static readonly Color ChestClearedTint = new Color(0.6f, 0.6f, 0.6f, 1f);

    // ── 主线宝箱 lifecycle 动画节奏（2026-10-23 主人拍板：通关未领=开启图可点领奖，领取完变灰→下移消失、
    //    上面槽位补位、新当前关从小到大开启；2026-10-23 晚常量自 BranchIslands.cs 搬来——常量跟使用者走）──
    /// <summary>打完变灰停留时长（秒）：灰状态停一拍让人看清「已领取」，再开始下移。</summary>
    const float BranchGrayHoldDur = 0.55f;
    /// <summary>打完退场时长（秒）：往下滑出 + 淡出。</summary>
    const float BranchExitDur = 0.45f;
    /// <summary>打完退场下滑距离（像素）。</summary>
    const float BranchExitSlide = 230f;
    /// <summary>新岛开启时长（秒）：从小到大 + 透明到出现。</summary>
    const float BranchGrowDur = 0.4f;
    /// <summary>新岛开启起始缩放（相对基准的倍数）。</summary>
    const float BranchGrowFromScale = 0.15f;

    /// <summary>关卡列跨越章数。
    /// 【2026-11-29 主人拍板「为什么第二章不能回到第一章了，应该从第一关到第80关都有」】
    /// 原 3 = 从选中章起铺 3 章（选第2章只有 11~40，滑不回第一章）；改为铺满全部 8 章。
    /// 铺列起点固定第 1 章第 1 关（见 RebuildSlotContents），与选中章无关。</summary>
    const int ChestSpanChapters = 8;
    /// <summary>章号上限（与 ChapterRouteTable 的 1~8 口径一致；跨章铺列钳住，不铺 8 之上的假章）。</summary>
    const int ChestRouteMaxChapter = 8;

    /// <summary>槽位上限 = 跨章数 × 每章关卡数（路线 B：每章 10 关（StageCountOf 真源）× 8 章 = 80 槽，
    /// 全局关号 1~80 全在列里、可从头滑到尾。瘦屏 Fit 只把「可见 5 关」排进带，多出的槽位溢出视口成滚动余量）。</summary>
    static int MaxSlotCount => Mathf.Max(4, ActProgressionDefs.StageCountOf(1) * ChestSpanChapters);

    /// <summary>当前浮动槽位下标（2026-10-23 主人「只有当前开放的宝箱关卡有浮动」：仅关闭态槽位浮动，
    /// 其余钉回基准；-1 = 无（整章通关后无「关闭」位，全列静止））。RefreshChestNodes 每次刷新重算。</summary>
    int _currentFloatSlot = -1;

    // ── 槽位浮动（2026-10-23 主人反馈「岛和宝箱没有浮动动效」：原只浮岛且幅度太小看不见 →
    //    改整槽位（岛+宝箱+编号牌）一起浮，幅度加大到肉眼可见）──
    /// <summary>浮动幅度（像素，槽位基准 y 上下的偏移；槽位自带 0.7 缩放，屏显约 7px）。</summary>
    const float SlotFloatAmp = 10f;
    /// <summary>浮动角速度（弧度/秒）——约 5.2 秒一个来回，缓慢明显。</summary>
    const float SlotFloatSpeed = 1.2f;

    /// <summary>槽位根节点在预制体里的基准坐标（浮动围绕它做正弦，不写死坐标）。</summary>
    readonly List<Vector2> _slotFloatBasePos = new List<Vector2>(4);

    /// <summary>槽位根节点预制体原始坐标（只增不改的底账）：
    /// 瘦屏重排会改写 _slotFloatBasePos，插值节奏与一键还原都以这份为准（Fit 调 RestoreSlotColumnBaseY 回这里）。</summary>
    readonly List<Vector2> _slotPrefabBasePos = new List<Vector2>(4);

    /// <summary>当前关（关闭态）整槽位放大倍数（2026-10-23 主人反馈：原宝箱单独×2 太大且与岛脱节 →
    /// 改整组一起缩放，倍数降为 ×1.35；嫌大嫌小改这一个数）。</summary>
    const float SlotCurrentScale = 1.35f;

    /// <summary>槽位根节点预制体基准缩放缓存（key=槽位 rectTransform，首次刷新时记录，代码只做倍乘不写死数值）。</summary>
    readonly Dictionary<Transform, Vector3> _slotBaseScales = new Dictionary<Transform, Vector3>();

    readonly Dictionary<string, Sprite> _chestSpriteCache = new Dictionary<string, Sprite>();

    // ── 主线宝箱 lifecycle（2026-10-23 主人拍板：通关未领=开启图可点领奖；领完变灰→下移消失、
    //    上面槽位补位滑动；轮到新当前关=从小到大开启。同日晚主人「宝箱上面不用要那个感叹号
    //    只有剧情关才有」→ 主线槽位不再挂「可打」徽章（支线岛剧情节点的「可接」徽章保留）──
    /// <summary>宝箱领取奖励：首通 +3 钻【2026-10-24 主人拍板：只有 Boss 关（金箱）给，并进「获得奖励」弹窗一起发】。</summary>
    const int ChestClaimDiamond = 3;
    /// <summary>每个槽位当前显示的关号（1 起；-1=隐藏）——点击领奖反查用，刷新时写。</summary>
    readonly List<int> _slotStage = new List<int>();
    /// <summary>每个槽位当前显示的章号（1 起；-1=隐藏）——领奖/反查按「槽位自己的章」算，不再全列当 _selectedChapter（2026-10-26 跨章连续列）。</summary>
    readonly List<int> _slotChapter = new List<int>();
    /// <summary>补位滑动偏移（>0 = 节点在基准上方这么多像素，Update 逐帧衰减到 0）。</summary>
    readonly List<float> _slotSlideOffset = new List<float>();
    /// <summary>领取退场协程（非空 = 动画拥有画面，刷新早退；ShowPage 进页清一次防页面隐藏杀协程后卡死）。</summary>
    Coroutine _claimRoutine;
    /// <summary>各章上次刷新的当前关（当前关前进了才播开启动画；切章/回城不播）。</summary>
    readonly Dictionary<int, int> _lastCurrentByChapter = new Dictionary<int, int>();

    // 【2026-10-26 修「点宝箱无反应」】动效协程若被异常/隐藏等路径杀掉，句柄会残留非空 →
    // 刷新早退(636) + 点击早退(OnClickChestClaim) 双双被挡，本页内永不自愈。
    // 除进页 ClearStaleClaimAnim 外，再加看门狗：超过动效总时长仍未收尾就强制放行并刷新。
    /// <summary>揭示动效起跳时刻（unscaled；看门狗超时判定用，-1=未在播）。</summary>
    float _revealStartedAt = -1f;
    /// <summary>领取退场起跳时刻（unscaled；看门狗超时判定用，-1=未在播）。</summary>
    float _claimStartedAt = -1f;

    // ── 刚通关宝箱「关闭→开启」动效（2026-10-24 主人拍板：回冒险页 → 刚打完那格
    //    左右快速晃 + 慢慢缩小 → 约 2 秒后猛地放大切成开启图回复原大小 → 才可点领奖）──
    /// <summary>开启揭示协程（非空 = 动效拥有画面，刷新早退；ShowPage 清残留）。</summary>
    Coroutine _openRevealRoutine;
    /// <summary>揭示动画所属章（玩家切到别的章时协程自灭还原、刷新放行；回切不重播）。</summary>
    int _revealChapter = -1;
    /// <summary>本次进页已播过揭示（同一次回城只播一次；ClearStaleClaimAnim 重置）。</summary>
    bool _revealPlayedThisVisit;
    /// <summary>晃动 + 缩小段总时长（秒）＝主人说的「2 秒后猛地放大」前段。</summary>
    const float RevealShakeDur = 2f;
    /// <summary>晃动幅度（度，localRotation.z 正弦摆动）。</summary>
    const float RevealShakeAmp = 8f;
    /// <summary>晃动角速度（弧度/秒，约 0.7 秒一个来回）。</summary>
    const float RevealShakeSpeed = 9f;
    /// <summary>缩小段终点（相对宝箱子图基准 scale 的倍数）。</summary>
    const float RevealShrinkTo = 0.6f;
    /// <summary>猛放大的过冲峰值（倍数）。</summary>
    const float RevealPopOver = 1.15f;
    /// <summary>猛放大段时长（秒）。</summary>
    const float RevealPopDur = 0.28f;

    Sprite LoadChestSprite(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_chestSpriteCache.TryGetValue(path, out var sp) && sp != null) return sp;
        sp = Resources.Load<Sprite>(path);
        if (sp != null) _chestSpriteCache[path] = sp;
        return sp;
    }

    /// <summary>
    /// 绑定预制体 RightContent/主线/关卡 下的窗口节点（只绑一次）。
    /// 【2026-10-23 主人新布局】关卡容器搬到「主线」节点下（无限节点下也有一份同名的，宝箱进度只属主线）。
    /// 槽位识别：名字形如「数字-数字」的子节点，按 y 升序（底→顶）。
    /// </summary>
    void EnsureChestNodes()
    {
        if (_guankaRoot != null) return;
        var right = transform.Find("RightContent");
        _guankaRoot = right != null ? right.Find(MainNodeName + "/关卡") : null;
        if (_guankaRoot == null && right != null)
            _guankaRoot = right.Find("关卡");   // 旧布局残留路径
        if (_guankaRoot == null)
            _guankaRoot = transform.Find("关卡");
        if (_guankaRoot == null)
        {
            if (!_guankaMissingReported)
            {
                _guankaMissingReported = true;
                Debug.LogError("[AdventureUI] 预制体里找不到 RightContent/主线/关卡 容器，宝箱节点不显示（缺真值不兜底）");
            }
            return;
        }

        _slotNodes.Clear(); _slotChestImgs.Clear(); _slotIslandImgs.Clear(); _slotLabels.Clear();
        _slotFloatBasePos.Clear(); _slotBaseScales.Clear(); _slotPrefabBasePos.Clear();
        _slotStage.Clear(); _slotChapter.Clear(); _slotSlideOffset.Clear();

        var slots = new List<RectTransform>();
        for (int i = 0; i < _guankaRoot.childCount; i++)
        {
            var child = _guankaRoot.GetChild(i) as RectTransform;
            if (child == null) continue;
            if (!Regex.IsMatch(child.name, @"^\d+-\d+$")) continue;   // 只认「数字-数字」命名的槽位节点
            slots.Add(child);
        }
        // 按 y 升序：底→顶 = 关卡从早到晚
        slots.Sort((a, b) => a.anchoredPosition.y.CompareTo(b.anchoredPosition.y));

        foreach (var slot in slots)
        {
            _slotNodes.Add(slot);
            var chestImg = slot.Find("宝箱")?.GetComponent<Image>();
            var islandImg = slot.Find("岛")?.GetComponent<Image>();
            _slotChestImgs.Add(chestImg);
            _slotIslandImgs.Add(islandImg);
            _slotLabels.Add(slot.Find("bg/Text (Legacy)")?.GetComponent<Text>());
            _slotStage.Add(-1);
            _slotChapter.Add(-1);
            _slotSlideOffset.Add(0f);

            // 槽位根的基准坐标/缩放记预制体值：浮动围绕基准做正弦，当前关放大做倍乘
            _slotFloatBasePos.Add(slot.anchoredPosition);
            _slotPrefabBasePos.Add(slot.anchoredPosition);
            _slotBaseScales[slot] = slot.localScale;

            // 不参与点按：关掉射线，避免挡地图左右滑翻章手势（关卡容器不在 MapRoot 子树内）
            var graphics = slot.GetComponentsInChildren<Graphic>(true);
            for (int g = 0; g < graphics.Length; g++)
                graphics[g].raycastTarget = false;
        }

        if (_slotNodes.Count < 4)
            Debug.LogError($"[AdventureUI] 关卡 容器下槽位节点数={_slotNodes.Count}（至少 4），窗口显示会不完整（缺真值不兜底）");

        // 渲染层级：下面的岛画在最上（2026-10-23 主人拍板）
        ApplySlotZOrder();

        // 【2026-10-24 主人拍板「关卡列改滑动列表」】运行时给 关卡 容器套竖向滑动视口（不改预制体排版）
        EnsureChestScrollWrap();
    }

    ScrollRect _chestScroll;
    /// <summary>滑动列表包裹后，内容参考中心相对原「关卡」容器 pivot 点的下移量 d（Fit 换算 ys 用；未包裹 = 0）。</summary>
    public float ChestScrollRefShift => _chestRefShift;
    float _chestRefShift;
    /// <summary>滑动内容 sizeDelta.y 的包裹基准值（标准屏/关适配还原用；瘦屏 Fit 按分辨率重写）。
    /// 【2026-10-24 视口按列占高撑出后包裹时恒为 0，保留字段作还原真源】。</summary>
    float _chestContentBaseDeltaY;

    /// <summary>
    /// 关卡容器 → 滑动列表（只包一次）：
    /// 视口纵向对准槽位列实际范围（列中心对列中心，见 2026-10-24 修「岛屿距离标题还有空隙」②）、
    /// 宽随「主线」撑满（滑动拖拽面）；
    /// 关卡容器变成滚动内容（纵向拉伸锚 (0,0)-(1,1)：高度 = 视口高 + sizeDelta.y，
    /// 内容中心 = 视口中心（两者同步上移 colCenter，槽位/示例子节点统一下移 colCenter 抵消）。
    /// 槽位坐标不动：浮动/补位/拉伸全部继续在容器内坐标系里跑。
    /// </summary>
    void EnsureChestScrollWrap()
    {
        if (_chestScroll != null) return;
        if (_guankaRoot == null) return;
        var parent = _guankaRoot.parent as RectTransform;
        if (parent == null) return;
        var old = parent.Find(ChestViewportName);
        if (old != null)
        {
            _chestScroll = old.GetComponent<ScrollRect>();
            return;
        }

        var srcRt = (RectTransform)_guankaRoot;
        var viewportGo = new GameObject(ChestViewportName, typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        var vp = (RectTransform)viewportGo.transform;
        vp.SetParent(parent, false);
        viewportGo.transform.SetSiblingIndex(0);   // 压到「主线」最底层：TitleBar/世界地图钮/支线岛的绘制与点击都在它之上
        // 视口：x 横向拉伸撑满「主线」再左右各外扩 ChestClipExtraWidthX（可见带覆盖岛图/支线，
        // 拖拽面同宽但不越侧栏），y 单点锚（0.5）按列占高撑出（瘦屏 Fit 再按分辨率带重拉）。
        // 【2026-10-24 修「岛屿距离标题还有空隙」②】视口纵向改为对准槽位列实际范围（列中心对列中心）：
        // 旧写法把视口中心钉在容器 pivot 上，而槽位列相对 pivot 偏上（顶槽 349 vs 半高 296.5），
        // 顶槽中心落在视口顶外 52.5 → 最上面的岛被 RectMask2D 裁掉、标题下先空一截。
        Vector2 frameCenter = srcRt.anchoredPosition;
        float spanH = Mathf.Max(srcRt.sizeDelta.y, SlotColumnSpan());
        float colMin = float.MaxValue, colMax = float.MinValue;
        var colSpanSrc = _slotFloatBasePos.Count > 0 ? _slotFloatBasePos : _slotPrefabBasePos;
        for (int i = 0; i < colSpanSrc.Count; i++)
        {
            colMin = Mathf.Min(colMin, colSpanSrc[i].y);
            colMax = Mathf.Max(colMax, colSpanSrc[i].y);
        }
        float colCenter = colSpanSrc.Count > 0 ? (colMin + colMax) * 0.5f : 0f;
        vp.anchorMin = new Vector2(0f, 0.5f);
        vp.anchorMax = new Vector2(1f, 0.5f);
        vp.offsetMin = new Vector2(frameCenter.x - ChestClipExtraWidthX, frameCenter.y + colCenter - spanH * 0.5f);
        vp.offsetMax = new Vector2(frameCenter.x + ChestClipExtraWidthX, frameCenter.y + colCenter + spanH * 0.5f);
        vp.pivot = srcRt.pivot;
        vp.localScale = Vector3.one;
        // 透明接收面：槽位图射线全关（防挡翻章），竖滑拖拽得落在这一层 ScrollRect 才收得到
        var vpImg = viewportGo.GetComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        vpImg.raycastTarget = true;

        // 容器变内容：纵向拉伸锚定（顶边与视口顶边重合 = 原位置），向下按内容高度撑出滚动余量
        srcRt.SetParent(vp, false);
        srcRt.anchorMin = new Vector2(0f, 0f);
        srcRt.anchorMax = new Vector2(1f, 1f);
        srcRt.pivot = new Vector2(0.5f, 1f);
        srcRt.anchoredPosition = Vector2.zero;
        float viewH = Mathf.Max(1f, spanH);   // 视口刚按 spanH 撑出，直接用计算值（不依赖 rect 时序）
        float span = SlotColumnSpan();
        float contentH = Mathf.Max(viewH, span);
        srcRt.sizeDelta = new Vector2(0f, contentH - viewH);   // 拉伸锚下 sizeDelta.y = 高度 - 视口高
        _chestContentBaseDeltaY = contentH - viewH;

        // 内容矩形中心比容器 pivot 高 colCenter（视口已按列中心对齐）→ 容器内全部子节点
        //（槽位 + 主人手摆的「支线」示例等）统一下移 colCenter，根帧位置与预制体分毫不差；
        // 再补回向下长高的 d，滚动到顶时仍钉在原屏幕位置（视觉零变化）
        float d = (contentH - viewH) * 0.5f;
        _chestRefShift = d;
        for (int i = 0; i < srcRt.childCount; i++)
        {
            var child = srcRt.GetChild(i) as RectTransform;
            if (child == null) continue;
            if (Mathf.Abs(child.anchorMin.y - child.anchorMax.y) > 1e-4f) continue;   // 非单点锚不动，防错排
            var p = child.anchoredPosition;
            child.anchoredPosition = new Vector2(p.x, p.y - colCenter);
        }
        for (int i = 0; i < _slotFloatBasePos.Count; i++)
            _slotFloatBasePos[i] = new Vector2(_slotFloatBasePos[i].x, _slotFloatBasePos[i].y + d - colCenter);
        for (int i = 0; i < _slotPrefabBasePos.Count; i++)
            _slotPrefabBasePos[i] = new Vector2(_slotPrefabBasePos[i].x, _slotPrefabBasePos[i].y + d - colCenter);

        var scroll = viewportGo.AddComponent<ScrollRect>();
        scroll.content = srcRt;
        scroll.viewport = vp;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 24f;
        scroll.verticalNormalizedPosition = 1f;   // 从顶部起步（= 原视觉）
        _chestScroll = scroll;
    }

    /// <summary>槽位列占高（含上下各半格余量）：按预制体基准坐标算，拉伸/增补后以当前基准为准。</summary>
    float SlotColumnSpan()
    {
        var list = _slotFloatBasePos.Count > 0 ? _slotFloatBasePos : _slotPrefabBasePos;
        if (list.Count == 0) return 0f;
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < list.Count; i++)
        {
            min = Mathf.Min(min, list[i].y);
            max = Mathf.Max(max, list[i].y);
        }
        float halfSlot = 90f;   // 单格视觉半径近似（岛+宝箱组），嫌余量不够只调这一个数
        return (max - min) + halfSlot * 2f;
    }

    /// <summary>把当前关滚进视口（刷新后调；内容不比视口高时不滚）。
    /// 【2026-10-24 修「岛屿距离标题还有空隙」①】弃「当前关滚到视口正中」——
    /// 顶格（滚到顶）看得见当前关就回顶部，岛屿列钉在标题下方不留空隙；
    /// 确实装不下才滚「刚好露出当前关」的最小量，不再把顶部关卡整格滚出视口。</summary>
    void ScrollChestToCurrent(int slotIdx)
    {
        if (_chestScroll == null || slotIdx < 0 || slotIdx >= _slotNodes.Count) return;
        var content = _chestScroll.content;
        var viewport = _chestScroll.viewport;
        if (content == null || viewport == null) return;
        float viewH = viewport.rect.height;
        float contentH = content.rect.height;
        if (contentH <= viewH + 1f) return;
        // 槽位锚点基准在内容中心（单点锚）：槽中心距内容顶
        float slotBelowTop = contentH * 0.5f - _slotFloatBasePos[slotIdx].y;
        const float halfSlot = 90f;   // 单格视觉半径（SlotColumnSpan 同口径）
        // 顶格时槽位底缘超出视口底的量；≤0 = 顶格就完整可见 → 回顶部
        float overflowAtTop = slotBelowTop + halfSlot - viewH;
        if (overflowAtTop <= 0f)
        {
            _chestScroll.verticalNormalizedPosition = 1f;
            return;
        }
        float t = Mathf.Clamp01(overflowAtTop / Mathf.Max(1f, contentH - viewH));
        _chestScroll.verticalNormalizedPosition = 1f - t;
    }

    // ────────────────────────────────────────────────────
    // 当前关标识（2026-11-01 主人拍板改版）：
    // 行为（主人原话「不管玩家滑动岛到哪 头像在右边显示 箭头指向需要打的当前关卡」；
    // 2026-11-01 晚主人追加「头像放大30% 放到左边 箭头应该指向1-1 现在直直的冲下」）：
    // ① 头像钉在滑动列表视口左侧垂直居中，不随滚动/槽位移动；
    // ② 箭头绕头像中心自由旋转瞄准当前关槽位（不再只上下翻转），尖始终指向该打的关；
    //    箭头图左右不对称（长翅扫左侧），槽位在头像右侧时水平镜像让长翅扫向岛链（2026-11-01 主人）；
    // ③ 跨章后该难度没有可打的关（灰锁章）→ 只有头像没有箭头；
    // ④ 点头像 = 一键滚回该打的关。
    // 节点来源：prefab 根下有「头像指示」→ 以预制体为准；没有 → 代码生成（图走 Adventure 新路径）。
    // ────────────────────────────────────────────────────

    RectTransform _stageMarker;
    RectTransform _stageMarkerArrow;
    RectTransform _stageMarkerArrowRot;   // 「旋转」容器（箭头方向翻转用）
    int _markerCurrentSlot = -1;

    // 【2026-11-01 主人拍板改版】头像/箭头换主人新放的图（Resources/UI/Art/Adventure/）；
    // prefab 里没有「头像指示」节点 → 缺节点时代码生成，样式常量集中在这组，主人要调尺寸只改这里。
    const string MarkerAvatarSpritePath = "UI/Art/Adventure/头像指引";
    const string MarkerArrowSpritePath = "UI/Art/Adventure/指引";
    const float MarkerAvatarW = 143f;     // 头像显示宽（原图 150×169 等比；2026-11-01 主人：放大 30%，110×124 → 143×161）
    const float MarkerAvatarH = 161f;
    const float MarkerArrowW = 55f;       // 箭头原尺寸 55×64
    const float MarkerArrowH = 64f;
    const float MarkerSideMargin = 56f;   // 头像中心距视口左缘（2026-11-01 主人：挪到左边）

    /// <summary>
    /// 绑定/生成当前关标识节点：prefab 里主人摆了「头像指示」→ 以预制体为准只绑不改样式；
    /// 没有 → 代码生成（2026-11-01 主人拍板：头像钉左边、箭头指当前关，图走 Adventure 新路径）。
    /// </summary>
    void EnsureStageMarkerNode()
    {
        if (_stageMarker != null) return;
        var root = transform.Find(StageMarkerNodeName);
        if (root != null)
        {
            // prefab 路线：真源 = 主人预制体节点（尺寸/摆位全不碰）
            _stageMarker = (RectTransform)root;
            _stageMarkerArrow = FindChildRecursive(_stageMarker, StageMarkerArrowNodeName);
            _stageMarkerArrowRot = _stageMarkerArrow != null ? _stageMarkerArrow.parent as RectTransform : null;
            var avatar = FindChildRecursive(_stageMarker, StageMarkerAvatarNodeName);
            if (avatar != null)
            {
                var btn = avatar.GetComponent<Button>();
                if (btn == null) btn = avatar.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(OnClickStageMarker);
            }
            else
            {
                Debug.LogError($"[AdventureUI] 「{StageMarkerNodeName}」下找不到「{StageMarkerAvatarNodeName}」子节点，点击回位无效（缺真值不兜底）");
            }
            // prefab sprite 空 → 补路径图（prefab 里主人重拖过活引用则以 prefab 为准）
            var avatarImg = avatar != null ? avatar.GetComponent<Image>() : null;
            if (avatarImg != null && avatarImg.sprite == null)
                avatarImg.sprite = LoadMarkerSprite(MarkerAvatarSpritePath, "头像");
            if (_stageMarkerArrow != null)
            {
                var arrowImg = _stageMarkerArrow.GetComponent<Image>();
                if (arrowImg != null && arrowImg.sprite == null)
                    arrowImg.sprite = LoadMarkerSprite(MarkerArrowSpritePath, "箭头");
            }
        }
        else
        {
            _stageMarker = BuildStageMarkerNode();
            if (_stageMarker == null) return;   // Build 内部已 LogError
        }
        // 挪进滑动列表视口（视口先于本方法建好，见 EnsureChestNodes → EnsureChestScrollWrap）；
        // 不进内容节点 → 不随内容滚动，位置每帧由贴位全量接管
        if (_chestScroll != null && _chestScroll.viewport != null && _stageMarker.parent != _chestScroll.viewport)
            _stageMarker.SetParent(_chestScroll.viewport, false);
        // 贴位数学按「视口中心锚点 (0.5,0.5)」写 anchoredPosition（prefab 节点锚点非中心时统一坐标系，不改视觉）
        if (_stageMarker.anchorMin != new Vector2(0.5f, 0.5f) || _stageMarker.anchorMax != new Vector2(0.5f, 0.5f))
        {
            Debug.LogWarning($"[AdventureUI] 「{StageMarkerNodeName}」预制体锚点({_stageMarker.anchorMin.x:0.##},{_stageMarker.anchorMin.y:0.##})非中心，已统一为(0.5,0.5)（贴位坐标系需要，不改视觉）");
            _stageMarker.anchorMin = new Vector2(0.5f, 0.5f);
            _stageMarker.anchorMax = new Vector2(0.5f, 0.5f);
        }
        // 【2026-11-01 主人「头像再整体x轴-1就行」】整个标识（头像立绘+箭头）水平镜像；
        // 箭头瞄准角在 UpdateStageMarkerFollow 里按镜像坐标系补偿（atan2(-dx,-dy)）
        if (_stageMarker.localScale.x > 0f)
            _stageMarker.localScale = new Vector3(-1f, 1f, 1f);
    }

    /// <summary>
    /// 代码生成标识节点（prefab 缺「头像指示」时）：头像（新图「头像指引」，点击一键回当前关）
    /// +「旋转」容器里的「箭头」（新图「指引」，尖朝下为基准态；容器每帧旋转瞄准当前关槽位）。
    /// </summary>
    RectTransform BuildStageMarkerNode()
    {
        var avatarSpr = LoadMarkerSprite(MarkerAvatarSpritePath, "头像");
        var arrowSpr = LoadMarkerSprite(MarkerArrowSpritePath, "箭头");
        if (avatarSpr == null || arrowSpr == null)
        {
            Debug.LogError("[AdventureUI] 头像/箭头贴图路径加载失败，当前关标识不生成（缺真值不兜底）");
            return null;
        }
        var center = new Vector2(0.5f, 0.5f);
        var root = new GameObject(StageMarkerNodeName, typeof(RectTransform));
        var rt = (RectTransform)root.transform;
        rt.anchorMin = center; rt.anchorMax = center; rt.pivot = center;

        var avatarGo = new GameObject(StageMarkerAvatarNodeName, typeof(RectTransform), typeof(Image), typeof(Button));
        var avatarRt = (RectTransform)avatarGo.transform;
        avatarRt.SetParent(rt, false);
        avatarRt.anchorMin = center; avatarRt.anchorMax = center; avatarRt.pivot = center;
        avatarRt.sizeDelta = new Vector2(MarkerAvatarW, MarkerAvatarH);
        avatarRt.anchoredPosition = Vector2.zero;
        var avatarImg = avatarGo.GetComponent<Image>();
        avatarImg.sprite = avatarSpr;
        avatarImg.preserveAspect = true;
        var btn = avatarGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnClickStageMarker);

        var rotGo = new GameObject("旋转", typeof(RectTransform));
        var rotRt = (RectTransform)rotGo.transform;
        rotRt.SetParent(rt, false);
        rotRt.anchorMin = center; rotRt.anchorMax = center; rotRt.pivot = center;
        rotRt.sizeDelta = new Vector2(MarkerAvatarW, MarkerAvatarH);
        rotRt.anchoredPosition = Vector2.zero;

        var arrowGo = new GameObject(StageMarkerArrowNodeName, typeof(RectTransform), typeof(Image));
        var arrowRt = (RectTransform)arrowGo.transform;
        arrowRt.SetParent(rotRt, false);
        arrowRt.anchorMin = center; arrowRt.anchorMax = center; arrowRt.pivot = center;
        arrowRt.sizeDelta = new Vector2(MarkerArrowW, MarkerArrowH);
        arrowRt.anchoredPosition = new Vector2(0f, -(MarkerAvatarH * 0.5f + StageMarkerGap + MarkerArrowH * 0.5f));
        var arrowImg = arrowGo.GetComponent<Image>();
        arrowImg.sprite = arrowSpr;
        arrowImg.preserveAspect = true;
        arrowImg.raycastTarget = false;

        _stageMarkerArrow = arrowRt;
        _stageMarkerArrowRot = rotRt;
        return rt;
    }

    /// <summary>标记图路径加载（复用 LoadChestSprite 缓存）；失败 Warning 不静默。</summary>
    Sprite LoadMarkerSprite(string path, string label)
    {
        var sp = LoadChestSprite(path);
        if (sp == null)
            Debug.LogWarning($"[AdventureUI] 路径加载「{label}」图失败：Resources/{path}（查文件是否存在且导入类型为 Sprite）");
        return sp;
    }

    /// <summary>点击头像 = 一键回到该打的关卡（滑动列表滚回当前关；灰锁章同样生效）。</summary>
    void OnClickStageMarker()
    {
        ScrollChestToCurrent(_markerCurrentSlot);
    }

    /// <summary>
    /// 刷新标识状态（RefreshChestNodes 调）：记录当前关槽位、灰锁章只隐箭头；
    /// 位置由 <see cref="UpdateStageMarkerFollow"/> 每帧贴。
    /// </summary>
    void UpdateStageMarker(int slotIdx, bool chapterDiffLocked)
    {
        EnsureStageMarkerNode();
        if (_stageMarker == null) return;
        // 绑定时视口可能尚未建好（EnsureStageMarkerNode 只绑一次），每次刷新补挂一次
        if (_chestScroll != null && _chestScroll.viewport != null && _stageMarker.parent != _chestScroll.viewport)
            _stageMarker.SetParent(_chestScroll.viewport, false);
        _markerCurrentSlot = slotIdx;
        bool hasSlot = slotIdx >= 0 && slotIdx < _slotNodes.Count && _slotNodes[slotIdx] != null;
        // 灰锁章（跨章后该难度没有可打的关）：只有头像没有箭头
        if (_stageMarkerArrow != null && _stageMarkerArrow.gameObject.activeSelf == chapterDiffLocked)
            _stageMarkerArrow.gameObject.SetActive(!chapterDiffLocked);
        if (_stageMarker.gameObject.activeSelf != hasSlot)
            _stageMarker.gameObject.SetActive(hasSlot);
        if (hasSlot)
            _stageMarker.SetAsLastSibling();
    }

    /// <summary>
    /// 标识每帧贴位（Update 调，槽位位置写入之后）：
    /// 【2026-11-01 主人拍板改版】头像钉在视口左侧垂直居中（不管滑到哪都不动）；
    /// 箭头绕头像中心旋转，尖始终指向当前关槽位。
    /// </summary>
    void UpdateStageMarkerFollow()
    {
        if (_stageMarker == null || !_stageMarker.gameObject.activeSelf || _chestScroll == null) return;
        var viewport = _chestScroll.viewport;
        // 【2026-11-02】裂隙页会把这颗标识「借」过去挂到 无限/关卡 下（AdventureUI.RiftMarker.cs）：
        // 父节点不是本页滑动视口 → 说明当前归裂隙页管，主线不要抢位置。
        if (viewport != null && _stageMarker.parent != viewport) return;
        var slotRt = _markerCurrentSlot >= 0 && _markerCurrentSlot < _slotNodes.Count
            ? _slotNodes[_markerCurrentSlot] : null;
        if (viewport == null || slotRt == null || !slotRt.gameObject.activeInHierarchy)
        {
            if (_stageMarker.gameObject.activeSelf) _stageMarker.gameObject.SetActive(false);
            return;
        }
        // 槽位世界坐标 → 视口本地坐标：直接用 InverseTransformPoint（含父链缩放），
        // 不再走 ScreenPointToLocalPointInRectangle——那个要的是「屏幕像素点」，
        // 旧代码把 UI 世界坐标当屏幕点喂（UI 已全摄像机模式，铁律 4.6），换算结果是畸变的
        var slotLocal = (Vector2)viewport.transform.InverseTransformPoint(slotRt.position);
        // localPoint 以 viewport.pivot 为原点 → 换到中心系（箭头方向判定按同一坐标系）
        slotLocal += new Vector2((0.5f - viewport.pivot.x) * viewport.rect.width,
                                 (0.5f - viewport.pivot.y) * viewport.rect.height);
        // 头像钉左边：贴视口左缘往里 MarkerSideMargin，y 恒居中（2026-11-01 主人：挪到左边）
        float x = -(viewport.rect.width * 0.5f - MarkerSideMargin);
        var pos = _stageMarker.anchoredPosition;
        if (Mathf.Abs(pos.x - x) > 0.5f || Mathf.Abs(pos.y) > 0.5f)
            _stageMarker.anchoredPosition = new Vector2(x, 0f);
        if (_stageMarkerArrowRot != null)
        {
            // 箭头瞄准当前关（2026-11-01 主人「箭头应该指向1-1 现在直直的冲下」）。
            // 【2026-11-01 主人「头像再整体x轴-1就行」】整个标识根节点 localScale.x=-1 水平镜像
            // （头像立绘朝向 + 箭头长翅一起翻）；镜像后子节点旋转视觉上是反角，
            // 瞄准角要按镜像后的向量算：z = atan2(-dx, -dy)，尖才仍指向槽位。
            float dx = slotLocal.x - x;
            float dy = slotLocal.y;
            if (dx * dx + dy * dy > 1f)   // 槽位与头像几乎重合时不转（避免无意义抖动）
            {
                float z = Mathf.Atan2(-dx, -dy) * Mathf.Rad2Deg;
                float cur = _stageMarkerArrowRot.localEulerAngles.z;
                if (Mathf.Abs(Mathf.DeltaAngle(cur, z)) > 0.5f)
                    _stageMarkerArrowRot.localEulerAngles = new Vector3(0f, 0f, z);
#if UNITY_EDITOR
                if (Time.frameCount % 60 == 0)   // 【临时诊断】滚动跟手性验证，验完删
                    Debug.Log($"[标识DBG] slotLocal=({slotLocal.x:0.0},{slotLocal.y:0.0}) z={z:0.0}° applied={cur:0.0}° scale.x={_stageMarker.localScale.x}");
#endif
            }
        }
    }

    /// <summary>递归找子节点（按名字，主人层级顺序不依赖）。</summary>
    static RectTransform FindChildRecursive(Transform root, string name)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            var c = root.GetChild(i);
            if (c.name == name) return (RectTransform)c;
            var r = FindChildRecursive(c, name);
            if (r != null) return r;
        }
        return null;
    }

    /// <summary>
    /// 槽位渲染层级反转（2026-10-23 主人「最下面的层级在最上面，现在被上面那个岛挡住了」）：
    /// 底槽（当前关）画在最上、顶槽（最晚关）画在最下 —— 当前关 ×1.35 放大后压住上方岛，而不是被压。
    /// 只调兄弟序（渲染顺序），不改位置/内容/预制体；槽位绑定、增补、缩减三个出口各调一次。
    /// 「连接点」容器（若有）永远垫在所有岛屿下层。
    /// </summary>
    void ApplySlotZOrder()
    {
        var dots = _guankaRoot != null ? _guankaRoot.Find(ConnectorRootName) : null;
        for (int i = 0; i < _slotNodes.Count; i++)
        {
            if (_slotNodes[i] == null) continue;
            _slotNodes[i].SetSiblingIndex(_slotNodes.Count - i - 1 + (dots != null ? 1 : 0));
        }
        if (dots != null) dots.SetSiblingIndex(0);
    }

    /// <summary>
    /// 槽位增补（2026-10-26 跨章连续列：刷新即拉满 MaxSlotCount=15，不再依赖瘦屏窗口装得下）：
    /// 克隆顶部槽位（岛/宝箱/编号牌结构同源）追加到窗口，返回当前槽位数。want 钳到 [4, MaxSlotCount]。
    /// 克隆槽位基准 = 上一槽基准 + 预制体节奏向上堆（不与源槽重叠）；瘦屏 Fit 会整体重写基准；
    /// 标准屏/还原路径靠这份往上排 + RestoreSlotColumnBaseY 复位。
    /// </summary>
    public int EnsureSlotCount(int want)
    {
        EnsureChestNodes();
        if (_guankaRoot == null) return _slotNodes.Count;
        want = Mathf.Clamp(want, 4, MaxSlotCount);
        while (_slotNodes.Count < want)
        {
            var src = _slotNodes[_slotNodes.Count - 1];
            var clone = Instantiate(src, _guankaRoot) as RectTransform;
            // 命名沿用「数字-数字」槽位命名规则（9-9 不是真实关号，仅防再绑定误认；列表只绑一次不重扫）
            clone.name = "9-9";
            _slotNodes.Add(clone);
            _slotChestImgs.Add(clone.Find("宝箱")?.GetComponent<Image>());
            _slotIslandImgs.Add(clone.Find("岛")?.GetComponent<Image>());
            _slotLabels.Add(clone.Find("bg/Text (Legacy)")?.GetComponent<Text>());
            _slotStage.Add(-1);
            _slotChapter.Add(-1);
            _slotSlideOffset.Add(0f);
            // 克隆源是已处理槽位：子图射线已关、CanvasGroup 已带（透明度每次刷新重算，无需再调）
            // 克隆槽位的浮动基准 = 上一槽基准 + 预制体节奏（向上堆，不再与源槽重叠）
            int prevIdx = _slotNodes.Count - 2;
            var prevBase = (prevIdx >= 0 && prevIdx < _slotFloatBasePos.Count)
                ? _slotFloatBasePos[prevIdx]
                : (Vector2)src.anchoredPosition;
            var cloneFloatBase = new Vector2(prevBase.x, prevBase.y + PrefabSlotRhythm());
            _slotFloatBasePos.Add(cloneFloatBase);
            // 基准缩放继承源槽位的「基准」而非克隆体现值 —— 源若正处于「当前关 ×1.35」放大态，
            // 克隆会把放大值当基准，之后永远偏大（RefreshChestNodes 按这里记录的基准做倍乘）。
            var srcBaseScale = _slotBaseScales.TryGetValue(src, out var sb) ? sb : src.localScale;
            clone.localScale = srcBaseScale;
            _slotBaseScales[clone] = srcBaseScale;
            // 立即摆到浮动基准位（不等下一帧 Update）
            clone.anchoredPosition = cloneFloatBase;
        }
        ApplySlotZOrder();   // 增补后重排渲染层级（底槽画在最上）
        return _slotNodes.Count;
    }

    /// <summary>预制体槽位节奏（相邻两槽基准 y 间距）；列表异常退化时用 SlotRhythm 的兜底值。</summary>
    float PrefabSlotRhythm()
    {
        if (_slotPrefabBasePos.Count >= 2)
            return Mathf.Abs(_slotPrefabBasePos[1].y - _slotPrefabBasePos[0].y);
        return 146f;
    }

    /// <summary>还原/标准屏：把克隆增补的槽位撤掉（销毁节点并从各列表剔除），窗口回到预制体 4 槽。</summary>
    public int ShrinkSlotCount(int want)
    {
        want = Mathf.Max(4, want);
        while (_slotNodes.Count > want)
        {
            int last = _slotNodes.Count - 1;
            var rt = _slotNodes[last];
            _slotNodes.RemoveAt(last);
            if (last < _slotChestImgs.Count) _slotChestImgs.RemoveAt(last);
            if (last < _slotIslandImgs.Count) _slotIslandImgs.RemoveAt(last);
            if (last < _slotLabels.Count) _slotLabels.RemoveAt(last);
            if (last < _slotFloatBasePos.Count) _slotFloatBasePos.RemoveAt(last);
            if (last < _slotPrefabBasePos.Count) _slotPrefabBasePos.RemoveAt(last);
            if (last < _slotStage.Count) _slotStage.RemoveAt(last);
            if (last < _slotChapter.Count) _slotChapter.RemoveAt(last);
            if (last < _slotSlideOffset.Count) _slotSlideOffset.RemoveAt(last);
            if (rt != null) _slotBaseScales.Remove(rt);
            if (rt != null) Destroy(rt.gameObject);
        }
        if (_currentFloatSlot >= _slotNodes.Count) _currentFloatSlot = -1;
        if (_markerCurrentSlot >= _slotNodes.Count) _markerCurrentSlot = -1;
        ApplySlotZOrder();   // 缩减后重排渲染层级（底槽画在最上）
        return _slotNodes.Count;
    }

    /// <summary>
        /// 按当前选中章刷新窗口内容。2026-10-23 主人拍板「领取制」，2026-10-29 主人拍板改「留列制」：
        /// · 【2026-10-29】已通关的关不再从列里消失：领取后灰图留在列里（列序底→顶=早→晚，
        ///   灰关天然在未打关下方）；还没打到的关一律「关闭」图；
        /// · 最新通关那格回页即灰（奖励战斗里已发，无需领取动效）；
        /// · 轮到新当前关（当前关前进了）播开启动画：从小到大+透明到出现；
        /// · 当前关 = 列里唯一浮动 + ×1.35 放大 + 头像指示的槽位。
    /// 进度真源 = 存档 clearedStages（键 "章_关卡"，0 起关号）；领取真源 = chestClaimedStages。
    /// </summary>
    void RefreshChestNodes()
    {
        // 【2026-12-20 主人拍板「关卡要换成岛屿的」】Newstage 章节横幅退役，旧「关卡」岛屿列（含宝箱列）恢复显示。
        // 踩过的坑：RefreshNewStage 与本方法都写这一组节点，RefreshAll 里 RefreshNewStage 在前、本方法在后，
        // 两个出口必须同口径（主线显示、其余模式隐藏），否则两套 UI 叠在同一个框里。
        // 只恢复显示，宝箱存档与领取逻辑原样保留。
        bool show = _selectedMode == 0;
        EnsureChestNodes();
        if (_guankaRoot == null) return;
        if (_guankaRoot.gameObject.activeSelf != show)
            _guankaRoot.gameObject.SetActive(show);
        // 视口随内容一起显隐【2026-10-24 视口扩到大显示区后，别的模式下不能再留一块吃点击的透明面】
        if (_chestScroll != null && _chestScroll.viewport != null
            && _chestScroll.viewport.gameObject.activeSelf != show)
            _chestScroll.viewport.gameObject.SetActive(show);
        if (!show) return;
        // 领取退场/开启揭示动画拥有画面时早退（揭示动画跨章切换时放行刷新，协程自己还原退出）
        if (_claimRoutine != null || (_openRevealRoutine != null && _revealChapter == _selectedChapter))
        {
            // 【2026-10-26 修「点宝箱无反应」】留一行原因日志：若这里反复出现而动效早已结束，即句柄残留被看门狗兜底
            Debug.Log($"[AdventureUI][宝箱] 刷新跳过：动效占用中（领取退场={_claimRoutine != null}，开启揭示={_openRevealRoutine != null}）");
            return;
        }

        var data = SaveSystem.Instance?.Data;
        // 【2026-10-31 B2 落地】每篇的小关总数不再是 5，而是 50/50/70/80/90/90/100/100
        // （ActProgressionDefs.StageCountOf）。「关」= 篇内小关下标（1 起），宝箱列按大关窗口铺。
        int total = ChapterSubTotal(_selectedChapter, data);
        // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】当前关 = 第一个未通关（精确查单关 key），
        // 不再用「最大通关号 + 1」推断——中断续局跳关会留下「后关已通、前关未通」的记录。
        int current = FirstUnclearedStage(_selectedChapter, total, data, _selectedDiff);   // 1 起；全通 = total+1
        _currentFloatSlot = -1;   // 浮动槽位每次刷新重算（只有当前关浮动）

        // 【2026-10-24 主人拍板「难度逐章解锁」】该章在当前难度未开启（上一章该难度没通）
        // → 关卡列全部按「未解锁」灰锁 + 整列压暗，点开始冒险在 Interaction 端统一提示。
        bool diffLocked = !ChapterRouteTable.CanEnterAtDiff(_selectedChapter, _selectedDiff, data);

        // 【2026-10-26 跨章连续列】槽位先拉满（标准屏也增补；瘦屏 Fit 再按带重排基准）
        EnsureSlotCount(MaxSlotCount);
        RebuildSlotContents(-1, data);
        // 槽位铺满 3 章后内容远高于视口：就地补滚动余量（标准屏没有 Fit 重排，全靠这里）
        RefreshChestContentSize();

        // 整列灰锁压暗（锁定时交互全关：宝箱按钮跟着 CanvasGroup.interactable 失效）
        var rootCg = _guankaRoot.GetComponent<CanvasGroup>();
        if (rootCg == null) rootCg = _guankaRoot.gameObject.AddComponent<CanvasGroup>();
        rootCg.alpha = diffLocked ? 0.55f : 1f;
        rootCg.interactable = !diffLocked;

        // 当前关标识（主人预制体「头像指示」）与滑动列表定位：
        // 【2026-10-26 跨章连续列】当前关可能是下一章的「2-1」（本章通关让位后列顶让给后章），
        // 标识优先指进行中的当前关槽（_currentFloatSlot）；指不到（本章通关/灰锁章）时
        // 回退到「本章应打的关」的槽（当前关=current 第一个未通关、灰锁=clamp 进度槽）。
        // 灰锁章标识仍显示（只有头像没有箭头）；内容比视口矮时不滚。
        int markerSlot = _currentFloatSlot;
        if (markerSlot < 0)
            markerSlot = FindSlotIndexOfChapterStage(_selectedChapter, Mathf.Clamp(current, 1, total));
#if UNITY_EDITOR
        Debug.Log($"[AdventureUI][标识] 章{_selectedChapter} 当前关{current} → 槽{markerSlot}（槽位[{string.Join(",", _slotChapter)}|{string.Join(",", _slotStage)}]）");
#endif
        UpdateStageMarker(markerSlot, diffLocked);
        ScrollChestToCurrent(markerSlot);

        // 首尾淡出：只淡最顶可见槽（列底=最早的未领关，可领宝箱不淡出；中段全亮）
        int lastVisible = -1;
        for (int i = 0; i < _slotStage.Count; i++)
            if (_slotStage[i] > 0) lastVisible = i;
        for (int slot = 0; slot < _slotNodes.Count; slot++)
        {
            if (slot >= _slotStage.Count || _slotStage[slot] <= 0) continue;
            var cg = _slotNodes[slot].GetComponent<CanvasGroup>();
            if (cg == null) cg = _slotNodes[slot].gameObject.AddComponent<CanvasGroup>();
            cg.alpha = slot == lastVisible ? ChestEdgeAlpha : 1f;
        }

        // 「轮到剧情关卡」开启动画：该章当前关前进了才播（切章/回城不播；灰锁章不播）。
        // 【2026-10-26 跨章连续列】按（章，关）找槽——列表里有后章同号关（1-3 与 2-3），
        // 只比关号会播错槽位。
        if (!diffLocked && _lastCurrentByChapter.TryGetValue(_selectedChapter, out var lastCur)
            && current > lastCur && current <= total)
        {
            int growSlot = FindSlotIndexOfChapterStage(_selectedChapter, current);
            if (growSlot >= 0) StartCoroutine(ChestCurrentGrowAnim(growSlot));
        }
        _lastCurrentByChapter[_selectedChapter] = current;

        // 【2026-10-26 主人拍板】进页「关闭→开启」揭示动效已随点宝箱领取一并废除：
        // 胜利奖励战斗里直接发，已通关的宝箱进页就是领取后图（WriteSlotContent 四态）。

        // 岛屿连接点（可见槽位两两相连；2026-10-23 主人「岛屿之间加上点连接起来」）
        RebuildSlotConnectors();
    }

    /// <summary>
    /// 重排槽位内容（【2026-11-29 全铺】从第 1 章第 1 关起铺，本章铺完接下一章，直至铺满 80 槽；
    /// 【2026-10-29 主人拍板】通关的关不再让位——灰图（领取后）留在列里、天然位于未打关下方；
    /// 各章按难度锁章；skipSlot=退场中的槽位不写内容）。
    /// 内容下移一档的槽位给 +rhythm 滑动偏移，由 Update 逐帧衰减实现补位滑动。
    /// 进度真源 = 存档 clearedStages（键 "章_关卡"，0 起关号）；领取真源 = chestClaimedStages。
    /// </summary>
    void RebuildSlotContents(int skipSlot, SaveData data)
    {
        var oldStage = new int[_slotNodes.Count];
        var oldChapter = new int[_slotNodes.Count];
        for (int i = 0; i < _slotNodes.Count; i++)
        {
            oldStage[i] = i < _slotStage.Count ? _slotStage[i] : -1;
            oldChapter[i] = i < _slotChapter.Count ? _slotChapter[i] : -1;
        }

        float rhythm = SlotRhythm();
        // 【2026-11-29 主人拍板「从第一关到第 80 关都有」】铺列固定从第 1 章第 1 关起，
        // 一路铺到末章末关，与选中章无关（选中章只决定详情/高亮/滚动落点）。
        // 8 章 × 每章 10 关 = 80 槽，全局关号 1~80 全在列里，可向上滑回第一章。
        int lastChapter = Mathf.Min(ChestSpanChapters, ChestRouteMaxChapter);
        int curCh = 1;
        int curTotal = ChapterSubTotal(curCh, data);
        int curStage = 0;
        int currentSlot = -1;
        for (int slot = 0; slot < _slotNodes.Count; slot++)
        {
            // 找下一个入槽的关（本篇铺完接下一章；章超出范围 → 槽位隐藏）
            int sCh = -1, sStage = -1, sCur = 0;
            int sTotal = 0;
            bool sLocked = true;
            while (curCh <= lastChapter)
            {
                if (curStage >= curTotal)
                {
                    curCh++;
                    curStage = 0;
                    curTotal = ChapterSubTotal(curCh, data);
                    continue;
                }
                // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】当前关 = 第一个未通关（精确查单关），
                // 不再用 max+1 推断；「是否已通关」在 WriteSlotContent 内按单关 key 判定。
                int chCur = FirstUnclearedStage(curCh, curTotal, data, _selectedDiff);
                bool chLocked = !ChapterRouteTable.CanEnterAtDiff(curCh, _selectedDiff, data);
                // 【2026-10-29 主人拍板】已通关/已领取的关一律照常入槽（变灰留在列里），不再 skip 让位
                sCh = curCh; sStage = curStage + 1; sCur = chCur; sLocked = chLocked; sTotal = curTotal;
                curStage++;
                break;
            }
            if (slot < _slotStage.Count) _slotStage[slot] = sStage;
            if (slot < _slotChapter.Count) _slotChapter[slot] = sCh;
            if (slot == skipSlot) continue;   // 退场中的槽位不动（收尾刷新再写新内容）

            if (sStage < 0)
            {
                var go0 = _slotNodes[slot].gameObject;
                if (go0.activeSelf) go0.SetActive(false);
                if (slot < _slotSlideOffset.Count) _slotSlideOffset[slot] = 0f;
                continue;
            }
            if (!_slotNodes[slot].gameObject.activeSelf)
                _slotNodes[slot].gameObject.SetActive(true);
            WriteSlotContent(slot, sCh, sStage, sCur, sLocked, data);
            // 【2026-11-29 全铺补丁】当前关浮动/头像标示只认选中章。原「列里最早命中」在
            // 1~80 全铺后会命中第 1 章的当前关（8 章各有一个 current），导致头像与滚动落点
            // 永远停在第 1 章、切章也回不去选中章。
            if (sCh == _selectedChapter && !sLocked && sStage == sCur && sStage <= sTotal && currentSlot < 0)
                currentSlot = slot;
            // 内容下移一档（新关来自更上面的旧槽，跨章按章号比）→ +rhythm 偏移；内容上移/新出现直接就位
            if (slot < _slotSlideOffset.Count)
            {
                bool movedDown = oldStage[slot] >= 0 && oldChapter[slot] >= 0
                    && (sCh > oldChapter[slot] || (sCh == oldChapter[slot] && sStage > oldStage[slot]));
                _slotSlideOffset[slot] = movedDown ? rhythm : 0f;
            }
        }
        _currentFloatSlot = currentSlot;
    }

    /// <summary>写单个槽位的显示内容（四态图/缩放/岛/编号；边沿淡出与滑动偏移不在此）。
    /// 【2026-10-26 跨章连续列】章/关/进度全部按槽位自己的章算（chCur/chLocked 由游标逐章取）。
    /// 【2026-10-24 主人拍板「难度逐章解锁」】chLocked=true 时一律按「未解锁」图显示。
    /// 【2026-10-29 修「1-1 未通 1-2 已标领取后」】签名去掉 chMaxCleared、改传 data：
    /// 「是否已通关」精确查单关 key（HasStageCleared），不再用最大通关号推断。</summary>
    void WriteSlotContent(int slot, int chapter, int stage, int chCurrent, bool chLocked, SaveData data)
    {
        // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】精确判单关：中断续局跳关会留下
        // 「后关已通、前关未通」的记录（clearedStages 只有 1_1 没有 1_0），
        // 旧写法 stage <= chMaxCleared 会把 1-1 误判已通 → 显示领取后灰图。
        bool isCleared = !chLocked && data != null && data.HasStageClearedAtDiff(chapter, stage - 1, _selectedDiff);
        // 【2026-11-29 全铺补丁】×1.35 放大只给选中章的当前关。全铺 8 章后每章各有一个
        // FirstUnclearedStage，若不按章收窄会同时出现 8 个放大槽（原来只铺 3 章最多 3 个）。
        bool isCurrent = !chLocked && chapter == _selectedChapter && stage == chCurrent;

        // 换图（【2026-10-29 主人拍板「打过一次后关卡变灰往下移，上面的从锁定变关闭」】）：
        // 胜利奖励已在战斗结果界面直接发放，冒险页不走「点宝箱领取」——
        // · 已通关 → 领取后灰图（不可点，留在列里、位于未打关卡下方）；
        // · 当前关与还没打到的关 → 一律「关闭」图；「未解锁」图只留给难度未开启的灰锁章。
        //   当前关另有整槽 ×1.35 放大 + 浮动 + 头像指示，与上方关闭关区分。
        string[] paths = ChestPathsForStage(chapter, stage);
        int state = chLocked ? ChestStateLocked : (isCleared ? ChestStateClaimed : ChestStateClosed);
        var sp = LoadChestSprite(paths[state]);
        var chestImg = _slotChestImgs[slot];
        if (chestImg != null)
        {
            if (sp != null)
            {
                chestImg.sprite = sp;
                chestImg.color = Color.white;
            }
            else
            {
                // 不兜底：素材缺失要被看见（铁律 15）
                chestImg.color = new Color(1f, 1f, 1f, 0.15f);
                Debug.LogError($"[AdventureUI] 宝箱图缺失：{paths[state]}");
            }
            // 点击领奖已废除（奖励战斗里直接发）：射线一律关掉（不挡翻章手势）
            SetChestClaimable(slot, false);
        }

        // 当前关整槽放大（基准 ×1.35），非当前关恢复基准
        var slotRt = _slotNodes[slot];
        if (!_slotBaseScales.TryGetValue(slotRt, out var baseScale))
        {
            baseScale = slotRt.localScale;
            _slotBaseScales[slotRt] = baseScale;
        }
        slotRt.localScale = isCurrent ? baseScale * SlotCurrentScale : baseScale;

        // 岛：岛1/2/3 按「章」轮换（2026-10-26 主人拍板：1 章全用岛1、2 章全用岛2、3 章全用岛3，
        // 4 章起回到岛1 循环；不再按关号轮换）
        var islandImg = _slotIslandImgs[slot];
        if (islandImg != null)
        {
            var islandSp = LoadChestSprite(IslandPaths[(chapter - 1) % IslandPaths.Length]);
            if (islandSp != null) islandImg.sprite = islandSp;
        }

        // 编号（2026-11-29 主人拍板：全局连续关号，第2章首关=11；同日再拍板「改成第1关 第2关，
        // 不要只有个数」→ 牌面加「第/关」字样，关号数值仍走 GlobalStageNumber 唯一出口）
        var lbl = _slotLabels[slot];
        if (lbl != null)
        {
            // 溢出展开防折行（只动文字展示属性，不动牌面排版）
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            lbl.text = $"第{ActProgressionDefs.GlobalStageNumber(chapter, stage - 1)}关";
        }
    }

    /// <summary>按（章,关）找槽位下标；找不到返回 -1。</summary>
    int FindSlotIndexOfChapterStage(int chapter, int stage)
    {
        for (int i = 0; i < _slotStage.Count && i < _slotChapter.Count; i++)
            if (_slotChapter[i] == chapter && _slotStage[i] == stage) return i;
        return -1;
    }

    /// <summary>
    /// 滑动内容高度就地补齐（2026-10-26 跨章连续列）：槽位铺满 3 章后列高远超视口，
    /// 内容不拉高 ScrollRect 没有滚动余量（1-5 之上滚不到 2-1）。只在内容需要变高时补；
    /// 内容向下长高 → 内容中心下移一半增量，槽位是内容子节点（Update 按基准摆位），浮动基准同步补偿画面不动。
    /// 瘦屏 Fit 重排后 span 与已设内容高一致 → 本方法空跑不干扰；标准屏没有 Fit，全靠这里撑出。
    /// </summary>
    void RefreshChestContentSize()
    {
        if (_chestScroll == null) return;
        var content = _chestScroll.content;
        var viewport = _chestScroll.viewport;
        if (content == null || viewport == null) return;
        float viewH = viewport.rect.height;
        if (viewH <= 1f) return;
        float contentH = Mathf.Max(viewH, SlotColumnSpan());
        float oldH = content.rect.height;
        if (contentH <= oldH + 0.5f) return;
        content.sizeDelta = new Vector2(content.sizeDelta.x, contentH - viewH);
        float half = (contentH - oldH) * 0.5f;
        for (int i = 0; i < _slotFloatBasePos.Count; i++)
            _slotFloatBasePos[i] = new Vector2(_slotFloatBasePos[i].x, _slotFloatBasePos[i].y + half);
    }

    /// <summary>该篇的小关总数（B2 后 50/50/70/80/90/90/100/100；存档取不到时按表算）。</summary>
    static int ChapterSubTotal(int chapter, SaveData data)
    {
        if (data != null) return data.ChapterSubTotal(chapter);
        return ActProgressionDefs.StageCountOf(Mathf.Clamp(chapter, 1, ActProgressionDefs.ActCount));
    }

    /// <summary>按（章,节序）取三态图路径（2026-10-24 从 WriteSlotContent 抽出：动效切图与刷新共用一个出口）。
    /// 【路线 B】每章 10 关：关 3/8 精英→银箱，关 5 小 Boss / 关 10 大 Boss→金箱，其余木箱（旧「第 3 节银、末节金，节数按章 5/8/10」口径退役）。</summary>
    static string[] ChestPathsForStage(int chapter, int stage)
    {
        int subs = GameConfig.StagesPerGrandOf(chapter);
        int s = ((stage - 1) % subs + subs) % subs + 1;   // 1-based 关号，越界（裂隙等）取模归一化保留
        int idx = s - 1;                                  // 真源吃 0-based
        // 【路线 B】档位判据收敛到关型真源（路径表不动）
        return ActProgressionDefs.BossKindOfStage(idx) != 0 ? ChestGoldPaths
             : ActProgressionDefs.TypeOfStage(idx) == StageType.Elite ? ChestSilverPaths
             : ChestWoodPaths;
    }

    /// <summary>该章已通关的最大小关号（1 起；一关没通返回 0）。真源 clearedStages，只读不写。
    /// 【2026-10-29 起「这一关打过没有 / 当前关是哪关」一律走 FirstUnclearedStage / SaveData.HasStageCleared
    /// 精确查单关——中断续局跳关会留下「后关已通、前关未通」的记录，max 口径会把没打的关误判已通。
    /// 本方法仅保留用于统计/日志类场景，禁止再用于推断「前面的关都通了」】。</summary>
    int GetMaxClearedStage(int chapter)
    {
        var cleared = SaveSystem.Instance?.Data?.clearedStages;
        if (cleared == null || cleared.Count == 0) return 0;
        int max = 0;
        string prefix = chapter + "_";
        int total = ChapterSubTotal(chapter, SaveSystem.Instance?.Data);
        foreach (var key in cleared)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (int.TryParse(key.Substring(prefix.Length), out int stage0)
                && stage0 >= 0 && stage0 < total)
                max = Mathf.Max(max, stage0 + 1);
        }
        return max;
    }

    /// <summary>本章第一个未通关的小关号（1 起；全通返回 total+1）。
    /// 【2026-10-29 修「1-1 未通 1-2 已标领取后」】当前关/下一关一律用本方法（精确查单关 key），
    /// 不再用「最大通关号 + 1」推断——中断续局跳关会产生「后关已通、前关未通」的记录，
    /// max 口径会跳过没打的关。与终章追查 FinaleDefs「第一个未通关」、BattleManager.FirstUnclearedStageIndex0 同口径。
    /// 【2026-11-05 难度隔离】difficulty &gt; 0 查该难度自己的真源，普通(≤0)仍查 clearedStages——
    /// 困难/噩梦页面的「当前关」不能被普通进度顶替。
    /// </summary>
    int FirstUnclearedStage(int chapter, int total, SaveData data, int difficulty)
    {
        for (int s0 = 0; s0 < total; s0++)
            if (data == null || !data.HasStageClearedAtDiff(chapter, s0, difficulty)) return s0 + 1;
        return total + 1;
    }

    // ────────────────────────────────────────────────────
    // 槽位浮动 + 补位滑动（Update 集中驱动）
    // 浮动：整槽位围绕基准 y 做小幅正弦，仅 _currentFloatSlot（当前关）浮动；
    // 滑动：_slotSlideOffset（补位偏移）逐帧指数衰减，叠加在基准上实现「上面的槽位滑下来补位」。
    // ────────────────────────────────────────────────────
    void Update()
    {
        if (_guankaRoot == null || !_guankaRoot.gameObject.activeInHierarchy) return;
        WatchdogChestAnims();   // 【2026-10-26】动效句柄超时自愈，防「点宝箱无反应」死锁
        float t = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < _slotNodes.Count && i < _slotFloatBasePos.Count; i++)
        {
            var rt = _slotNodes[i];
            if (rt == null) continue;
            // 补位滑动偏移衰减（指数缓出，≈0.35s 收敛）
            if (i < _slotSlideOffset.Count && _slotSlideOffset[i] != 0f)
            {
                var off = _slotSlideOffset[i];
                off -= off * Mathf.Min(1f, dt * 9f);
                if (Mathf.Abs(off) < 0.5f) off = 0f;
                _slotSlideOffset[i] = off;
            }
            float slide = i < _slotSlideOffset.Count ? _slotSlideOffset[i] : 0f;
            float target = _slotFloatBasePos[i].y + slide
                + (i == _currentFloatSlot ? Mathf.Sin(t * SlotFloatSpeed + i * 1.57f) * SlotFloatAmp : 0f);
            var p = rt.anchoredPosition;
            if (!Mathf.Approximately(p.y, target))
            {
                p.y = target;
                rt.anchoredPosition = p;
            }
        }
        // 当前关标识钳边跟随（槽位位置写入之后算，含浮动/补位滑动；随滚动实时贴/钳边）
        UpdateStageMarkerFollow();
    }

    /// <summary>
    /// 【2026-10-26 修「点宝箱无反应」】动效看门狗：揭示/领取退场协程若被异常、页面隐藏等路径
    /// 半途杀死，句柄残留非空会同时挡死刷新(636)与点击(OnClickChestClaim)且本页内永不自愈。
    /// 这里按「动效总时长 + 余量」判定超时，强制清标志并全量刷新（可点射线由 WriteSlotContent 重写）。
    /// </summary>
    void WatchdogChestAnims()
    {
        float now = Time.unscaledTime;
        if (_openRevealRoutine != null
            && now - _revealStartedAt > RevealShakeDur + RevealPopDur + 0.5f)
        {
            Debug.LogWarning("[AdventureUI][宝箱] 开启揭示超时未收尾（协程被杀？），看门狗强制放行并刷新");
            _openRevealRoutine = null;
            _revealStartedAt = -1f;
            RefreshChestNodes();
            return;
        }
        if (_claimRoutine != null
            && now - _claimStartedAt > BranchGrayHoldDur + BranchExitDur + 1.5f)
        {
            Debug.LogWarning("[AdventureUI][宝箱] 领取退场超时未收尾（协程被杀？），看门狗强制刷新");
            _claimRoutine = null;
            _claimStartedAt = -1f;
            RefreshChestNodes();
        }
    }

    // ────────────────────────────────────────────────────
    // 瘦屏槽位列拉伸（AdventureUI.Fit.FitMainColumnStretch 调用；主人 2026-10-23
    // 「右边列表手机拉长时要跟着拉长，别跟下面关卡信息有大空隙」）
    // 病根：槽位全 center 单点锚，瘦屏时整列随屏幕中心漂移，而 DetailPanel 沉底不动，
    //       列底与详情面板之间空隙随屏高越拉越大。
    // 治法：Fit 解析出「关卡容器帧」的目标 y 后写进 _slotFloatBasePos（浮动基准），
    //       Update 每帧从这里摆位 —— 不绕过浮动动画，浮动照常围绕新基准做正弦。
    // ────────────────────────────────────────────────────

    /// <summary>槽位列预制体基准 y（绑定时的 anchoredPosition，升序底→顶；拉伸插值节奏与还原都用它）。</summary>
    public IReadOnlyList<Vector2> SlotPrefabBasePos => _slotPrefabBasePos;

    /// <summary>
    /// 瘦屏重排：按 ysLocal（关卡容器帧 y，升序对应槽位）改写槽位浮动基准，x 不动。
    /// 标准屏 / 关掉瘦屏适配走 RestoreSlotColumnBaseY 还原预制体值。
    /// </summary>
    public void ApplySlotColumnStretchY(IReadOnlyList<float> ysLocal)
    {
        if (ysLocal == null) return;
        for (int i = 0; i < _slotFloatBasePos.Count && i < ysLocal.Count; i++)
        {
            var p = _slotFloatBasePos[i];
            p.y = ysLocal[i];
            _slotFloatBasePos[i] = p;
        }
    }

    /// <summary>还原槽位浮动基准（标准屏 / 关掉瘦屏适配时调；下一帧 Update 生效）。
    /// 【2026-10-26 跨章连续列】预制体底账只有 4 槽（克隆不再追加底账），多出的克隆槽
    /// 按预制体节奏向上堆恢复，否则克隆槽基准残留在 Fit 帧上、与还原后的 4 槽错位重叠。</summary>
    public void RestoreSlotColumnBaseY()
    {
        int prefabCount = _slotPrefabBasePos.Count;
        if (prefabCount == 0) return;
        var top = _slotPrefabBasePos[prefabCount - 1];
        float rhythm = PrefabSlotRhythm();
        for (int i = 0; i < _slotFloatBasePos.Count; i++)
            _slotFloatBasePos[i] = i < prefabCount
                ? _slotPrefabBasePos[i]
                : new Vector2(top.x, top.y + (i - prefabCount + 1) * rhythm);
    }

    // ────────────────────────────────────────────────────
    // 「获得奖励」弹窗消费（2026-10-22 新增；2026-10-24 主人拍板改造：
    //   进页不再自动弹，改为玩家点击宝箱时按关取用 AdventureRewardNotice.Take；
    //   Boss 关（金箱）首通 +3 钻并入同一张弹窗一起发）
    // ────────────────────────────────────────────────────

    /// <summary>
    /// 按单关掉落构建「获得奖励」条目（口径与旧进页自动弹一致：金币 ≥2 才上格、
    /// 天赋石/强化材料、装备逐件列）；bossDiamond=true 追加「钻石 ×3」一条。
    /// </summary>
    List<RewardPopupUI.Entry> BuildChestRewardEntries(AdventureRewardNotice.StageClear n, bool bossDiamond)
    {
        var entries = new List<RewardPopupUI.Entry>();
        if (n != null)
        {
            // 金币 ≥2 才上格（与结算同口径：1 个金币视为没获得）
            if (n.gold >= 2)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_gold"), $"金币 ×{n.gold}"));
            if (n.talent > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_talent_stone"), $"天赋石 ×{n.talent}"));
            if (n.mats > 0)
                entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_decompose_mat"), $"强化材料 ×{n.mats}"));
            // 【2026-12-27 主人拍板「装备和道具只有通关后掉落，在获得奖励界面显示」】本关洗练石（按稀有档展示）
            if (n.enchantStones > 0)
            {
                var stoneEntry = new RewardPopupUI.Entry(CommonIconSprites.Load("icon_weapon_enhance"), $"洗练石 ×{n.enchantStones}");
                stoneEntry.nameColor = RarityPalette.Get(Rarity.Rare);
                entries.Add(stoneEntry);
            }
            for (int i = 0; i < n.equips.Count; i++)
            {
                var g = n.equips[i];
                if (g == null) continue;
                entries.Add(new RewardPopupUI.Entry(
                    g.icon,
                    string.IsNullOrEmpty(g.name) ? "装备 ×1" : $"{g.name} ×1"));
            }
        }
        // 首通钻只有 Boss 关给（2026-10-24 主人拍板：每关首通 +3 钻口径废除，并入 Boss 金箱弹窗）
        if (bossDiamond)
            entries.Add(new RewardPopupUI.Entry(CommonIconSprites.Load("icon_diamond_blue"), $"钻石 ×{ChestClaimDiamond}"));
        return entries;
    }

    // ────────────────────────────────────────────────────
    // 宝箱领取 lifecycle（2026-10-23 主人拍板：通关未领=开启图可点；领取完变灰停一拍→下移消失、
    // 上面槽位补位滑动；轮到新当前关=从小到大开启）
    // ────────────────────────────────────────────────────

    /// <summary>进页清残留领取/揭示动画标志（页面 SetActive(false) 会杀协程，标志不清刷新会永远早退）。ShowPage 调。</summary>
    public void ClearStaleClaimAnim()
    {
        _claimRoutine = null;
        _openRevealRoutine = null;
        _revealPlayedThisVisit = false;
        _claimStartedAt = -1f;    // 【2026-10-26】看门狗时间戳一并复位
        _revealStartedAt = -1f;
    }

    /// <summary>槽位节奏（相邻基准间距）：Fit 拉伸后取当前基准间距，否则取预制体间距。</summary>
    float SlotRhythm()
    {
        if (_slotFloatBasePos.Count >= 2) return Mathf.Abs(_slotFloatBasePos[1].y - _slotFloatBasePos[0].y);
        if (_slotPrefabBasePos.Count >= 2) return Mathf.Abs(_slotPrefabBasePos[1].y - _slotPrefabBasePos[0].y);
        return 146f;
    }

    /// <summary>
    /// 开/关某槽宝箱的点击领奖（Button；on 只管挂/摘点击，射线恒开）。
    /// 【2026-10-26 修「列表手动滑不了」】点领奖废除后宝箱图是列表里唯一的射线面，
    /// 射线一关 ScrollRect 就收不到拖动事件 → 列表滑不动。故射线常开：
    /// 拖动事件向上冒泡给 ScrollRect 正常滚列表；点击无 Button 监听无效果，也不挡翻章（翻章手势不在本列表内）。
    /// </summary>
    void SetChestClaimable(int slot, bool on)
    {
        if (slot < 0 || slot >= _slotChestImgs.Count) return;
        var chestImg = _slotChestImgs[slot];
        if (chestImg == null) return;
        chestImg.raycastTarget = true;   // 恒开：列表拖动滚动的唯一射线面（见上注释）
        var btn = chestImg.GetComponent<Button>();
        if (on)
        {
            if (btn == null)
            {
                btn = chestImg.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;   // 灰/亮全由刷新控制
            }
            btn.onClick.RemoveAllListeners();
            int captured = slot;   // 按值捕获槽位号
            btn.onClick.AddListener(() => OnClickChestClaim(captured));
        }
        else if (btn != null)
        {
            btn.onClick.RemoveAllListeners();
        }
    }

    /// <summary>
    /// 点宝箱领奖（2026-10-24 主人拍板改造）：
    /// · 该关有待领掉落（AdventureRewardNotice.Take）→ 弹「获得奖励」弹窗（单关内容）；
    /// · Boss 关（金箱）首通 +3 钻并入同一张弹窗一起发；普通关不再发钻；
    /// · 发放后标记已领（防重复发奖）→ 变灰停一拍 → 下滑淡出消失（补位滑动）。
    /// </summary>
    void OnClickChestClaim(int slot)
    {
        // 【2026-10-26 修「点宝箱无反应」】每个早退分支都落一行原因日志，报问题时一眼定位卡在哪
        if (_claimRoutine != null || _openRevealRoutine != null)
        {
            Debug.Log($"[AdventureUI][宝箱] 点击忽略：动效占用中（领取退场={_claimRoutine != null}，开启揭示={_openRevealRoutine != null}，槽{slot}）");
            return;
        }
        if (slot < 0 || slot >= _slotStage.Count || _slotStage[slot] <= 0)
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：槽位上没有关卡（槽{slot}，stage={(slot >= 0 && slot < _slotStage.Count ? _slotStage[slot] : -1)}）");
            return;
        }
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogWarning("[AdventureUI][宝箱] 点击忽略：存档未就绪");
            return;
        }
        // 【2026-10-26 跨章连续列】按「槽位自己的章」取关，不再全列当 _selectedChapter
        int slotCh = slot < _slotChapter.Count ? _slotChapter[slot] : -1;
        if (slotCh <= 0)
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：槽位章号异常（槽{slot}，chapter={slotCh}）");
            return;
        }
        int stage1 = _slotStage[slot];   // 1 起关号
        // 【2026-10-29 修「1-1 未通 1-2 已标领取后」】精确判单关，不再用最大通关号推断
        //（该点击路径当前射线已关、属领取制退役代码，口径仍修一致防将来复用复发）。
        bool cleared = data.HasStageClearedAtDiff(slotCh, stage1 - 1, _selectedDiff);
        if (!cleared || data.IsChestClaimed(slotCh, stage1 - 1))
        {
            Debug.LogWarning($"[AdventureUI][宝箱] 点击忽略：章{slotCh} 关{stage1} 未通关或已领（已领={data.IsChestClaimed(slotCh, stage1 - 1)}）");
            return;
        }
        Debug.Log($"[AdventureUI][宝箱] 领取：章{slotCh} 关{stage1}（槽{slot}）");

        if (!data.MarkChestClaimed(slotCh, stage1 - 1)) return;   // 防重复发奖
        // 先标记再取/发：保证只发一次；Take 返回 null = 该关没有记录（重复通关补领），不弹窗直接退场
        var notice = AdventureRewardNotice.Take(slotCh, stage1 - 1);
        // 【路线 B】Boss 箱 = 关5小boss / 关10大boss（真源 BossKindOfStage）
        bool isBossChest = ActProgressionDefs.BossKindOfStage(stage1 - 1) != 0;
        var entries = BuildChestRewardEntries(notice, bossDiamond: isBossChest);
        if (isBossChest)
        {
            // 【2026-12-28 主人拍板「不用弹两个」】钻石已在下方 entries 里展示，静默入账避免 toast 与弹窗重叠
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, ChestClaimDiamond, save: false, notify: false);
        }
        if (entries.Count > 0)
        {
            // 【2026-10-31 结算双倍】有本关金币可翻时，弹窗上多一颗「看广告 · 金币×2」
            //（每日 3 次，走 SettleDoubleAd；不满足条件就退回原弹窗，界面零变化）。
            long doubleGold = notice != null ? notice.gold : 0;
            if (SettleDoubleAd.CanOffer(doubleGold))
                RewardPopupUI.Show(entries, onResult => SettleDoubleAd.Request(doubleGold, onResult));
            else
                RewardPopupUI.Show(entries);
        }
        SaveSystem.Instance?.Save();

        _claimRoutine = StartCoroutine(ChestClaimExitAnim(slot));
        _claimStartedAt = Time.unscaledTime;
    }

    /// <summary>
    /// 领取退场两段式：先变灰停一拍（看得清「已领取」）→ 自己下滑淡出 + 上面槽位重排补位滑动
    /// → 收尾全量刷新（新内容铺进空槽、边沿淡出/徽章/浮动槽位重算）。
    /// </summary>
    System.Collections.IEnumerator ChestClaimExitAnim(int slot)
    {
        var rt = _slotNodes[slot];
        var chestImg = slot < _slotChestImgs.Count ? _slotChestImgs[slot] : null;
        var cg = rt != null ? rt.GetComponent<CanvasGroup>() : null;
        float alpha0 = cg != null ? cg.alpha : 1f;

        // 段一：变灰停一拍（原地不动，点击关掉）
        SetChestClaimable(slot, false);
        if (chestImg != null) chestImg.color = ChestClearedTint;
        yield return new WaitForSecondsRealtime(BranchGrayHoldDur);

        // 段二：自己下滑淡出（改浮动基准走 Update，不硬写 anchoredPosition 不打架）；
        // 同时上面槽位重排（内容下移一档 + 滑动偏移）
        var data = SaveSystem.Instance?.Data;
        RebuildSlotContents(slot, data);
        float exitFrom = slot < _slotFloatBasePos.Count ? _slotFloatBasePos[slot].y : 0f;
        float t = 0f;
        while (t < BranchExitDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / BranchExitDur);
            float e = k * k;   // 越走越快，像被收走
            if (slot < _slotFloatBasePos.Count)
            {
                var fb = _slotFloatBasePos[slot];
                fb.y = exitFrom - BranchExitSlide * e;
                _slotFloatBasePos[slot] = fb;
            }
            if (cg != null) cg.alpha = alpha0 * (1f - e);
            yield return null;
        }
        if (rt != null) rt.gameObject.SetActive(false);
        if (cg != null) cg.alpha = 1f;
        if (slot < _slotFloatBasePos.Count)   // 基准复位（Fit/还原不受退场残影影响）
        {
            var fb = _slotFloatBasePos[slot];
            fb.y = exitFrom;
            _slotFloatBasePos[slot] = fb;
        }

        _claimRoutine = null;
        _claimStartedAt = -1f;
        RefreshChestNodes();
    }

    /// <summary>
    /// 刚通关那格宝箱的「关闭→开启」揭示（2026-10-24 主人拍板）：
    /// 关闭图 → 左右快速晃 + 慢慢缩小（约 2 秒）→ 猛地放大（过冲）峰值切开启图 → 回基准大小
    /// → 收尾才开射线可点领奖。只动「宝箱」子图 scale/rotation/sprite，不碰槽位根
    /// （槽位根由 Update 浮动系统每帧驱动，动根必打架）。玩家切章则协程立即还原退出。
    /// </summary>
    System.Collections.IEnumerator ChestOpenRevealAnim(int slot)
    {
        _revealChapter = _selectedChapter;
        var chestImg = slot >= 0 && slot < _slotChestImgs.Count ? _slotChestImgs[slot] : null;
        var rt = slot >= 0 && slot < _slotNodes.Count ? _slotNodes[slot] : null;
        if (chestImg == null || rt == null)
        {
            _openRevealRoutine = null;
            yield break;
        }
        var tr = chestImg.transform;
        int stage1 = slot < _slotStage.Count ? _slotStage[slot] : -1;
        int chSlot = slot < _slotChapter.Count ? _slotChapter[slot] : -1;
        string[] paths = stage1 > 0 && chSlot > 0 ? ChestPathsForStage(chSlot, stage1) : null;
        var closedSp = paths != null ? LoadChestSprite(paths[ChestStateClosed]) : null;
        var openSp = paths != null ? LoadChestSprite(paths[ChestStateOpen]) : null;
        if (closedSp == null || openSp == null)
        {
            // 素材缺失要被看见（不兜底，铁律 15）：LogError 后按开启图定场，可点交还玩家
            Debug.LogError($"[AdventureUI] 宝箱开启动效素材缺失：{paths?[ChestStateClosed]} / {paths?[ChestStateOpen]}");
            if (openSp != null) chestImg.sprite = openSp;
            SetChestClaimable(slot, true);
            _openRevealRoutine = null;
            yield break;
        }

        // 基准缓存（宝箱子图自身，动画结束/被打断全还原）
        Vector3 baseScale = tr.localScale;
        Quaternion baseRot = tr.localRotation;
        SetChestClaimable(slot, false);   // 动效全程不可点
        chestImg.sprite = closedSp;       // 从关闭图起跳

        // 段一：左右快速晃 + 慢慢缩小
        float t = 0f;
        while (t < RevealShakeDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            if (_selectedChapter != _revealChapter)
            {
                tr.localScale = baseScale; tr.localRotation = baseRot;
                _openRevealRoutine = null;
                yield break;
            }
            float k = Mathf.Clamp01(t / RevealShakeDur);
            tr.localRotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * RevealShakeSpeed) * RevealShakeAmp);
            tr.localScale = baseScale * Mathf.Lerp(1f, RevealShrinkTo, k);
            yield return null;
        }

        // 段二：猛地放大（过冲再回落），峰值处切成开启图
        t = 0f;
        bool swapped = false;
        while (t < RevealPopDur && rt != null)
        {
            t += Time.unscaledDeltaTime;
            if (_selectedChapter != _revealChapter)
            {
                tr.localScale = baseScale; tr.localRotation = baseRot;
                _openRevealRoutine = null;
                yield break;
            }
            float k = Mathf.Clamp01(t / RevealPopDur);
            if (!swapped && k >= 0.5f)
            {
                swapped = true;
                chestImg.sprite = openSp;
            }
            tr.localScale = baseScale * Mathf.Lerp(RevealShrinkTo, RevealPopOver, EaseOutBack(k));
            tr.localRotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 30f) * 2f);
            yield return null;
        }
        tr.localScale = baseScale;
        tr.localRotation = baseRot;
        chestImg.sprite = openSp;

        // 收尾：最新通关未领 = 开启图可点（与 WriteSlotContent 口径一致）
        SetChestClaimable(slot, true);
        _openRevealRoutine = null;
        _revealStartedAt = -1f;
        Debug.Log($"[AdventureUI][宝箱] 开启揭示完成：槽{slot} 已可点领取");
    }

    /// <summary>
    /// 轮到新当前关的开启动画：整槽从小到大（ease-out-back 微冲过头）+ 透明到出现。
    /// 【2026-10-23 主人「宝箱上面不用要那个感叹号 只有剧情关才有」】主线槽位不再挂「可打」徽章
    /// （支线岛剧情节点的「可接」徽章保留，见 BranchIslands）。
    /// </summary>
    System.Collections.IEnumerator ChestCurrentGrowAnim(int slot)
    {
        var rt = _slotNodes[slot];
        if (rt == null) yield break;
        var cg = rt.GetComponent<CanvasGroup>();
        if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
        var baseScale = _slotBaseScales.TryGetValue(rt, out var bs) ? bs : rt.localScale;
        float alpha1 = cg.alpha;   // 刷新刚写过边沿淡出，以它为终点

        float t = 0f;
        while (t < BranchGrowDur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / BranchGrowDur);
            rt.localScale = baseScale * SlotCurrentScale * Mathf.Lerp(BranchGrowFromScale, 1f, EaseOutBack(k));
            cg.alpha = alpha1 * Mathf.Clamp01(k * 1.6f);   // 前 60% 走完透明→出现
            yield return null;
        }
        rt.localScale = baseScale * SlotCurrentScale;
        cg.alpha = alpha1;
    }

    /// <summary>ease-out-back：终点前轻微冲过头再回落，给「长出来」一点弹性。</summary>
    static float EaseOutBack(float k)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float x = k - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }
}
