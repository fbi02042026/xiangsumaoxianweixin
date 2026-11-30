using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// 角色栏：玩家与三名佣兵的头像、血蓝条、布局修正。
/// BattleUI 的 partial 分部，与 BattleUI.cs 同属一个类，成员签名保持原名。
/// </summary>
public partial class BattleUI : MonoBehaviour
{
    /// <summary>
    /// 【2026-10-06 主人拍板】佣兵头像框右上角<b>不显示技能角标</b> ——
    /// 佣兵技能由 <c>MercSkillCaster</c> <b>自动释放</b>（<c>MercSkillMigrate.IsMercSkillAutoCast() == true</c>），
    /// 玩家既不需要看、也没有手动点击入口，图标一律隐藏。
    ///
    /// <para>旧口径（2026-09-26）只关 index 0 那一个槽，其余槽照旧显示 —— 现已作废，
    /// <b>全部佣兵槽都不显示</b>。旧开关 <c>HideFirstMercSkillBadge</c> 一并删除
    ///（铁律：不留 <c>xxxEnabled</c> 开关）—— 两处调用点直接写 <c>SetSkillBadge(null)</c>。</para>
    /// </summary>

    /// <summary>
    /// 只刷新玩家头像下的第二条（雷击奥义充能）。
    /// 击杀充能时由 HeroThunderUltimate 回调这里，避免动用完整的 UpdateCharacterSlots
    /// （那会连带刷新三名佣兵与布局，击杀频繁时没必要）。
    /// </summary>
    public void RefreshPlayerUltBar()
    {
        if (playerSlot == null) return;
        var ult = HeroThunderUltimate.Instance;
        // 【2026-10-16 主人拍板「0/10 没用就去掉」】奥义关闭时 SetUltCharge 内部整条隐藏，
        // 不再按旧口径显示「0/10」。
        if (ult == null)
            playerSlot.SetUltCharge(0f, 0, GameConfig.THUNDER_ULT_NEED_MIN, false);
        else
            playerSlot.SetUltCharge(ult.ChargeRatio, ult.Charge, ult.Need, ult.IsCasting);
    }

    /// <summary>
    /// 刷新三张角色卡的蓝色盾条（抵扣型护盾：玩家自身盾 + 佣兵 SK008 全队盾，两层并存）。
    /// 与血条分开刷：护盾掉值 / 到期时血量数字不一定变，不能挂进 RefreshLiveBars 的
    /// 「血量有变化才刷」判定里，否则盾条会卡在旧值不消失。
    /// </summary>
    public void RefreshShieldBars()
    {
        var passive = PlayerPassiveCombat.Instance;
        if (playerSlot != null)
        {
            // 玩家槽两层盾合并成一条显示（自身盾 + 团队盾互不影响，条只表达当前/上限比例）
            playerSlot.SetShield(passive != null ? passive.SelfShieldAmount + passive.TeamShieldAmount : 0f,
                                 passive != null ? passive.SelfShieldMax + passive.TeamShieldMax : 0f);
        }

        var mercs = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetActiveMercs() : null;
        for (int i = 0; i < RunLoadout.MaxRunMercs; i++)
            RefreshMercShield(MercSlotAt(i), mercs, i);
    }

    static void RefreshMercShield(CharacterSlotUI slot, List<Mercenary> mercs, int index)
    {
        if (slot == null) return;
        var runner = (mercs != null && index < mercs.Count && mercs[index] != null)
            ? mercs[index].PassiveRunner
            : null;
        if (runner == null)
        {
            slot.SetShield(0f, 0f);
            return;
        }
        slot.SetShield(runner.ShieldAmount, runner.ShieldMax);
    }

