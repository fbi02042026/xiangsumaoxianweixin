using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// TutorialDirector.Elite.cs partial —— 2026-10-17 由 TutorialDirector.cs 纯位移拆出（无逻辑改动）
// 职责：精英宿敌拍（找精英/挑衅/遗言）、技能自动释放观察、压轴拍

public partial class TutorialDirector
{
    // ============================================================
    // 精英宿敌拍（2026-10-07 主人拍板）
    // ============================================================

    // 【2026-11-28 主人拍板】遗言只认死亡门钳到 1 点（血条真到底）：
    // 旧的 5% 阈值在 300~400 血档上 = 15~20 点，红条明显还挂一截就开口，反复复发。
    /// <summary>
    /// 等精英真刷出来（波次是异步进场的），找到就回调出去。
    /// 找精英只看 <c>Monster.IsEliteWave</c> 一处真源，找不到再按满血最高的那只兜 ——
    /// 兜不住就回 null，由调用方 LogError，绝不拿普通小怪冒充精英说台词。
    /// </summary>
    IEnumerator CoFindWaveElite(BattleManager bm, System.Action<Monster> onFound)
    {
        onFound?.Invoke(null);
        if (bm == null) yield break;

        float t = 0f;
        Monster elite = null;
        while (t < 8f)
        {
            elite = FindElite(bm);
            if (elite != null) break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        if (elite == null)
        {
            // 再按「满血最高」兜一次：精英血档本来就比小怪高一截
            float best = -1f;
            for (int i = 0; i < bm.monsters.Count; i++)
            {
                var m = bm.monsters[i] as Monster;
                if (m == null || m.isDead) continue;
                float maxHp = m.attr != null ? m.attr.GetAttr(AttrType.MaxHp) : 0f;
                if (maxHp > best) { best = maxHp; elite = m; }
            }
        }

        // 【2026-10-14 主人报「精英还没出来就先出现对话框了」】波次是异步进场的，对象刷出 ≠ 人到了。
        // 找到精英后必须等他进场走一段再回调弹宿敌对白，否则对白弹在半路上、精英还堵在屏外。
        // 上限 15s 防卡死（超时放行，不拖死流程）。
        // 【2026-10-28 主人又报「精英还没出来又先出现对话了」】当时改为等「走到停步位站定」
        //（EnterAtPauseStop），但停步位在真屏幕边内 1.3 个世界单位、入场速度只有移速×2（≈0.69/s），
        // 从露面到站定要 2~3 秒 → 2026-10-29 主人报「精英出来几秒后才出现对话」。
        // 【2026-10-29 主人拍板方案 A】人一进屏就开口，不等站定（边走边说，气泡跟头走）。
        // 防穿帮边界：pad 取 0.55（中心点须进到真屏幕边以内 0.55 个世界单位）——放大精英
        // 半宽 0.5~0.8，此时大半身子已可见，不会「屏外先闻声、不知谁在说」。
        if (elite != null)
        {
            float enterWait = 0f;
            while (enterWait < 15f && !elite.isDead)
            {
                BattleManager.GetBattleVisibleX(out float vMin, out float vMax, 0.55f);
                // Visual 与 MonsterBody 同 X（Init 里 localPosition 归零），直接读 transform 即可
                float ex = elite.transform.position.x;
                if (ex >= vMin && ex <= vMax) break;
                enterWait += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        onFound?.Invoke(elite);
    }

    static Monster FindElite(BattleManager bm)
    {
        if (bm == null || bm.monsters == null) return null;
        for (int i = 0; i < bm.monsters.Count; i++)
        {
            var m = bm.monsters[i] as Monster;
            if (m != null && !m.isDead && m.IsEliteWave) return m;
        }
        return null;
    }

    /// <summary>
    /// 【2026-12-13 主人拍板】精英<b>入场先砸一发</b>，砸完再弹宿敌对白。
    /// <para>方案 A（主人 2026-12-13 选定）：<c>CoSkillTelegraphThenCast</c> 的预警循环在
    /// <c>UnitsCanAct=false</c> 时原地不推进，所以这一发期间<b>临时解冻</b>，砸完立刻按原样冻回进场暂停窗
    ///（<c>UnitsCanAct=false + AllowMonsterMapEnter=true</c>），把「说完话才放开动手」的原有节奏还给对白。</para>
    /// <para>代价（主人已确认接受）：这 3~5 秒全场一起动，几只小怪会围上来；砸地伤害照常结算（主人「允许」）。
    /// 精英自己仍挂着死亡门，不会被玩家抢先打死而跳过对白。</para>
    /// </summary>
    IEnumerator CoEliteEntrySlam(BattleManager bm, Monster elite)
    {
        if (bm == null || elite == null || elite.isDead) yield break;

        // 先让一步：CoFindWaveElite 返回的那一帧人刚进屏，等一帧站稳再起跳，避免在入场插值里抢位移
        yield return null;

        bm.UnitsCanAct = true;                     // 临时解冻：预警 / 蓄力压扁 / 高跳 才能推进
        // 【2026-12-15 主人拍板】「精英出现之前玩家脚下显示红圈，然后再直接跳过来」→ 保留红圈，改成跳过来。
        // 旧值 skipTelegraph:true 把红圈预警与蓄力压扁整段跳过，只剩 0.37s 的抛物线，
        // 观感就是人「唰」地直接贴到玩家脸上。改 false 后走完整链路：
        // 玩家脚下红圈读秒(3s) → 蓄力压扁 → 抛物线高跳 → 落地砸地，跳的过程看得见。
        // 冻结仍由本方法负责：预警循环在 UnitsCanAct=false 时不计时，故上面临时解冻、砸完冻回。
        elite.ForceCastActiveSkillNow(Hero.Instance, skipTelegraph: false, trackTargetOnLand: true);

        // 等「起手成功」：强制入口是同步起协程、_skillTelegraphing 当帧就置 true。
        // 若技能不可用被跳过（有 Warning），这里等不到起手，直接放行，绝不卡流程。
        float startWait = 0f;
        while (startWait < 0.5f && elite != null && !elite.isDead && !elite.IsSkillPerforming)
        {
            startWait += Time.unscaledDeltaTime;
            yield return null;
        }

        // 等整套演出走完（预警 3s → 蓄力压扁 → 高跳 → 落地砸）：IsSkillPerforming 是唯一「放完」真源
        float t = 0f;
        while (t < 10f && elite != null && !elite.isDead && elite.IsSkillPerforming)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (elite != null && !elite.isDead && t >= 10f && elite.IsSkillPerforming)
            Debug.LogWarning("[Tutorial] 等精英入场砸地超时（10s），照常进对白");

        // 砸完冻回进场暂停窗：对白期间全场静止，与原有「先说话，再开始准备放技能」口径一致
        if (bm != null)
        {
            bm.UnitsCanAct = false;
            bm.AllowMonsterMapEnter = true;
        }
    }

    /// <summary>
    /// 精英遗言：【2026-10-19 主人拍板】血条<b>到底</b>才开口 —— 宿敌挂着死亡门（holdAtDeathDoor），
    /// 血被打到底只会钳在 1 点不死；这里等血条到底（≤5% 或被钳到 1 点）就冻场让他说完，
    /// 返回前解除死亡门，交调用方判死收尾。超时没打到底 → 同样解除后直接返回，不拖流程。
    /// </summary>
    IEnumerator CoEliteLastWords(BattleManager bm, BattleHeadTalkUI headTalk, Monster elite)
    {
        float maxHp = 0f;
        if (bm != null && elite != null && !elite.isDead && elite.attr != null)
            maxHp = elite.attr.GetAttr(AttrType.MaxHp);

        try
        {
            if (maxHp <= 0f) yield break;

            float t = 0f;
            while (t < 25f)
            {
                if (elite == null || elite.isDead) yield break;
                // 只认死亡门钳住（currentHp≤1.5＝血条真到底）。5% 残血仍有一截，不再提前开口。
                if (elite.currentHp <= 1.5f) break;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (elite == null || elite.isDead) yield break;

            // 【2026-11-14 修「精英聚力跳滞空期血条到底，遗言挂在半空、判死后尸体也悬空」】
            // 血条到底那一刻精英可能正跳在半空；TalkBlock 会冻场，而 CoEliteLeapArc 冻场时原地悬停
            // 不推进，头顶气泡（BattleHeadTalkUI 跟说话人坐标）就跟着停在半空。
            // 先在未冻场的状态下等整套主动技能演出落地再开口；超时放行，绝不卡流程。
            float settleT = 0f;
            while (settleT < 5f && elite != null && !elite.isDead && elite.IsSkillPerforming)
            {
                settleT += Time.unscaledDeltaTime;
                yield return null;
            }
            if (elite == null || elite.isDead) yield break;
            if (settleT >= 5f && elite.IsSkillPerforming)
                Debug.LogWarning("[Tutorial] 等精英聚力跳落地超时，遗言照常播出");

            // 【2026-11-23 主人拍板】遗言加一句「可恶……」——被打到血条见底的不甘，语气更活。
            yield return TalkBlock(bm, headTalk,
                new TalkLine(elite, "可恶……我居然会输。", 2.2f),
                new TalkLine(elite, "我不过是个小杂鱼……", 2.2f),
                new TalkLine(elite, "可你前面的路，将会是一片黑暗。", 2.6f));
        }
        finally
        {
            // 任何出口都解除死亡门：遗言说完交给调用方判死；超时/异常也不能把引导怪留成不死身
            if (elite != null) elite.holdAtDeathDoor = false;
        }
    }

    /// <summary>
    /// 【2026-10-14 已删】原「塔克收头」演出（遗言后冲身侧挥剑判死）—— 主人拍板
    /// 「精英播放完剧情后立即播放死亡动画 不要让塔克再打一下」，遗言后直接判死（见调用处）。
    /// </summary>

    /// <summary>
    /// P3：最后一波把所有技能充满，让玩家亲眼看到技能自动放出去。
    /// 「技能真放出去了」或「这一波打完」哪个先到就结束；最多等 8 秒，不拖流程。
    /// </summary>
    IEnumerator CoWatchPlayerSkill(BattleManager bm, TutorialHintUI hint)
    {
        if (bm == null) yield break;

        _sawPlayerSkillCast = false;
        // 【2026-12-14 主人报「引导让点技能，技能却在 CD」】这一拍改为「玩家手动点技能回血」，
        // 不再调 FillPlayerSkillEnergy —— 它会 ResetPlayerSkillGcd + PrimePlayerSkillOpeningCooldowns，
        // 给技能重挂整段开场 CD。改为清冷却，保证技能图标此刻可点。
        SkillSystem.Instance?.ClearPlayerSkillCooldowns();
        RunSkillBarUI.Refresh();

        // 2026-10-06 主人拍板：说清「顺序＝优先级」。
        // 【2026-10-18】左栏「本局构筑」面板已整体下线（主人拍板「把这个都去掉」），
        // 提示不再锚它，改为无目标居中气泡；①②③④ 口径与底部技能槽 / SkillOrderGuide 一致。
        // 2026-12-13 字数统一：压到 35 字，横幅两行收尾，末行不留孤字。
        try
        {
            ManualHealTutorialOpen = true;
            hint.ShowHard("受伤了别慌。点一下右下角的技能图标，就能给自己回血，来试试。", ResolvePlayerSkillTarget(BattleUI.Instance));

            float t = 0f;
            const float wait = 8f;
            while (t < wait)
            {
                if (_sawPlayerSkillCast) break;
                if (Hero.Instance == null || Hero.Instance.isDead) break;
                if (bm.GetAliveMonsterCount() <= 0) break;
                t += Time.unscaledDeltaTime;
                yield return null;
            }

            if (_sawPlayerSkillCast)
            {
                hint.Show("就是这样，受伤时点技能给自己回血——你学会了。", null, 3f);
                yield return new WaitForSecondsRealtime(1.2f);
            }
            hint.Hide();
        }
        finally
        {
            ManualHealTutorialOpen = false;
        }
    }

    /// <summary>
    /// 压轴拍（tutorial_battle order=6）：夹击 + 2 精英，正常打不完。
    /// 这里<b>不能</b>等清场——清不完会白等 WaitFieldClear 的 90s 超时。
    /// 收尾条件是三选一：血量跌破阈值 / 撑满时长 / 场上被打空（再补一波援军后仍空）。
    /// 设计意图不是必死，而是让玩家自己产生「该撤了」的判断，撤离才不是被流程按头。
    /// </summary>
    IEnumerator CoFinalPressureBeat(BattleManager bm, TutorialHintUI hint,
        BattleHeadTalkUI headTalk, UnitBase merc)
    {
        if (bm == null) yield break;

        yield return EnsureTutorialStep(bm, 6);
        // 【2026-10-17 主人拍板】压轴波同样解锁：按距离打玩家/塔克，不全程锁英雄。
        bm.ClearMonsterForcedTargets();
        hint.Show("撑不住就撤。活着，才能把东西带回去——这是命令。", null, 4f);

        const float maxHold = 20f;
        const float hpBailRatio = 0.4f;
        float t = 0f;
        bool reinforced = false;

        while (t < maxHold)
        {
            if (bm == null || Hero.Instance == null || Hero.Instance.isDead) break;

            float maxHp = Hero.Instance.attr != null ? Hero.Instance.attr.GetAttr(AttrType.MaxHp) : 0f;
            if (maxHp > 0f && Hero.Instance.currentHp / maxHp <= hpBailRatio) break;

            if (bm.GetAliveMonsterCount() <= 0 && !bm.HasPendingWaves)
            {
                // 玩家太强、压轴被打穿：补一波援军，保证「该撤了」的体感仍然成立
                if (!reinforced)
                {
                    reinforced = true;
                    yield return EnsureTutorialStep(bm, 6);
                    // 【2026-10-17 主人拍板】援军同样按距离索敌，不锁英雄。
                    bm.ClearMonsterForcedTargets();
                }
                else break;
            }

            t += Time.unscaledDeltaTime;
            yield return null;
        }

        hint.Hide();
        yield return TalkBlock(bm, headTalk,
            new TalkLine(Hero.Instance, "撑不住了，先撤？", 1.2f),
            new TalkLine(merc, "嗯，回城包扎管够。", 1.2f)); // 【2026-10-16 主人拍板】「疗个痛快」→「包扎管够」
    }
}
