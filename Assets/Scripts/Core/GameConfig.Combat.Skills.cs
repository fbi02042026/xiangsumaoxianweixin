using UnityEngine;

// GameConfig partial —— 精英与Boss技能/弹幕/职业技/击退数值（纯位移拆出，无逻辑改动）
public static partial class GameConfig
{
    // =====================================================================
    // ⚠【2026-10-12 整段删除·主人「把关卡的怪物数量回复正常」】
    // 这里原本是 2026-09-23 加的**流程测试开关**，当时自己就写着「测完必须整段删掉」，
    // 结果一直留到今天：`TEST_BOSS_SOLO = true`（Boss 关不出小怪波）+ `TEST_BOSS_HP = 1`
    // （Boss 血量压到 1，一击通关）。它俩与 stage_spawn.csv 的「TEST 每关 1 只怪 1 波」
    // 是同一批测试数据（后者已一并还原，见该文件）。
    // 按铁律「不留 xxxEnabled 开关」，两个常量**连同调用点一起删干净**，不设为 false / 0 了事：
    //   · TEST_BOSS_SOLO  → 原调用点在 WavePlanner（Boss 小怪数归 0）
    //   · TEST_BOSS_HP    → 原调用点在 Monster.cs:756（Boss 血被设成 1）
    // 之后 Boss 关照常出小怪波、血量走正式公式。
    // =====================================================================

    /// <summary>精英血厚档</summary>
    public static float ELITE_TANK_HP_MUL => CombatTuningTable.Get("ELITE_TANK_HP_MUL", 1.1f);
    public static float ELITE_TANK_ATK_MUL => CombatTuningTable.Get("ELITE_TANK_ATK_MUL", 0.92f);
    public static float ELITE_TANK_TELEGRAPH => CombatTuningTable.Get("ELITE_TANK_TELEGRAPH", 3.2f);
    /// <summary>精英血薄档</summary>
    public static float ELITE_GLASS_HP_MUL => CombatTuningTable.Get("ELITE_GLASS_HP_MUL", 0.75f);
    public static float ELITE_GLASS_ATK_MUL => CombatTuningTable.Get("ELITE_GLASS_ATK_MUL", 1.35f);
    public static float ELITE_GLASS_TELEGRAPH => CombatTuningTable.Get("ELITE_GLASS_TELEGRAPH", 2.0f);
    /// <summary>精英/Boss 红圈/扇形预警结束、技能真正释放时的震屏：精英震屏幅度</summary>
    public static float ELITE_SKILL_RELEASE_SHAKE_AMP => CombatTuningTable.Get("ELITE_SKILL_RELEASE_SHAKE_AMP", 0.12f);
    /// <summary>精英/Boss 红圈/扇形预警结束、技能真正释放时的震屏：精英震屏时长</summary>
    public static float ELITE_SKILL_RELEASE_SHAKE_DUR => CombatTuningTable.Get("ELITE_SKILL_RELEASE_SHAKE_DUR", 0.20f);

    // ---- 精英蓄力跳演出（2026-10-17 主人拍板：蓄力压扁→高跳快落→红圈半透放大→玩家影子降透明）----
    /// <summary>蓄力末身体 Y 压到原高的该比例（1=不压）。主人原话「慢慢缩小Y轴」。</summary>
    public static float ELITE_LEAP_SQUASH => CombatTuningTable.Get("ELITE_LEAP_SQUASH", 0.72f);
    /// <summary>跳起高度（世界单位）。精英体型大，跳高点。</summary>
    public static float ELITE_LEAP_HEIGHT => CombatTuningTable.Get("ELITE_LEAP_HEIGHT", 3.2f);
    /// <summary>起跳上升到最高点用时（秒）。</summary>
    public static float ELITE_LEAP_RISE_SEC => CombatTuningTable.Get("ELITE_LEAP_RISE_SEC", 0.22f);
    /// <summary>最高点砸落到地面用时（秒）——比上升短，主人原话「落得迅速点」。</summary>
    public static float ELITE_LEAP_FALL_SEC => CombatTuningTable.Get("ELITE_LEAP_FALL_SEC", 0.15f);
    /// <summary>红圈起始缩放比例（相对全尺寸），预警期从该值线性放大到 1。</summary>
    public static float ELITE_TELEGRAPH_GROW_FROM => CombatTuningTable.Get("ELITE_TELEGRAPH_GROW_FROM", 0.35f);
    /// <summary>蓄力期间玩家影子 alpha 乘的系数（降 20% → ×0.8，落地还原）。</summary>
    public const float PLAYER_SHADOW_CHARGE_DIM = 0.8f;

    // ---- 远程专属反应技「瞬移遁走」（2026-10-20 主人拍板：被贴脸→竖向压扁消失→远处原地复原）----
    /// <summary>触发线：最近威胁者（玩家/佣兵）战斗距离 ≤ 该值触发瞬移（世界单位）。</summary>
    public static float MONSTER_BLINK_TRIGGER_DIST => CombatTuningTable.Get("MONSTER_BLINK_TRIGGER_DIST", 1.8f);
    /// <summary>瞬移冷却（秒）。冷却内被贴脸就硬扛着继续射（Boss「贴脸也射」不受影响）。
    /// 【2026-10-22 主人拍板】7→15：原 7s 在贴脸追打里像「连着放两次」，拉长冷却杜绝连发观感。</summary>
    public static float MONSTER_BLINK_COOLDOWN => CombatTuningTable.Get("MONSTER_BLINK_COOLDOWN", 15f);
    /// <summary>遁走位移下限（世界单位）。</summary>
    public static float MONSTER_BLINK_MIN_DIST => CombatTuningTable.Get("MONSTER_BLINK_MIN_DIST", 3.0f);
    /// <summary>遁走位移上限（世界单位）。实际取 [MIN, MAX] 随机，落点再钳回战场可视范围。</summary>
    public static float MONSTER_BLINK_MAX_DIST => CombatTuningTable.Get("MONSTER_BLINK_MAX_DIST", 4.5f);
    /// <summary>压扁遁地用时（秒）：scale.y 1→0，EaseIn 越压越快。</summary>
    public static float MONSTER_BLINK_SQUASH_SEC => CombatTuningTable.Get("MONSTER_BLINK_SQUASH_SEC", 0.30f);
    /// <summary>隐形挪移空窗（秒）：完全消失，中点换位。</summary>
    public static float MONSTER_BLINK_HIDE_SEC => CombatTuningTable.Get("MONSTER_BLINK_HIDE_SEC", 0.10f);
    /// <summary>原地复原用时（秒）：scale.y 0→1，EaseOut 先快后慢弹出。</summary>
    public static float MONSTER_BLINK_RESTORE_SEC => CombatTuningTable.Get("MONSTER_BLINK_RESTORE_SEC", 0.35f);
    /// <summary>复原后的收势停顿（秒）：停稳才恢复行动，主人要求节奏别太快。</summary>
    public static float MONSTER_BLINK_SETTLE_SEC => CombatTuningTable.Get("MONSTER_BLINK_SETTLE_SEC", 0.10f);