    /// <summary>
    /// 更新角色栏
    /// </summary>
    public void UpdateCharacterSlots()
    {
        var mm = MercenaryManager.Instance;

        // 玩家槽位
        if (playerSlot != null)
        {
            if (playerSlot.lockedOverlay != null)
                playerSlot.lockedOverlay.SetActive(false);
            var hero = Hero.Instance;
            if (hero != null)
            {
                float maxHp = hero.attr.GetAttr(AttrType.MaxHp);
                // 等级系统已停用（2026-09-14）：局内不再显示 Lv，属性只由天赋/装备决定
                playerSlot.UpdateSlot(PlayerIdentity.DisplayName, hero.level, hero.currentHp, maxHp, showLevel: false);
            }
            // 玩家头像对接；玩家技能走底部 4 个被动槽，头像右上角不放技能图标
            Sprite playerIcon = mm != null ? mm.GetPlayerIcon() : null;
            playerSlot.SetPortrait(playerIcon);
            // 头像框：玩家默认普通，日后「大厅考证」提档只改 MercHireSession.PlayerFrameRarity
            playerSlot.SetFrame(MercHireSession.LoadPlayerPortraitFrame());
            playerSlot.SetSkillBadge(null);
            // 【2026-10-08 主人拍板】常驻战力接<b>玩家头像下面</b>的「战斗力」节点
            // （预制体 PlayerSlot → 战斗力：标题 zhandouli 是静态贴图，数字位由代码按位换图）。
            // 不再运行时建树 / 加载图集 —— 取不到节点由 AttachToPowerNode 自己打 Error。
            PlayerPowerHud.Ensure(hero != null ? hero.transform : null)
                          .AttachToPowerNode(playerSlot);
            // 【2026-11-22 主人拍板还原】玩家槽职业角标回到四分类徽标（物攻/防御/法术/恢复），
            // 与佣兵槽同一套：玩家职业名换算到四分类后取图，唯一出口 JobIconResolver.CombatBadge。
            // 11-21 曾改成专属武器 icon（游侠=弓、剑盾=蓝盾剑、法师=法杖），主人要求还原。
            var selJob = PlayerJobDefs.GetSelected();
            playerSlot.SetJobIcon(PlayerJobDefs.TryLoadCombatBadgeIcon(selJob));
            // 第二条 = 雷击奥义充能（开关关闭也显示 0/N 空条，不隐藏）
            RefreshPlayerUltBar();
        }

        if (GameConfig.SOLO_PLAYER_BATTLE || TutorialDirector.IsTutorialBattle)
        {
            ApplySoloBattleHud();
            if (TutorialDirector.Instance != null && TutorialDirector.Instance.ShowMercHud)
                RefreshTutorialMercSlot(mm);
            return;
        }

        // 佣兵槽位（根据酒馆等级解锁 + 存档出战佣兵）
        //
        // 2026-10-09 主人拍板（根因修复）：「列表与槽索引错位」。
        // 局内佣兵只存在于 RunLoadout（出战序即槽序），存档 hiredMercs 在局内是空的 ——
        // 旧实现却拿存档列表 GetActiveMercIds()/GetActiveMercHireIds() 当槽位判据，
        // 与 ResolveMercSlotCount（走 RunLoadout）的槽数不同源：抽到佣兵后 mercIds 仍为空，
        // SetupMercSlot 里 `index < mercIds.Count` 恒 false → 槽位被判成「空」，头像永不显示
        //（主人报的「第二次抽到塔克不显示」）。局内一律以 RunLoadout 为准；非局内（旧存档）才回退存档名册。
        BuildMercSlotLists(out List<string> mercIds, out List<string> mercHireIds, mm);
        // 【2026-11-11】场上存活列表在阵亡 Destroy 后会原地压缩前移，而出战名单的阵亡占位不删，
        // 两者按同一 index 配对就会错位（主人报「两个佣兵头像位置显示的是一个佣兵」）→ 按 id 对齐。
        var activeMercs = AlignActiveMercsToSlots(mercIds, mercHireIds, mm);
        int maxSlots = ResolveMercSlotCount();

        // 槽位顺序 = 入队顺序（与 RunLoadout.Mercs() 同源）；上限走 MaxRunMercs，别再逐张抄一遍
        for (int i = 0; i < RunLoadout.MaxRunMercs; i++)
            SetupMercSlot(MercSlotAt(i), i, mercIds, mercHireIds, activeMercs, maxSlots, mm);
    }

    /// <summary>
    /// 【2026-11-11 主人报「两个佣兵头像位置显示的是一个佣兵」根因修复】
    /// 槽位名单唯一真源：局内 = RunLoadout（阵亡占位不删、入队顺序即槽序），非局内才回退存档名册。
    /// UpdateCharacterSlots 与 RefreshLiveBars 共用，保证两处同源。
    /// </summary>
    static void BuildMercSlotLists(out List<string> mercIds, out List<string> mercHireIds, MercenaryManager mm)
    {
        if (RunLoadout.IsActive)
        {
            var runMercs = RunLoadout.Mercs();
            mercIds = new List<string>(runMercs.Count);
            mercHireIds = new List<string>(runMercs.Count);
            for (int i = 0; i < runMercs.Count; i++)
            {
                var e = runMercs[i];
                mercIds.Add(e != null ? e.mercId : null);
                mercHireIds.Add(e != null ? e.hireId : null);
            }
            return;
        }
        mercIds = mm != null ? mm.GetActiveMercIds() : new List<string>();
        mercHireIds = mm != null ? mm.GetActiveMercHireIds() : new List<string>();
    }

    /// <summary>
    /// 把「场上存活佣兵」按槽位名单对齐：阵亡单位 Destroy 后 GetActiveMercs() 会压缩前移，
    /// 直接按 index 取会把后面的活单位刷进阵亡槽（或钻石复活重新生成后两槽对调）。
    /// 按 hireId / mercId 找，找不到的槽 = null = 阵亡，SetupMercSlot 已有的压暗分支原样处理，不用改它。
    /// </summary>
    static List<Mercenary> AlignActiveMercsToSlots(List<string> mercIds, List<string> mercHireIds, MercenaryManager mm)
    {
        var onField = mm != null ? mm.GetActiveMercs() : new List<Mercenary>();
        int count = mercIds != null ? mercIds.Count : 0;
        var bySlot = new List<Mercenary>(count);
        for (int i = 0; i < count; i++)
        {
            string id = mercIds[i];
            string hire = (mercHireIds != null && i < mercHireIds.Count) ? mercHireIds[i] : null;
            Mercenary found = null;
            for (int k = 0; k < onField.Count; k++)
            {
                var cand = onField[k];
                if (cand == null) continue;
                if (!string.IsNullOrEmpty(hire) && cand.hireId == hire) { found = cand; break; }
                if (!string.IsNullOrEmpty(id) && cand.mercId == id) { found = cand; break; }
            }
            bySlot.Add(found);
        }
        return bySlot;
    }

    // ============================================================
    // 【2026-10-15 主人拍板】点佣兵头像 → 弹「获得佣兵」详情
    // 获得佣兵弹窗已不再抽中默认弹出（BattleManager 佣兵分支只发 Toast），入口移到这里：
    // 点 MercSlot1/2/3 整卡任意处，弹该佣兵的详情（MercObtainPopupUI.ShowFromEntry）。
    // 数据源 = 本局出战名单 RunLoadout（入队顺序即槽序，与 SetupMercSlot 同源）；
    // 槽里还没入队人 = 正常状态（还没抽到），静默不弹，不算错误。
    // 点击接收靠事件冒泡：点中槽内任意 raycast 图元（头像/框/血条）都会冒泡到 root 的 Button。
    // ============================================================
    void EnsureMercAvatarClick()
    {
        for (int i = 0; i < RunLoadout.MaxRunMercs; i++)
            WireMercAvatarClick(MercSlotAt(i), i);
    }

