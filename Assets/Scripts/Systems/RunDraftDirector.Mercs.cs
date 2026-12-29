using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 局内构筑导演 partial —— 局内佣兵装配/入队/离队/生成（纯位移拆出，无逻辑改动）
public partial class RunDraftDirector
{
    // ============================================================
    // 佣兵装配
    // ============================================================

    void RestoreRunMercs()
    {
        var bm = BattleManager.Instance;
        var mm = MercenaryManager.Instance;
        if (bm == null || mm == null) return;

        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            if (IsMercAlreadyOut(e)) continue;
            SpawnRunMerc(e);
        }
    }

    /// <summary>
    /// 按花名册 hireId 组一条局内佣兵账本项（等级/星级真源仍走存档）。
    /// 两个调用方：开局播种玩家配置好的战队、引导塔克剧情后直接上阵。
    /// </summary>
    static RunMercEntry BuildRunMercEntry(string hid)
    {
        if (string.IsNullOrEmpty(hid)) return null;
        if (!MercRosterDefs.TryGetByHireId(hid, out var def)) return null;
        int level = Mathf.Max(1, MercLevelSystem.LevelOf(hid));
        int star = MercStarSystem.InRunStarOf(hid);
        var md = BuildMercData(def.AssetId, hid, level, star);
        if (md == null) return null;
        return new RunMercEntry
        {
            hireId = md.hireId,
            mercId = md.mercId,
            displayName = md.displayName,
            nickname = md.nickname,
            level = md.level,
            star = md.star,
            skillId = md.skillId,
            passiveSkillId = md.passiveSkillId
        };
    }

    /// <summary>
    /// 【2026-12-15 主人拍板「默认两白去掉」】开局只带玩家在酒馆已配置的战队（SaveData.mercDrawPool）。
    /// 🔴 不再有硬编码 fallback：新档空队列就是空队伍，第一位佣兵由第 5 关小白剧情给、
    /// 第二位由第 8 关酒馆三选一免费抽，塔克走第 4 关每日登录 D1（且要玩家手动上阵）。
    /// 老档已配好的队列照旧生效。
    /// </summary>
    void SeedDefaultRunMercs()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // 【2026-12-27】名单唯一出口收敛到 MercHireSession.GetDeployedMercHireIds：
        // 与城镇战力 PowerCalc.TownTeamPower、冒险页队伍头像同源，避免进本瞬间战力佣兵段跳变。
        IList<string> candidates = MercHireSession.GetDeployedMercHireIds(data);
        if (candidates == null || candidates.Count == 0) return;
        for (int i = 0; i < candidates.Count; i++)
        {
            string hid = candidates[i];
            if (RunLoadout.IsMercFull) break;
            if (RunLoadout.FindMerc(hid) != null) continue;
            var entry = BuildRunMercEntry(hid);
            if (entry == null) continue;
            RunLoadout.TryAddMerc(entry);
        }
    }

    /// <summary>
    /// 【2026-12-12 主人拍板】引导局塔克不再靠「第二抽保底」招募：
    /// 天降救场剧情结束后直接上阵。复用 SpawnRunMerc 里既有的「引导替身原地转正」出口，
    /// 场上那位塔克不会消失、也不会出现两个。只动局内账本，不写永久解锁（沿用引导期佣兵口径）。
    /// </summary>
    public bool EnlistTutorialMerc()
    {
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsTutorialRun) return false;
        string hid = StoryProgress.TutorialMercHireId;
        if (string.IsNullOrEmpty(hid)) return false;
        if (RunLoadout.FindMerc(hid) != null) return true;   // 幂等：重进剧情不重复入队

        var entry = BuildRunMercEntry(hid);
        if (entry == null)
        {
            Debug.LogError("[RunDraft] 引导塔克直接上阵失败：花名册取不到 " + hid);
            return false;
        }
        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraft] 引导塔克直接上阵失败：局内队伍已满或账本异常 " + hid);
            return false;
        }
        SpawnRunMerc(entry);   // 替身原地转正（非重新生成）
        RunLoadout.Save();
        if (MercRosterDefs.TryGetByHireId(hid, out var rd))
        {
            string fullName = !string.IsNullOrEmpty(entry.displayName)
                ? entry.displayName : entry.nickname;
            MercJoinBannerUI.Show(hid, fullName, rd.Rarity);
        }
        AdventureLogAchievements.OnMercBattled(hid);
        Debug.Log("[RunDraft] 引导塔克剧情后直接上阵：" + hid);
        return true;
    }

    /// <summary>
    /// 【2026-12-15 小白剧情】剧情发放佣兵后当场进本局队伍（永久解锁由调用方先写存档）。
    /// 与 EnlistTutorialMerc 同构，但不局限引导局：正式主线第 5 关战前剧情结束即上阵，
    /// 不从左侧重新入场（此时首波未刷，按编队位直接生成）。
    /// </summary>
    public bool EnlistStoryMerc(string hireId, bool showJoinBanner = true)
    {
        var bm = BattleManager.Instance;
        if (bm == null || string.IsNullOrEmpty(hireId)) return false;
        if (RunLoadout.FindMerc(hireId) != null) return true;   // 幂等
        var entry = BuildRunMercEntry(hireId);
        if (entry == null)
        {
            Debug.LogError("[RunDraft] 剧情佣兵上阵失败：花名册取不到 " + hireId);
            return false;
        }
        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraft] 剧情佣兵上阵失败：本局队伍已满或账本异常 " + hireId);
            return false;
        }
        SpawnRunMerc(entry);
        RunLoadout.Save();
        if (showJoinBanner && MercRosterDefs.TryGetByHireId(hireId, out var rd))
        {
            string fullName = !string.IsNullOrEmpty(entry.displayName)
                ? entry.displayName : entry.nickname;
            MercJoinBannerUI.Show(hireId, fullName, rd.Rarity);
        }
        AdventureLogAchievements.OnMercBattled(hireId);
        Debug.Log("[RunDraft] 剧情佣兵入队：" + hireId);
        return true;
    }

    static bool IsMercAlreadyOut(RunMercEntry e)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || e == null) return false;
        var active = mm.GetActiveMercs();
        for (int i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m == null) continue;
            if (!string.IsNullOrEmpty(e.hireId) && m.hireId == e.hireId) return true;
            if (m.mercId == e.mercId) return true;
        }
        return false;
    }

    /// <summary>
    /// 【2026-10-27 主人拍板】羁绊副本：把该佣兵强制塞进本局队伍（"该佣兵已经上阵了"）。
    /// 已在队 → 跳过；有空位 → 加入并上场；满员 → 顶掉最后一位，保证羁绊佣兵必在场上。
    /// hireId 取自 BattleManager.BondMercHireId（进本时由好感界面 PendingBondHireId 捕获）。
    /// </summary>
    void EnsureBondMercInLoadout()
    {
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsBondDungeon) return;
        string hid = bm.BondMercHireId;
        if (string.IsNullOrEmpty(hid) || !MercRosterDefs.TryGetByHireId(hid, out var def)) return;

        // 【T7 2026-11-09】队伍只有玩家 + 该佣兵：RestoreRunMercs 恢复出来的其它佣兵
        // 连账本带场上单位一起清掉（ClearAllMercs 只清佣兵，不碰玩家 Hero）。
        var existing = RunLoadout.Mercs();
        RunMercEntry bond = null;
        for (int i = 0; i < existing.Count; i++)
            if (existing[i] != null && existing[i].hireId == hid) { bond = existing[i]; break; }
        existing.Clear();
        MercenaryManager.Instance?.ClearAllMercs();

        RunMercEntry entry = bond;
        if (entry == null)
        {
            // 【2026-11-03 修正】养成等级不再塞进局内 level：局内基底恒 Lv1，养成等级只由 trainLevel 承载；
            // 养成收益唯一生效口 = Mercenary.ApplyGrowBonus（按 hireId 读存档累计资质），避免等级基底与资质乘区双吃。
            int trainLevel = Mathf.Max(1, MercGrowSystem.LevelOf(hid));
            // 星级与战斗抽卡同一出口（MercStarSystem.InRunStarOf）：未拥有按 ★1 档，已拥有按 1~4 星入场；
            // 局外星级带来的攻防加成另由 Mercenary.ApplyOutStarBonus 按存档 outStar 乘。
            int star = MercStarSystem.InRunStarOf(hid);
            var md = BuildMercData(def.AssetId, hid, 1, star);
            if (md == null) return;
            entry = new RunMercEntry
            {
                hireId = md.hireId, mercId = md.mercId, displayName = md.displayName,
                nickname = md.nickname, level = md.level, star = md.star, trainLevel = trainLevel,
                skillId = md.skillId, passiveSkillId = md.passiveSkillId
            };
        }

        if (!RunLoadout.TryAddMerc(entry))
        {
            Debug.LogError("[RunDraftDirector] 羁绊副本清空队伍后仍无法加入 " + hid + "（账本被改过？）");
            return;   // 缺真值 LogError，不兜底
        }
        SpawnRunMerc(entry);
    }

    static Mercenary FindOutMerc(string hireIdOrMercId)
    {
        var mm = MercenaryManager.Instance;
        if (mm == null || string.IsNullOrEmpty(hireIdOrMercId)) return null;
        var active = mm.GetActiveMercs();
        for (int i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m == null) continue;
            if (m.hireId == hireIdOrMercId || m.mercId == hireIdOrMercId) return m;
        }
        return null;
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】佣兵离开本局：战斗头像详情弹窗的「离开」按钮走这条。
    /// <para>顺序钉死：先摘账本（头像栏下一帧就按新名单重排，不会留着已走的人）→
    /// 剩下的人重排编队位 → 场上单位往左走出后销毁。已阵亡的没有场上单位，就只掉账本 + 头像，不播动画。</para>
    /// <para>不碰存档已拥有状态：走掉的佣兵之后还能再被抽到。</para>
    /// </summary>
    public void LeaveMerc(int index)
    {
        var mercs = RunLoadout.Mercs();
        if (mercs == null || index < 0 || index >= mercs.Count) return;
        var e = mercs[index];
        if (e == null) return;

        string key = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;
        Mercenary unit = FindOutMerc(key);          // 先找场上单位：账本摘掉后就查不到了

        var removed = RunLoadout.RemoveMercAt(index);
        if (removed == null) return;

        ReindexRunMercs();
        if (unit != null) StartCoroutine(CoWalkOutAndDespawn(unit));
        BattleUI.Instance?.UpdateCharacterSlots();
        Debug.Log($"[RunDraft] 佣兵离开：{removed.displayName}({key})，队伍剩 {RunLoadout.Mercs().Count}/{RunLoadout.MaxRunMercs}");
        // 少一个人 → 名额可能变（2 人 1 位 → 1 人 0 位），重算技位；走人的那个已不在名单，不会被接管。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>离开/替换后按新名单重排编队位（阵型下标唯一真源 = RunLoadout 的下标）。</summary>
    void ReindexRunMercs()
    {
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            var m = FindOutMerc(!string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId);
            if (m != null) m.SetPartyIndex(i);
        }
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】满员替换：把第 <paramref name="index"/> 位换成 <paramref name="entry"/>。
    /// 旧人往左走出 → 新人从屏外走入站到同一个坑 → 重排编队位 → 刷头像栏。
    /// 拥有状态与正常入队同口径（首获写永久解锁 + 补池），但不再弹全屏获得演出（避免连着两个大弹窗）。
    /// </summary>
    public void ReplaceRunMercAt(int index, RunMercEntry entry)
    {
        var mercs = RunLoadout.Mercs();
        if (mercs == null || entry == null || index < 0 || index >= mercs.Count) return;

        var old = mercs[index];
        string oldKey = old == null ? null : (!string.IsNullOrEmpty(old.hireId) ? old.hireId : old.mercId);
        Mercenary oldUnit = string.IsNullOrEmpty(oldKey) ? null : FindOutMerc(oldKey);

        RunLoadout.ReplaceMercAt(index, entry);
        RunLoadout.Save();

        if (oldUnit != null) StartCoroutine(CoWalkOutAndDespawn(oldUnit));
        SpawnRunMerc(entry, walkInFromLeft: true, slotOverride: index);
        ReindexRunMercs();
        BattleUI.Instance?.UpdateCharacterSlots();
        // 与正常入队同口径：替换上场也算一次「参战」（S006/S007/S008 喂食口）
        AdventureLogAchievements.OnMercBattled(entry.hireId);

        bool newlyOwned = false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsTutorialRun)
        {
            var d = SaveSystem.Instance?.Data;
            if (d != null && d.UnlockMerc(entry.hireId))
            {
                d.EnsurePoolFilled();
                SaveSystem.Instance.Save();
                newlyOwned = true;
            }
        }

        bool hasRoster = MercRosterDefs.TryGetByHireId(entry.hireId, out var rd);
        string fullName = !string.IsNullOrEmpty(entry.displayName) ? entry.displayName : entry.nickname;
        MercJoinBannerUI.Show(entry.hireId, fullName,
            hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common);

        Debug.Log($"[RunDraft] 满员替换：{oldKey} → {entry.hireId}（第 {index + 1} 位）"
                  + (newlyOwned ? "，首次拥有" : ""));
    }

    /// <summary>
    /// 往左走出屏幕后销毁。停 AI 的方式 = 关掉单位组件（UnitBase.Update 不再改写速度/朝向），
    /// 位移仍交给刚体速度，观感与平时走路一致，不瞬移。
    /// </summary>
    IEnumerator CoWalkOutAndDespawn(Mercenary merc)
    {
        const float walkSpeed = 6.5f;
        const float walkSec = 0.85f;
        if (merc == null) yield break;
        merc.enabled = false;
        if (merc.rb != null) merc.rb.velocity = new Vector2(-walkSpeed, 0f);
        merc.PlayWalkOutLeft();

        float t = 0f;
        while (t < walkSec && merc != null)
        {
            t += Time.deltaTime;
            yield return null;
        }
        if (merc != null) MercenaryManager.Instance?.DespawnMercenary(merc);
    }

    /// <summary>
    /// 升级/升星后：把场上该佣兵按新等级重算（Init 会重置满血，视为顺带补血）。
    /// 【2026-11-28】打怪升级也要刷（BattleManager.GrantMercKillExp），故从 private 放开为 internal。
    /// </summary>
    internal void RefreshMercUnit(string hireIdOrMercId)
    {
        var merc = FindOutMerc(hireIdOrMercId);
        var entry = RunLoadout.FindMerc(hireIdOrMercId);
        if (merc == null || entry == null) return;

        string lvKey = !string.IsNullOrEmpty(entry.hireId) ? entry.hireId : entry.mercId;
        entry.level = Mathf.Max(1, MercLevelSystem.LevelOf(lvKey));
        merc.Init(entry.mercId, Mathf.Max(1, entry.level));
        // 【2026-11-25 主人拍板恢复局内升级】Init → ResetForReuse 会把 OnDead 清空（UnitBase.Damage.cs:266），
        // 升级刷新后必须按 PromoteMerc 同款「先摘再挂」补回来，否则这只佣兵之后阵亡
        // 不会通知 BattleManager（阵亡标记 / 惩罚复活 / 复活读条整条失效）。
        var bm = BattleManager.Instance;
        if (bm != null)
        {
            merc.OnDead -= bm.OnMercenaryDead;
            merc.OnDead += bm.OnMercenaryDead;
        }
        merc.mercStar = Mathf.Clamp(entry.star, 1, 5);   // 2026-10-06：MP 池/回复的星级真源
        merc.SetupBattleSkills(entry.skillId, entry.passiveSkillId);
        merc.SetDisplayName(entry.displayName);
        if (!string.IsNullOrEmpty(entry.hireId)) merc.SetHireId(entry.hireId);
        if (!string.IsNullOrEmpty(entry.displayName))
            merc.gameObject.name = "Merc_" + entry.displayName;
        // 【2026-11-25】升级后强制刷一次头像栏：UpdateCharacterSlots 是全量刷（不判血量变化），
        // 否则满血升级时 currentHp 数值没变 → RefreshLiveBars 的差异闸拦掉 → 卡面等级停在旧值。
        BattleUI.Instance?.UpdateCharacterSlots();
        Debug.Log($"[RunDraft] 佣兵刷新：{entry.displayName} Lv{entry.level} ★{entry.star}");
        // 升级/升星会把技能按条目原样重绑，这里必须再走一次技位分配，否则被挤掉的佣兵会"复活"技能。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>
    /// 生成局内佣兵。
    /// <paramref name="walkInFromLeft"/> = true（抽奖入队）时从相机左缘屏外生成，
    /// 走入编队位交给佣兵 AI 自带的拴绳回队完成（屏外点距玩家必然超过 MERC_LEASH_RADIUS
    /// → BeginRecallToHero → FollowHeroOrIdle 走到 GetMercDesiredCombatX 的编队位：
    /// 远程站玩家身后、近战站身前；走路动画由 AI 的 SetMove 播放，无需新写移动代码）。
    /// 还原 / 羁绊进本等其余路径保持原样：按编队位直接生成。
    /// </summary>
    void SpawnRunMerc(RunMercEntry e, bool walkInFromLeft = false, int slotOverride = -1)
    {
        var bm = BattleManager.Instance;
        var mm = MercenaryManager.Instance;
        if (bm == null || mm == null || e == null || string.IsNullOrEmpty(e.mercId)) return;

        // 【2026-11-26 主人拍板】等级 = 存档永久等级（全局唯一）：生成前把账本同步成存档数，
        // 属性基底、头像栏、信息框、战力四处拿的是同一个值。战场上练的新等级在这里生效。
        string lvKey = !string.IsNullOrEmpty(e.hireId) ? e.hireId : e.mercId;
        e.level = Mathf.Max(1, MercLevelSystem.LevelOf(lvKey));

        // 【2026-10-10 主人拍板】引导局：场上天降的塔克替身**直接转正**，不再"收掉 → 重新生成"
        // （主人反馈「第二次抽奖时塔克消失了但名字还在，不要让塔克消失」）。
        // 判据 = 引导局 && 场上已有同 hireId 佣兵（引导局只此一位，正式局不受影响）。
        if (bm.IsTutorialRun)
        {
            var actives = mm.GetActiveMercs();
            Mercenary standIn = null;
            for (int i = 0; i < actives.Count; i++)
            {
                var m = actives[i];
                if (m != null && !string.IsNullOrEmpty(m.hireId) && m.hireId == e.hireId) { standIn = m; break; }
            }
            if (standIn != null)
            {
                int slot0 = Mathf.Max(0, actives.Count - 1);   // 替身已占一个 active 名额
                PromoteMerc(standIn, e, slot0);
                Debug.Log($"[RunDraft] 引导替身转正：{e.displayName}({e.hireId}) 原地入队，不重新生成");
                return;
            }
        }

        var hero = bm.hero != null ? bm.hero : Hero.Instance;
        float z = bm.unitRoot != null ? bm.unitRoot.position.z : 0f;
        int slot = slotOverride >= 0 ? slotOverride : mm.GetActiveMercs().Count;
        // 【2026-11-24】满员替换要顶到同一个坑：场上老单位还在走人，active 数量不可靠 → 由调用方给下标。
        float baseX;
        // 【2026-10-31 主人拍板「抽到佣兵要从左侧入场，不许瞬现」】两条路都屏外生成、走入到编队位：
        // · 开打前抽到（首波未刷，LiveStart 抽奖阶段）：屏外生成 + BeginMapEnter(walkWhileFrozen:true)，
        //   冻场期间由代码驱动走回编队位 —— 早上报修「没有立即上阵」的真因是屏外生成后被冻住看不见，
        //   正确修法是让它走出来，不是瞬现（瞬现口径废弃）。
        // · 战斗中抽到（首波已刷）：屏外生成 + 拴绳回队（10-29 拍板口径不变，AI 自行走回来）。
        float enterX = 0f;   // CS0165：短路时 TryGetMercWalkInX 可能不执行，显式初始化
        bool walkInOffscreen = walkInFromLeft && hero != null && TryGetMercWalkInX(hero, out enterX);
        if (walkInOffscreen)
            baseX = enterX;                                  // 屏外左走入（开打前/战斗中抽奖入队共用起点）
        else if (hero != null)
            baseX = UnitCrowd.GetMercDesiredCombatX(hero, null, slot);   // 编队位直接生成（还原/羁绊等非走入路径共用）
        else
            baseX = MercSpawnOffsetX;                        // 无英雄参照时的兜底（同旧口径）

        var merc = mm.SpawnMercenary(e.mercId, new Vector3(baseX, UnitBase.GROUND_Y, z), Mathf.Max(1, e.level));
        if (merc == null) return;

        // 开打前抽到：冻场也照走，走到编队位收队（战斗中抽到走拴绳回队，不进走入段）
        if (walkInOffscreen && !bm._firstWaveSpawned)
        {
            float slotX = UnitCrowd.GetMercDesiredCombatX(hero, null, slot);
            merc.BeginMapEnter(slotX, 1, walkWhileFrozen: true);
        }
        else if (walkInOffscreen && bm._firstWaveSpawned)
        {
            // 【2026-11-06 主人拍板】战斗中抽到/获得佣兵：以更高移速冲到玩家身边，
            // 接近到 MERC_RUSH_STOP_DIST 后自动恢复正常移速（阵型/站位规则不变）。
            merc.BeginRushToHero();
        }

        merc.mercStar = Mathf.Clamp(e.star, 1, 5);       // 2026-10-06：MP 池/回复的星级真源

        // 2026-10-06 主人拍板：阵亡过的佣兵**带惩罚复活**（血 20% 起步，每通过一关 +30%）。
        // SpawnMercenary → Init 会重置满血，所以惩罚必须在这里补砍回去。
        float reviveRatio = RunLoadout.MercReviveHpRatio(e);
        if (reviveRatio < 1f && merc.attr != null)
        {
            float maxHp = merc.attr.GetAttr(AttrType.MaxHp);
            merc.currentHp = Mathf.Max(1f, maxHp * reviveRatio);
            Debug.Log($"[RunDraft] 佣兵 {e.displayName} 阵亡复活：血量 {reviveRatio * 100f:0.}%（蓝条照常灌满）");
        }

        merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
        merc.SetPartyIndex(slot);
        merc.SetDisplayName(e.displayName);
        if (!string.IsNullOrEmpty(e.hireId))
            merc.SetHireId(e.hireId);
        if (!string.IsNullOrEmpty(e.displayName))
            merc.gameObject.name = "Merc_" + e.displayName;

        if (!bm.allyUnits.Contains(merc))
            bm.allyUnits.Add(merc);
        merc.OnDead += bm.OnMercenaryDead;
        merc.Face(1);

        Debug.Log($"[RunDraft] 局内佣兵出场：{e.displayName}({e.mercId}) Lv{e.level} ★{e.star}"
            + (e.trainLevel > 1 ? $"（局外养成 Lv{e.trainLevel}，仅记录，不参与 level 基底）" : ""));
        // 队伍构成变了 → 重算主动技位（名额按人数给，见 MercTeamSkillSlots）。只改分配变化者，不刷冷却。
        MercTeamSkillSlots.Apply();
    }

    /// <summary>
    /// 抽到佣兵的屏外走入起点：取「镜头左缘再外扩」与「玩家左侧超出拴绳半径」两者更靠左者。
    /// 两个条件都要满足：
    /// ① 在画面外 —— 镜头左缘外扩（任何屏幕比例都成立，竖屏宽屏都照走）；
    /// ② 距玩家 &gt; MERC_LEASH_RADIUS —— 生成瞬间拴绳即触发回队（BeginRecallToHero），
    ///    回队途中不索敌开打，保证佣兵先走到玩家身后的编队位，不会半途被怪引走。
    /// 相机缺失 / 非正交时返回 false，调用方回落到按编队位直接生成（不兜底强造坐标）。
    /// </summary>
    static bool TryGetMercWalkInX(Hero hero, out float walkInX)
    {
        walkInX = 0f;
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return false;
        float halfW = cam.orthographicSize * cam.aspect;
        float cameraLeftX = cam.transform.position.x - halfW - MercWalkInOffscreenPad;
        float leashX = UnitBase.GetCombatX(hero) - (GameConfig.MERC_LEASH_RADIUS + 0.6f);
        walkInX = Mathf.Min(cameraLeftX, leashX);
        return true;
    }

    /// <summary>
    /// 引导局专用：把天降演出替身**原地转正**为正式入队佣兵（2026-10-10 主人拍板「不要让塔克消失」）。
    /// 只重绑局内数据（星级/技能/站位/名字），不重新生成实例 —— 全程塔克不消失。
    /// </summary>
    void PromoteMerc(Mercenary merc, RunMercEntry e, int slot)
    {
        var bm = BattleManager.Instance;
        if (merc == null || e == null) return;
        merc.mercStar = Mathf.Clamp(e.star, 1, 5);
        merc.SetupBattleSkills(e.skillId, e.passiveSkillId);
        merc.SetPartyIndex(slot);
        merc.SetDisplayName(e.displayName);
        if (!string.IsNullOrEmpty(e.hireId))
            merc.SetHireId(e.hireId);
        if (!string.IsNullOrEmpty(e.displayName))
            merc.gameObject.name = "Merc_" + e.displayName;
        if (bm != null)
        {
            if (!bm.allyUnits.Contains(merc))
                bm.allyUnits.Add(merc);
            merc.OnDead -= bm.OnMercenaryDead;   // 替身阶段已挂过一次，先摘再挂，防重复订阅
            merc.OnDead += bm.OnMercenaryDead;
        }
        merc.Face(1);
        // 引导替身转正后也要过一遍技位规则（引导局内部破例：保留各自技能）。
        MercTeamSkillSlots.Apply();
    }
}