    // ---- 【2026-11-26 主人拍板】强盗三人组专属战斗行为数值 ----
    // 老雷：命中玩家眩晕，时长短、CD 长（调味剂，不把玩家锁死）。复用 ApplyStun 一处带走僵直 + 断治疗读条。
    public static float BANDIT_OLDLEI_STUN_SEC => CombatTuningTable.Get("BANDIT_OLDLEI_STUN_SEC", 0.40f);
    public static float BANDIT_OLDLEI_STUN_CD => CombatTuningTable.Get("BANDIT_OLDLEI_STUN_CD", 6.0f);
    // 阿刃：脆皮索敌。Hero 只是「轻微偏好」不能压过随机扰动 —— 主人要的是「随机挑一个脆皮」，
    // 加分给到扰动同量级即可（3000 会让阿刃永远只戳玩家，随机换人形同虚设）。
    public static float BANDIT_ARENS_HERO_PRIORITY => CombatTuningTable.Get("BANDIT_ARENS_HERO_PRIORITY", 100f);
    public static float BANDIT_ARENS_RANDOM_JITTER => CombatTuningTable.Get("BANDIT_ARENS_RANDOM_JITTER", 500f);
    // 夜薇：被贴脸闪现（触发线复用怪物档，CD 稍短因是法师保命）；星落 VFX 别名走玩家 starfall 现成资源。
    public static float BANDIT_NIGHTWEI_BLINK_TRIGGER => CombatTuningTable.Get("BANDIT_NIGHTWEI_BLINK_TRIGGER", 2.0f);
    public static float BANDIT_NIGHTWEI_BLINK_CD => CombatTuningTable.Get("BANDIT_NIGHTWEI_BLINK_CD", 9.0f);
    public const string BANDIT_NIGHTWEI_STARFALL_VFX_ALIAS = "ally_starfall";

    // ---- 【2026-11-30 主人拍板】强盗第二招：被玩家击败过一次后学会，每人只多这一招 ----
    // 解锁不存新字段：读「首战章强盗关(0-based 6)是否已通关」推导，打赢过 = 击败过他一次。
    // 阿刃·背刺：闪到另一个脆皮背后打一发必暴（复用夜薇那套压扁遁走演出，不造新资源）。
    public static float BANDIT_ARENS_STAB_CD => CombatTuningTable.Get("BANDIT_ARENS_STAB_CD", 9.0f);
    public static float BANDIT_ARENS_STAB_MUL => CombatTuningTable.Get("BANDIT_ARENS_STAB_MUL", 2.2f);
    /// <summary>落点相对目标背侧的偏移（战斗单位）：站到背对方向这么远，不与人重叠。</summary>
    public static float BANDIT_ARENS_STAB_BEHIND_DIST => CombatTuningTable.Get("BANDIT_ARENS_STAB_BEHIND_DIST", 0.9f);
    // 老雷·铁山靠：普攻命中的同一下顺带震一圈，范围内我方一起僵住（坦克的第二招是控场，不加伤害）。
    public static float BANDIT_OLDLEI_CHARGE_CD => CombatTuningTable.Get("BANDIT_OLDLEI_CHARGE_CD", 12.0f);
    public static float BANDIT_OLDLEI_CHARGE_RADIUS => CombatTuningTable.Get("BANDIT_OLDLEI_CHARGE_RADIUS", 3.0f);
    public static float BANDIT_OLDLEI_CHARGE_STUN_SEC => CombatTuningTable.Get("BANDIT_OLDLEI_CHARGE_STUN_SEC", 1.2f);
    // 夜薇·霜环：闪现起跳点爆开，贴身我方受伤并被钉住一拍（用眩晕代减速，不新增减速系统）。
    public static float BANDIT_NIGHTWEI_FROST_CD => CombatTuningTable.Get("BANDIT_NIGHTWEI_FROST_CD", 10.0f);
    public static float BANDIT_NIGHTWEI_FROST_RADIUS => CombatTuningTable.Get("BANDIT_NIGHTWEI_FROST_RADIUS", 2.5f);
    public static float BANDIT_NIGHTWEI_FROST_STUN_SEC => CombatTuningTable.Get("BANDIT_NIGHTWEI_FROST_STUN_SEC", 0.6f);
    public static float BANDIT_NIGHTWEI_FROST_DMG_MUL => CombatTuningTable.Get("BANDIT_NIGHTWEI_FROST_DMG_MUL", 0.8f);

