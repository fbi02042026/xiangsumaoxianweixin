using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// 槽位工厂与查找工具：底部技能槽 / 装备槽的运行时构建，以及按名字找节点的通用方法。
/// BattleUI 的 partial 分部，与 BattleUI.cs 同属一个类，成员签名保持原名。
/// </summary>
public partial class BattleUI : MonoBehaviour
{
    // ============================================================
    // 新底部布局：skill（4 主动技槽） / zhuangbei（5 装备快捷槽）
    // 临时 UI 上没挂任何项目脚本，这里纯按节点顺序建视图对象并缓存。
    // ============================================================

    void BindBottomQuickSlots()
    {
        Transform backpack = FindDeepChildIgnoreCase(transform, "BackpackPanel");
        if (skillSlotRoot == null)
        {
            // 新预制体：4 个主动技槽挂在 BackpackPanel/SkillBar（旧预制体叫 skill）。
            // 坑：MercSlot1 / MercSlot2 下还残留两个同名的空 "skill" 节点，
            // 深度优先查找会先命中它们（子节点 0 个）导致技能槽全绑不上。
            // 所以先找 SkillBar，并且只认「真的有子节点」的容器。
            skillSlotRoot = PickSlotContainer(
                (backpack != null ? FindDeepChildIgnoreCase(backpack, "SkillBar") : null)
                    ?? FindDeepChildIgnoreCase(transform, "SkillBar"),
                (backpack != null ? FindDeepChildIgnoreCase(backpack, "skill") : null)
                    ?? FindDeepChildIgnoreCase(transform, "skill"));
        }
        if (equipSlotRoot == null)
        {
            Transform raw = (backpack != null ? FindDeepChildIgnoreCase(backpack, "zhuangbei") : null)
                            ?? FindDeepChildIgnoreCase(transform, "zhuangbei");
            // 新预制体把装备槽又包了一层 bg，真正槽位在下一级，这里下探到槽位层
            equipSlotRoot = ResolveEquipSlotContainer(raw);
        }

        // SkillBar 链路（BackpackPanel -> SkillBar）里任何一级被关掉，
        // 表现就是「战斗中技能不见了」，连带挂在链路上的说明文字（如「战斗中无法调整」）也不显示。
        // 这里在绑定前统一拉活，不动 prefab。
        EnsureVisibleUpwards(backpack);
        EnsureVisibleUpwards(skillSlotRoot);

        BindRunSkillSlots();
        // 【2026-12-12 主人拍板「羁绊队伍的技能主动被动都加载」】技能槽绑完立刻建羁绊技两槽：
        // 被动槽（整格可点开羁绊说明）+ 主动槽（CD 条 + ?角标 + 手动释放）。野队时两槽整体隐藏。
        // 安卓端 12-05 起停用运行时生成（槽位已摆进预制体），但两端预制体的 jiban 都只是「羁绊」文字占位、
        // 无脚本绑定 —— 安卓同样没显示出功能槽；小游戏端按主人指令恢复运行时生成。
        BondSkillBarUI.Ensure();
        BindEquipQuickSlots();
        // 若此刻已经在战斗中，遮罩状态不会发生变化（TickBattleMask 会提前 return），
        // 这里补一次，保证技槽在绑定后立刻被顶到遮罩之上。
        EnsureBattleMask();
        RefreshSkillBarMaskState();
        Debug.Log($"[BattleUI] 底部快捷槽绑定 skill={runSkillSlots?.Count ?? 0} equip={equipQuickSlots?.Count ?? 0}");
    }

    /// <summary>
    /// 从候选容器里挑真正装了槽位的那一个：优先「有子节点」的，全空则返回第一个非空。
    /// 预制体里常有同名的空壳节点（历史残留），只按名字找会绑到空容器上。
    /// </summary>
    static Transform PickSlotContainer(params Transform[] candidates)
    {
        Transform first = null;
        for (int i = 0; i < candidates.Length; i++)
        {
            var c = candidates[i];
            if (c == null) continue;
            if (first == null) first = c;
            if (c.childCount > 0) return c;
        }
        return first;
    }

    /// <summary>
    /// 向上逐级拉活：prefab 合并或美术误操作可能把关掉某一级整条链路。
    /// 只拉到 BattleUI 自身节点为止（不含），避免把整个 HUD 强行点亮。
    /// </summary>
    static void EnsureVisibleUpwards(Transform t)
    {
        var stop = Instance != null ? Instance.transform : null;
        Transform cur = t;
        int guard = 0;
        while (cur != null && cur != stop && guard++ < 32)
        {
            if (!cur.gameObject.activeSelf)
                cur.gameObject.SetActive(true);
            cur = cur.parent;
        }
    }

