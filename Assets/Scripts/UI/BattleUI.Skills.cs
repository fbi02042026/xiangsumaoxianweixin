using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// 底部 4 个主动技槽与 5 个装备快捷槽的刷新，以及技能/自动战斗相关的点击回调。
/// BattleUI 的 partial 分部，与 BattleUI.cs 同属一个类，成员签名保持原名。
/// </summary>
public partial class BattleUI : MonoBehaviour
{
    /// <summary>
    /// 刷新底部 4 个技能槽：全部为被动技能，充能满后由 PlayerSkillPassive 自动释放，
    /// 头像/槽位不再接手动释放。
    /// </summary>
    /// <summary>技能槽没绑上时只报一次，别每帧刷屏。</summary>
    static bool _runSkillSlotsWarned;

    public void UpdateRunSkillSlots()
    {
        // 【2026-11-24】技能栏「自动」勾选框：补点击层 + 同步勾选态（幂等，刷技能槽时顺手走一遍）
        WireAutoCastToggle();

        if (runSkillSlots == null || runSkillSlots.Count == 0)
        {
            // 2026-10-11：主人反馈「抽中了技能还是没有立即显示图标」。刷新链路
            // （CoInstantPick → UpdateRunSkillSlots）本来就是通的，若槽位列表为空则**整条静默失效** ——
            // 这里报一次，主人跑一把就能从日志判断是「没绑定」还是「别处没刷」。
            if (!_runSkillSlotsWarned)
            {
                _runSkillSlotsWarned = true;
                Debug.LogError("[BattleUI] runSkillSlots 未绑定或为空 → 底部技能槽不会显示任何图标，" +
                               "抽到技能也看不见（查 BattleUI 预制体上的槽位绑定 / EnsureRunSkillSlotsRepaired）");
            }
            return;
        }

        var job = PlayerJobDefs.GetSelected();
        // 【2026-12-24 主人拍板】底部 4 槽：槽 0 = 职业技能，槽 1~3 = 玩家手动选择上阵的 3 个技能（RunLoadout.SkillBarIds 唯一出口）
        var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
        for (int i = 0; i < runSkillSlots.Count; i++)
        {
            var slot = runSkillSlots[i];
            if (slot == null) continue;

            string id = ids != null && i < ids.Count ? ids[i] : null;
            if (string.IsNullOrEmpty(id))
            {
                slot.SetAvatar(null);
                // 没装备技能：底框压暗（base × 0.45），空槽仍保留美术的框体
                slot.SetEmptyDim(true);
                // 空槽保留美术的框体，但不写「无」字：
                // 与佣兵技能槽同一口径（没有就不显示，别留空字占位）。
                slot.SetLabelVisible(false);
                slot.SetLevelText("");
                slot.SetOrderText("");   // 空槽不标序号，避免「这格也算一发」的误读
                slot.SetNewBadge(false); // 空槽不可能「新」
                slot.SetEnergyFillVisible(GameConfig.PLAYER_SKILL_USE_ENERGY);
                slot.SetEnergyFill(0f);
                if (slot.cooldownText != null) slot.cooldownText.gameObject.SetActive(false);
                slot.SetCooldownRatio(0f, false);
                continue;
            }

            var active = RunDraftDirector.BuildBarSkill(id, job);
            // 2026-12-13：等级数字不再显示，StarOf 的取值随之删除（避免留下未使用的局部变量）。
            // 2026-09-22：ActiveSkill.icon 从来没有赋值链路（SkillRegistry 不填），技槽因此一直空白。
            // 这里按 id 兜底加载（图在 Resources/Icons/SkillIcon/{id}.png，6 张玩家技能全齐）。
            var icon = active != null ? active.icon : null;
            if (icon == null) icon = LoadRunSkillIcon(id);
            slot.SetAvatar(icon);
            // 已装备技能：底框还原原始色，不压暗
            slot.SetEmptyDim(false);
            // 底字不再写死「被动」：有技能就显示技能名。
            // 【2026-10-19 主人拍板】名字颜色 = 角色界面技能弹窗（SkillSelectUI）的手涂色：
            // 技槽 id 是运行时 id（可能带后缀），先 ResolveRealSkillId 归一，再 IndexOf 定位；
            // 查不到（-1）时 NameColorOf 回退白色。
            slot.SetSkillName(active != null ? active.skillName : id,
                nameColor: SkillSelectUI.NameColorOf(PlayerSkillDefs.IndexOf(PlayerSkillDefs.ResolveRealSkillId(id))));
            // 右下角等级数字：【2026-12-13 主人要求「把战斗中技能的等级数字去掉」】不再写数字，
            // SetLevelText("") 会把 level 节点整体隐藏（SkillAvatarUI.SetLevelText 内 SetActive(false)），
            // 美术在预制体里摆的 level 节点保留不动，只是不显示。
            // 旧口径（2026-09-22 主人要求）：只显示数字、不拼「★」前缀。
            slot.SetLevelText("");
            // 【2026-12-13 主人要求「把战斗技能栏每个技能左上角的编号去掉」】不再写序号，
            // SetOrderText("") 会把左上角角标节点整体隐藏（SkillAvatarUI.SetOrderText 内 SetActive(false)）；
            // 【2026-12-24 主人拍板「不要可调整顺序的设定了」】顺序角标节点也不再创建，槽位按固定槽序显示。
            slot.SetOrderText("");
            // 【2026-10-06 主人拍板】本拍抽奖刚拿到的技能，右上角亮「新」，点「继续」后清。
            slot.SetNewBadge(NewLootMarks.Has(NewLootMarks.KindSkill, id));
        }

        LogSkillBarOcclusion();
        LogRunSkillDiagnostics(ids);
    }

    // 2026-10-11 主人报「技能还是看不见」→ 加屏幕级遮挡诊断。
    // 原来只打一次（首次出现带技能的槽），正好错过「抽中瞬间闪一下又没了」那一刻，
    // 这里放宽到 8 次：技能列表每次变化打一条，够抓现行又不刷屏。
    /// <summary>技槽体检最多打 8 次（技能列表每次变化打一次），别刷屏；原来只打一次抓不到「闪一下又没了」。</summary>
    const int MaxOcclusionLogs = 8;
    static int _occlusionLogCount;