    // ==================== 【2026-10-20 主人拍板】远程精英/Boss 双弹幕技 ====================
    /// <summary>
    /// 【2026-11-13 主人拍板「boss 可以带，但是要有 cd 稍微长点，现在感觉一直在放」】
    /// 远程 Boss **依然恒带**扇形散射（10-20 原口径，不删不禁），只是给它单独一档更长的冷却：
    /// 沿用精英的 MONSTER_FAN_VOLLEY_COOLDOWN(20s) 在长时间的 Boss 战里显得一直在放，故 Boss 拉到 40s。
    /// 想调频率只改这一个数；精英仍走 MONSTER_FAN_VOLLEY_COOLDOWN，不受影响。
    /// 消费点唯一 = Monster.Skills.TryCastRangedVolleySkill 扇形起手处。
    /// </summary>
    public const float BOSS_FAN_VOLLEY_COOLDOWN = 40f;
    /// <summary>远程 Boss 扇形弹幕首发延迟（秒）：给玩家进射程前留缓冲，别一开打就齐射。</summary>
    public const float BOSS_FAN_VOLLEY_FIRST_DELAY = 8f;
    /// <summary>扇形弹幕冷却（秒）。</summary>
    public static float MONSTER_FAN_VOLLEY_COOLDOWN => CombatTuningTable.Get("MONSTER_FAN_VOLLEY_COOLDOWN", 20f);
    /// <summary>扇形弹幕一次齐射的弹道数（Boss 用）。
    /// 【2026-10-22 主人拍板】数量减负：精英 3 发、Boss 5 发，拆成两条配置。</summary>
    public static int MONSTER_FAN_VOLLEY_COUNT => Mathf.Max(2, Mathf.RoundToInt(CombatTuningTable.Get("MONSTER_FAN_VOLLEY_COUNT", 5f)));
    /// <summary>扇形弹幕一次齐射的弹道数（精英用，主人定 3）。</summary>
    public static int MONSTER_FAN_VOLLEY_COUNT_ELITE => Mathf.Max(2, Mathf.RoundToInt(CombatTuningTable.Get("MONSTER_FAN_VOLLEY_COUNT_ELITE", 3f)));
    /// <summary>扇形弹幕相邻弹道夹角（度）。5 发 × 9° → 总扇面 ±18°。</summary>
    public static float MONSTER_FAN_VOLLEY_ANGLE_STEP => CombatTuningTable.Get("MONSTER_FAN_VOLLEY_ANGLE_STEP", 9f);
    /// <summary>扇形弹幕弹道飞行距离（世界单位），飞满即在终点爆开结算。</summary>
    public static float MONSTER_FAN_VOLLEY_RANGE => CombatTuningTable.Get("MONSTER_FAN_VOLLEY_RANGE", 11f);
    /// <summary>扇形弹幕单发命中判定半径（世界单位），走位出爆点即躲开。</summary>
    public static float MONSTER_FAN_VOLLEY_HIT_RADIUS => CombatTuningTable.Get("MONSTER_FAN_VOLLEY_HIT_RADIUS", 1.4f);
    /// <summary>弹幕单发伤害 = 普攻 raw × 此系数（主人定 80%）。</summary>
    public const float MONSTER_VOLLEY_DAMAGE_MUL = 0.8f;
    /// <summary>追踪弹幕冷却（秒）。</summary>
    public static float MONSTER_HOMING_BARRAGE_COOLDOWN => CombatTuningTable.Get("MONSTER_HOMING_BARRAGE_COOLDOWN", 20f);
    /// <summary>追踪弹幕连发条数下限（主人定 3，与上限之间随机）。</summary>
    public const int MONSTER_HOMING_BARRAGE_MIN = 3;
    /// <summary>追踪弹幕连发条数上限（主人定 5）。</summary>
    public const int MONSTER_HOMING_BARRAGE_MAX = 5;
    /// <summary>追踪弹幕相邻两发间隔（秒），感知冻场。</summary>
    public static float MONSTER_HOMING_BARRAGE_GAP => CombatTuningTable.Get("MONSTER_HOMING_BARRAGE_GAP", 0.22f);
    /// <summary>追踪弹幕飞行速度倍率（乘 projectileSpeed 全局链路；要能追上走位的单位）。</summary>
    public static float MONSTER_HOMING_BARRAGE_SPEED_MUL => CombatTuningTable.Get("MONSTER_HOMING_BARRAGE_SPEED_MUL", 0.45f);

    /// <summary>公会等级系数：0.02×公会等级</summary>
    public static float GUILD_SCALE_PER => CombatTuningTable.Get("GUILD_SCALE_PER", 0.02f);

    [Header("战斗配置")]
    /// <summary>
    /// 怪物伤害倍率（数值表已校准）。
    /// 2026-09-26 主人反馈「玩家受击只掉 1 血、开不开护盾都是 -1」：
    /// monster_stats 的 baseAttack 只有 3.6~13.7，而玩家防御起步就有 10.5（剑盾）+ 体力 5 + 装备，
    /// DamageFormula.FinalHit 的减法结果长期 ≤ 0，被 MinDamage=1 钳成 1 —— 不是护盾没接，是根本没得可减。
    /// 【原值 1f → 3f】2026-09-26：第 1 章杂兵 raw 26~41，3f 下剑盾净伤 6~21。
    /// 【3f → 2f】2026-09-28 主人拍板：3f 连引导关都嫌痛，先降回 2f。
    /// 【2f → 2.1f】2026-10-12 主人拍板「怪物的伤害再高一点点」：+5%，全局生效（Boss 同步）。
    /// 这是唯一的全局旋钮（Monster.cs 攻击赋值处），嫌狠就往下调。
    /// 【2.1f → 1.8f】2026-10-17 主人拍板「开局卡关」回调：10-10 玩家全职业血×0.8 与 10-12 怪伤+5%
    /// 叠加后，新档无佣兵单挑第一关被围约 9 秒倒（玩家反馈「刚开局就卡关」）→ 回调到 1.8（-14%）。
    /// 【2026-12-29 主人拍板「怪物整体难度降低30%」】1.8 × 0.7 = 1.26：全模式怪物攻/魔攻再降 30%，
    /// 与 MONSTER_HP_GLOBAL_MUL 同幅下调；EnemyPowerCalc 共用本常量，战力显示/门禁自动同步。
    /// 【2026-12-30 主人拍板「敌方难度再降30% · 整体含攻击防御」】1.26 × MONSTER_OVERALL_STAT_MUL(0.7) = 0.882：
    /// 全模式怪物攻/魔攻再降 30%，与血/防同幅；EnemyPowerCalc 共用本常量，战力显示/门禁自动同步。
    /// </summary>
    public const float MONSTER_DAMAGE_MULTIPLIER = 1.26f * MONSTER_OVERALL_STAT_MUL;
    /// <summary>
    /// 按章的敌人攻击/魔攻减免倍率（唯一真源，唯一入口 Monster.Init.cs 攻击赋值处）。
    /// 演进：2026-10-20「前期敌人的攻击再降30%」0.7 → 2026-10-22「近战也砍，前期要让玩家稍微
    /// 抽点奖就能过」第1~2章 0.35 → 同日主人拍板「第三章砍40% 后面的砍20%」→
    /// 【2026-10-25 主人拍板「断崖调缓 不要让玩家察觉 只是觉得运气不好」】三档阶梯废除，
    /// 改 8 章缓坡表（下表）：原第2→第5章（主线大关20→21）入口跳档 ×1.71 是全曲线唯一断崖
    /// （叠上章倍率 ×1.13 与 ch5 怪表 baseAtk ×1.35，实测玩家承受次数 48→21 下腰斩）；
    /// 现拆成每站 ×1.05~1.15 的连续爬坡，配合玩家天赋/装备同步成长，体感只剩「这关运气不好」。
    /// 验算（玩家 HP 含天赋进度 360→850）：ch1→ch8 承受次数 84 → 70 → 51 → 45 → 39 → 32，无单点跳变。
    /// 远程共用这条倍率（远程另有 MONSTER_RANGED_ATK_MUL 一档）。只压攻击/魔攻，血防不动；
    /// 无尽裂隙不参与（强度只随层数走，Monster.Init 已排除）、引导局不参与。
    /// ⚠ 外溢提示：活动副本场景章跟随本表（金币=1 不变 / 徽记=2 +3% 无感 / 卷轴=6 怪 ATK ×0.65 变弱，
    /// 2026-10-25 已报主人，若嫌简单后续给副本难度分层补独立乘区，未动）。
    /// 【2026-11-25 主人拍板「整体难度曲线更高、第一章按当天手感、第二章起往上抬」】
    /// 第 1 章维持 0.90（当天手感），第 2~8 章按「可挨刀」逐章收紧：
    ///   ch1 21 / ch2 15 / ch3 11 / ch4 11 / ch5 9 / ch6 9 / ch7 8 / ch8 5 刀。
    /// 前几版把 2~3 章压到 0.8 以下，绝对伤害几乎和第一章一样平，第二章起没有「变难」的体感。
    /// 改手感只动这张表。
    /// </summary>
    static readonly float[] ChapterAtkMulTable = { 0.90f, 0.86f, 0.80f, 0.78f, 0.76f, 0.78f, 0.82f, 0.85f };