    /// <summary>
    /// 装备快捷槽容器解析：新预制体是 zhuangbei/bg/[头|胸|脚|主手|副手]，
    /// 旧预制体是 zhuangbei/[槽位]。这里返回真正含槽位的那一层。
    /// </summary>
    static Transform ResolveEquipSlotContainer(Transform root)
    {
        if (root == null) return null;
        if (CountSlotLikeChildren(root) >= 2) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var r = ResolveEquipSlotContainer(root.GetChild(i));
            if (r != null) return r;
        }
        return null;
    }

    static int CountSlotLikeChildren(Transform parent)
    {
        int n = 0;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c == null) continue;
            if (IsEquipSlotNode(c)) n++;
        }
        return n;
    }

    /// <summary>装备槽判定：按预制体实际命名（头/胸/手/脚/主手/副手），或带 icon底 子节点。</summary>
    static bool IsEquipSlotNode(Transform t)
    {
        if (t == null) return false;
        switch (t.name)
        {
            case "头": case "胸": case "手": case "脚":
            case "主手": case "副手": case "披风":
                return true;
        }
        return FindDeepChildIgnoreCase(t, "icon底") != null
               || FindDeepChildIgnoreCase(t, "ItemIcon") != null;
    }

    /// <summary>槽位 → 装备部位。按名字认，不再按下标（新预制体少了「手」且顺序不同）。</summary>
    static EquipSlotType EquipSlotTypeOf(string nodeName, int index)
    {
        if (!string.IsNullOrEmpty(nodeName))
        {
            // 先判主手/副手，避免被「手」抢先命中
            if (nodeName.IndexOf("主手", System.StringComparison.Ordinal) >= 0) return EquipSlotType.MainHand;
            if (nodeName.IndexOf("副手", System.StringComparison.Ordinal) >= 0) return EquipSlotType.OffHand;
            if (nodeName.IndexOf("头", System.StringComparison.Ordinal) >= 0) return EquipSlotType.Head;
            if (nodeName.IndexOf("胸", System.StringComparison.Ordinal) >= 0) return EquipSlotType.Chest;
            if (nodeName.IndexOf("手", System.StringComparison.Ordinal) >= 0) return EquipSlotType.Hands;
            if (nodeName.IndexOf("脚", System.StringComparison.Ordinal) >= 0) return EquipSlotType.Feet;
            if (nodeName.IndexOf("披风", System.StringComparison.Ordinal) >= 0) return EquipSlotType.Cape;
        }
        return index < QuickSlotOrder.Length ? QuickSlotOrder[index] : EquipSlotType.Head;
    }

    /// <summary>
    /// 【2026-11-24】技槽容器 SkillBar 下的「非技槽」子节点（目前只有「自动」勾选框）。
    /// 判定按名字：勾选框由美术/预制体手摆，没有「槽根 Image + icon 子层」这套结构，
    /// 按结构判定会误伤老预制体里的空壳槽，所以显式认名字。
    /// </summary>
    static bool IsSkillBarExtraNode(Transform t)
    {
        if (t == null) return true;
        string n = t.name;
        if (string.IsNullOrEmpty(n)) return false;
        // 【2026-12-02】BondSkillBar = 羁绊技两个槽（BondSkillBarUI 运行时建的），也不是技槽
        if (n == "BondSkillBar") return true;
        // 【2026-12-16 主人报「两个羁绊的字还有技能图标都跑到左边了」并授权改节点名】SkillBar 下的四个纯装饰节点
        // 在预制体里已改成唯一名字：bg_player / bg_bond（青=玩家 / 黄=羁绊底框）、
        // label_player / label_bond（竖排「玩家 / 羁绊」文字）。它们都不是技槽：不排除会被算成槽 [0]/[1]，
        // ItemIcon / SkillLevel / SkillEnergy / SkillOrder / SkillNew / SkillSlotClick 全补挂到装饰节点上，
        // 技能图标被画到左边文字处，真正的 icon底0 反而成空槽。
        // 旧名 bg / bg (1) / jiban 一并保留排除（安卓端预制体同源未改名）。
        if (n == "bg" || n == "bg (1)" || n == "jiban"
            || n.IndexOf("jiban", System.StringComparison.OrdinalIgnoreCase) >= 0
            || n.StartsWith("bg_", System.StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("label_", System.StringComparison.OrdinalIgnoreCase))
            return true;
        return n == "\u81EA\u52A8"                                   // 自动
            || n.IndexOf("\u81EA\u52A8", System.StringComparison.Ordinal) >= 0;
    }

    void BindRunSkillSlots()
    {
        if (runSkillSlots == null) runSkillSlots = new List<SkillAvatarUI>();
        runSkillSlots.Clear();
        if (skillSlotRoot == null) return;

        // 槽位是美术手摆的 anchoredPosition，没有 LayoutGroup（见 SkillOrderChip.UseLayoutGroup）
        // 【2026-12-16】步长取「前两个真正的技槽」的横向间距：原写法直接读 GetChild(0)/GetChild(1)，
        // 那两位是 bg / bg(1) 背景板 → 量成 322（拖拽 SlotStep 与羁绊两槽落位都会偏）。
        float step = 0f;
        Transform firstSlot = null;
        for (int k = 0; k < skillSlotRoot.childCount; k++)
        {
            var c = skillSlotRoot.GetChild(k);
            if (IsSkillBarExtraNode(c)) continue;
            if (firstSlot == null) { firstSlot = c; continue; }
            step = Mathf.Abs(c.position.x - firstSlot.position.x);
            break;
        }
        if (step <= 0f) step = 100f;

        for (int i = 0; i < skillSlotRoot.childCount; i++)
        {
            Transform t = skillSlotRoot.GetChild(i);
            if (t == null) continue;
            // 【2026-11-24】SkillBar 下除了 4 个技槽还挂了「自动」勾选框（切换自动/手动施法），
            // 它不是技槽：当槽位绑会把它的子文字 labelText 当技能名刷掉（SetLabelVisible(false) →
            // 「自动」两字消失），还会在它身上补能量条 / 冷却遮罩 / 序号角标（那条横线就是能量条）。
            if (IsSkillBarExtraNode(t)) continue;
            EnsureVisibleUpwards(t);
            var av = new SkillAvatarUI { root = t.gameObject };
            // 图标层：不能用 icon底 自身背景（会盖掉美术底图），统一补一个子层
            av.avatarImage = ResolveSlotIcon(t);
            // 底框就是槽根自己那层 Image；空槽压暗只动它（见 SkillAvatarUI.SetEmptyDim）
            av.frameImage = t.GetComponent<Image>();
            av.labelText = t.GetComponentInChildren<Text>(true);   // 原「被动」底字，改成显示技能名
            // 右下角等级：美术在每个技能槽下放了 level 节点，优先用它；没有再运行时补
            av.levelText = FindTextNamed(t, "level", "Level", "SkillLevel")
                ?? EnsureCornerText(t, "SkillLevel", 12);
            // 【2026-10-07 主人拍板】冷却遮罩 / 倒计时数字**只挂在图标框那一个节点上**，
            // 不再铺满整个槽位根：主人原话「转圈的冷却中心有点偏离，把左边那个加号也算上了，
            // 应该就只有右边图标框的地方显示那个转圈冷却」。
            // 槽位根里除了图标框还有别的装饰（左边的「+」），铺满根 = 圆心被拉偏、还盖住加号。
            Transform cdNode = av.avatarImage != null ? av.avatarImage.transform : t;
            // 【2026-10-11 主人拍板】冷却倒计时数字放大并在图标内居中（主人原话
            // 「把技能的倒计时放大点 然后在图标中居中显示」）—— 不再用底部细条的 EnsureChildText。
            av.cooldownText = EnsureCenteredCdText(cdNode, "SkillCd", 34);
            av.cooldownMask = EnsureChildMask(cdNode, "SkillCdMask");
            av.energyFill = EnsureChildBar(t, "SkillEnergy", new Color(0.98f, 0.78f, 0.28f, 1f));
            // 左上角释放顺序角标（① 最先放）：与整理阶段的拖拽调序同一口径，空槽由 SetOrderText("") 隐藏
            av.orderText = EnsureTopLeftText(t, "SkillOrder", 16);
            // 【2026-10-06 主人拍板】右上角「新」角标：本拍抽奖刚拿到的技能才亮，点「继续」后清。
            // 建出来先隐藏，点亮与否由 UpdateRunSkillSlots 按 NewLootMarks.Has 决定（判据只有一处）。
            av.newText = EnsureTopRightText(t, "SkillNew", 14);
            av.SetNewBadge(false);
            // 纯冷却制：节点照样建（置 true 就能回来），默认隐藏
            av.SetEnergyFillVisible(GameConfig.PLAYER_SKILL_USE_ENERGY);
            runSkillSlots.Add(av);

            // 整理阶段可拖拽调序（空槽与「只有 1 个技能」时禁用，见 OnSkillSlotReordered）
            var chip = t.GetComponent<SkillOrderChip>();
            if (chip == null) chip = t.gameObject.AddComponent<SkillOrderChip>();
            chip.UseLayoutGroup = false;
            chip.SlotStep = step;
            chip.DragEnabled = false;          // 由 RefreshSkillSlotDragState 按阶段打开
            chip.OnOrderChanged = OnSkillSlotReordered;

            // 【2026-10-19 主人拍板「点击后弹出获得技能那个弹窗 统一一下」】
            // 点技槽弹技能详情弹窗（SkillObtainPopupUI.ShowFromId，同一预制体；2026-12-16 起标题「技能详情」——
            // 技槽里是开局自带的技能，不是掉落获得），与佣兵头像点弹详情（WireMercAvatarClick）同一范式。拖拽调序不受影响
            // （拖动超过阈值后 Unity 不再派发 click + IsDragging 双保险）。
            // 点击仍然不施放：技能由 PlayerSkillPassive / MercSkillCaster 自动释放。
            // 【2026-12-14】用槽列表下标而非子节点下标：排除 bg/bg(1) 后两者不再相等，
            // OnSkillSlotClick 按下标取 SkillIds()，传错会点错技能。
            WireSkillSlotClick(av, runSkillSlots.Count - 1);
        }
    }

    /// <summary>
    /// 在槽位左上角补一行小字（释放顺序 ①②③④）。锚在角上，只占一小块，不碰任何图片节点的尺寸。
    /// 与 EnsureCornerText 同口径，只是锚点镜像到左上角、字号放大一档（顺序＝优先级，要看得清）。
    /// </summary>
    static Text EnsureTopLeftText(Transform parent, string name, int fontSize)
        => EnsureCornerBadge(parent, name, fontSize, topRight: false,
                             new Color(1f, 0.88f, 0.42f));   // 顺序角标：金

    /// <summary>
    /// 【2026-10-06 主人拍板】右上角「新」角标：本拍抽奖刚拿到的技能 / 佣兵技能才显示。
    /// 与左上角顺序角标同一套盒子（各占一角，互不遮挡），只是锚点镜像 + 改成醒目的红。
    /// </summary>
    static Text EnsureTopRightText(Transform parent, string name, int fontSize)
        => EnsureCornerBadge(parent, name, fontSize, topRight: true,
                             new Color(1f, 0.34f, 0.28f));   // 「新」角标：红

    /// <summary>
    /// 槽位角标的<b>唯一建节点出口</b>：在槽根的左上 / 右上角固定一个小盒子（宽 42%、高 24%），
    /// 只放一行小字，不碰任何图片节点的尺寸。已存在同名节点就直接复用（幂等）。
    /// </summary>
    static Text EnsureCornerBadge(Transform parent, string name, int fontSize, bool topRight, Color color)
    {
        var exist = FindDeepChildIgnoreCase(parent, name);
        if (exist != null)
        {
            var e = exist.GetComponent<Text>();
            if (e != null) return e;
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        go.transform.SetAsLastSibling();
        var rt = go.GetComponent<RectTransform>();
        // 角标小盒子：宽 = 父的 42%，高 = 父的 24%；topRight 时横向镜像到右上角
        rt.anchorMin = new Vector2(topRight ? 0.58f : 0f, 0.76f);
        rt.anchorMax = new Vector2(topRight ? 1f : 0.42f, 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var txt = go.GetComponent<Text>();
        txt.alignment = topRight ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
        txt.fontSize = fontSize;
        txt.color = color;
        txt.raycastTarget = false;
        var f = GameFonts.GetChinese();
        if (f != null) txt.font = f;
        return txt;
    }

    /// <summary>
    /// 保险丝：战斗 UI 因预制体重导入 / 父链变化 / 别处代码改动导致底部 4 个被动技能槽消失时，
    /// 兜底修复。能不修就不修；只有真正发生了修复动作才打 [BattleUI-保险丝] 警告，正常时不刷日志。
    /// 调用点：AutoGameInitializer.FixBattleUICanvas、BattleManager 两处 EnsureBattleControls 之后。
    /// </summary>
    public void EnsureRunSkillSlotsRepaired()
    {
        // 1) 容器根丢失 → 重新解析容器（BindBottomQuickSlots 内部会顺带 BindRunSkillSlots）
        if (skillSlotRoot == null)
        {
            BindBottomQuickSlots();
            Debug.LogWarning("[BattleUI-保险丝] skillSlotRoot 为空，已重新执行 BindBottomQuickSlots 重建容器");
        }

        // 2) 槽列表为空或含空引用 → 重新实例化
        if (runSkillSlots == null || runSkillSlots.Count == 0 || runSkillSlots.Exists(s => s == null))
        {
            BindRunSkillSlots();
            Debug.LogWarning("[BattleUI-保险丝] runSkillSlots 为空或含空引用，已重新执行 BindRunSkillSlots 重建");
        }

        if (skillSlotRoot != null)
        {
            // 3) 强制把 SkillBar 自身嵌套 Canvas 抬到 BackpackPanel 的 Canvas order + 1
            //    （直接以 BackpackPanel 为准，不依赖 SkillBar 父链查找）；没有 Canvas 就补一个 overrideSorting。
            Canvas skillCanvas = skillSlotRoot.GetComponent<Canvas>();
            bool addedCanvas = false;
            if (skillCanvas == null)
            {
                skillCanvas = skillSlotRoot.gameObject.AddComponent<Canvas>();
                skillCanvas.overrideSorting = true;
                addedCanvas = true;
            }
            int orderBefore = skillCanvas.sortingOrder;
            RaiseSlotCanvasAboveParent(skillSlotRoot);
            if (addedCanvas || skillCanvas.sortingOrder != orderBefore)
                Debug.LogWarning($"[BattleUI-保险丝] SkillBar 嵌套 Canvas 已抬到 {skillCanvas.sortingOrder}" +
                                 $"（基准 = max(父链最高+1, BattlePopup{GameConfig.UiSort.BattlePopup}+1) = " +
                                 $"{GameConfig.UiSort.BattlePopup + 1}；抽奖面板开着不收会把技槽整片压住）。" +
                                 "注意：这是每场战斗都会发生的正常抬层，不是故障 —— " +
                                 "AutoGameInitializer 先把 SkillBar 置 100，这里再抬到最终值。");

            // 4) 任一槽未激活 → 置 active；并确保 SkillBar 的 sibling 顺序在 zhezhao 遮罩之后
            bool needActive = false;
            for (int i = 0; i < runSkillSlots.Count; i++)
            {
                var av = runSkillSlots[i];
                if (av != null && av.root != null && !av.root.activeInHierarchy)
                {
                    av.root.SetActive(true);
                    needActive = true;
                }
            }
            if (needActive)
                Debug.LogWarning("[BattleUI-保险丝] 存在未激活的技能槽，已置 active");

            var maskNode = FindDeepChildIgnoreCase(transform, "zhezhao");
            if (maskNode != null)
            {
                var maskTr = maskNode.transform;
                if (skillSlotRoot.parent == maskTr.parent
                    && skillSlotRoot.GetSiblingIndex() < maskTr.GetSiblingIndex())
                {
                    skillSlotRoot.SetSiblingIndex(maskTr.GetSiblingIndex() + 1);
                    Debug.LogWarning("[BattleUI-保险丝] SkillBar sibling 顺序已抬到 zhezhao 遮罩之后");
                }
            }
        }
    }

    void BindEquipQuickSlots()
    {
        if (equipQuickSlots == null) equipQuickSlots = new List<EquipQuickSlotUI>();
        equipQuickSlots.Clear();
        if (equipSlotRoot == null) return;

        for (int i = 0; i < equipSlotRoot.childCount; i++)
        {
            Transform t = equipSlotRoot.GetChild(i);
            if (t == null) continue;
            // 槽位层里混着 BackpackTitle 之类装饰节点，只认真正的装备槽
            if (!IsEquipSlotNode(t)) continue;
            var slot = new EquipQuickSlotUI
            {
                root = t.gameObject,
                slotType = EquipSlotTypeOf(t.name, i)
            };
            slot.iconImage = ResolveSlotIcon(t);
            // 先记下美术在这层放的占位图（临时图），空槽时 Bind 会把它还原回来
            slot.placeholderSprite = slot.iconImage != null ? slot.iconImage.sprite : null;
            slot.slotLabel = t.GetComponentInChildren<Text>(true);  // 头 / 胸甲 / 手 / 脚 / 左手 / 右手
            equipQuickSlots.Add(slot);
        }
    }

    /// <summary>
    /// 取槽位图标层：**优先用美术自己摆的节点**（icon / ItemIcon / Icon，不区分大小写）。
    /// 美术调好位置的节点必须优先，否则代码另建一层就会和他摆的图叠在一起。
    /// 若同时存在美术节点与代码以前补建的 ItemIcon，把后者关掉。
    /// </summary>
    static Image ResolveSlotIcon(Transform slotRoot)
    {
        if (slotRoot == null) return null;
        var art = FindImageNamedNoFallback(slotRoot, "icon", "ItemIcon", "Icon");
        if (art != null)
        {
            KillRedundantGeneratedIcon(slotRoot, art);
            // 【2026-10-11 主人反馈「脚的部位里面有个脚的图标，就是两个套在一起了」】
            // 实锤：BattleUI.prefab 的「脚」槽 —— 槽自身 Image 与子层 ItemIcon 挂的是**同一张**鞋子图
            // （guid c2f8a55e855609a45bec7d4372fa8ffe），两层都画 → 图标套图标。
            // 其余 5 个槽（主手 / 副手 / 头 / 手 / 胸）口径统一：槽自身 = 该部位占位图，ItemIcon = None（空槽不画）。
            // 所以这里把脚槽 ItemIcon 那张重复的图清掉，与其余槽对齐；占位图仍由槽自身那层显示。
            // ⚠ 不碰 prefab（铁律 3），只在运行时去重；美术哪天把脚槽 ItemIcon 清空，这段自动失效（图不同就不动）。
            ClearDuplicateArtIcon(slotRoot, art);
            art.preserveAspect = true;
            art.raycastTarget = false;
            return art;
        }
        return EnsureChildIcon(slotRoot);
    }

    /// <summary>
    /// 图标层与槽自身挂着同一张图（美术重复摆了一份）→ 清掉图标层那张，避免两张图叠着画。
    /// 判据只有一条：<b>两张 sprite 是同一个对象</b>。底框 ≠ 占位图的正常槽不受影响。
    /// </summary>
    static void ClearDuplicateArtIcon(Transform slotRoot, Image art)
    {
        if (slotRoot == null || art == null || art.sprite == null) return;
        var self = slotRoot.GetComponent<Image>();
        if (self == null || self == art) return;
        if (self.sprite != art.sprite) return;
        Debug.LogWarning($"[BattleUI] 槽「{slotRoot.name}」的图标层与槽自身挂着同一张图（{art.sprite.name}），"
            + "已清空图标层 —— 占位图由槽自身那层显示，与其余槽口径一致。"
            + "要彻底修就把 prefab 里这个 ItemIcon 的 sprite 置空（改 prefab 需主人点头）。");
        art.sprite = null;
    }

    /// <summary>代码补建的图标层固定叫 ItemIcon；若美术另有自己的节点，把代码那份关掉避免重叠。</summary>
    static void KillRedundantGeneratedIcon(Transform slotRoot, Image keep)
    {
        if (slotRoot == null || keep == null) return;
        var gen = FindDeepChildIgnoreCase(slotRoot, "ItemIcon");
        if (gen != null && gen != keep.transform && gen.name == "ItemIcon")
            gen.gameObject.SetActive(false);
    }

    /// <summary>在槽位下补一个居中图标层，避免覆盖 icon底 的背景图。</summary>
    static Image EnsureChildIcon(Transform parent)
    {
        var exist = FindDeepChildIgnoreCase(parent, "ItemIcon");
        if (exist != null)
        {
            var e = exist.GetComponent<Image>();
            if (e != null) { e.preserveAspect = true; e.raycastTarget = false; return e; }
        }
        var go = new GameObject("ItemIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.16f, 0.16f);
        rt.anchorMax = new Vector2(0.84f, 0.84f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        img.preserveAspect = true;
        img.sprite = null;   // 无 sprite 时不绘制，靠 SetAvatar 显隐控制
        return img;
    }

    /// <summary>
    /// 【2026-10-11 主人拍板】冷却倒计时数字：**铺满图标居中**（旧 EnsureChildText 锚在底部 14%~36% 的细条里，
    /// 字小又偏下）。加黑描边保证压在冷却遮罩上仍可读。
    /// </summary>
    static Text EnsureCenteredCdText(Transform parent, string name, int fontSize)
    {
        var exist = FindDeepChildIgnoreCase(parent, name);
        if (exist != null)
        {
            var e = exist.GetComponent<Text>();
            if (e != null)
            {
                // 复用旧节点也要搬到居中锚点（防上一版本建过的节点还挂在老位置）
                var ert = e.GetComponent<RectTransform>();
                ert.anchorMin = new Vector2(0.08f, 0.08f);
                ert.anchorMax = new Vector2(0.92f, 0.92f);
                ert.offsetMin = Vector2.zero;
                ert.offsetMax = Vector2.zero;
                e.alignment = TextAnchor.MiddleCenter;
                e.fontSize = fontSize;
                return e;
            }
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.08f, 0.08f);
        rt.anchorMax = new Vector2(0.92f, 0.92f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var txt = go.GetComponent<Text>();
        txt.alignment = TextAnchor.MiddleCenter;
        txt.fontSize = fontSize;
        txt.color = new Color(1f, 0.96f, 0.86f);
        txt.raycastTarget = false;
        txt.fontStyle = FontStyle.Bold;
        go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
        var f = GameFonts.GetChinese();
        if (f != null) txt.font = f;
        return txt;
    }

    /// <summary>
    /// 在槽位右下角补一行小字（等级/星级）。锚在角上，只占一小块，不碰任何图片节点的尺寸。
    /// </summary>
    static Text EnsureCornerText(Transform parent, string name, int fontSize)
    {
        var exist = FindDeepChildIgnoreCase(parent, name);
        if (exist != null)
        {
            var e = exist.GetComponent<Text>();
            if (e != null) return e;
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        go.transform.SetAsLastSibling();
        var rt = go.GetComponent<RectTransform>();
        // 右下角固定一个小盒子：宽 = 父的 45%，高 = 父的 22%
        rt.anchorMin = new Vector2(0.55f, 0.02f);
        rt.anchorMax = new Vector2(1f, 0.24f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var txt = go.GetComponent<Text>();
        txt.alignment = TextAnchor.LowerRight;
        txt.fontSize = fontSize;
        txt.color = new Color(1f, 0.96f, 0.78f);
        txt.raycastTarget = false;
        var f = GameFonts.GetChinese();
        if (f != null) txt.font = f;
        return txt;
    }

    /// <summary>冷却遮罩复用的纯白 sprite（只创建一次）。</summary>
    static Sprite _maskWhiteSprite;
    static Sprite GetMaskWhiteSprite()
    {
        if (_maskWhiteSprite != null) return _maskWhiteSprite;
        var tex = Texture2D.whiteTexture;
        _maskWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
        _maskWhiteSprite.name = "SkillCooldownMaskWhite";
        return _maskWhiteSprite;
    }

    /// <summary>在槽位上补一层黑色半透遮罩（Radial360 填充），用于技能冷却的钟表式收缩。</summary>
    static Image EnsureChildMask(Transform parent, string name)
    {
        var exist = FindDeepChildIgnoreCase(parent, name);
        if (exist != null)
        {
            var e = exist.GetComponent<Image>();
            if (e != null)
            {
                // 缺陷1：已存在节点也要确保有 sprite，否则 fillAmount 不生效
                if (e.sprite == null) e.sprite = GetMaskWhiteSprite();
                return e;
            }
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        // 铺满整个技能槽图标区域（stretch 锚点），不改槽位本身的锚点/尺寸/位置。
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        img.color = new Color(0f, 0f, 0f, 0.6f);   // 黑色半透，不遮死图标
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Radial360;
        img.fillOrigin = (int)Image.Origin360.Top;
        img.fillClockwise = true;
        img.fillAmount = 0f;
        img.sprite = GetMaskWhiteSprite();   // 缺陷1：必须有 sprite，Radial360 才会按 fillAmount 收缩
        // 缺陷2：把遮罩插到第一个带 Text 子节点之前（图标之后、文字之下），避免盖住技能名/等级文字
        Transform textTr = null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c != null && c.GetComponent<Text>() != null) { textTr = c; break; }
        }
        if (textTr != null) go.transform.SetSiblingIndex(textTr.GetSiblingIndex());
        go.SetActive(false);   // 默认隐藏，冷却时再点亮
        return img;
    }

    /// <summary>在槽位底部补一条细进度条，返回填充 Image。</summary>
    static Image EnsureChildBar(Transform parent, string name, Color color)
    {
        var exist = FindDeepChildIgnoreCase(parent, name);
        if (exist != null)
        {
            var existFill = FindImageNamed(exist, "Fill");
            if (existFill != null) return existFill;
        }
        var bgGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(parent, false);
        var bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0.10f, 0.03f);
        bgRt.anchorMax = new Vector2(0.90f, 0.11f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        var bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0.06f, 0.06f, 0.09f, 0.85f);
        bg.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        var fRt = fillGo.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;
        var fill = fillGo.GetComponent<Image>();
        fill.color = color;
        fill.raycastTarget = false;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;
        return fill;
    }

    Text FindUIText(string name)
    {
        Transform t = FindDeepChildIgnoreCase(transform, name);
        return t != null ? t.GetComponent<Text>() : null;
    }

    static Image FindImageNamed(Transform root, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            Transform t = FindDeepChildIgnoreCase(root, names[i]);
            if (t != null)
            {
                var img = t.GetComponent<Image>();
                if (img != null) return img;
            }
        }
        // 退而求其次：根上的 Image
        return root.GetComponent<Image>();
    }

    /// <summary>
    /// 严格查找：只按名字找，不回退 root Image（避免把 PlayerSlot 背景误绑成头像/血条）
    /// </summary>
    static Image FindImageNamedNoFallback(Transform root, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            Transform t = FindDeepChildIgnoreCase(root, names[i]);
            if (t != null)
            {
                var img = t.GetComponent<Image>();
                if (img != null) return img;
            }
        }
        return null;
    }

    static Text FindTextNamed(Transform root, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            Transform t = FindDeepChildIgnoreCase(root, names[i]);
            if (t != null)
            {
                var tx = t.GetComponent<Text>();
                if (tx != null) return tx;
            }
        }
        return null;
    }

    /// <summary>
    /// 职业图标位（头像框左下角）。
    ///
    /// <para><b>【2026-10-06 主人报「左下角职业 icon 没加载 / 还是缩放」→ 真正的根因】</b>
    /// 团结日志里<b>从来没有</b> <c>JobIconResolver</c> 的「取不到」警告 —— 说明不是资源路径的问题，
    /// 而是这个节点<b>根本不存在</b>：预制体里没有「职业icon」，老代码「找不到就 return null」，
    /// 于是 <c>SetJobIcon</c> 一进门就 return，<c>Icons/职业icon</c> 那 4 张图<b>一次都没被加载过</b>。</para>
    ///
    /// <para>现在：有美术摆的就用（英文 <c>JobIcon</c> / 中文「职业icon」都认），
    /// <b>没有就运行时在头像框左下角补一个</b>（铁律 2：预制体里空 → 代码兜底）。
    /// 节点名统一用英文 <c>JobIcon</c>（主人 2026-10-06 要求「重新起个名，免得每次都找不到」）。</para>
    /// </summary>
    static Image EnsureJobIcon(Transform root)
    {
        if (root == null) return null;

        Transform t = FindDeepChildIgnoreCase(root, "JobIcon")
                      ?? FindDeepChildIgnoreCase(root, "职业icon");

        if (t == null)
        {
            // 位置口径跟 EnsureLevelLabel 的 (-52, 34) 上下对称，落在头像框左下角
            var go = new GameObject("JobIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-52f, -34f);
            rt.sizeDelta = new Vector2(44f, 44f);
            t = go.transform;
        }

        var img = t.GetComponent<Image>();
        if (img == null) img = t.gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        img.preserveAspect = true;                               // 只按比例，绝不拉变形
        if (img.sprite == null) img.color = new Color(1f, 1f, 1f, 0f);
        return img;
    }

    /// <summary>只在直接子节点里按名找（不递归），避免被更深层的同名节点抢走。</summary>
    static Transform FindDirectChildIgnoreCase(Transform parent, string name)
    {
        if (parent == null || string.IsNullOrEmpty(name)) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c != null && string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase))
                return c;
        }
        return null;
    }

    /// <summary>
    /// 佣兵自带技能槽：挂在各自角色卡下（MercSlot1/skill、MercSlot2/skill、MercSlot3/skill）。
    /// 与底部 4 个「玩家被动技能」槽是**两套不同的东西**，不要合并、也不要互相顶替：
    /// 玩家 4 槽走 BackpackPanel/SkillBar，佣兵技能走角色卡里的 skill 节点。
    /// </summary>
    void BindMercSkillSlots()
    {
        if (mercSkillSlots == null) mercSkillSlots = new List<SkillAvatarUI>();
        mercSkillSlots.Clear();
        // 槽数 = RunLoadout.MaxRunMercs（战斗 HUD 有几张佣兵卡就绑几个），别再写死两条 Add
        for (int i = 0; i < RunLoadout.MaxRunMercs; i++)
            mercSkillSlots.Add(BuildMercSkillSlot(MercSlotAt(i)));
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < mercSkillSlots.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(i + 1).Append('=').Append(mercSkillSlots[i].root != null);
        }
        Debug.Log($"[BattleUI] 佣兵技能槽绑定 {sb}");
    }

    static SkillAvatarUI BuildMercSkillSlot(CharacterSlotUI slot)
    {
        var av = new SkillAvatarUI();
        Transform t = slot?.root != null ? FindDirectChildIgnoreCase(slot.root.transform, "skill") : null;
        if (t == null) return av;
        av.root = t.gameObject;
        // 容器在预制体里是空的（美术待填），图标/能量条/冷却字都运行时补
        av.avatarImage = FindImageNamedNoFallback(t, "ItemIcon", "Icon") ?? EnsureChildIcon(t);
        av.energyFill = EnsureChildBar(t, "MercSkillEnergy", new Color(0.55f, 0.85f, 1f, 1f));
        // 同上（2026-10-07 主人拍板）：冷却只画在图标框上，不铺满整个 skill 容器。
        Transform mercCdNode = av.avatarImage != null ? av.avatarImage.transform : t;
        // 【2026-10-17 主人拍板】数字倒计时去掉：角色卡右上角只留技能图标 + 转圈遮罩，
        // 不再建 MercSkillCd 数字节点（cooldownText 保持 null，各处判空调用均安全）。
        av.cooldownMask = EnsureChildMask(mercCdNode, "MercSkillCdMask");
        // 【2026-10-06 主人拍板】佣兵技能同样要「新」角标（主人点名：不管是佣兵技能还是装备）。
        // 建出来先隐藏，点亮由 UpdateMercSkillSlots 按 NewLootMarks.Has 决定。
        av.newText = EnsureTopRightText(t, "MercSkillNew", 14);
        av.SetNewBadge(false);
        return av;
    }

    static Transform FindDeepChildIgnoreCase(Transform parent, string name)
    {
        if (parent == null || string.IsNullOrEmpty(name)) return null;
        if (string.Equals(parent.name, name, System.StringComparison.OrdinalIgnoreCase))
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var r = FindDeepChildIgnoreCase(parent.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    static Transform FindChildIgnoreCase(Transform root, string name)
    {
        if (root == null) return null;
        if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase))
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var found = FindChildIgnoreCase(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }
}