    void WireMercAvatarClick(CharacterSlotUI slot, int index)
    {
        if (slot == null || slot.root == null)
        {
            Debug.LogError("[BattleUI] 佣兵槽 " + (index + 1) + " 没绑到 root，头像点击弹窗挂不上");
            return;
        }
        var btn = slot.root.GetComponent<Button>();
        if (btn == null) btn = slot.root.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;   // 只收点击，不要按下变色的反馈
        btn.onClick.RemoveAllListeners();
        int captured = index;
        btn.onClick.AddListener(() => OnMercAvatarClicked(captured));
    }

    void OnMercAvatarClicked(int index)
    {
        // 【2026-11-20 主人报「引导让我点开始战斗，误点头像弹出弹窗、引导却停在原地」】
        // 引导局里只放行「点新伙伴头像」那一步；其余时刻误点头像一律吞掉 + 轻提示，
        // 不让详情弹窗盖住正在指路的引导。非引导局完全不受影响。
        var tutorialDir = TutorialDirector.Instance;
        if (TutorialDirector.IsTutorialBattle &&
            (tutorialDir == null || !tutorialDir.WaitingMercAvatarTap))
        {
            GlobalToastUI.Show("先跟着引导点，别乱翻人家底细～");
            return;
        }
        if (!RunLoadout.IsActive) return;              // 不在局内（旧存档战斗）：没有出战名单可看
        var mercs = RunLoadout.Mercs();
        if (mercs == null || index >= mercs.Count || mercs[index] == null) return;   // 槽还没抽到人：正常态
        var e = mercs[index];
        // 【2026-11-13 主人拍板「没有重生护符这个道具了」】阵亡佣兵不再弹「复活/取消」双钮：
        // 护符道具已下线，玩家侧复活入口整条收掉，阵亡/存活统一走只读详情弹窗。
        //
        // 【2026-11-24 主人拍板】详情弹窗加「离开」：活着往左走出去，已阵亡的只掉头像。
        // 三种模式不放开：引导局（塔克是剧情临时队员，走了引导就断）、羁绊本（该佣兵强制上阵）、
        // 竞技场（对手镜像队伍有独立口径）。放开判据只此一处，别在弹窗里再判一遍。
        var bm = BattleManager.Instance;
        bool canLeave = bm != null && !bm.IsTutorialRun && !bm.IsBondDungeon && !bm.IsArena;
        System.Action onLeave = null;
        if (canLeave)
        {
            int captured = index;
            onLeave = () => { RunDraftDirector.Instance?.LeaveMerc(captured); };
        }
        MercObtainPopupUI.ShowFromEntry(e.hireId, e.mercId, e.level, e.star, onLeave: onLeave);
        if (!e.fallen)
        {
            // 引导（TutorialDirector 二抽后那一步）在等这一下
            TutorialDirector.Instance?.NotifyMercAvatarTapped();
        }
    }

    void RefreshTutorialMercSlot(MercenaryManager mm)
    {
        // 星级真源 = MercStarSystem.OutStarOf（局外星），不用局内 star；引导局也刷，否则预制体默认 3 颗常亮
        var starMercs = mm != null ? mm.GetActiveMercs() : null;
        string tutHire = (starMercs != null && starMercs.Count > 0 && starMercs[0] != null)
            ? (!string.IsNullOrEmpty(starMercs[0].hireId) ? starMercs[0].hireId : StoryProgress.TutorialMercHireId)
            : null;
        RefreshMercSlotStars(mercSlot1, tutHire);
        for (int i = 1; i < RunLoadout.MaxRunMercs; i++)
            RefreshMercSlotStars(MercSlotAt(i), null);
        if (mercSlot1 == null || mm == null) return;
        var mercs = mm.GetActiveMercs();
        if (mercs == null || mercs.Count == 0 || mercs[0] == null) return;
        var m = mercs[0];
        mercSlot1.SetLocked(false);
        bool tutHasActive = m.SkillCaster != null && m.SkillCaster.HasActiveSkill;
        // 2026-10-06：蓝条只给「有蓝」的技能显示（治疗/法术型），无蓝技能纯 CD 不显示
        mercSlot1.SetEnergyEnabled(tutHasActive && m.SkillCaster != null
                                   && m.SkillCaster.MpType != MpArchetype.None);
        Sprite mercIcon = MercPortraitSprites.GetHead(!string.IsNullOrEmpty(m.hireId) ? m.hireId : StoryProgress.TutorialMercHireId)
            ?? mm.GetIcon(m.mercId);
        mercSlot1.SetPortrait(mercIcon);
        // 右上角小图标=该佣兵的技能：2026-10-06 主人拍板 → 佣兵技能角标全部隐藏（技能自动释放，不需要手点）
        mercSlot1.SetSkillBadge(null);
        // 教程救援佣兵不在存档出战列表里，技能圆形头像要单独绑
        merc1SkillAvatar?.SetAvatar(mercIcon);
        // 职业 icon：教程佣兵同样显示（四分类徽标，走 JobIconResolver.CombatBadge 唯一入口）
        mercSlot1.SetJobIcon(JobIconResolver.CombatBadge(mm != null ? mm.GetJobName(m.mercId) : null));
        // 没配头像时也不要露出「头像」占位白框
        if (mercIcon == null && mercSlot1.portraitPlaceholder != null)
            mercSlot1.portraitPlaceholder.SetActive(false);
        float maxHp = m.attr.GetAttr(AttrType.MaxHp);
        // 2026-10-11 主人拍板：佣兵名字统一 —— 退路也走**真名**，不再退回昵称（小红），
        // 否则头像栏与场景头顶名又各写一份（主人反馈「抽奖提示米娅 / 场景小红 / 头像游侠」）。
        string tutName = !string.IsNullOrEmpty(m.DisplayName) ? m.DisplayName : StoryProgress.TutorialMercDisplayName;
        mercSlot1.UpdateSlot(tutName, m.mercLevel, m.currentHp, maxHp, showLevel: true);
        // 【2026-10-19 主人拍板】教程佣兵名字同样随稀有度上色（塔克=稀有蓝）
        mercSlot1.SetNameColor(RarityPalette.Get(ResolveMercRarity(m.mercId, m.hireId)));
    }