    public static float ChapterAtkMul(int chapter)
    {
        int ch = Mathf.Max(1, chapter);
        // 表内 8 章直查；第 9 章及以后（越界续算篇）按尾档 0.75（与 chapter_stat_scale 越界同口径：不抛错续算）
        return ch <= ChapterAtkMulTable.Length ? ChapterAtkMulTable[ch - 1] : ChapterAtkMulTable[ChapterAtkMulTable.Length - 1];
    }

    /// <summary>
    /// 【2026-11-26 主人拍板「第一章难度还原、只稍微提高精英和 Boss」】按怪类分流的章攻击系数。
    /// <para>第一章：普通怪回 11-24 的 <b>0.35</b>（开局木剑剑盾恢复 2 刀一只）；
    /// 精英 / Boss 用 <b>0.45</b>（比旧 +29%，小幅提高，不是 11-25 的 0.90 ×2.57 碾压）。</para>
    /// <para>第二章起：完全不动，仍走 11-25 提高后的 <see cref="ChapterAtkMulTable"/>（整体更难）。</para>
    /// 唯一消费点 = <c>Monster.Init</c> 的 earlyAtkMul；UI / 其它系统仍调单参数版本。
    /// </summary>
    public static float ChapterAtkMul(int chapter, bool eliteOrBoss)
    {
        if (chapter == 1)
            return eliteOrBoss ? 0.45f : 0.35f;
        return ChapterAtkMul(chapter);
    }

    // 【2026-11-22 主人拍板】1章3关起（含全部玩法 + 裂隙）后期加强，判据与倍率的唯一出口。
    // 精英 / 小BOSS(10号) / 真Boss(11,12)：血×2 攻×1.5；其余小怪（含 3~6 号表定词条怪）血攻各 ×1.3。
    // 门槛：主线 chapter>1 或 (chapter==1 && stageIdx0>=2)（stageIdx0 0 起，2 = 第3关）；
    //       裂隙无「1章3关」映射，作为后期内容恒吃；活动副本/支线岛/竞技场等非主线玩法同样恒吃。
    // 引导局恒不吃（沿用既有「引导的不要动」口径）。
    public const float LATE_ELITE_BOSS_HP_MUL = 2f;
    public const float LATE_ELITE_BOSS_ATK_MUL = 1.5f;
    public const float LATE_MOB_HP_MUL = 1.3f;
    public const float LATE_MOB_ATK_MUL = 1.3f;

    // 【2026-11-25 主人拍板「从第二章开始难度曲线高点」】主线普通怪的攻击按章递增（唯一出口）。
    // 为什么必须单开一条、不能靠 ChapterAtkMulTable：那张表同时喂 Boss，抬它会先把 Boss 抬成一击必杀；
    // 而玩家的手套/头部攻击、胸/头生命都按 chapterGrowth 同步长，怪物只吃 LATE_MOB_ATK_MUL 恒 1.3 的话，
    // 「可挨刀」会从头到尾压在 14~20 之间、完全没有爬坡（实测：18/20/17/20/18/18/17/14）。
    // 本表只作用于「主线正式关的非精英、非 Boss 怪」，副本 / 裂隙 / 支线 / 竞技场仍走常量 1.30，零影响。
    // 目标「可挨刀」：ch1 20 → ch8 7。实跑要改只动这张表。
    // 【2026-11-26 还原第一章】ch1 1.25 → 1.30（= 11-24 的 LATE_MOB_ATK_MUL 常量），第二章起原样不动。
    static readonly float[] LateMobAtkRamp = { 1.30f, 1.50f, 1.60f, 2.10f, 2.30f, 2.60f, 2.75f, 2.70f };
    public static float LateMobAtkMulForChapter(int chapter)
        => LateMobAtkRamp[Mathf.Clamp(chapter, 1, LateMobAtkRamp.Length) - 1];

    public static bool LateGameBuffActive(int chapter, int stageIdx0, bool isTutorialRun, bool endlessRift, bool formalMainRun)
    {
        if (isTutorialRun) return false;
        if (endlessRift || !formalMainRun) return true;
        if (chapter > 1) return true;
        return chapter == 1 && stageIdx0 >= 2;
    }

    // 【2026-11-24 主人拍板「精英/Boss 的增长系数改成从小到大，第3关精英血太多」】
    // 旧口径：LATE_ELITE_BOSS_HP_MUL 恒 2f —— 1-3 一进门就 ×2（把 1-2 的精英衬得极薄），
    // 是「前重后轻」的硬台阶；11-23 又拿 stage3EliteHpMul=2/3 打补丁，1-3 净剩 ×1.333。
    // 新口径（2026-11-24 二次收口）：**只调第 1 章**。
    //   第 1 章：精英 1.00 / Boss 1.35，把「1-3 一进门 ×2」的硬台阶拆掉；
    //   第 2~8 章：一律回 2.00（= 改动前的旧值），避免「只想改 1-3、却把第 2 章精英砍掉 34~40%」的外溢。
    //   代价是「按章递增」只剩第 1 章这一段；要恢复递增，把后 7 项按
    //   1.15/1.30/1.42/1.55/1.68/1.85/2.05 填回即可。
    //   第 1 章关 8 精英另走 stageIdx 特调（见函数内注释），不在这张表里表达。
    //   Boss 第 1 章保 1.35 兜底，不让第一章大 Boss 被这一刀砍半。
    // 只给主线正式关（formalMainRun）；裂隙 / 活动副本 / 支线岛 / 竞技场仍走常量
    // LATE_ELITE_BOSS_HP_MUL，行为零变化。要整体更肉/更薄只动这两张表。
    static readonly float[] LateEliteHpRamp = { 1.00f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f };
    static readonly float[] LateBossHpRamp  = { 1.35f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f, 2.00f };
    public static float LateEliteBossHpMulForChapter(int chapter, bool isBoss, int stageIdx0 = -1)
    {
        var ramp = isBoss ? LateBossHpRamp : LateEliteHpRamp;
        int ch = Mathf.Clamp(chapter, 1, ramp.Length);
        float v = ramp[ch - 1];
        // 【2026-11-24 主人拍板·峰3】第 1 章关 8 精英单独抬厚 1.70 倍（294 → 500 血）：
        //   关 3 精英 260 → 关 8 精英 500，精英渐强才成立；普通怪 / Boss / 其他章一律 ×1。
        //   只乘精英这一层，不动 CH1_STAGE_WALL（那个会连普通怪一起抬，关 8 会变成 180 秒长关）。
        if (chapter == 1 && !isBoss && stageIdx0 == 7) v *= 1.70f;
        return v;
    }