    /// <summary>
    /// 技槽为什么看不见 —— 一次把量打全：自带 Canvas order / 父链最高 Canvas / 有没有同父兄弟盖在上面。
    /// 主症状「闪一下又没了」= 画上去了但被别的东西压住，只有这条日志能一次说清是谁压的。
    /// </summary>
    void LogSkillBarOcclusion()
    {
        if (_occlusionLogCount >= MaxOcclusionLogs || skillSlotRoot == null) return;
        var rt = skillSlotRoot as RectTransform;
        if (rt == null) return;
        _occlusionLogCount++;

        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector2 center = (c[0] + c[2]) * 0.5f;

        var sb = new System.Text.StringBuilder();
        sb.Append("[BattleUI-技槽体检] 世界中心=").Append(center.x.ToString("F0")).Append(",").Append(center.y.ToString("F0"));

        var self = skillSlotRoot.GetComponent<Canvas>();
        sb.Append(" 自带Canvas=").Append(self != null
            ? self.sortingOrder + (self.overrideSorting ? "(override)" : "")
            : "无");

        int maxOrder = -1;
        string maxName = "-";
        for (var p = skillSlotRoot.parent; p != null; p = p.parent)
        {
            var pc = p.GetComponent<Canvas>();
            if (pc != null && pc.sortingOrder > maxOrder) { maxOrder = pc.sortingOrder; maxName = p.name; }
        }
        sb.Append(" 父链最高画布=").Append(maxName).Append("(").Append(maxOrder).Append(")");

        var parent = skillSlotRoot.parent;
        var c2 = new Vector3[4];
        for (int i = skillSlotRoot.GetSiblingIndex() + 1; i < parent.childCount; i++)
        {
            var sib = parent.GetChild(i);
            if (sib == null || !sib.gameObject.activeInHierarchy) continue;
            var srt = sib as RectTransform;
            if (srt == null) continue;
            srt.GetWorldCorners(c2);
            bool covers = center.x >= Mathf.Min(c2[0].x, c2[2].x) && center.x <= Mathf.Max(c2[0].x, c2[2].x)
                       && center.y >= Mathf.Min(c2[0].y, c2[2].y) && center.y <= Mathf.Max(c2[0].y, c2[2].y);
            if (covers)
                sb.Append(" ⚠被同父兄弟[").Append(sib.name).Append("]覆盖");
        }
        Debug.Log(sb.ToString());
        // 2026-10-11 主人报「技能还是看不见」→ 加屏幕级遮挡诊断：上面那条只比 order 和同父兄弟，
        // 看不出到底哪个画布压在技槽上面；这条按屏幕矩形求交，直接点名。
        DumpScreenRectAndOccluders(rt);
    }

    /// <summary>
    /// 2026-10-11 主人报「技能还是看不见」→ 加屏幕级遮挡诊断。
    /// 把技槽换算成屏幕矩形，再把场景里所有 sortingOrder 更高（或 layer 更高）的画布也算成屏幕矩形，
    /// 两者相交的就是「可能盖住技槽」的嫌疑对象 —— 一条日志点名，纯只读，不碰任何节点。
    /// </summary>
    void DumpScreenRectAndOccluders(RectTransform rt)
    {
        var rootCanvas = rt.GetComponentInParent<Canvas>();
        Camera cam = null;
        if (rootCanvas != null) cam = rootCanvas.worldCamera;
        if (cam == null) cam = Camera.main;

        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        float sx0 = float.MaxValue, sy0 = float.MaxValue, sx1 = float.MinValue, sy1 = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            // 相机拿不到时直接用世界坐标当屏幕坐标（正交 + 原点对齐的兜底），不抛异常。
            Vector2 p = cam != null ? RectTransformUtility.WorldToScreenPoint(cam, c[i])
                                    : new Vector2(c[i].x, c[i].y);
            if (p.x < sx0) sx0 = p.x;
            if (p.x > sx1) sx1 = p.x;
            if (p.y < sy0) sy0 = p.y;
            if (p.y > sy1) sy1 = p.y;
        }

        var sb2 = new System.Text.StringBuilder();
        sb2.Append("[BattleUI-技槽屏幕] 屏幕=").Append(Screen.width).Append("x").Append(Screen.height)
           .Append(" 技槽屏幕矩形=(").Append(sx0.ToString("F0")).Append(",").Append(sy0.ToString("F0"))
           .Append(")~(").Append(sx1.ToString("F0")).Append(",").Append(sy1.ToString("F0")).Append(")");

        var selfC = skillSlotRoot != null ? skillSlotRoot.GetComponent<Canvas>() : null;
        int myOrder = selfC != null ? selfC.sortingOrder : 0;
        int myLayer = selfC != null ? selfC.sortingLayerID : 0;
        sb2.Append(" 自身Canvas=").Append(selfC != null ? myOrder.ToString() : "无")
           .Append(" layer=").Append(myLayer);

        var all = FindObjectsOfType<Canvas>();
        var list = new List<Canvas>();
        if (all != null)
            for (int i = 0; i < all.Length; i++) list.Add(all[i]);
        list.Sort((a, b) => (a != null ? a.sortingOrder : 0).CompareTo(b != null ? b.sortingOrder : 0));
        list.Reverse();   // 从大到小

        int found = 0;
        for (int i = 0; i < list.Count && found < 5; i++)
        {
            var cv = list[i];
            if (cv == null || cv == selfC) continue;
            if (!cv.enabled) continue;
            if (!(cv.transform is RectTransform)) continue;
            // 只留「画在技槽之上」的：layer 更高，或同 layer 下 order 更高。
            if (!(cv.sortingLayerID > myLayer
                  || (cv.sortingLayerID == myLayer && cv.sortingOrder > myOrder))) continue;

            var crt = cv.transform as RectTransform;
            if (crt == null) continue;
            var cc = new Vector3[4];
            crt.GetWorldCorners(cc);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                Vector2 p = cam != null ? RectTransformUtility.WorldToScreenPoint(cam, cc[k])
                                        : new Vector2(cc[k].x, cc[k].y);
                if (p.x < x0) x0 = p.x;
                if (p.x > x1) x1 = p.x;
                if (p.y < y0) y0 = p.y;
                if (p.y > y1) y1 = p.y;
            }
            // 相交：两个轴都要有重叠
            bool hitX = x0 < sx1 && x1 > sx0;
            bool hitY = y0 < sy1 && y1 > sy0;
            if (!hitX || !hitY) continue;

            found++;
            // 节点路径：从该节点往上拼 3 层名字
            string path = cv.name;
            if (cv.transform.parent != null)
            {
                path = cv.transform.parent.name + "/" + path;
                if (cv.transform.parent.parent != null)
                    path = cv.transform.parent.parent.name + "/" + path;
            }
            var img = cv.GetComponent<Image>();
            sb2.Append(" ⚠上层[").Append(path).Append("] order=").Append(cv.sortingOrder)
               .Append(" layer=").Append(cv.sortingLayerID)
               .Append(" 矩形=(").Append(x0.ToString("F0")).Append(",").Append(y0.ToString("F0"))
               .Append(")~(").Append(x1.ToString("F0")).Append(",").Append(y1.ToString("F0"))
               .Append(") 自身Image颜色=").Append(img != null ? img.color.ToString() : "无Image");
        }
        Debug.Log(sb2.ToString());
    }

    // SkillOrderLabel（①…⑩ 圈字符）随 2026-12-13「去掉左上角编号」一起移除，避免留死代码。

    /// <summary>玩家技能图标：Resources 优先（打包可用），编辑器再兜 Art 源目录；与 SkillSelectUI 同路径口径。
    /// <para>2026-10-09：技能卡（LevelUpDraftUI）也走这里取图 —— 同一语义只留这一个出口，别再抄一份路径。</para></summary>
    public static Sprite LoadRunSkillIcon(string skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return null;
        var sp = Resources.Load<Sprite>("UI/Icons/SkillIcon/" + skillId);
        if (sp != null) return sp;
        var all = Resources.LoadAll<Sprite>("UI/Icons/SkillIcon/" + skillId);
        if (all != null && all.Length > 0) return all[0];
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Art/UI/Icons/玩家SkillIcon/" + skillId + ".png");
        }