    // =====================================================================
    // 【2026-10-08 主人拍板：先注释掉，不删】
    // 引导局「未招募」佣兵槽的预览（2026-10-05 旧口径）：
    // 灰掉 + 佣兵头像 + 血条 + 稀有度头像框，不挂锁图标。
    // 人从哪来 = 真源链 StoryProgress.TutorialMercHireId（H003 塔克）→ MercRosterDefs 花名册，
    // 不写死头像 / 血量 / 稀有度，花名册一改这里跟着变。
    //
    // 停用原因：① 口径已改成「抽中入队之后才显示头像」，入队前露灰头像正好相反；
    //          ② 唯一调用点（BattleUI.Binding.ApplySoloBattleHud 里那一支）与外层条件互斥，
    //             本来就走不到（2026-10-08 已删）。
    // 恢复办法：去掉下面的注释，并在 BattleUI.Binding.ApplySoloBattleHud 里重新加调用点。
    // =====================================================================
    // public void ApplyTutorialMercPreview(CharacterSlotUI slot)
    // {
    //     if (slot == null) return;
    //     string hireId = StoryProgress.TutorialMercHireId;
    //     MercRosterDefs.Def def;
    //     bool hasDef = MercRosterDefs.TryGetByHireId(hireId, out def);
    //     float maxHp = hasDef ? def.BaseHp : 0f;
    //     slot.ShowLockedPreview(
    //         MercPortraitSprites.GetHead(hireId),
    //         MercHireSession.LoadPortraitFrame(hasDef ? def.Rarity : MercRosterDefs.MercRarity.Common),
    //         hasDef && !string.IsNullOrEmpty(def.Nickname) ? def.Nickname : StoryProgress.TutorialMercNickname,
    //         maxHp, maxHp);
    // }