    public const float STAGE_LENGTH = 20f; // 每关长度20单位，走到头通关
    public const int EQUIP_CHOOSE_COUNT = 3; // 每关结束三选一装备
    public const int MAX_EQUIP_SLOT = 7; // 身上装备槽位数量：头/胸/手/脚/披风/主手/副手（已改为包内同部位唯一，无穿戴槽）

    [Header("难度 / 金币副本")]
    /// <summary>通关满 N 章后开启困难（2026-10-23 主人拍板「困难的应该提示通关第一章开启」：3 → 1）</summary>
    public const int DIFF_HARD_NEED_CLEARS = 1;
    /// <summary>通关满 N 章后开启噩梦（2026-10-23 主人拍板「噩梦应该提示通关第三章开启」；
    /// 覆盖 2026-09-17「困难通关第 8 章开噩梦」旧规——SaveData.hardCleared 从此只写不读）。</summary>
    public const int DIFF_NIGHTMARE_NEED_CLEARS = 3;
    /// <summary>
    /// 难度档位数量：普通 / 困难 / 噩梦 = 3。
    /// 2026-09-17 改动：
    /// ① **删除地狱**——原「地狱」与噩梦共用同一个数值分支（<c>diff &gt;= 2</c>），是空壳，已彻底移除；
    /// ② **噩梦不再按通关章节数解锁**，改判「在困难难度下通关第 8 章」，
    ///    存 <c>SaveData.hardCleared</c>（原 DIFF_NIGHTMARE_NEED_CLEARS 已删除）。
    /// </summary>
    public const int DIFF_COUNT = 3;

    /// <summary>
    /// 【2026-10-06 主人拍板】难度名<b>全局唯一出处</b>：下标 = 难度档（0 普通 / 1 困难 / 2 噩梦），
    /// 与 <see cref="DIFF_COUNT"/> 一一对应。
    /// 收敛原因（主人铁律「同一语义只留一个出口」）：原先 AdventureUI 里有一份私有 DiffNames，
    /// 战斗内左上角 HUD 还要再显示同一个难度名 —— 两份各写必然漂移（改一处忘一处）。
    /// 现在谁要显示难度名都走 <see cref="GetDifficultyName"/>，别再抄一份字符串。
    /// 颜色不在这里：难度按钮配色是冒险页自己的美术色彩，留在 AdventureUI。
    /// </summary>
    public static readonly string[] DifficultyNames = { "普通", "困难", "噩梦" };

    /// <summary>
    /// 难度名。越界<b>不静默</b>：打 Error 并落到「普通」（铁律「认不出/越界 → LogError + 占位」）。
    /// </summary>
    public static string GetDifficultyName(int diff)
    {
        if (diff < 0 || diff >= DifficultyNames.Length)
        {
            Debug.LogError($"[GameConfig] 难度档越界：{diff}（合法 0~{DifficultyNames.Length - 1}）");
            return DifficultyNames[0];
        }
        return DifficultyNames[diff];
    }

    /// <summary>
    /// 难度属性倍率（怪物血/攻/防）。
    /// 【2026-11-14 主人拍板「困难在普通难度加20-50% 噩梦加80-100%」】区间<b>随章爬坡</b>：
    /// 第 1 章吃区间下沿（刚开档不劝退）、第 8 章吃上沿，第 9 章起按尾档续。
    /// 困难 1.20→1.50（+20%→+50%）；噩梦 1.80→2.00（+80%→+100%）。
    /// 防"无限难"的红线不变：只调这一个乘区，不新增；怪物抗性封顶 50%。
    /// 唯一消费方 = BattleManager.State.DifficultyStatScale（活动副本走 GetActivityDifficultyStatScale 独立表，不动）。
    /// </summary>
    public static float GetDifficultyStatScale(int diff, int chapter = 1)
    {
        if (diff <= 0) return 1f;
        int ch = Mathf.Clamp(Mathf.Max(1, chapter), 1, 8);
        float t = (ch - 1) / 7f;
        if (diff == 1) return Mathf.Lerp(1.20f, 1.50f, t);   // 困难 +20% → +50%
        return Mathf.Lerp(1.80f, 2.00f, t);                  // 噩梦 +80% → +100%
    }

    /// <summary>
    /// 活动副本（金币/徽记）难度属性倍率（2026-10-23 主人拍板）：每档 ×1.5 → 1.0 / 1.5 / 2.25。
    /// 现仅用于羁绊副本固定噩梦档；资源副本 2026-12-27 改走 <see cref="GetResourceDungeonDifficultyStatScale"/>。
    /// 无限裂隙不选难度（层数曲线 +7%/层），天然不适用本表；主线仍走 <see cref="GetDifficultyStatScale"/>。
    /// </summary>
    public static float GetActivityDifficultyStatScale(int diff)
    {
        if (diff >= 2) return 2.25f;   // 1.5 × 1.5
        if (diff == 1) return 1.5f;
        return 1f;
    }

    /// <summary>
    /// 【2026-12-27 主人拍板「初中高三个差距有点大，中的应该在初和高之间的中间值」】
    /// 资源副本（金币/徽记/卷轴/礼物）难度属性倍率：1.0 / 1.1 / 1.2，
    /// 与主难度差异（每波精英 0~2 / +1 / +2）配合，使三档敌方战力近似等比、中级落在初高正中。
    /// 唯一消费方 = BattleManager.State.DifficultyStatScale 与 EnemyPowerCalc.ContextDifficultyScale；
    /// 羁绊副本仍走 <see cref="GetActivityDifficultyStatScale"/>（固定噩梦 ×2.25），行为不变。
    /// </summary>
    public static float GetResourceDungeonDifficultyStatScale(int diff)
    {
        if (diff >= 2) return 1.20f;
        if (diff == 1) return 1.10f;
        return 1f;
    }

    /// <summary>难度掉金倍率。2026-09-17：噩梦 3.0 → **3.5**。</summary>
    public static float GetDifficultyGoldMul(int diff)
    {
        if (diff >= 2) return 3.5f;
        if (diff == 1) return 1.8f;
        return 1f;
    }