#endif
        return sp;
    }

    // ============================================================
    // 技槽点击 → 技能详情弹窗（2026-10-19 主人拍板「点击后弹出获得技能那个弹出 统一一下」；
    // 2026-12-16 主人拍板「技能是一开始就带的 不是掉落出来的」→ 标题改「技能详情」，不写获得）
    // ============================================================

    // 前身是 2026-10-12 的「技能简介小浮框」（WireSkillInfoClick），2026-10-19 按主人口径下线，
    // 统一改弹 <see cref="SkillObtainPopupUI"/>（与抽中技能、佣兵头像点弹详情同一套获得类弹窗）。

    /// <summary>
    /// 给技槽补一层透明点击层 + Button：手动模式（含引导局）点一下 = 尝试施放技能，
    /// 放不出去提示具体原因；自动模式点携带技能弹「技能详情」弹窗。
    /// 与佣兵头像点弹详情（WireMercAvatarClick）同一范式：不碰预制体、不加美术，
    /// 透明 Image 只负责接射线（槽位底图 raycastTarget 未必开着）；Button 挂在它上面，
    /// 与槽里原有的图标 / 「新」角标共存。幂等：已有就复用，只重绑 onClick。
    /// <para>2026-12-24：技槽不再挂 SkillOrderChip；在下面板内滑动由 BackpackPanel 上的
    /// BattleJoystickPanelDrag 接成摇杆（拖拽超阈值时 Unity 自动取消 Button click），单击仍走本 Button。</para>
    /// </summary>
    void WireSkillSlotClick(SkillAvatarUI av, int index)
    {
        if (av == null || av.root == null) return;

        var node = FindDeepChildIgnoreCase(av.root.transform, "SkillSlotClick");
        if (node == null)
        {
            var hit = new GameObject("SkillSlotClick", typeof(RectTransform), typeof(Image));
            hit.transform.SetParent(av.root.transform, false);
            hit.transform.SetAsLastSibling();
            var rt = hit.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = hit.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0f);   // 全透明，纯接射线
            img.raycastTarget = true;
            node = hit.transform;
        }

        var btn = node.GetComponent<Button>();
        if (btn == null)
        {
            btn = node.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
        }
        btn.targetGraphic = node.GetComponent<Image>();
        btn.onClick.RemoveAllListeners();
        int capture = index;
        btn.onClick.AddListener(() => OnSkillSlotClick(capture, av.root));
    }

    /// <summary>
    /// 技槽点击：按下标取本局技能 id（与 <see cref="UpdateRunSkillSlots"/> 同一取法）。空槽不响应。
    /// 手动模式（含引导局）= 释放：放得出去直接生效；放不出去按具体原因给明确轻提示，不再弹技能详情。
    /// 自动模式下点携带技能仍弹「技能详情」（此时技能由自动链释放）。
    /// </summary>
    void OnSkillSlotClick(int index, GameObject slotRoot)
    {
        var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
        string id = ids != null && index < ids.Count ? ids[index] : null;
        if (string.IsNullOrEmpty(id)) return;

        // 【2026-12-24 主人拍板「职业技能也是玩家手动释放」】职业技能（槽 0）任何模式下点击都优先尝试手动施放；
        // 其他携带技能仍按「自动」开关分流（手动模式点了就放，自动模式点图标看详情）。
        // 【2026-12-28 主人拍板】引导局也放开（能放就放）；放不出去改为提示具体原因，
        // 不再一律退回 SkillObtainPopupUI 详情弹窗 —— 原兜底把 CD / 无目标 / 满血等失败原因全吞掉了。
        if (PlayerSkillCastMode.IsManual || RunLoadout.IsCareerSkillId(id))
        {
            var bm = BattleManager.Instance;
            string failReason = null;
            if (bm != null && bm.TryUsePlayerSkillAt(index, out failReason)) return;
            string hint = string.IsNullOrEmpty(failReason) ? "当前无法释放技能" : failReason;
            Debug.Log($"[BattleUI] 技能点击释放失败: slot={index} id={id} reason={hint}");
            UIManager.Instance?.ShowToast(hint);
            return;
        }

        SkillObtainPopupUI.ShowFromId(id);
    }

    // ============================================================
    // 技能栏「自动」勾选框（2026-11-24 主人拍板）
    // 勾选 = 自动（默认）／取消 = 手动（点技能槽才放）
    // ============================================================

    /// <summary>「自动」节点缺失只报一次，别每次刷新刷屏。</summary>
    static bool _autoCastToggleWarned;

    /// <summary>
    /// 给预制体 <c>SkillBar/自动</c> 补点击层。外观是标准 Toggle 结构
    /// （<c>AgreeToggle/Background</c> + <c>AgreeToggle/Checkmark</c>）但<b>没有 Toggle 组件</b>，
    /// 按 <see cref="WireSkillSlotClick"/> 同款范式在运行时补透明 Image + Button（不改成预制体）。
    /// 勾选态的视觉 = <c>AgreeToggle/Checkmark</c> 的 SetActive。幂等：重复调用只重绑 onClick。
    /// </summary>
    void WireAutoCastToggle()
    {
        if (skillSlotRoot == null) return;
        var autoNode = FindDeepChildIgnoreCase(skillSlotRoot, "\u81EA\u52A8");   // 「自动」
        if (autoNode == null)
        {
            if (!_autoCastToggleWarned)
            {
                _autoCastToggleWarned = true;
                Debug.LogError("[BattleUI] SkillBar 下找不到「自动」节点 → 技能自动/手动开关无法点击，" +
                               "玩家会一直停留在自动模式（查 BattleUI 预制体 SkillBar 子节点名）");
            }
            return;
        }

        var toggle = FindDeepChildIgnoreCase(autoNode, "AgreeToggle");
        var check = toggle != null ? FindDeepChildIgnoreCase(toggle, "Checkmark") : null;
        if (check == null && !_autoCastToggleWarned)
        {
            _autoCastToggleWarned = true;
            Debug.LogError("[BattleUI] 「自动」节点下找不到 AgreeToggle/Checkmark → 勾选态不会随状态变化");
        }

        var btn = autoNode.GetComponent<Button>();
        if (btn == null)
        {
            var hitImg = autoNode.GetComponent<Image>();
            if (hitImg == null)
            {
                hitImg = autoNode.gameObject.AddComponent<Image>();
                hitImg.color = new Color(0f, 0f, 0f, 0f);   // 全透明，纯接射线
                hitImg.raycastTarget = true;
            }
            btn = autoNode.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = hitImg;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(TogglePlayerSkillCastMode);

        // 【2026-12-24 主人拍板】通关全局第 5 关以后「自动」勾选框才点亮；前期（引导局 + 1-1~1-5 未通关）恒灰并强制手动。
        // 锁定期若残留自动态，会一个技能都不等玩家点就自己放 —— 与「前期手动放技能」相悖，直接掰回手动。
        bool unlocked = IsAutoCastUnlocked();
        if (!unlocked && !PlayerSkillCastMode.IsManual) PlayerSkillCastMode.SetManual(true);
        btn.interactable = unlocked;
        ApplyAutoCastGray(autoNode, !unlocked);

        RefreshAutoCastCheckmark(check);

        // 【2026-12-24 主人拍板】前期教「手动点技能」，通关第 5 关放开自动后再告知一次。两条各自全局一次。
        TryShowCastModeGuide(autoNode, unlocked);
    }

    /// <summary>切一次：自动 ⇄ 手动。立即生效，不重开关卡、不重进战斗。</summary>
    void TogglePlayerSkillCastMode()
    {
        if (!IsAutoCastUnlocked()) return;   // 未解锁关卡：按钮置灰，这里再挡一层
        PlayerSkillCastMode.SetManual(!PlayerSkillCastMode.IsManual);
        // 切回手动时立即清掉当次战斗的反击追击锁，否则主角仍会追着刚才攻击者跑（重进战斗才恢复的原因）
        if (PlayerSkillCastMode.IsManual) Hero.Instance?.ClearRetaliate();
        if (skillSlotRoot != null)
        {
            var autoNode = FindDeepChildIgnoreCase(skillSlotRoot, "\u81EA\u52A8");
            var toggle = autoNode != null ? FindDeepChildIgnoreCase(autoNode, "AgreeToggle") : null;
            RefreshAutoCastCheckmark(toggle != null ? FindDeepChildIgnoreCase(toggle, "Checkmark") : null);
        }
    }

    /// <summary>勾选态 = 自动。手动时把勾去掉。</summary>
    static void RefreshAutoCastCheckmark(Transform check)
    {
        if (check == null) return;
        check.gameObject.SetActive(!PlayerSkillCastMode.IsManual);
    }

    // ============================================================
    // 「自动」开关的解锁门槛
    // 【2026-12-24 主人拍板】「当第5关通关以后勾选自动后可以自动打怪 自动放技能 自动行走」——
    // 门槛 = **通关**全局第 5 关（FeatureUnlock.AutoBattleOpen → HasStageCleared(1,4)），
    // 不是进入第 5 关（旧的 CurrentSubIndex0 >= 4 在进入 1-5 时就亮了，已纠正）。
    // 前期（引导局 + 第 5 关未通关）恒灰不可点且强制手动：手动走 + 自动普攻 + 手动点技能；
    // 通关第 5 关后勾选自动 = 自动打怪 + 自动放技能 + 自动行走（摇杆仍可手动干预）。
    // 判据统一走 FeatureUnlock.AutoBattleOpen（业务唯一门槛出口），不在这里另算章节下标。
    // ============================================================

    /// <summary>「自动」开关是否已解锁（通关全局第 5 关起；引导局恒不解锁）。进度取不到时按未解锁 —— 宁灰不亮。</summary>
    static bool IsAutoCastUnlocked()
    {
        // 引导局（Rules.Active / IsTutorialRun）恒灰 + 恒手动：这一场就是教「手动走 + 手动点技能放」的教学关，
        // 哪怕老档章节进度早就过了第 5 关也不放开。
        var bm = BattleManager.Instance;
        if (bm != null && (bm.IsTutorialRun || (bm.Rules != null && bm.Rules.Active))) return false;

        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        return FeatureUnlock.AutoBattleOpen(data);
    }

    /// <summary>变灰要覆盖的可见 Graphic：zidong 文字 + AgreeToggle 的框与勾（节点都没有 Image 之外的装饰）。</summary>
    static Graphic[] _autoCastVisuals;
    static Color[] _autoCastVisualColors;
    static bool _autoCastGrayApplied;
    static bool _autoCastVisualsWarned;

    /// <summary>首次（或跨局重建后）记录原色；之后不再重记，避免把灰色当成原色。</summary>
    static void EnsureAutoCastVisuals(Transform autoNode)
    {
        if (_autoCastVisuals != null && _autoCastVisuals.Length > 0 && _autoCastVisuals[0] != null) return;

        var list = new System.Collections.Generic.List<Graphic>(4);
        AddAutoCastGraphic(list, FindDeepChildIgnoreCase(autoNode, "zidong"));
        AddAutoCastGraphic(list, FindDeepChildIgnoreCase(autoNode, "Background"));
        AddAutoCastGraphic(list, FindDeepChildIgnoreCase(autoNode, "Checkmark"));

        _autoCastVisuals = list.ToArray();
        _autoCastVisualColors = new Color[list.Count];
        for (int i = 0; i < list.Count; i++) _autoCastVisualColors[i] = list[i].color;
        _autoCastGrayApplied = false;

        if (list.Count == 0 && !_autoCastVisualsWarned)
        {
            _autoCastVisualsWarned = true;
            Debug.LogError("[BattleUI] 「自动」下找不到 zidong / Background / Checkmark 任何一个 Graphic " +
                           "→ 前两关的置灰不会有任何视觉变化（查 BattleUI 预制体 SkillBar/自动 子树）");
        }
    }

    /// <summary>
    /// 一个节点上可能同时挂 Image 和 Text（<c>zidong</c> 就是 Image + Text），
    /// 必须<b>全取</b>：只取第一个会把「自动」二字的 Text 漏掉，字仍然是亮的。
    /// </summary>
    static void AddAutoCastGraphic(System.Collections.Generic.List<Graphic> list, Transform t)
    {
        if (t == null) return;
        var gs = t.GetComponents<Graphic>();
        for (int i = 0; i < gs.Length; i++)
            if (gs[i] != null) list.Add(gs[i]);
    }

    /// <summary>
    /// 置灰 / 还原（幂等）。灰值取全局禁用色 <see cref="PurchasePriceStyle.BuyDisabledColor"/>，
    /// 只改颜色，不动字号 / 尺寸 / 图片（美术归预制体）。
    /// </summary>
    static void ApplyAutoCastGray(Transform autoNode, bool gray)
    {
        EnsureAutoCastVisuals(autoNode);
        if (_autoCastVisuals == null || _autoCastVisuals.Length == 0) return;
        if (_autoCastGrayApplied == gray) return;

        Color grayColor = PurchasePriceStyle.BuyDisabledColor;
        for (int i = 0; i < _autoCastVisuals.Length; i++)
        {
            var g = _autoCastVisuals[i];
            if (g == null) continue;
            Color c = _autoCastVisualColors[i];
            g.color = gray ? new Color(grayColor.r, grayColor.g, grayColor.b, c.a) : c;
        }
        _autoCastGrayApplied = gray;
    }

    // ============================================================
    // 技能释放教学气泡（2026-11-25 建立，2026-12-13 按「前期手动」重写）
    // 两条独立气泡，各自全局只弹一次：
    //   ① 前期（自动开关灰）→ 「点技能图标手动释放」，教玩家自己点；
    //   ② 第 5 关解锁后   → 「可点亮自动释放」，告知自动已开放。
    // 只用一条软引导气泡（TutorialHintUI + DraftHintBubble）：不挖空、不挡点击、不显示手指箭头；
    // 3 秒自动收，点一下立刻收。2026-12-20 起只弹正式主线关（第一关起，引导局不弹）；裂隙 / 竞技场 / 副本不弹。
    // ============================================================

    /// <summary>① 手动释放气泡的全局一次性标记。</summary>
    // v5：v4 标记已被引导局消费过（旧口径「引导局也弹」），换 key 保证改到第一关后还能再弹一次。
    const string ManualCastGuidePrefsKey = "RiftGuide_ManualCastHint_v5";

    /// <summary>② 自动已开放气泡的全局一次性标记。</summary>
    const string AutoCastOpenGuidePrefsKey = "RiftGuide_AutoCastOpenHint_v1";

    /// <summary>① 文案：前期教手动点技能。</summary>
    const string ManualCastGuideText = "点技能图标手动释放";

    /// <summary>② 文案：通关第 5 关后告知自动已开放。</summary>
    const string AutoCastOpenGuideText = "勾选自动：自动打怪推图";

    /// <summary>本条气泡专用版式：气泡本体允许出屏（尖角正对「自动」开关），文字单独补偿留屏内。</summary>
    static readonly TutorialHintUI.HintLayout ManualCastBubbleLayout = new TutorialHintUI.HintLayout
    {
        BubbleWidth = 300f,   // 【2026-11-25 主人「框可以宽点」】240→280；2026-12-13 文案加长再放宽到 300
        BubbleHeight = 160f,
        BubbleAllowOffscreenKeepTextIn = true,
        BubbleOffsetX = 10f,  // 2026-12-31 主人「偏右点往下点」：水平 -30 → +10（右移 40px），文字仍由补偿留屏内
        BubbleOffsetY = -24f, // 2026-12-31 主人「偏右点往下点」：原贴目标上沿 24px → 0，气泡整体下移 24px
    };

    /// <summary>
    /// 技能释放气泡的唯一入口（幂等，每次刷技槽都会走一遍，靠 PlayerPrefs 标记只弹一次）。
    /// unlocked=true → 第 5 关已放开自动，弹「已可点亮自动释放技能」；
    /// unlocked=false → 前期锁定期，弹「点技能图标手动释放」。
    /// 【2026-11-25 主人拍板「就一个框：出 3 秒、点击消失、有别的弹窗就让位，别影响流程」】
    /// 条件齐了才弹：3 秒自动收（TutorialHintUI 计时）/ 点击即收（SetTapToHideOnce）。
    /// 【2026-12-24 修「黑幕的时候出现引导玩家勾选自动」】黑幕 / Loading / 章节卡 / 剧情 / 台词 / 硬引导 /
    /// 弹窗占用期间不弹也不烧一次性标记，揭开后由 RetryPendingCastModeGuide 补弹。
    /// </summary>
    void TryShowCastModeGuide(Transform autoNode, bool unlocked)
    {
        if (!isActiveAndEnabled) return;
        // 先抽中技能再弹：没技能时教「怎么放」没有意义（抽中技能会刷技槽走这里）。
        // 2026-12-24：职业技能固定占槽 0，技能栏恒有技能可点，第一关开局即满足。
        var skills = RunLoadout.SkillBarIds();
        if (skills == null || skills.Count == 0) return;
        var target = autoNode as RectTransform;
        if (target == null) return;
        var bm = BattleManager.Instance;
        // 【2026-12-20 主人「把引导那个点击手动释放的弹窗去掉，改成第一关开启」】
        // 引导局点了技能没反应，教学气泡留在引导局没有意义 → 引导局不弹，改到正式主线第一关起弹。
        // 注意 IsFormalMainRun 对引导局也为真（Mode.Id=Normal），必须显式排除 IsTutorialRun。
        // 气泡全局一次（PlayerPrefs）：玩家进正式第一关、抽中技能后自然弹一次。裂隙 / 竞技场 / 副本仍不弹。
        bool allow = bm != null && bm.IsFormalMainRun && !bm.IsTutorialRun;
        if (!allow) return;

        // 【2026-12-24 修「黑幕的时候出现引导玩家勾选自动」】黑幕 / 过场 Loading / 章节卡 / 剧情（含 PlayIntroVeil
        // 揭示黑幕）/ 硬引导 / 弹窗占用或角色尚不能行动时一律不弹，也不写 PlayerPrefs 一次性标记；
        // 等黑幕揭开后由 TickRunSkillSlots 的 RetryPendingCastModeGuide 补弹给玩家看。
        if (IsCastModeGuideOverlayBusy(bm)) return;

        string key = unlocked ? AutoCastOpenGuidePrefsKey : ManualCastGuidePrefsKey;
        if (PlayerPrefs.GetInt(key, 0) != 0) return;
        string text = unlocked ? AutoCastOpenGuideText : ManualCastGuideText;

        var hint = TutorialHintUI.Instance;
        if (hint == null) return;

        // 【2026-12-13 修·引导被技能栏挡住】技能栏嵌套 Canvas 固定 ≥ BattlePopup+1(301)，
        // 引导基准已改为 TutorialHint = BattlePopup+2(302) 稳定压过它 → 这里不再需要一次性抬层。
        hint.SetBannerSpriteOnce(BattleManager.DraftHintBubble);   // 气泡底框 + 尖角指「自动」
        // 【2026-12-31 主人拍板·方向2】通关第 5 关引导勾选自动这条气泡（unlocked）：
        // 时长 3f→6f，且关掉「软引导期间点 UI 按钮即收」——它正浮在底部技能栏上方，玩家手在附近乱点会把它秒关（体感不到 1 秒）。
        // 前期手动气泡（unlocked=false）维持原 3f + 点按钮即收，不受影响。
        float autoHide = unlocked ? 6f : 3f;
        if (unlocked) hint.SetNoTapToHideOnButtonOnce(true);
        hint.Show(text, target, autoHide, false, ManualCastBubbleLayout,
                  ignoreHeadTalkGuard: false);   // 2026-12-24 修：头顶台词在播不抢屏，改由揭开后再补弹
        // 被台词 / 别的提示占屏挡掉时 Show 不会生效：这次不记标记，下次刷技槽再试。
        if (!hint.IsVisible)
        {
            hint.Hide();   // 清掉一次性底框，别串给下一条引导
            return;
        }
        if (hint.CurrentHint != text) return;   // 被别的提示占用：不抢、不记标记

        // 【2026-12-31 自检修正】自动施放气泡（unlocked）不挂「点任意处即收」：否则它仍会被任意点击秒关，
        // 与上面关掉「点 UI 按钮即收」的意图冲突；只靠 6 秒自动收起。前期手动气泡维持点哪收哪。
        if (!unlocked) hint.SetTapToHideOnce(true);
        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();
        Debug.Log($"[BattleUI] 技能释放气泡已弹出（{(unlocked ? "自动已开放" : "前期手动")}）：{text}（{autoHide:0}s，{(unlocked ? "自动收起" : "点击即收")}，全局一次）");
    }

    /// <summary>黑幕 / Loading / 章节卡 / 剧情 / 弹窗占用判定（口径对齐 BattleJoystick.IsBlockedByOverlay 的黑幕与遮罩项）。</summary>
    static bool IsCastModeGuideOverlayBusy(BattleManager bm)
    {
        if (bm == null || !bm.UnitsCanAct) return true;    // 黑幕揭幕 / 队伍进场 / 关间切关 / 结算
        if (Time.timeScale <= 0.01f) return true;          // 暂停 / 剧情三选一等
        if (BattleLoadingOverlay.IsShowing || SceneLoadingCoordinator.IsActive) return true;  // 黑屏 Loading 过场
        if (ChapterSplashOverlay.BattleSplashPending) return true;
        if (ChapterSplashOverlay.Current != null && !ChapterSplashOverlay.Current.IsFinished) return true;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return true;   // 含剧情 PlayIntroVeil 揭示黑幕
        if (BattleAmbienceBanner.IsTextBannerShowing) return true;
        var hint = TutorialHintUI.Instance;
        if (hint != null && hint.IsHardGuideActive) return true;
        if (SettingsPopupUI.IsBlockingSoftGuide) return true;
        if (LevelUpDraftUI.IsShowing || LevelUpPopup.IsShowing || RewardPopupUI.IsShowing
            || FeatureUnlockPopupUI.IsShowing || MercGainCinematicUI.IsShowing)
            return true;
        return false;
    }

    /// <summary>未弹过的一次性技能释放气泡：黑幕/剧情揭开后补弹（已写 PlayerPrefs 时立即 return，零查找开销）。</summary>
    void RetryPendingCastModeGuide()
    {
        bool unlocked = IsAutoCastUnlocked();
        string key = unlocked ? AutoCastOpenGuidePrefsKey : ManualCastGuidePrefsKey;
        if (PlayerPrefs.GetInt(key, 0) != 0) return;
        if (skillSlotRoot == null) return;
        var autoNode = FindDeepChildIgnoreCase(skillSlotRoot, "\u81EA\u52A8");
        if (autoNode == null) return;
        TryShowCastModeGuide(autoNode, unlocked);
    }

    /// <summary>上次诊断输出的特征串，避免每次刷新都刷屏。</summary>
    string _lastSkillDiagKey = "\u0000";

    /// <summary>
    /// 4 个技槽不显示时的定位日志：一次就能分清是「节点没绑上 / 被关掉」还是「本局没有技能」。
    /// 只在结果特征变化时输出，不做任何显示上的改动。
    /// </summary>
    void LogRunSkillDiagnostics(System.Collections.Generic.List<string> ids)
    {
        if (runSkillSlots == null) return;
        var sb = new System.Text.StringBuilder();
        sb.Append("loadoutActive=").Append(RunLoadout.IsActive)
          .Append(" ids=").Append(ids == null ? "null" : string.Join(",", ids));
        if (SkillRegistry.Instance == null) sb.Append(" SkillRegistry=NULL");
        for (int i = 0; i < runSkillSlots.Count; i++)
        {
            var s = runSkillSlots[i];
            sb.Append(" | #").Append(i).Append(' ');
            if (s == null) { sb.Append("slot=null"); continue; }
            sb.Append("root=").Append(s.root == null ? "null"
                      : (s.root.activeInHierarchy ? "on" : "OFF"));
            sb.Append(" img=").Append(s.avatarImage == null ? "NO-IMG"
                      : (s.avatarImage.sprite != null ? s.avatarImage.sprite.name : "no-sprite"));
        }
        string key = sb.ToString();
        if (string.Equals(key, _lastSkillDiagKey)) return;
        _lastSkillDiagKey = key;
        Debug.Log("[BattleUI-技槽诊断] " + key);
    }

    /// <summary>
    /// 2026-10-09 主人拍板：佣兵技能槽 / 头像只服务「真正入队」的佣兵。
    /// 引导局「塔克天降」的演出替身会 SpawnMercenary 进 MercenaryManager._activeMercs、
    /// 并 SetupBattleSkills 挂上 MercSkillCaster，但此时玩家还没走第 2 抽把他招入队
    /// （hireId 已写入却不在 RunLoadout.mercs 里）。若不过滤，玩家会在塔克入队前就看到
    /// 他头像旁的技能槽并转 CD，与「没招募就不该出现」相悖。
    /// 同一语义只此一处：是否「在队」= 当前局 RunLoadout 里有没有这条 hireId。
    /// </summary>
    static bool MercIsInParty(Mercenary m)
    {
        if (m == null) return false;
        // 2026-10-09 复查修复：非局内（旧存档兜底路径，BattleManager 开局 SpawnMercenaries 分支）
        // RunLoadout 未激活，不能恒判 false——否则该路径下头像栏照常显示佣兵、技能槽却整槽隐藏且不转 CD。
        // 非局内回退旧判据：有 hireId 即视为在队（与 2026-09-17「没有佣兵不显示」口径一致）。
        if (!RunLoadout.IsActive) return !string.IsNullOrEmpty(m.hireId);
        if (string.IsNullOrEmpty(m.hireId)) return false;
        return RunLoadout.HasMerc(m.hireId);
    }

    /// <summary>刷新底部 5 个装备快捷槽：头 / 胸 / 脚 / 主手 / 副手（暂不做「手」和「披风」）。</summary>
    public void UpdateEquipQuickSlots()
    {
        if (equipQuickSlots == null || equipQuickSlots.Count == 0) return;
        var bag = BattleBagSystem.Instance;
        for (int i = 0; i < equipQuickSlots.Count; i++)
        {
            var slot = equipQuickSlots[i];
            if (slot == null) continue;
            slot.Bind(bag != null ? bag.GetEquippedInSlot(slot.slotType) : null);
        }
    }

    /// <summary>
    /// 刷新佣兵自带技能槽（MercSlot1/skill、MercSlot2/skill）。
    /// 注意：这是**佣兵自己的技能**，和上面 4 个玩家被动技槽是两套，不要共用。
    /// 佣兵技能同样由 MercSkillCaster 自动释放，这里只表现 图标 / 充能 / 冷却。
    /// 没有对应佣兵或该佣兵没配技能时整槽隐藏，不露空框。
    /// </summary>
    public void UpdateMercSkillSlots()
    {
        if (mercSkillSlots == null || mercSkillSlots.Count == 0) return;
        var mm = MercenaryManager.Instance;
        // 【2026-12-24 主人拍板「技能按佣兵自己的走」】必须按槽位名单对齐（同角色卡口径）：
        // GetActiveMercs() 在阵亡 Destroy 后会压缩前移，直接 mercs[i] 会把后面佣兵的技能画到前一张卡上。
        var mercs = AlignedActiveMercsForSlots(mm);

        for (int i = 0; i < mercSkillSlots.Count; i++)
        {
            var slot = mercSkillSlots[i];
            if (slot == null || slot.root == null) continue;

            var m = (mercs != null && i < mercs.Count) ? mercs[i] : null;
            var caster = m != null ? m.SkillCaster : null;
            // 2026-10-09 主人拍板：没入队的演出替身（如引导天降塔克）不显示技能槽
            bool inParty = MercIsInParty(m);
            bool active = inParty && caster != null && caster.HasActiveSkill;
            // 【2026-11-30 队伍主动技位】这轮没分到技位（队伍名额不够）→ 槽位保留、图标灰显。
            // 整槽隐藏会被当成 bug（玩家以为招了人把技能弄丢），灰显才看得出「人在、技位被占」。
            bool benched = !active && inParty && MercTeamSkillSlots.IsBenched(m);
            bool show = active || benched;
            // 没有佣兵 / 该佣兵表里没配主动技：整槽隐藏，既不留空框也不留「空」字。
            // （2026-09-17 用户口径：没有佣兵时不用显示佣兵技能图标。）
            slot.root.SetActive(show);
            if (!show)
            {
                slot.SetAvatar(null);
                if (slot.labelText != null) slot.labelText.gameObject.SetActive(false);
                slot.SetLevelText("");
                slot.SetEnergyFill(0f);
                if (slot.cooldownText != null) slot.cooldownText.gameObject.SetActive(false);
                slot.SetCooldownRatio(0f, false);
                slot.SetNewBadge(false);
                continue;
            }

            // 灰显的槽画「他本来会放的技能」图标，让玩家知道被挤掉的是哪个技
            string skillId = active ? caster.ActiveSkillId : MercTeamSkillSlots.CandidateSkillId(m?.hireId, m?.mercId);
            slot.SetAvatar(MercSkillTable.LoadIcon(skillId));
            slot.SetBenched(benched);
            if (!active)
            {
                if (slot.labelText != null) slot.labelText.gameObject.SetActive(false);
                slot.SetLevelText("");
                if (slot.cooldownText != null) slot.cooldownText.gameObject.SetActive(false);
                slot.SetCooldownRatio(0f, false);
                slot.SetNewBadge(false);
                slot.SetEnergyFill(0f);
                continue;
            }
            // 【2026-10-06 主人拍板】佣兵技能刚抽到时右上角亮「新」，点「继续」后清。
            slot.SetNewBadge(NewLootMarks.Has(NewLootMarks.KindSkill, caster.ActiveSkillId));
            // 2026-10-06：底部细条语义由「充能」改为「剩余 MP 比例」（仍 0~1）
            slot.SetEnergyFill(BattleManager.Instance != null ? BattleManager.Instance.GetMercMp(i) : 0f);
        }
    }

    /// <summary>
    /// 场上存活佣兵按「出战槽位名单」对齐（与角色卡头像同一套 BuildMercSlotLists + AlignActiveMercsToSlots）：
    /// 佣兵技能槽要跟它那张卡上的佣兵本人走，不能按压缩后的 GetActiveMercs() 下标硬取。
    /// </summary>
    static List<Mercenary> AlignedActiveMercsForSlots(MercenaryManager mm)
    {
        BuildMercSlotLists(out List<string> mercIds, out List<string> mercHireIds, mm);
        return AlignActiveMercsToSlots(mercIds, mercHireIds, mm);
    }

    string _lastMercSkillKey = "\u0000";

    /// <summary>逐帧刷佣兵技能充能 / 冷却；佣兵进出队或换人时整槽重建。</summary>
    void TickMercSkillSlots()
    {
        if (mercSkillSlots == null || mercSkillSlots.Count == 0) return;
        var mm = MercenaryManager.Instance;
        var mercs = AlignedActiveMercsForSlots(mm);

        string key = "";
        if (mercs != null)
        {
            for (int i = 0; i < mercs.Count && i < mercSkillSlots.Count; i++)
                key += (mercs[i] != null && mercs[i].SkillCaster != null
                           ? mercs[i].SkillCaster.ActiveSkillId : "-") + ",";
        }
        if (!string.Equals(key, _lastMercSkillKey))
        {
            _lastMercSkillKey = key;
            UpdateMercSkillSlots();
        }

        for (int i = 0; i < mercSkillSlots.Count; i++)
        {
            var slot = mercSkillSlots[i];
            if (slot == null || slot.root == null || !slot.root.activeSelf) continue;
            var m = (mercs != null && i < mercs.Count) ? mercs[i] : null;
            // 2026-10-09 主人拍板：没入队的演出替身不转 CD（与 UpdateMercSkillSlots 同一判据 MercIsInParty）
            if (!MercIsInParty(m)) continue;
            var caster = m != null ? m.SkillCaster : null;
            if (caster == null) continue;
            // 灰显槽（队伍技位没分到）既不刷蓝也不刷 CD，保持 SetBenched 的灰态
            if (!caster.HasActiveSkill) { slot.SetEnergyFill(0f); continue; }

            slot.SetEnergyFill(BattleManager.Instance != null ? BattleManager.Instance.GetMercMp(i) : 0f);
            // 冷却遮罩 → TickCooldownMasks（每帧顺滑更新，不在这里节流）
        }
    }

    // —— 冷却遮罩单独每帧更新 ——
    // TickRunSkillSlots / TickMercSkillSlots 被 LiveBarInterval=0.1s 节流（10 帧/秒），
    // 用这个频率更新 Radial360 冷却遮罩会一顿一顿的（主人 2026-11-11 反馈）。
    // 所以把遮罩填充率 + 数字倒计时拆出来，每帧 Update 里调。

    /// <summary>每帧顺滑更新所有技能槽的冷却遮罩填充率 + 数字倒计时。</summary>
    void TickCooldownMasks()
    {
        // 玩家 4 个被动技槽
        if (runSkillSlots != null && runSkillSlots.Count > 0)
        {
            var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
            var sys = SkillSystem.Instance;
            for (int i = 0; i < runSkillSlots.Count; i++)
            {
                var slot = runSkillSlots[i];
                if (slot == null) continue;
                bool has = ids != null && i < ids.Count;
                if (!has)
                {
                    slot.SetCooldownRatio(0f, false);
                    continue;
                }
                float cd = sys != null ? sys.GetPlayerSkillCooldownRemaining(i) : 0f;
                float total = sys != null ? sys.GetPlayerSkillCooldownTotal(i) : 0f;
                slot.SetCooldownRatio(total > 0f ? cd / total : 0f);
                // 数字倒计时（整秒跳变，每帧设也没事，值不变 fillAmount 不会刷 UI）
                slot.SetCooldownText(cd > 0.05f ? Mathf.CeilToInt(cd).ToString() : "");
            }
        }

        // 佣兵自带技能槽（角色卡上那个）：同样按槽位对齐后的佣兵取冷却，避免阵亡压缩后错位
        if (mercSkillSlots != null && mercSkillSlots.Count > 0)
        {
            var mm = MercenaryManager.Instance;
            var mercs = AlignedActiveMercsForSlots(mm);
            for (int i = 0; i < mercSkillSlots.Count; i++)
            {
                var slot = mercSkillSlots[i];
                if (slot == null || slot.root == null || !slot.root.activeSelf) continue;
                var m = (mercs != null && i < mercs.Count) ? mercs[i] : null;
                if (!MercIsInParty(m)) continue;
                var caster = m != null ? m.SkillCaster : null;
                if (caster == null || slot.cooldownMask == null) continue;

                float cd = caster.CooldownRemain;
                float total = caster.CooldownTotal;
                slot.SetCooldownRatio(total > 0f ? cd / total : 0f);
            }
        }

        // 【2026-12-30 B2】驱动技能槽「冷却结束就绪弹跳」（每帧，unscaled）
        float unscaledDt = Time.unscaledDeltaTime;
        if (runSkillSlots != null)
        {
            for (int i = 0; i < runSkillSlots.Count; i++)
                runSkillSlots[i]?.TickCooldownReadyFlash(unscaledDt);
        }
        if (mercSkillSlots != null)
        {
            for (int i = 0; i < mercSkillSlots.Count; i++)
                mercSkillSlots[i]?.TickCooldownReadyFlash(unscaledDt);
        }
    }

    string _lastSkillKey = "\u0000";

    /// <summary>「槽上有技能但图标是空」只报一次，别每帧刷屏（2026-10-11 主人报「图标显示一下又不见了」）。</summary>
    static bool _iconLostWarned;

    /// <summary>逐帧（0.1s 节流）刷技能槽充能 / 冷却；技能列表变了就整槽重建。</summary>
    void TickRunSkillSlots()
    {
        if (runSkillSlots == null || runSkillSlots.Count == 0) return;

        var ids = RunLoadout.IsActive ? RunLoadout.SkillBarIds() : null;
        string key = ids == null ? "" : string.Join(",", ids);
        if (!string.Equals(key, _lastSkillKey))
        {
            _lastSkillKey = key;
            UpdateRunSkillSlots();
        }
        else
        {
            // 开局黑幕期间被 IsCastModeGuideOverlayBusy 推迟的气泡，揭开后在这里补弹
            RetryPendingCastModeGuide();
        }

        var bm = BattleManager.Instance;
        var sys = SkillSystem.Instance;
        for (int i = 0; i < runSkillSlots.Count; i++)
        {
            var slot = runSkillSlots[i];
            if (slot == null) continue;
            bool has = ids != null && i < ids.Count;

            // 【2026-10-11 主人报「抽中时图标能显示一下 然后又不见了」】
            // UpdateRunSkillSlots 明明设上了 sprite（日志实证 img=技能id），之后却看不到 ——
            // 若此处发现「有技能但图标为空」，说明中途被谁清掉/换掉了图标层。只报一次，不兜底，
            // 把节点信息打全（名字/父/激活/alpha）让主人下一把抓到现行。
            if (has && !_iconLostWarned
                && (slot.avatarImage == null || slot.avatarImage.sprite == null))
            {
                _iconLostWarned = true;
                var img = slot.avatarImage;
                Debug.LogError("[BattleUI] 技槽图标丢失现行：槽 #" + i + " 有技能 " +
                               (ids != null ? ids[i] : "?") + " 但 sprite 为空" +
                               " img=" + (img == null ? "NULL（图标层被删/换）" : img.name) +
                               " 父=" + (img != null && img.transform.parent != null ? img.transform.parent.name : "?") +
                               " 激活=" + (img != null && img.gameObject.activeInHierarchy) +
                               " alpha=" + (img != null ? img.color.a : -1f));
            }

            // 纯冷却制：能量条隐藏（PLAYER_SKILL_USE_ENERGY 置 true 可退回）
            slot.SetEnergyFillVisible(GameConfig.PLAYER_SKILL_USE_ENERGY);
            if (GameConfig.PLAYER_SKILL_USE_ENERGY)
                slot.SetEnergyFill(has && bm != null ? bm.GetPlayerSkillEnergy(i) : 0f);
            if (!has)
            {
                // 缺陷3：空槽（技能已卸下）清掉上一次残留的状态
                slot.SetMpShortage(false);
                continue;
            }
            // 2026-10-06：蓝不够这一发 → 头像压暗，让玩家一眼看出「这个现在放不出来」。
            // 无蓝技能（耗蓝 0）永远不压暗 —— 它们是地板节奏，照常按 CD 放。
            float mpNeed = PlayerSkillDefs.MpCostOf(ids[i]);
            slot.SetMpShortage(bm != null && mpNeed > 0f && !bm.CanAffordPlayerMp(mpNeed));
            // 冷却遮罩 / 数字倒计时 → TickCooldownMasks（每帧顺滑更新，不在这里节流）
        }
    }

    /// <summary>自动战斗未接线：隐藏按钮；若仍被点到只 Toast，不改战斗 AI。</summary>
    void BindAutoBattleUnavailable()
    {
        if (autoButton == null) return;
        autoButton.onClick.RemoveListener(OnAutoBattleUnavailableClicked);
        autoButton.onClick.AddListener(OnAutoBattleUnavailableClicked);
        autoButton.gameObject.SetActive(false);
        if (BattleManager.Instance != null)
            BattleManager.Instance.isAutoBattle = false;
    }

    void OnAutoBattleUnavailableClicked()
    {
        if (BattleManager.Instance != null)
            BattleManager.Instance.isAutoBattle = false;
        UIManager.Instance?.ShowToast("未开放");
    }

    /// <summary>
    /// 暂停已收进设置弹窗（SettingsPopupUI：继续/撤离），这里不再维护独立的暂停面板。
    /// 头像/槽位也不再接手动释放：技能由 PlayerSkillPassive / MercSkillCaster 自动放。
    /// </summary>

    /// <summary>更新技能区圆形头像</summary>
    public void UpdateSkillAvatars()
    {
        var mm = MercenaryManager.Instance;
        if (playerSkillAvatar != null)
            playerSkillAvatar.SetAvatar(mm != null ? mm.GetPlayerIcon() : null);

        bool tutorialMerc = TutorialDirector.Instance != null && TutorialDirector.Instance.ShowMercHud;
        if (GameConfig.SOLO_PLAYER_BATTLE && !tutorialMerc) return;

        if (tutorialMerc)
        {
            var mercs = mm != null ? mm.GetActiveMercs() : null;
            Mercenary m0 = (mercs != null && mercs.Count > 0) ? mercs[0] : null;
            // 教程技能圆优先佣兵头像（H011），勿错绑技能图
            string hire = m0 != null && !string.IsNullOrEmpty(m0.hireId)
                ? m0.hireId
                : StoryProgress.TutorialMercHireId;
            Sprite icon = MercPortraitSprites.GetHead(hire)
                ?? (m0 != null && mm != null ? mm.GetIcon(m0.mercId) : null)
                ?? GetMercSkillIcon(m0);
            merc1SkillAvatar?.SetAvatar(icon);
            // 2026-10-06：蓝条只看「这个技能有没有蓝」—— 无蓝技能（物攻/防御/被动）纯 CD，不显示蓝条。
            if (mercSlot1 != null && m0 != null)
                mercSlot1.SetEnergyEnabled(m0.SkillCaster != null && m0.SkillCaster.HasActiveSkill
                                           && m0.SkillCaster.MpType != MpArchetype.None);
            return;
        }

        var mercIds = mm != null ? mm.GetActiveMercIds() : new List<string>();
        var mercsList = mm != null ? mm.GetActiveMercs() : null;
        if (merc1SkillAvatar != null)
            merc1SkillAvatar.SetAvatar(GetMercSkillIconAt(mercsList, 0) ?? GetMercPortraitAt(mm, mercIds, 0));
        if (merc2SkillAvatar != null)
            merc2SkillAvatar.SetAvatar(GetMercSkillIconAt(mercsList, 1) ?? GetMercPortraitAt(mm, mercIds, 1));
    }

    static Sprite GetMercSkillIcon(Mercenary m)
    {
        if (m?.SkillCaster == null || !m.SkillCaster.HasActiveSkill) return null;
        return MercSkillTable.LoadIcon(m.SkillCaster.ActiveSkillId);
    }

    static Sprite GetMercSkillIconAt(List<Mercenary> mercs, int index)
    {
        if (mercs == null || index < 0 || index >= mercs.Count) return null;
        return GetMercSkillIcon(mercs[index]);
    }

    static Sprite GetMercPortraitAt(MercenaryManager mm, List<string> mercIds, int index)
    {
        if (mm == null || mercIds == null || index < 0 || index >= mercIds.Count) return null;
        var mercs = mm.GetActiveMercs();
        if (mercs != null && index < mercs.Count && mercs[index] != null && !string.IsNullOrEmpty(mercs[index].hireId))
            return MercPortraitSprites.GetHead(mercs[index].hireId) ?? mm.GetIcon(mercs[index].mercId);
        var hireIds = mm.GetActiveMercHireIds();
        if (hireIds != null && index < hireIds.Count && !string.IsNullOrEmpty(hireIds[index]))
            return MercPortraitSprites.GetHead(hireIds[index]) ?? mm.GetIcon(mercIds[index]);
        return mm.GetIcon(mercIds[index]);
    }

    /// <summary>
    /// 更新技能头像能量（玩家=0；佣兵 = 1..N，对应编队位 0..N-1，N = RunLoadout.MaxRunMercs）
    /// </summary>
    public void UpdateSkillEnergy(int skillIndex, float energyRatio)
    {
        // skillIndex 0 = 玩家。**玩家头像下第二条已改为「雷击奥义充能」**（见 SetUltCharge），
        // 这里不能再写 skill 能量，否则两边抢同一个 lanBarFill 会互相覆盖。
        // 玩家 4 个被动技各自有独立能量条（RunSkillBarUI），第二条不必再重复显示技能能量峰值。
        if (skillIndex == 0) return;

        // 佣兵槽按下标取（skillIndex 1..N → 编队位 0..N-1），别再为第 3 位抄一段 else if
        var slot = MercSlotAt(skillIndex - 1);
        if (slot == null) return;
        if (!slot.EnergyEnabled) energyRatio = 0f;
        slot.SetEnergy(energyRatio);
    }

}