    void RefreshTutorialMercLiveBar()
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || mercSlot1 == null) return;
        var mercs = mm.GetActiveMercs();
        if (mercs == null || mercs.Count == 0 || mercs[0] == null) return;
        var m = mercs[0];
        float maxHp = m.attr.GetAttr(AttrType.MaxHp);
        // 2026-10-11 主人拍板：佣兵名字统一 —— 退路也走**真名**，不再退回昵称（小红），
        // 否则头像栏与场景头顶名又各写一份（主人反馈「抽奖提示米娅 / 场景小红 / 头像游侠」）。
        string tutName = !string.IsNullOrEmpty(m.DisplayName) ? m.DisplayName : StoryProgress.TutorialMercDisplayName;
        mercSlot1.UpdateSlot(tutName, m.mercLevel, m.currentHp, maxHp, showLevel: true);
        // 【2026-10-19 主人拍板】教程佣兵名字同样随稀有度上色（塔克=稀有蓝）
        mercSlot1.SetNameColor(RarityPalette.Get(ResolveMercRarity(m.mercId, m.hireId)));
        // 【2026-11-28】教程槽那条也是经验条（不再是技能能量）
        string tutExpKey = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
        mercSlot1.SetExpBar(MercLevelSystem.ExpOf(tutExpKey),
            MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(tutExpKey)));
    }

    /// <summary>
    /// 设置单个佣兵槽位显示
    /// </summary>
    /// <summary>佣兵槽锁定文案：新流程下招募即解锁。</summary>
    const string MercLockedHint = "三选一解锁";

    /// <summary>佣兵槽解锁数：优先本局已招募数（三选一解锁），未开局时回退酒馆等级。</summary>
    static int ResolveMercSlotCount()
    {
        if (RunLoadout.IsActive)
            return Mathf.Clamp(RunLoadout.Mercs() != null ? RunLoadout.Mercs().Count : 0, 0, RunLoadout.MaxRunMercs);
        return MercenaryManager.Instance != null ? MercenaryManager.Instance.GetMaxMercSlots() : 0;
    }

    /// <summary>佣兵稀有度：优先按 H 编号查花名册，查不到再按战斗 AssetId 查。</summary>
    static MercRosterDefs.MercRarity ResolveMercRarity(string assetId, string hireId)
    {
        MercRosterDefs.Def def;
        if (!string.IsNullOrEmpty(hireId) && MercRosterDefs.TryGetByHireId(hireId, out def))
            return def.Rarity;
        if (!string.IsNullOrEmpty(assetId) && MercRosterDefs.TryGetByAssetId(assetId, out def))
            return def.Rarity;
        return MercRosterDefs.MercRarity.Common;
    }

    // 星级真源 = MercStarSystem.OutStarOf（局外星 1~4），不用局内 star；空槽 / null 全灭防槽位复用残留
    static bool _mercStarNodeMissingLogged;
    static void RefreshMercSlotStars(CharacterSlotUI slot, string hireId)
    {
        if (slot == null || slot.root == null) return;
        var stars = FindDeepChildIgnoreCase(slot.root.transform, "star");
        if (stars == null)
        {
            if (!_mercStarNodeMissingLogged) { _mercStarNodeMissingLogged = true; Debug.LogError("[BattleUI] 佣兵槽找不到 star 容器节点，星级不刷新"); }
            return;
        }
        int lit = hireId == null ? 0 : Mathf.Clamp(MercStarSystem.OutStarOf(hireId), 0, MercStarDefs.MaxOutStar);
        for (int i = 0; i < MercStarDefs.MaxOutStar; i++)
        {
            Transform n = stars.Find((i + 1).ToString());
            if (n == null)
            {
                if (!_mercStarNodeMissingLogged) { _mercStarNodeMissingLogged = true; Debug.LogError("[BattleUI] star 下找不到子节点 " + (i + 1) + "，跳过"); }
                continue;
            }
            n.gameObject.SetActive(i < lit);
        }
    }

    void SetupMercSlot(CharacterSlotUI slot, int index,
        List<string> mercIds, List<string> mercHireIds, List<Mercenary> activeMercs, int maxSlots, MercenaryManager mm)
    {
        if (slot == null) return;

        // 新流程：佣兵靠「三选一」招募解锁，没招募到的槽给明确指引
        bool unlocked = index < maxSlots;
        if (!unlocked)
        {
            slot.SetJobIcon(null);
            slot.ShowUnavailable(MercLockedHint);
            slot.SetBondBadge(null);   // 【2026-11-09】未解锁槽清掉复用残留的羁绊角标
            RefreshMercSlotStars(slot, null);
            return;
        }
        if (index < mercIds.Count)
        {
            slot.SetLocked(false);
            slot.SetFallen(false);      // 在场/活着：清掉上一帧可能留下的阵亡压暗
            bool hasActive = index < activeMercs.Count
                && activeMercs[index] != null
                && activeMercs[index].SkillCaster != null
                && activeMercs[index].SkillCaster.HasActiveSkill;
            // 2026-10-06：蓝条只给「有蓝」的技能显示（治疗/法术型）；无蓝技能纯 CD，不显示。
            // 旧口径是「手动模式才显示」，而自动模式恒为 true → 蓝条永远是关的，这条判定已作废。
            bool hasMpBar = hasActive && activeMercs[index].SkillCaster.MpType != MpArchetype.None;
            slot.SetEnergyEnabled(hasMpBar);
            string id = mercIds[index];
            string hireId = index < mercHireIds.Count ? mercHireIds[index] : null;
            if (index < activeMercs.Count && activeMercs[index] != null && !string.IsNullOrEmpty(activeMercs[index].hireId))
                hireId = activeMercs[index].hireId;
            Sprite icon = MercPortraitSprites.GetHead(hireId) ?? MercPortraitSprites.GetHead(id) ?? (mm != null ? mm.GetIcon(id) : null);
            // 【只用于职业徽标】四分类徽标要的是职业（防御/恢复/法术/物攻），不是名字。
            string job = mm != null ? mm.GetJobName(id) : id;
            // 2026-10-11 主人拍板：头像栏名字用**真名**（马库斯），不再显示职业名（剑盾卫士）。
            // 主人反馈「佣兵的名字怎么还是没有统一」—— 场景头顶名显示真名、头像栏显示职业名，两边各写一份。
            // 真源优先级：在场单位 DisplayName（与头顶名同一个出口）→ 花名册 Name（单位已阵亡/未生成时）。
            // 真源缺名字 → fail closed：LogError 报出来，不拿职业名 / 编号悄悄顶上（铁律 14）。
            string mercName = null;
            if (index < activeMercs.Count && activeMercs[index] != null)
                mercName = activeMercs[index].DisplayName;
            if (string.IsNullOrEmpty(mercName)
                && MercRosterDefs.TryGetByAssetId(id, out var rosterDef)
                && !string.IsNullOrEmpty(rosterDef.Name))
                mercName = rosterDef.Name;
            if (string.IsNullOrEmpty(mercName))
            {
                Debug.LogError($"[BattleUI] 佣兵 {id}（hireId={hireId}）花名册没名字，头像栏名字留空"
                               + "—— 去 merc_roster.csv 补 Name，别拿职业名顶替");
                mercName = string.Empty;
            }
            slot.SetPortrait(icon);
            // 头像框按本佣兵稀有度换（普通灰白 / 稀有蓝 / 传奇橙金）
            slot.SetFrame(MercHireSession.LoadPortraitFrame(ResolveMercRarity(id, hireId)));
            // 【2026-10-19 主人拍板「佣兵的名字应该随稀有度」】名字同色：与头像框、头顶名签同一张 RarityPalette
            slot.SetNameColor(RarityPalette.Get(ResolveMercRarity(id, hireId)));
            // 职业 icon：按佣兵职业名取四分类（防御/恢复/法术/物攻），唯一入口 JobIconResolver.CombatBadge
            slot.SetJobIcon(JobIconResolver.CombatBadge(job));
            // 右上角小图标=该佣兵的技能：2026-10-06 主人拍板 → 佣兵技能角标全部隐藏（技能自动释放，不用手点）
            slot.SetSkillBadge(null);
            // 【2026-11-09】左上角「羁绊」角标：与佣兵队列列表卡同款（共用 BondBadge 出口）
            slot.SetBondBadge(hireId);
            RefreshMercSlotStars(slot, hireId);

            if (index < activeMercs.Count && activeMercs[index] != null)
            {
                var m = activeMercs[index];
                float maxHp = m.attr.GetAttr(AttrType.MaxHp);
                slot.UpdateSlot(mercName, m.mercLevel, m.currentHp, maxHp, showLevel: true);
                // 【2026-11-28】血条下那条即时刷成经验条，不等 0.1s 的 RefreshLiveBars
                string expKey = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
                slot.SetExpBar(MercLevelSystem.ExpOf(expKey),
                    MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(expKey)));
            }
            else
            {
                // 出战名单有占位但单位未生成（绝大多数就是<b>已阵亡</b>）：也不涨蓝条
                // 【2026-10-07 主人拍板】阵亡不再 ShowEmpty 清成空框 —— 头像 / 职业 icon 保留，整槽压暗（变灰）。
                slot.SetEnergyEnabled(false);
                // 【2026-11-25】阵亡槽也显示等级：等级真源是 RunLoadout 名单（单位已销毁时读账本，
                // 读数方式与 BuildMercSlotLists 同源，不另判一份）
                int fallenLv = 1;
                var runMercs = RunLoadout.Mercs();
                if (runMercs != null && index < runMercs.Count && runMercs[index] != null)
                    fallenLv = Mathf.Max(1, runMercs[index].level);
                slot.UpdateSlot(mercName, fallenLv, 0, 0, showLevel: true);
                // 【2026-11-28】阵亡槽经验条按存档真值刷（经验不因阵亡清零），别留上一帧残影
                string fallenExpKey = index < mercHireIds.Count && !string.IsNullOrEmpty(mercHireIds[index])
                    ? mercHireIds[index] : (index < mercIds.Count ? mercIds[index] : null);
                if (!string.IsNullOrEmpty(fallenExpKey))
                    slot.SetExpBar(MercLevelSystem.ExpOf(fallenExpKey),
                        MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(fallenExpKey)));
                slot.SetFallen(true);
            }
        }
        else
        {
            // 已解锁但无佣兵：空槽占位
            slot.SetJobIcon(null);
            slot.ShowEmpty();
            RefreshMercSlotStars(slot, null);
        }
    }

    /// <summary>角色栏：禁止 ForceExpand 把槽拉扁；不强制 childControl（否则无 LayoutElement 会被压成 0）</summary>
    void FixCharacterBarLayout()
    {
        Transform bar = FindDeepChildIgnoreCase(transform, "CharacterBar");
        if (bar == null) return;
        var hlg = bar.GetComponent<HorizontalLayoutGroup>();
        if (hlg != null)
        {
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            // 保留美术预制体的 childControl*，不要改成 true
        }

        // 只给已有 LayoutElement 的槽关 flex，未解锁槽不 AddComponent
        SoftFixLayoutElement(playerSlot?.root);
        for (int i = 0; i < RunLoadout.MaxRunMercs; i++)
            SoftFixLayoutElement(MercSlotAt(i)?.root);
    }

    /// <summary>
    /// 头像栏保留美术摆的位置，<b>只在父级真有可见边框时才夹</b>。
    ///
    /// <para>⚠ 2026-10-05 主人拍板（根因修复）：父级 <c>zhuangshi</c> 是<b>纯 RectTransform、零组件</b>
    /// 的锚点容器，它的 100×100 sizeDelta 只是 Unity 新建节点的默认值，<b>不是框、不是边界</b>。
    /// 老版本拿这个 100×100 当硬边界，把 CharacterBar（y=165）一路推到 y=0，
    /// 每次进战斗推一次 —— 主人报的「老是调整 zhuangshi 里面的位置」就是这里干的，
    /// 跟 BattleEntryDraftPanel 一点关系都没有。</para>
    ///
    /// <para>现在的判据：父级<b>没有 Image/Graphic 之类的可见框</b>时一律不夹
    /// （美术摆哪就哪，类只做兜底、不做重排）；只有父级确实画了一块可见面板（宽高有效）
    /// 才把越界的部分推回来。</para>
    /// </summary>
    public void ClampCharacterBarInsideParent()
    {
        Transform t = FindDeepChildIgnoreCase(transform, "CharacterBar");
        var bar = t as RectTransform;
        if (bar == null) return;
        var parent = bar.parent as RectTransform;
        if (parent == null) return;

        // 父级没有可见 Graphic（zhuangshi 就是这种纯锚点容器）→ 它没有"框"，无从谈越界。
        // 绝不按它默认的 100×100 去夹子节点，否则每次进战斗都会把美术摆好的栏推走。
        if (parent.GetComponent<Graphic>() == null)
            return;

        // 布局这一帧可能还没算完，先强制刷新再量
        LayoutRebuilder.ForceRebuildLayoutImmediate(bar);

        Rect pr = parent.rect;
        // Canvas 还没定尺寸时不要动，否则会把栏推到错的地方
        if (pr.width <= 1f || pr.height <= 1f) return;

        float halfH = bar.rect.height * 0.5f;
        float halfW = bar.rect.width * 0.5f;
        if (halfH <= 0.01f || halfW <= 0.01f) return;

        // bar 在 parent 局部空间里的中心
        Vector3 center = parent.InverseTransformPoint(bar.TransformPoint(bar.rect.center));
        const float margin = 6f;

        float minY = pr.yMin + halfH + margin;
        float maxY = pr.yMax - halfH - margin;
        float minX = pr.xMin + halfW + margin;
        float maxX = pr.xMax - halfW - margin;

        float wantY = minY <= maxY ? Mathf.Clamp(center.y, minY, maxY) : (pr.yMin + pr.yMax) * 0.5f;
        float wantX = minX <= maxX ? Mathf.Clamp(center.x, minX, maxX) : (pr.xMin + pr.xMax) * 0.5f;

        float dx = wantX - center.x;
        float dy = wantY - center.y;
        if (Mathf.Abs(dx) < 0.5f && Mathf.Abs(dy) < 0.5f) return;

        bar.anchoredPosition += new Vector2(dx, dy);
        Debug.Log($"[BattleUI] CharacterBar 越界已推回 dx={dx:F1} dy={dy:F1} " +
                  $"size={bar.rect.width:F0}x{bar.rect.height:F0} parent={pr.width:F0}x{pr.height:F0}");
    }

    static void SoftFixLayoutElement(GameObject root)
    {
        if (root == null) return;
        var le = root.GetComponent<UnityEngine.UI.LayoutElement>();
        if (le == null) return; // 不新增组件
        le.flexibleWidth = 0f;
        le.flexibleHeight = 0f;
        le.ignoreLayout = false;
    }

    // ============================================================
    // 【2026-11-26 主人拍板】佣兵升级特效（替代原「升级详情弹窗」）
    // 美术在两个 MercSlot 下各摆了一个 effect 节点（内含 MagicDust 粒子，2 秒非循环）。
    // 等级数字照旧走 CharacterSlotUI.UpdateSlot → LV 节点；这里只负责「播一次」。
    // 节点缺失只报错，不补建、不造特效。
    // ============================================================
    readonly Coroutine[] _levelUpFxCo = new Coroutine[RunLoadout.MaxRunMercs];

    /// <summary>按 hireId / mercId 找到对应头像槽，把该槽的 effect 粒子重播一次。</summary>
    public void PlayMercLevelUpEffect(string hireIdOrMercId)
    {
        int index = -1;
        if (RunLoadout.IsActive)
        {
            var mercs = RunLoadout.Mercs();
            for (int i = 0; i < (mercs != null ? mercs.Count : 0); i++)
            {
                var e = mercs[i];
                if (e == null) continue;
                if ((!string.IsNullOrEmpty(hireIdOrMercId) &&
                     (string.Equals(e.hireId, hireIdOrMercId, System.StringComparison.Ordinal)
                      || string.Equals(e.mercId, hireIdOrMercId, System.StringComparison.Ordinal))))
                { index = i; break; }
            }
        }
        if (index < 0 || index >= RunLoadout.MaxRunMercs)
        {
            Debug.LogError("[BattleUI] 佣兵升级特效找不到对应槽位：" + hireIdOrMercId + "（未在局内出战名单）");
            return;
        }
        var slot = MercSlotAt(index);
        // 【2026-11-26 主人追加】effect 节点若因绑定时机没挂上，这里按 root 现找一次（只找不造）；
        // 仍取不到才报错，避免「节点明明在 prefab 里却因初始化顺序跳过特效」。
        if (slot != null && slot.levelUpEffect == null && slot.root != null)
        {
            var fxRoot = FindDeepChildIgnoreCase(slot.root.transform, "effect");
            if (fxRoot != null) { slot.levelUpEffect = fxRoot.gameObject; slot.levelUpEffect.SetActive(false); }
        }
        if (slot == null || slot.levelUpEffect == null)
        {
            Debug.LogError("[BattleUI] 佣兵槽 " + (index + 1) + " 找不到美术摆的 effect 节点，升级特效跳过（id=" + hireIdOrMercId + "）");
            return;
        }

        // 连抽连中同一个佣兵时，先把上一次的收尾协程停掉，避免它提前关掉本次特效。
        if (_levelUpFxCo[index] != null) { StopCoroutine(_levelUpFxCo[index]); _levelUpFxCo[index] = null; }
        _levelUpFxCo[index] = StartCoroutine(CoPlayLevelUpEffectOnce(slot.levelUpEffect));

        // 【2026-11-26 主人追加】同一时刻让这个佣兵在头像上冒一句升级台词（通用短句换着说）。
        // 走现成的 BattleHeadTalkUI 固定锚点气泡，不造第二套 UI；正在有别的气泡时不抢。
        if (slot.root != null)
            MercBattleBanter.SayLevelUpAt(slot.root.transform);
    }

    // ============================================================
    // 【2026-11-28 主人拍板】佣兵获得经验时，在对应头像的经验条上飘一个绿色 "+X"。
    // 与升级特效分开：每次加经验都飘（含未升级），升级另播 effect / 台词。
    // 纯运行时白模、用完即毁；不动 prefab、不动经验条本身。
    // ============================================================
    /// <summary>按 hireId / mercId 找到对应头像槽，在经验条上方飘绿色 "+gain"。</summary>
    public void PlayMercExpGainEffect(string hireIdOrMercId, int gain)
    {
        if (gain <= 0 || string.IsNullOrEmpty(hireIdOrMercId)) return;
        int index = -1;
        if (RunLoadout.IsActive)
        {
            var mercs = RunLoadout.Mercs();
            for (int i = 0; i < (mercs != null ? mercs.Count : 0); i++)
            {
                var e = mercs[i];
                if (e == null) continue;
                if (string.Equals(e.hireId, hireIdOrMercId, System.StringComparison.Ordinal)
                    || string.Equals(e.mercId, hireIdOrMercId, System.StringComparison.Ordinal))
                { index = i; break; }
            }
        }
        if (index < 0 || index >= RunLoadout.MaxRunMercs) return;   // 不在战内出战名单（局外/竞技场）：不飘，不报错
        var slot = MercSlotAt(index);
        if (slot == null || slot.lanBarFill == null) return;
        StartCoroutine(CoPlayExpGainFloat(slot.lanBarFill.transform, gain));
    }

    static readonly Color MercExpGainColor = new Color(0.486f, 0.878f, 0.486f, 1f);   // 同经验条绿 #7CE07C

    /// <summary>【2026-11-28 18:42 主人「再往右 20」】经验飘字在「0.26×经验条宽」之上再右移的像素。</summary>
    const float ExpGainRightOffset = 20f;
    /// <summary>【2026-11-28 18:42 主人「字往上飘」】飘字全程上浮的高度（本地单位，约等于字号 18 的一行）。</summary>
    const float ExpGainRiseUp = 22f;

    static System.Collections.IEnumerator CoPlayExpGainFloat(Transform bar, int gain)
    {
        var barRt = bar as RectTransform;
        if (barRt == null) yield break;

        // 同一条上重复获得经验：先清掉上一条残影，只留最新一次（沿用体力飘字口径）
        var old = bar.Find("MercExpGainFloat");
        if (old != null) Destroy(old.gameObject);

        var go = new GameObject("MercExpGainFloat", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(bar, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        // 【2026-11-28 主人拍板】飘字挂在经验条上、偏右一点。经验条只有 12px 高、上方 4px 就是血条，
        // 所以字号压到 18、起点 y 略下（-4），免得一开始就压在血条上。
        // 【2026-11-28 18:42 主人「再往右 20 字往上飘」】起点在 0.26×条宽 基础上再右移 ExpGainRightOffset；
        // 动画由早间的「原地右滑 10px」改成「向上飘 ExpGainRiseUp + 淡出」（淡出快，飘过血条时已很浅）。
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(barRt.rect.width * 0.26f + ExpGainRightOffset, -4f);
        rt.sizeDelta = new Vector2(56f, 24f);
        var t = go.GetComponent<Text>();
        t.font = GameFonts.GetNumber();
        t.fontSize = 18;
        t.fontStyle = FontStyle.Bold;
        t.color = MercExpGainColor;
        t.alignment = TextAnchor.MiddleCenter;
        t.text = "+" + gain;
        t.raycastTarget = false;

        const float Life = 0.75f;
        float baseX = rt.anchoredPosition.x;
        float baseY = rt.anchoredPosition.y;
        for (float a = 0f; a < Life; a += Time.unscaledDeltaTime)
        {
            // 【2026-11-28 修 MissingReferenceException 刷屏】飘字挂在经验条下面，而升级走
            // RefreshMercUnit 会重建/销毁整个佣兵槽（连经验条带飘字一起没）→ 协程还在跑，
            // 下一帧对已销毁的 RectTransform 写 anchoredPosition 就抛。
            // 每帧判一次：对象没了直接收工（Unity 的假 null，Destroy 后即为 true）。
            if (rt == null || t == null) yield break;
            float k = Mathf.Clamp01(a / Life);
            // 【2026-11-28 18:42 主人「字往上飘」】x 定死（只在起点右移那 20px），y 匀速上浮 + 同时淡出
            rt.anchoredPosition = new Vector2(baseX, baseY + ExpGainRiseUp * k);
            var c = t.color;
            c.a = 1f - k;
            t.color = c;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    /// <summary>
    /// 升级粒子「在头像槽里真的看得见」的两处运行时矫正。
    /// 【2026-11-28 主人「佣兵升级没有看到升级特效」】美术在 MercSlot1/2 下摆的 effect（MagicDust）是按
    /// 100px/单位 的世界尺度给的参数，直接塞进 170×100 的头像槽会失效：
    /// ① startSpeed 4~14 → 世界 400~1400 px/s，粒子 0.1 秒就飞出屏幕，观感等于「压根没播」
    ///    → 超过 3 的压到 0.3~1.2（30~120 px/s），环状粒子在槽内慢慢扩散完；
    ///    寿命 / 颜色 / 形状 / 尺寸 / 发射量一律不动（美术口径只改这一项）。
    /// ② ParticleSystemRenderer.sortingOrder 只有 21 —— 只比 BackpackPanel 画布(20) 高一点，
    ///    被根画布 BattleHud(950) 整片压住 → 抬到 BattleHud+1，稳定盖在头像与血条之上。
    /// </summary>
    static void TuneLevelUpFx(ParticleSystem[] pss)
    {
        if (pss == null) return;
        for (int i = 0; i < pss.Length; i++)
        {
            var ps = pss[i];
            if (ps == null) continue;

            var main = ps.main;
            if (main.startSpeed.constantMax > 3f)
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);

            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                int order = GameConfig.UiSort.BattleHud + 1;
                if (r.sortingOrder < order) r.sortingOrder = order;
            }
        }
    }

    static System.Collections.IEnumerator CoPlayLevelUpEffectOnce(GameObject fx)
    {
        if (fx == null) yield break;
        var pss = fx.GetComponentsInChildren<ParticleSystem>(true);
        TuneLevelUpFx(pss);
        fx.SetActive(false);
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null) pss[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // 通过重新激活触发 playOnAwake；再显式 Play 一次，保证停到一半被打断也能从头播。
        fx.SetActive(true);
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null) pss[i].Play(true);

        float duration = 0.5f;
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null)
                duration = Mathf.Max(duration, pss[i].main.duration + pss[i].main.startDelay.constantMax);
        yield return new WaitForSecondsRealtime(duration + 0.2f);
        if (fx != null) fx.SetActive(false);
    }
}