    /// <summary>
    /// 装备折金（唯一口径：多余奖励件折金 / 穿装失败折金 / 主动分解都走这里）。
    /// 2026-09-15 产出去零：原 rarity * 5 * (1 + star) → 整体 ÷10。
    /// 档位（满星）：白1 / 绿3 / 蓝6 / 紫10 / 橙15 金。
    /// 设计理由：分解金是"装备塞不下"的兜底，必须显著低于卖一件装备的商店价，
    /// 否则后期刷装备分解会反超打怪，把战斗产出挤成零头。
    /// </summary>
    public static int EquipScrapGold(Rarity rarity, int star)
    {
        int s = star < 0 ? 0 : star;
        int v = (int)rarity * (1 + s) / 2;
        return v < 1 ? 1 : v;
    }

    /// <summary>
    /// 难度装备属性系数（困难 +30% / 噩梦 +60%；第十节主人拍板，让困境装备能破局普通卡关；T5 重标锚点时重新标定）。
    /// 0=普通 1.0f / 1=困难 1.30f / 2=噩梦 1.60f，越界按 clamp 到 0~2。
    /// </summary>
    public static float GetDifficultyEquipMul(int difficulty)
    {
        const float NormalMul = 1.0f;
        const float HardMul = 1.30f;
        const float NightmareMul = 1.60f;
        switch (Mathf.Clamp(difficulty, 0, 2))
        {
            case 1: return HardMul;
            case 2: return NightmareMul;
            default: return NormalMul;
        }
    }

    // —— 替换装备折抽奖币（【2026-10-31 主人拍板「替换掉的道具转换成抽奖币 要整十数根据稀有度和部位来」】）——
    /// <summary>稀有度基础折币（整十）：白10 / 绿20 / 蓝40 / 紫60 / 橙100。下标 = (int)Rarity（1~5）。</summary>
    static readonly int[] ScrapDraftCoinByRarity = { 0, 10, 20, 40, 60, 100 };

    /// <summary>
    /// 替换/分解装备折成<b>抽奖币</b>的金额（战斗内替换链路专用出口，唯一调用方 =
    /// <see cref="WeaponLoadoutRules.GrantScrapGold"/>；城镇主动分解/结算折金仍走 <see cref="EquipScrapGold"/>）。
    /// 金额 = 稀有度基础值（整十）× 部位系数（整数）→ 结果<b>恒为整十数</b>：白10 起、武器组 ×2、
    /// 满档（橙·武器）200。数值要调只改 ScrapDraftCoinByRarity 与部位系数，出口不动。
    /// </summary>
    public static int EquipScrapDraftCoin(Rarity rarity, EquipSlotType slot)
    {
        int r = (int)rarity;
        int v = (r >= 1 && r < ScrapDraftCoinByRarity.Length) ? ScrapDraftCoinByRarity[r] : 10;
        if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand)
            v *= 2;   // 武器组部位系数 ×2（双手武器经 ResolveLogicalSlot 归 MainHand，同样吃到）
        return v < 10 ? 10 : v;   // 整十保底，绝不出现零头
    }

    [Header("怪物章节文件夹映射")]
    /// <summary>
    /// 章节对应的怪物文件夹名（在 Icons/default size/no shadow/ 下）
    /// 同时也是战斗背景文件夹名（在 Assets/Art/UI/background/ 下）
    /// </summary>
    public static readonly string[] ChapterMonsterFolders = new string[]
    {
        "1 Forest",   // 第1章 森林
        "2 Undead",   // 第2章 墓园
        "3 Jungle",   // 第3章 雨林
        "4 Field",    // 第4章 草原
        "5 Sea",      // 第5章 海岛
        "6 Cave",     // 第6章 洞穴
        "7 Devil",    // 第7章 熔岩
        "8 Ice"       // 第8章 冰川
    };

    /// <summary>与 ChapterMonsterFolders 一一对应的地图显示名</summary>
    public static readonly string[] ChapterMapNames = new string[]
    {
        "暮影森林", // Forest
        "幽冥墓园", // Undead
        "翡翠秘境", // Jungle
        "晨曦草原", // Field
        "海岛遗迹", // Sea
        "巨岩深窟", // Cave
        "赤焰炼狱", // Devil
        "永霜雪境"  // Ice
    };

    public static string GetChapterMapName(int gameChapter)
    {
        if (ChapterThemeMapTable.HasData)
            return ChapterThemeMapTable.GetMapName(gameChapter);
        int idx = Mathf.Clamp(gameChapter - 1, 0, ChapterMapNames.Length - 1);
        return ChapterMapNames[idx];
    }

    public static string GetChapterTitleText(int gameChapter)
    {
        string[] cn = { "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        int idx = Mathf.Clamp(gameChapter - 1, 0, cn.Length - 1);
        return $"第{cn[idx]}章  {GetChapterMapName(gameChapter)}";
    }


    // ============================================================
    // 职业自带技能（2026-11-13 主人拍板）：独立攒槽通道，不占 4 槽 / 不进抽卡池 / 无 UI。
    // 攒满靠普攻命中次数，表里 cooldown 只作「防连喷的短保底间隔」，长 CD 不在这里。
    // ============================================================
    public const float CAREER_SKILL_START_CHARGE_RATIO = 0.30f;  // 开局送 30% 起步槽
    public const int   CAREER_CHARGE_HITS  = 8;   // 剑盾：攒满所需普攻命中数
    // 【2026-11-24 主人拍板「把剑盾的冲锋伤害+10%」】只作用于破阵冲锋（CareerSkillExecutor.CoCharge），
    // 散射箭/法球职业技不受影响。原配表 damageMultiplier × 1.1 = 最终冲锋伤害。
    public const float CAREER_CHARGE_DAMAGE_MUL = 1.1f;
    public const int   CAREER_SCATTER_HITS = 10;  // 游侠
    public const int   CAREER_ORB_HITS     = 9;   // 法师

    public const float CAREER_SKILL_KNOCKBACK = 1.6f;   // 职业技命中的强击退距离（普通怪），精英/Boss 仍免退
    // 【2026-11-16 主人「让小怪被击飞的距离再大一点」】只放大剑盾破阵冲锋撞开的那一档：
    // 1.6 → 2.4（+50%）；散射箭 / 法球仍读 CAREER_SKILL_KNOCKBACK，不受影响。
    // 击退时长固定 KNOCKBACK_DURATION(0.09s)，改这里只改推出去多远、不拖慢节奏；精英/Boss 照旧免退。
    public const float CAREER_CHARGE_KNOCKBACK = 2.4f;
    // 【2026-11-14 主人「距离可以再长点」】5.0 → 7.0（上限，仍受 CAMERA 视野约束，冲出屏外由镜头跟随兜）
    public const float CAREER_CHARGE_DIST = 4.67f;      // 冲锋最大横移距离（只动 X，不动 lane 的 Y）【2026-11-16 主人「距离缩短三分之一」】7.0 × 2/3 = 4.667
    public const float CAREER_CHARGE_DURATION = 0.12f;  // ⚠ 2026-11-14 起停用（改按 CAREER_CHARGE_SPEED_MUL 反推时长），常量保留不删
    public const float CAREER_CHARGE_STOP_GAP = 0.8f;   // ⚠ 2026-11-14 起不再使用：冲锋改为越过目标继续冲（见 CAREER_CHARGE_OVERSHOOT），常量保留不删
    // 【2026-11-14 主人拍板「冲目标往前迅速冲一段距离，不是冲到怪物跟前就不动了」】
    // 冲锋终点 = 目标位置 + 这段越过量：贴着目标起手也要冲出一段，冲过它再停。
    // 【2026-11-14 主人「往前冲的距离短」】1.4 → 2.4，贴身出手也冲出 3.3 左右。
    // 【2026-11-14 主人「距离可以再长点」】2.4 → 3.2。
    public const float CAREER_CHARGE_OVERSHOOT = 2.13f;   // 【2026-11-16 主人「距离缩短三分之一」】3.2 × 2/3 = 2.133（越过量同步缩短，冲锋总长才真的少三分之一）
    // 【2026-11-14 主人报「冲撞速度太快了，比走快 40%」】旧值是按固定 0.12 秒冲 3.2 距离算的
    // （= 走速的 27 倍，看着像瞬移）。改成按移速倍率反推时长：dur = dist / (当前移速 × 本倍率)。
    // 【2026-11-14 主人「速度可以再快点」】1.4 → 1.9。
    // 【2026-11-15 主人「速度再快 30%」】1.9 × 1.3 = 2.47；dur = dist / (当前移速 × 本倍率)，只改这一处。
    public const float CAREER_CHARGE_SPEED_MUL = 2.72f;   // 【2026-11-16 主人「速度快 10%」】2.47 × 1.1 = 2.717；仍只改这一处（dur = dist / 移速×本倍率）
    // ⚠【2027-01-01 主人拍板「去掉顿帧，一路冲过去」】原分段顿帧参数 CAREER_CHARGE_HITSTOP(0.10s) /
    // CAREER_CHARGE_HITSTOP_MAX(4) 已删除：冲锋撞到怪不再停顿，接触点直接结算伤害+弹开，全程连续滑行。
    // CONTACT_GAP 含义随之变为「滑行到敌人身前这么远就结算撞击」（不穿进身体里）。
    public const float CAREER_CHARGE_CONTACT_GAP = 0.35f;    // 停在敌人身前这么远就结算撞击（不穿进身体里）
    // 【2026-11-16 主人「玩家能推着精英往后退一段距离，但退 Boss 推不动，玩家也只是在 Boss 跟前，保持推的状态一段时间」】
    // 真 Boss：冲锋到它身前 CONTACT_GAP 就停住 + 保持顶住状态这么久，不穿过它（MarkCharging 心跳 0.6s 盖得住）。
    public const float CAREER_CHARGE_BOSS_PIN = 0.35f;
    public const float CAREER_CHARGE_BURST_RADIUS = 1.2f;    // ⚠ 2026-11-16 起停用：撞击判定改矩形，尺寸由盾的世界大小推导（见 CAREER_CHARGE_HIT_RANGE_MUL），常量保留不删
    // 【2026-11-16 主人「让剑盾的冲锋伤害范围再小一半，应该是盾的一半大小的范围」】
    // 【2026-11-19 主人「剑盾冲锋的时候面积还是大」】再收一档：0.5 → 0.4（约 1.92 × 1.35 的矩形）。
    // 判定框 = 盾的世界尺寸 × 本倍率（0.5 = shield_block 148×104 帧 / 100ppu × 预制体 3.6 × 0.9 缩放
    // -> 盾 4.795 × 3.370，一半即 2.40 × 1.69 的矩形），撞击点居中、横纵各取一半作半径。
    // 想再收/再放只改这一个倍率，不要另写第二份尺寸数值。
    public const float CAREER_CHARGE_HIT_RANGE_MUL = 0.4f;
    // 【2026-11-15 主人「尘土这个特效在玩家冲锋的时候加到脚后面」】脚后偏移（世界单位，只动 X、Y 恒用 FootY）。
    public const float CAREER_CHARGE_DUST_BACK = 0.4f;
    // 【2026-11-15 主人「盾在小 10% 再往下 20 / 尘土小一半往上 10」】
    // 设计像素 → 世界：正交相机全高 2*orthoSize 对应 DESIGN_HEIGHT 个设计像素（1px = 0.0084375 世界）。
    // 缩放走倍率、prefab 原值不动；尺寸真源仍是 prefab，本处只承担「再小多少」这一份口径。
    // 【2026-11-29 主人「剑盾冲锋时的盾往上20」】原「再往下20」= DROP +20；现在往上 20 = 抵消这 20 → DROP 0（世界位置正好上移 20 设计像素）。换算口径不变。
    public const float CAREER_CHARGE_SHIELD_SCALE_MUL = 0.9f;
    public const float CAREER_CHARGE_SHIELD_DROP_WORLD = 0f * (2f * GameConfig.CAMERA_ORTHO_SIZE / GameConfig.DESIGN_HEIGHT);
    public const float CAREER_CHARGE_DUST_SCALE_MUL = 0.5f;
    public const float CAREER_CHARGE_DUST_UP_WORLD = 10f * (2f * GameConfig.CAMERA_ORTHO_SIZE / GameConfig.DESIGN_HEIGHT);
    // 【2026-11-14 主人报「没看到剑盾的冲撞」】剑盾是近战，攒满 8 次普攻时目标早已贴身，
    // 旧算法 reach = |到目标 X| - STOP_GAP 只剩 0.1（Editor.log 实测 dist=0.10）→ 原地不动、看不出冲锋。
    // 给一个最小冲锋量：贴身时也至少冲出 1.6，让突进 + 落点刀光看得见；上限仍受 CAREER_CHARGE_DIST 约束。
    public const float CAREER_CHARGE_MIN_DIST = 1.07f;  // 【2026-11-16 主人「距离缩短三分之一」】1.6 × 2/3 = 1.067（贴身兜底同比缩，免得缩小后最小量反超总长）

    public const float CAREER_SCATTER_ANGLE_STEP = 9f;  // 每条箭道的角度间隔（度）
    public const float CAREER_SCATTER_RANGE = 9f;       // 箭道飞行距离上限
    // 【2026-12-29 主人「箭直接从怪身上穿过，应该把碰撞调大点，必须打到」】
    // 1.4 → 2.0：与 CareerSkillExecutor.DealArrowHit 的「整条箭道扫掠 + 躯干中心」判定配套，
    // 覆盖散射角偏移与箭飞行期间怪的位移，箭穿身即命中；每只怪最多被 2 条箭命中（下行上限）不变。
    public const float CAREER_SCATTER_HIT_RADIUS = 2.0f;
    public const int   CAREER_SCATTER_MAX_HITS_PER_ENEMY = 2;

    // 【2026-11-14 主人「我是对比原来普通的法球的比例」】倍数指相对普通法球的视觉比例，
    // 不是直接乘在 3 号素材上：普通法球运行时 scaleMul=1 / prefab localScale=1，从未改过大小；
    // 3 号素材自身更大（fly3 主粒子 startSize 1.4，Base 1）。
    // 【2026-11-14 主人「改成2吧」】3.5 → 1.75 → 2（飞行 1.4×2≈2.8 倍普通法球）。
    // 只作用职业技能大法球（仅 CoOrb 读本常量）；普攻法球不吃本常量，不受影响。
    public const float CAREER_ORB_SCALE_MUL = 2f;       // 法球放大倍数（飞行体）
    // 【2026-11-15 主人「法球爆炸后的烟雾有点大 小20%吧」】只缩命中的爆炸烟云，
    // 飞行体仍按 CAREER_ORB_SCALE_MUL=2 放大不变；1 = 与飞行体同倍，0.8 = 小 20%。
    // 仅 CoOrb 的 impactScaleMul 读本常量，其它技能 / 佣兵法球命中特效不受影响。
    public const float CAREER_ORB_IMPACT_SCALE_MUL = 0.8f;
    // 【2026-11-14 主人「要往前飞一段距离后爆炸」】落点从「最近目标身上」改为沿朝向固定前飞这么远再自爆；
    // 取值沿用本技能无目标时的既有兜底 8f（散射箭 CAREER_SCATTER_RANGE 9f 同尺度），想调只改这里。
    public const float CAREER_ORB_FLIGHT_DIST = 8f;
    public const float CAREER_ORB_SPEED_MUL = 0.55f;    // 大法球慢速飞行，压迫感
    // 【2026-11-14 主人「法师的大法球技能发射点再往前点」】只作用于大法球起手点，
    // 不动全局 firePointOffset（英雄普攻/散射箭共用，改了会一起挪）。想再调直接改这个值。
    public const float CAREER_ORB_FIRE_FORWARD = 0.8f;  // 沿当前朝向额外前移的世界单位

    // ===== 三职业自带技「技能精通」增伤（2026-12-31 主人「精通改成伤害增多」）=====
    // 精通判定 = R_DUAL（技能精通）右列节点等级；形态不再随精通变化（盾/箭数/法球恒用完整形态：
    // 盾 CAREER_CHARGE_SHIELD_SCALE_MUL 0.9、箭数读表 projectileCount=5、法球 CAREER_ORB_SCALE_MUL 2），
    // 精通改为只加自带技伤害：等级 1/2/3 → +10% / +20% / +35%。
    // 原 2026-11-20 未精通弱化档（小盾 0.5 / 3 箭 / 小法球 1 / 目标数 3）已随本次口径停用并删除。
    static readonly float[] CareerMasteryDamageBonuses = { 0f, 0.10f, 0.20f, 0.35f };
    /// <summary>R_DUAL 等级 → 自带技伤害增幅（0 = 未点；等级越界取最高档）。</summary>
    public static float CareerMasteryDamageBonus(int level)
    {
        if (level <= 0) return 0f;
        int i = Mathf.Min(level, CareerMasteryDamageBonuses.Length - 1);
        return CareerMasteryDamageBonuses[i];
    }
    // 【2026-12-31 主人「升级后可以让技能变大一些」→ 选「精通升级·视觉+范围」】
    // 精通等级同时放大三个自带技的视觉与命中范围（盾/盾的撞击框、散射箭体+箭道判定半径、法球+爆炸半径）：
    // 1/2/3 级 = 1.0 / 1.10 / 1.20 倍（0 级与 1 级同 = 1.0，不缩小）。
    // ⚠ 例外：法球 0 级（初级/未点精通）再 × CAREER_ORB_LEVEL0_SIZE_MUL（0.5，见下），
    // 即初级法球 = 完整倍率的一半；1/2/3 级仍按完整倍率，不受此常量影响。盾与散射箭 0 级不缩。
    public const float CAREER_ORB_LEVEL0_SIZE_MUL = 0.5f;   // 【2026-12-31 主人「现在初级的法球有点大了 小一半」】
    static readonly float[] CareerMasterySizeBonuses = { 0f, 0f, 0.10f, 0.20f };
    /// <summary>R_DUAL 等级 → 自带技尺寸/范围增幅（倍率 = 1 + 本值）。</summary>
    public static float CareerMasterySizeBonus(int level)
    {
        if (level <= 0) return 0f;
        int i = Mathf.Min(level, CareerMasterySizeBonuses.Length - 1);
        return CareerMasterySizeBonuses[i];
    }

    // ---- 受击后退（2026-11-05 主人拍板：普通怪受击小退；精英/Boss 免击退；它们打玩家/俇兵把人打退）----
    public const float KNOCKBACK_MONSTER = 0.35f; // 普通怪受击退移（世界单位）
    public const float KNOCKBACK_ALLY = 0.7f;     // 精英/Boss 命中玩家/俇兵的击退移（世界单位）
    public const float KNOCKBACK_RETRIGGER_INTERVAL = 0.8f; // 同一单位两次击退的最小间隔（2026-11-06）：留出「走回来再交手」的时间；原 0.15s 时连续受击的怪会被钉在击退落点，永远够不着攻击距离
    /// <summary>击退位移时长（秒）。距离不变、时间越短退得越快；2026-11-07 主人「被击退的速度要快一点」0.15→0.09。</summary>
    public const float KNOCKBACK_DURATION = 0.09f;

    // 【2026-11-16 主人「被重斩劈死的怪要有击退效果」】重斩致死那一刀的击退距离（世界单位）。
    // 走独立"位置直推"通道（见 UnitBase.Damage.ApplyDeathKnockback），避开 Die() 的 rb.velocity 清零；
    // 精英/Boss 免退沿用全局规则。用职业技强击退同档，保证肉眼可见。
    public const float HEAVY_CLEAVE_DEATH_KNOCKBACK = 1.6f;
}
