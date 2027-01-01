using UnityEngine;

/// <summary>
/// GameConfig 的 战斗数值 / 射程 / 怪物 / 难度 部分（2026-09-26 从 GameConfig.cs 按域拆出，partial 同类型）。
/// 只搬位置，**数值与调用点一字未改**；改这里的常量 = 改原 GameConfig。
/// </summary>
public static partial class GameConfig
{
    [Header("武器攻击范围(像素) — 对齐《像素冒险_数值表》武器属性表")]
    public const float RANGE_PX_SWORD = 96f;      // 单手剑
    // 【2026-10-11 主人拍板】原 144 → 120：主人实测狂战 / 重武「攻击范围有点远」，拍板统一压到 120。
    // ⚠ 本常量只是**表读不到时的兜底**，真源是 attack_range 表的 weapon_greatsword —— 两边必须同值，
    // 别让兜底和表各说一套（同 MONSTER_RANGED_RANGE_MUL 的口径）。
    public const float RANGE_PX_GREATSWORD = 120f; // 大剑/双手斧/双手锤
    public const float RANGE_PX_POLEARM = 180f;   // 长柄
    public const float RANGE_PX_STAFF = 156f;     // 单手杖
    public const float RANGE_PX_BOW = 300f;       // 弓箭
    public const float RANGE_PX_SHIELD = 64f;     // 盾

    public static float RangeSword => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Sword);
    public static float RangeGreatsword => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Greatsword);
    public static float RangePolearm => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Polearm);
    public static float RangeStaff => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Staff);
    public static float RangeBow => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Bow);
    public static float RangeShield => AttackRangeTable.GetWeaponWorld(WeaponCombatTable.WeaponKind.Shield);
    /// <summary>Screen Space Camera 的 planeDistance</summary>
    public const float UI_PLANE_DISTANCE = 100f;

    [Header("场景缩放")]
    /// <summary>玩家与佣兵本地缩放。unit 在 BattleUI 下时由 Compensate 保证 lossy≈1，故此处用 1</summary>
    public const float UNIT_SCALE = 1f;
    /// <summary>
    /// 普通怪根缩放。用户说的 250~300 是 Canvas≈0.01 下的观感值；
    /// 迁到 WorldRoot 后等价为 2.5~3.0，并把 Monsters 子节点归一为 1。
    /// </summary>
    /// <summary>小怪整体缩小 30%（主人 2026-09-26 定）：在原有 MIN/MAX 之上乘 0.7，不写死新数值。
    /// 精英仍乘 ELITE_SCALE_MULTIPLIER（Normal : Elite 保持 1 : 1.3）；Boss 除外，见下。</summary>
    public const float MONSTER_SMALL_SHRINK = 0.7f;
    /// <summary>普通小怪整体放大 20%（主人 2026-11-20 拍板）。只作用于普通怪 rootScale，精英/Boss 走各自倍率不变。
    /// 放在 MONSTER_SCALE_MIN/MAX 之上乘，不写死新数值。</summary>
    public const float MONSTER_NORMAL_SCALE_MUL = 1.2f;
    /// <summary>Boss 是否参与 MONSTER_SMALL_SHRINK 缩小。
    /// 【2026-10-20 主人拍板「boss有点大 锁小30%」】打开此开关 = Boss 与小怪同吃 ×0.7（覆盖
    /// 2026-09-26「Boss 先不缩」的旧口径）。true = 不再把 0.7 除回去，Boss 视觉体型整体缩 30%。
    /// 只动这一处：BOSS_SCALE_MULTIPLIER（表值 2.6）保持不动 —— 它还兼作 Monster.Init 判
    /// Boss/精英档位的阈值，改表值会把精英误判成 Boss。</summary>
    public const bool MONSTER_BOSS_APPLY_SMALL_SHRINK = true;
    public const float MONSTER_SCALE_MIN = 3.75f * MONSTER_SMALL_SHRINK;
    public const float MONSTER_SCALE_MAX = 4.5f * MONSTER_SMALL_SHRINK;
    public const float MONSTER_CHILD_REF_SCALE = 1f;
    /// <summary>Monstersmoban / ani 片段已按 scale=1 录制，不再做 Canvas→战斗缩放</summary>
    public const float MONSTER_PREFAB_MONSTERS_SCALE = 1f;
    public const float MONSTER_ANCHOR_SCALE_FACTOR = 1f;
    /// <summary>
    /// 【2026-11-10 主人拍板「空中单位要和阴影有一段空隙 不用太大 能看出来就行」】
    /// 空中怪（monster_stats.airUnit=1）身体相对移动根的上抬高度（本体 local 单位），
    /// 脚下阴影由 Monster.Init.ApplyAirHoverOffset 反向补偿留在地面。
    /// 只影响视觉（本体 localPosition），移动/判定仍走 _bodyRoot。量级参考：怪根 scale≈2.6~4.5、阴影宽≈0.9。
    /// 【2026-11-15 主人口径「浮空的距离减一半」】0.3 → 0.15。
    /// </summary>
    /// 空中怪按档上抬（主人 2026-11-20 拍板、17:55 再拍板「减少一半」）：这是【世界单位】的视觉抬升，
    /// 三档 0.1 / 0.25 / 0.4（= 原 0.2/0.5/0.8 减半，对应约 10/25/40 屏幕像素）。
    /// 【2026-11-20 修】ApplyAirHoverOffset 会先除以 MoveRoot 根缩放再写 localPosition.y —— 否则被 3~8 倍
    /// 根缩放放大成 Boss 抬 6.5 世界单位（飞出屏幕、视觉与判定脱节、打不到）。
    /// 阴影由 ApplyAirHoverOffset 反向补偿留地面，不跟着抬。</summary>
    public const float MONSTER_AIR_HOVER = 0.1f;
    public const float MONSTER_AIR_HOVER_ELITE = 0.25f;
    public const float MONSTER_AIR_HOVER_BOSS = 0.4f;
    /// <summary>空中怪漂浮缓动（2026-11-20 主人「站立和行走加上下缓动表示漂浮」）：
    /// 幅度是【世界单位】，绕 hover 基线上下正弦浮动，各体型视觉一致（写 local 前除以根缩放）。
    /// 周期 = 2π / MONSTER_AIR_BOB_SPEED ≈ 3.5s；每只怪按实例 id 错开相位，避免整齐划一。</summary>
    public const float MONSTER_AIR_BOB_AMP_WORLD = 0.06f;
    public const float MONSTER_AIR_BOB_SPEED = 1.8f;
    // 2026-09-21：精英/Boss 体型倍率已迁 combat_tuning 表（可运行时调）。
    // 【2026-10-10 主人拍板】精英 1.3 → 2.0（「精英的大小应该放大几倍」）；Boss 等比 1.6 → 2.6 保持 Boss > 精英。
    public static float ELITE_SCALE_MULTIPLIER => CombatTuningTable.Get("ELITE_SCALE_MULTIPLIER", 2.0f);
    public static float BOSS_SCALE_MULTIPLIER => CombatTuningTable.Get("BOSS_SCALE_MULTIPLIER", 2.6f);
    /// <summary>
    /// 【2026-10-22 主人拍板 v4.1】第 5 关小 Boss 降配：正式关 currentStageIndex（0-based）==4 的
    /// Boss 波，Boss 模板血/攻 ×0.6；第 10 关大 Boss（==9）不乘，精英/普通怪不乘。
    /// 消费点唯一：Monster.Init 的 Boss 血攻装配处。
    /// </summary>
    /// <summary>
    /// 【2026-10-24 主人拍板「章末大Boss 独立档」】正式关章末 Boss（B1 后 stageIdx0==4 就是章末大 Boss）
    /// 的血/攻倍率。旧 MINI_BOSS_STAT_MUL=0.6 是给「第 5 关小 Boss」配的，B1 后小 Boss 位不存在、
    /// 大 Boss 一直被误吃 ×0.6 —— 本档恢复满配 1.0（想再压/抬只改这一个数，如 1.2 = 大 Boss 再厚两成）。
    /// 无限裂隙不吃（走 EndlessDifficultyMul / ENDLESS_BIGBOSS_HP_MUL 自己的两条线）。
    /// </summary>
    public const float BOSS_FINAL_STAT_MUL = 1.0f;
    /// <summary>
    /// 【2026-11-05 主人拍板 / 2026-11-23 攻改 0.8】1-5 及其后所有 Boss：攻击 -20%（0.8）、血量 x2。
    /// 真源只此一处，消费点唯一 = Monster.Init 最终写 attr 处（物理 / 魔法两条攻击线都吃）；
    /// 普通怪 / 精英不受影响，副本 / 裂隙里的 Boss 同样生效。
    /// 【2026-11-25 主人拍板「不要总加血，血多拖长战斗让人烦」】血量回 2.0（不增），
    /// 难度改由 <see cref="MONSTER_BOSS_ATK_INTERVAL"/> 1.0（出招快一倍）+ 攻击系数承担。
    /// </summary>
    public const float BOSS_ATTACK_MUL = 0.8f;
    public const float BOSS_HP_MUL = 2.0f;
    /// <summary>
    /// 【2026-11-23 主人拍板】章末大 Boss（stageIdx0=9）专属血量倍率，只乘血、不动攻。
    /// 消费点唯一 = Monster.Init 的 chapterFirstHpRule 与 bossStatMul 两处 baseHp 写入。
    /// 【2026-11-25 回 1.3】血量不参与本次加难，收尾靠出招频率 + 攻击。
    /// </summary>
    public const float BOSS_FINAL_HP_MUL = 1.3f;
    /// <summary>
    /// 【2026-11-23 主人拍板「每关稳定出、由少到多」】正式主线关每关词条怪配额档（章内关序 0 基）：
    ///   第 1 关 = 0（只有 1/2 号普通小怪，1 近 1 远）；
    ///   第 2 关起逐关递增 1~2 / 2~3 / 3~4 … 第 7 关起封顶 6~7（11-15「每两关+1」会让第2、3关同档，由本次覆盖）。
    /// 真源只此一处；消费点唯一 = WavePlanner.InitAffixQuota。
    /// </summary>
    public static void AffixQuotaRange(int stageIdx, out int min, out int max)
    {
        if (stageIdx <= 0) { min = 0; max = 0; }
        else
        {
            min = Mathf.Clamp(stageIdx, 1, 6);              // 1,2,3,4,5,6,6,6,6（逐关+1，封顶6）
            max = Mathf.Min(7, min + 1);                    // 2,3,4,5,6,7,7,7,7
        }
    }
    /// <summary>主线每关词条怪编号池上限：第 2 关起逐关 +1，封顶 6（3~6 为词条段）。
    /// 【2026-11-23 改】旧「每两关+1」让第2/3关都只有编号3一种词条；现在第2关编号3、
    /// 第3关编号3/5（两种）、第4关起编号3/5/6（三种），让玩家由少到多认全词条。
    /// 4 号 minWave=9 只在末节入池，故前期实际是 3/5/6 三条。</summary>
    public static int AffixSpriteMaxForStage(int stageIdx)
        => Mathf.Min(6, 3 + Mathf.Max(0, stageIdx));
    /// <summary>主线每波词条怪上限：第 2 关 1 只 / 第 3 关 2 只 / 第 4 关起 3 只。
    /// 【2026-11-23 改】旧「每3关+1」让第2~4关都只 1 只（第3关因开场波排除只剩末波1只，玩家看不到），
    /// 现在逐关 +1 封顶 3，配合配额曲线兑现「由少到多」。裂隙不吃这里。</summary>
    public static int AffixWaveCapForStage(int stageIdx, int waveMonsterCount)
        => Mathf.Min(waveMonsterCount, Mathf.Clamp(stageIdx, 1, 3));
    /// <summary>2026-11-12 主人拍板：每关词条怪上限 = 本关正常波总怪数 × 比例。
    /// 【2026-11-15 改】5% → 25%：5% 会把 AffixQuotaRange 的递增曲线压成恒 1 只（本关总怪数 28~100，
    /// 5% 只有 1~5 只），「数量由少变多」兑现不了；25% 下封顶 ≥ qMax(6)，配额完全由曲线决定，
    /// 实际投放仍受 AffixWaveCapForStage 每波上限约束，不会满屏词条。</summary>
    public const float AFFIX_QUOTA_RATIO = 0.25f;
    /// <summary>引导关精英固定精灵编号（1 Forest 第 7 号 = 树精）。主人 2026-10-10 反馈精英不许是蘑菇，表可调。</summary>
    public static int TUTORIAL_ELITE_SPRITE_ID => Mathf.RoundToInt(CombatTuningTable.Get("TUTORIAL_ELITE_SPRITE_ID", 7f));
    public const float MONSTER_BASE_SCALE = 4.125f;
    /// <summary>怪物血条脚下 Y（与预制体 Monstersmoban 本地坐标一致）</summary>
    public const float MONSTER_HP_BAR_FOOT_LOCAL_Y = -2.2f;
    /// <summary>站立线 = unit 节点 Y，不再额外抬高</summary>
    public const float UNIT_STAND_Y_OFFSET = 0f;
    public const float CAMERA_ORTHO_SIZE = 5.4f;

    [Header("基础属性（对齐数值表·玩家 Lv1）")]
    public const float BASE_MOVE_SPEED = 0.96f;
    /// <summary>
    /// 【2026-12-20 主人「整体战斗节奏加快 50%」→ 1.5；2026-12-23 主人拍板定 2.0】
    /// 全局战斗节奏倍率（观感加速，真源只此一处）：
    /// ① UnitBase.GetAttackCooldown 全体单位（我方+敌方）攻速 ×本值；
    /// ② Monster.Init 怪物移速 ×本值（入场走速同吃）；
    /// ③ WavePlanner 出海 stagger ÷本值；④ 波流式衔接间隔 ÷本值。
    /// 想回调节奏只改这里；1f = 恢复改前（12-20 前）。
    /// </summary>
    public const float BATTLE_PACE_MUL = 2f;
    /// <summary>
    /// 【2026-12-28 主人「现在攻击速度有点快 都减50%」+「我方的减」】我方单位攻速总倍率 0.5：
    /// 攻击频率减半、攻击间隔翻倍。唯一消费点 = UnitBase.GetAttackCooldown 的 isAlly 分支
    /// （覆盖 Hero / Mercenary / Pet；敌方 Monster / Boss / 竞技场敌方一律不吃），
    /// 不动 BATTLE_PACE_MUL 管的全体节奏与怪物移速、出海 stagger、波衔接。
    /// 想回调节奏只改这里；1f = 恢复改前。
    /// 【2026-12-31 主人拍板「我方速度加快」】0.5 → 0.8：我方全体攻速 +60%（相对 12-28 口径），
    /// 玩家剑盾实际 ≈1.15 次/秒（间隔 0.87s）、佣兵 ≈0.70×表速；敌方攻速不吃本值，节奏不变。
    /// 【2027-01-01 主人要求回退到 12-31「改战斗中切换敌人单位」之前那版】当晚 0.8→0.6→0.48 的回调一并作废，回到 0.5。
    /// 【2027-01-02 主人「玩家攻速太快了……攻速降 40%」】0.5 → 0.3（出手间隔 1.667 倍）：
    /// 我方全体（玩家 / 佣兵 / 宠物）同乘 0.6，玩家与佣兵的攻速比例保持不变
    /// （只降 Hero 会让游侠佣兵 0.696 次/秒反超玩家游侠 0.524 次/秒，踩 11-23「佣兵比玩家快」旧账）。
    /// 敌方攻速不吃本值；想回调节奏只改这里，1f = 恢复改前。
    /// 【2027-01-02 主人确认「佣兵也按玩家的来，自身属性加成按自身设定」】佣兵与玩家同样吃本值（isAlly 已覆盖），
    /// 移速同理走 UnitBase.GetCombatMoveSpeed 抄 Hero 的 MoveSpeed（玩家表降 30% 后佣兵自动跟着降）；
    /// 佣兵自身攻速/移速设定一律不动：花名册 merc_roster.AtkSpeed、MERC_ATTACK_SPEED_MUL(0.29)、
    /// 剑盾 ×1.1 / 狂战 ×1.25、连杀 / 技能团队攻速 / 升星养成等加成照旧各自生效。
    /// </summary>
    public const float ALLY_ATTACK_SPEED_MUL = 0.3f;
    /// <summary>
    /// 【2026-12-28】我方弹道速度倍率 0.75：只作用我方弹道（含竞技场佣兵 projectileVfxAsAlly），
    /// 敌方保持原速；与 PROJECTILE_SPEED_GLOBAL_MUL 叠乘。想调只改这里；1f = 恢复改前。
    /// </summary>
    public const float ALLY_PROJECTILE_SPEED_MUL = 0.75f;
    /// <summary>
    /// 【2026-12-30 主人「游侠射的箭没有力度、软绵绵」】我方弓矢普攻的弹速额外倍率（只作用于弓，法球仍吃 ALLY_PROJECTILE_SPEED_MUL）。
    /// 当前净速度 = 24 × PROJECTILE_SPEED_GLOBAL_MUL(0.4) × ALLY_PROJECTILE_SPEED_MUL(0.75) × 本值(2.2) ≈ 15.8 单位/秒：
    /// 3 单位射程飞行约 0.19 秒（改前约 0.42 秒，箭在空中的慢飘是「软绵绵」的主因之一）。想更脆/更稳只改这里。
    /// </summary>
    public const float ALLY_BOW_PROJECTILE_SPEED_MUL = 2.2f;
    /// <summary>【2026-12-30】我方弓矢普攻飞行体放大倍率（原预制体 0.72×0.16 仅 0.66 缩放，太细小；放大让箭更醒目有力）。</summary>
    public const float ALLY_BOW_PROJECTILE_SCALE_MUL = 1.35f;
    /// <summary>进战斗后首波刷怪延迟（秒）</summary>
    public const float FIRST_WAVE_SPAWN_DELAY = 1.5f;
    /// <summary>
    /// 仅玩家单人战斗（不生成/显示佣兵）。正式局默认 false；
    /// 引导关的佣兵（塔克 H003）由第 2 抽招募入队，不再单独刷（2026-10-06 主人拍板）。
    /// </summary>
    public static bool SOLO_PLAYER_BATTLE = false;
    /// <summary>怪刷在英雄前方多远（原地等玩家走过来），约 3~4 身位</summary>
    public const float MONSTER_ENGAGE_OFFSET = 3.2f;
    /// <summary>剧情前置暂停（AllowMonsterMapEnter）期间，怪物只走到屏幕边缘内多远即停（不再深入英雄）。配合 MONSTER 进场逻辑使用。</summary>
    public const float MONSTER_PAUSE_STOP_MARGIN = 0.6f;
    /// <summary>同波怪物横向间距（世界单位）；需大于精灵半宽，避免首波叠在同一点</summary>
    public const float MONSTER_WAVE_SPACING = 0.72f;
    /// <summary>怪物近战射程倍率（相对单手剑；勿超过玩家近战体感）</summary>
    public const float MONSTER_MELEE_RANGE_MUL = 0.85f;
    /// <summary>
    /// 怪物远程射程倍率（相对数值表弓射程）；**只在 attack_range 表读不到时兜底**。
    /// 真源是表：表内 monster_ranged / monster_bow 现在写 230（2026-10-07 主人拍板拉开远程射程），
    /// 300 × 0.767 ≈ 230 —— 与表同值，别让兜底和表各说一套。
    /// </summary>
    public const float MONSTER_RANGED_RANGE_MUL = 0.767f;
    /// <summary>【2026-11-13 主人拍板】远程普通小怪攻击距离减 20%；唯一消费点 Monster.Init.cs 的 atkRange。</summary>
    public const float MONSTER_NORMAL_RANGED_RANGE_MUL = 0.8f;
    /// <summary>普通（非精英/非Boss）远程小怪的技能伤害折扣：技能只是为了看得到子弹，不该秒人</summary>
    public static float MONSTER_NORMAL_SKILL_DAMAGE_MUL => CombatTuningTable.Get("MONSTER_NORMAL_SKILL_DAMAGE_MUL", 0.55f);
    /// <summary>
    /// 【2026-11-16 主人拍板「不要一上来就攒槽，用血量触发」】精英 / Boss 的主动技能改为血量档位触发：
    /// 血量每下降这么一档触发一次（0.2 = 每掉 20% 一次，满血进场不放，一场最多 4 次）；
    /// 触发后照常走 _skillCooldown，CD 期间继续掉血不补放，CD 结束若血量还压在下一档之下再补一次。
    /// 普通小怪仍按时间攒槽（0.28/s），不受本常量影响。
    /// </summary>
    public const float MONSTER_HP_SKILL_STEP = 0.2f;
    /// <summary>怪物普攻弹道速度倍率（勿随意改快）</summary>
    public const float MONSTER_BASIC_PROJECTILE_SPEED_MUL = 0.196f;
    /// <summary>怪物技能弹道速度倍率（勿随意改快）</summary>
    public static float MONSTER_SKILL_PROJECTILE_SPEED_MUL => CombatTuningTable.Get("MONSTER_SKILL_PROJECTILE_SPEED_MUL", 0.138f);
    /// <summary>敌方远程普攻：落点与目标当前受击点距离超过此值则 miss（可躲开）。</summary>
    public const float PROJECTILE_IMPACT_MISS_DIST = 0.55f;

    /// <summary>怪物血条宽度 = 精灵宽 × 此系数</summary>
    public const float MONSTER_HP_BAR_WIDTH_MUL = 0.72f;
    /// <summary>怪物血条高度（世界单位）</summary>
    public const float MONSTER_HP_BAR_HEIGHT = 0.09f;
    /// <summary>怪物血条相对脚底下沉（世界单位，负=更低）</summary>
    public const float MONSTER_HP_BAR_FOOT_DROP = -0.05f;
    /// <summary>小怪默认移速（再降 20%）</summary>
    public const float MONSTER_DEFAULT_MOVE_SPEED = 0.6912f;
    /// <summary>
    /// 怪物表移速(baseMoveSpeed) → 世界移速换算系数。
    /// 推导：历史硬编码 MONSTER_DEFAULT_MOVE_SPEED(0.6912) 实际对应「表值 2.2」的世界速度，
    /// 即 0.6912 = 2.2 × k → k = 0.6912 / 2.2 ≈ 0.3142。
    /// monster_stats 表 moveSpeed 已全体减半（2.2→1.1），乘同一系数得 1.1 × 0.3142 = 0.3456（世界单位）。
    /// </summary>
    public const float MONSTER_MOVE_SPEED_TO_WORLD = 0.3142f;
    /// <summary>【2026-11-13 主人拍板】所有敌人（怪物）最终移速减 20%；唯一消费点 Monster.Init.cs 的 moveSpd；jitter / 词缀基于降后的值，入场速度另由 MONSTER_ENTER_SPEED_MUL 补回。</summary>
    public const float MONSTER_GLOBAL_MOVE_SPEED_MUL = 0.8f;
    /// <summary>
    /// 【2026-10-11 主人拍板】入场速度 = 怪物自身 MoveSpeed × 本系数。
    /// 旧实现是死的 1.0（`MONSTER_ENTER_SPEED`），而怪物常态移速只有 0.3456 → 入场比自己走路快 2.9 倍，
    /// 看着像「飞过来」再急刹。挂自身移速后又直除太慢（屏外到交战点约 3 个世界单位，
    /// 纯自身速度要 9 秒以上，一波到齐严重拖节奏），故保留一个「比走路略快」的倍率。
    /// 2.5 → 约 0.69 世界单位/秒：11-13 常态移速降到 0.27648 后用它补回改动前的入场速度（仍是他走路的 2.5 倍，观感是跑不是飞）。
    /// <b>调快慢只改这一个出口。</b>
    /// </summary>
    public const float MONSTER_ENTER_SPEED_MUL = 2.5f;
    /// <summary>
    /// 【2026-10-05 主人拍板「多点出生点」】同波第 i 只怪的入场起点比第 0 只再往外错开多少（世界单位）。
    /// 一整波不再从屏外同一个点排队进场，而是从远近不同的位置一起涌进来。
    /// 不能复用 MONSTER_WAVE_SPACING(0.72)：入场要走的绝对距离有 3 个世界单位上下，按 0.72 累加到最后几只
    /// 会晚到十几秒，观感变成「一只一只慢慢来」而不是「一波压过来」。
    /// 0.18 时最远那只比第一只晚约 (i×0.18)/入场速度 秒抵达（入场速度见 `MONSTER_ENTER_SPEED_MUL`）。
    /// </summary>
    public const float MONSTER_ENTER_DEPTH_STEP = 0.18f;
    /// <summary>入场起点比交战点再远多少（世界单位）；过大容易出场「往前窜」</summary>
    public const float MONSTER_ENTER_DISTANCE = 1.2f;
    /// <summary>
    /// 【2026-10-20 主人拍板「多出生点随机抽」】出生点池的车道槽数：把 walk 可行走区切成这么多格。
    /// 取 5 是<b>槽密度与贴边风险的取舍</b>：walk 框实测只有 1.335 高，上下各内缩
    /// `MONSTER_SPAWN_LANE_EDGE_PAD`(0.18) 后可用高度只剩 0.975 —— 切 9 槽每槽仅 0.108，
    /// 怪挤成一坨且仍然贴边；切 5 槽每槽 0.195，既不贴边也不会全叠在一起。
    /// 槽数不再等于一波人数上限（同槽靠 `TryTakeSpawnPoint` 的间距校验兜底）。
    /// <b>调车道密度只改这一个出口。</b>
    /// </summary>
    public const int MONSTER_SPAWN_LANE_SLOTS = 5;
    /// <summary>
    /// 【2026-10-20 主人拍板「多出生点随机抽」】车道槽上下各往里收多少（世界单位）：
    /// 用来防止最上 / 最下槽贴到 walk 框的上下边，导致怪站到地面外面（主人实测「有的怪跑到上面去了」）。
    /// 走 `BattleLaneBounds.GetLaneSlots` 生效；不内缩时最上槽中心的世界 Y 约 1.082，已顶到框顶 1.156。
    /// <b>调上下留白只改这一个出口。</b>
    /// </summary>
    public const float MONSTER_SPAWN_LANE_EDGE_PAD = 0.18f;
    /// <summary>
    /// 【2026-10-20 主人拍板「多出生点随机抽」】进场深度三档：近 / 中 / 远（世界单位，累加在
    /// `SpawnMonsterOffscreenEnter` 的屏外余量之上）。
    /// 故意比原 `MONSTER_ENTER_DEPTH_STEP`(0.18) × 8 = 1.44 更近：最远只到 0.6，是<b>刻意保守</b>，
    /// 保证最远那只也不会明显晚到，不破坏「一波压过来」的观感。
    /// 【2026-10-22 主人拍板「出怪有点慢，把出生点提前点」】{0,0.45,0.9} → {0,0.3,0.6}，
    /// 与 `SpawnMonsterOffscreenEnter` 的屏外余量(1.35→0.8)一起收紧，出生点整体前移。
    /// <b>调远近只改这一个出口。</b>
    /// </summary>
    public static readonly float[] MONSTER_SPAWN_DEPTH_TIERS = { 0f, 0.3f, 0.6f };
    /// <summary>玩家出生相对 SpawnPoint 再往左偏（世界单位）</summary>
    public const float SPAWN_X_LEFT_BIAS = -0.5f;
    /// <summary>SPUM 移动动画播放速率（再 +20%）</summary>
    public const float MOVE_ANIM_SPEED_SCALE = 0.4853f;
    /// <summary>受击动画播放速率（相对 1.0 快 20%）</summary>
    public const float DAMAGED_ANIM_SPEED = 1.2f;
    /// <summary>玩家/佣兵低血警告阈值（含等于）</summary>
    public const float LOW_HP_WARN_RATIO = 0.2f;
    /// <summary>镜头相对主角 X 偏移（过大易把身后佣兵挤出左缘）</summary>
    public const float CAMERA_FOLLOW_OFFSET_X = 0.85f;
    /// <summary>默认近战攻击距离（单手剑 96px @ PPU100）</summary>
    public const float BASE_ATTACK_RANGE = 0.864f; // 剑基准再缩 10%（原 0.96）
    public const float BASE_ATTACK_SPEED = 1.428f; // 单手剑间隔 0.7s → 1/0.7
    public const int BASE_ATTACK = 30;
    public const int BASE_HP = 200;
    public const int BASE_DEFENSE = 8;
    public const float BASE_CRIT_RATE = 0.05f;
    public const float BASE_CRIT_DAMAGE = 0.5f; // 额外暴击伤害（无职业表时总倍率 1.5+该值）
    /// <summary>
    /// 暴击倍率（主人 2026-09-26 拍板 = 2，统一口径）。
    /// 原值：DefaultCritMultiplier = 1.5f + BASE_CRIT_DAMAGE = 2.0f，但 player_job_base_stats 表的
    /// 「暴击伤害」列（150%~180%）会把实战倍率覆盖成 1.5~1.8，所以现在统一写本常量，
    /// 不再读表列（见 PlayerJobBaseStats.WriteCombat）。
    /// </summary>
    public const float CRIT_MULTIPLIER = 2f;
    /// <summary>无职业/表暴击伤害时的默认暴击倍率。</summary>
    public static float DefaultCritMultiplier => CRIT_MULTIPLIER;

    /// <summary>
    /// 吸血：【2026-10-09 主人拍板】玩家/我方**不再自带吸血**，本基础比例归零。
    /// 只有装备词缀 / 技能真的带「吸血」（AttrType.LifeSteal，配表 0.02~0.05 的比例值）时才回血；
    /// 一点吸血都没带就是 0，不回血。
    /// 想恢复旧行为（一上来人人 10% 吸血）：把这个常量改回 0.1f 即可。
    /// </summary>
    public const float LIFESTEAL_RATIO = 0f;

    /// <summary>
    /// 魔法防御的**基础真源**：属性系统初始化时写入 AttrType.MagicDefense，之后由装备/词缀往上叠。
    /// 2026-09-27 主人拍板：防御拆成物理(Defense)与魔法(MagicDefense)两条，魔法防御是**独立属性**，
    /// 不再由物理防御换算（原 MAGIC_DEFENSE_FALLBACK_RATIO 兜底已删除）。
    /// 主人还没给数值 → 先 0（目标魔法防御为 0 时，魔法伤害打上去就是全额）。
    /// </summary>
    public const float BASE_MAGIC_DEFENSE = 0f;
    /// <summary>怪物魔法攻击 = baseAttack × 本值（主人没给数 → 等比沿用物理攻击）。</summary>
    public const float MONSTER_MAGIC_ATK_RATIO = 1f;
    /// <summary>怪物魔法防御 = 物理防御 baseDef × 本值（主人没给数 → 等比沿用物理防御）。</summary>
    public const float MONSTER_MAGIC_DEF_RATIO = 1f;

    /// <summary>
    /// 火/冰附加伤害「每点词缀 = 百分之几」（主人 2026-09-26 拍板「冰火附加按百分比」）。
    /// 附加伤害 = 最终伤害 × 词缀值 × 本值。默认 0.01f 即 1%/点（词缀值 5 → +5% 最终伤害）。
    /// 后期调数值只改这里：想让词缀值 5 变成 +50%，把本值改成 0.1f 即可。
    /// </summary>
    public const float FIRE_BONUS_PER_POINT = 0.01f;
    /// <summary>同上，冰霜附加每点词缀 = 百分之几（默认 1%/点）。</summary>
    public const float ICE_BONUS_PER_POINT = 0.01f;
    public const float BASE_HP_REGEN_RATE = 0.005f; // MaxHP×0.5%/秒
    // === 毒 DOT（游侠武器「中毒」词缀结算）2026-09-26 主人拍板：之前毒根本没落地，本次补上 ===
    // 节奏参数全部集中在这里，后期想「调快/调痛」只改本段，不用动 PoisonDotRunner。
    /// <summary>毒 DOT 跳伤间隔（秒）。之前没有 DOT，本值即首版默认。</summary>
    public const float POISON_TICK_INTERVAL = 0.5f;
    /// <summary>毒 DOT 总持续时间（秒）。照抄流血 3s。</summary>
    public const float POISON_DURATION = 3f;
    /// <summary>毒每跳伤害系数：每跳伤害 = 攻击者攻击力 × 中毒词缀值(如0.10) × 本值。</summary>
    public const float POISON_DPS_RATIO = 0.5f;
    public const int BASE_STRENGTH = 5;
    public const int BASE_INTELLIGENCE = 5;
    public const int BASE_AGILITY = 5;
    public const int BASE_VITALITY = 5;

    [Header("怪物基础（对齐数值表·未缩放）")]
    public const float MONSTER_NORMAL_HP = 60f;
    /// <summary>
    /// 全局怪物 HP 倍率（主线/引导线；【2026-10-22 主人拍板「无限裂隙先排除了 分成两条线」】
    /// 无尽裂隙不吃这条，裂隙强度只随层数走）。1.0 = 直接用 monster_stats 表的 baseHp。
    /// 曾设为 0.6（减 40%），导致图鉴写「生命 78」而实战只有 46（当时图鉴没跟着乘，现已乘回）。
    /// 【2026-10-22 主人拍板「把敌人血量也砍50%」】1.0 × 0.5 = 0.5：主线全体敌人
    /// （普通/精英/Boss/引导）血量整体砍半；冒险图鉴血量预览走同一常量，显示与实战一致。
    /// 要整体调难/调易只改这里即可。
    /// 【2026-12-29 主人拍板「怪物整体难度降低30%」】0.5 × 0.7 = 0.35：全局血量再降 30%，
    /// 与 MONSTER_DAMAGE_MULTIPLIER 同幅下调；装备锚点（monster_stats.baseAttack）不受影响。
    /// 【2026-12-30 主人拍板「敌方难度再降30% · 整体含攻击防御」】0.35 × MONSTER_OVERALL_STAT_MUL(0.7) = 0.245：
    /// 全局血量再降 30%，与攻击/防御同幅；EnemyPowerCalc 共用本常量，战力显示/门禁自动同步。
    /// </summary>
    public const float MONSTER_HP_GLOBAL_MUL = 0.35f * MONSTER_OVERALL_STAT_MUL;

    /// <summary>
    /// 【2026-12-30 主人拍板「敌方难度整体降 30%，包括攻击防御什么的」】敌方五项核心数值属性的<b>唯一整体旋钮</b>：
    /// 血（MONSTER_HP_GLOBAL_MUL）、攻/魔攻（MONSTER_DAMAGE_MULTIPLIER）、防/魔防（Monster.Init 防御写入处）
    /// 全部乘本常量，整体 ×0.7。攻速/移速/暴击/闪避/Boss 减伤等节奏与机制属性不动（避免攻速与攻击叠乘超 -30%）。
    /// 将来要整体再调只改这里；基础锚点 monster_stats.baseAttack 不动，装备评分口径不受影响。
    /// 【2026-12-31 主人拍板「敌方整体血量防御攻击降低」】0.7 → 0.55：血/攻/魔攻/防/魔防再降 21.4%
    /// （相对 12-30 口径；累计 HP_MUL 0.35×0.55=0.1925、DAMAGE_MUL 1.26×0.55=0.693），
    /// EnemyPowerCalc 共用同源常量，战力显示/门禁自动同步。攻速/移速/机制不动。
    /// </summary>
    public const float MONSTER_OVERALL_STAT_MUL = 0.55f;

    /// <summary>
    /// 【2026-12-31 主人拍板「第一章整体降血提爽感」】第一章（森林）主线正式关专属整体旋钮，仅 chapter==1 且主线正式关生效：
    /// 血量 ×本值；引导关 / 裂隙 / 副本 / 支线岛 / 竞技场 / 羁绊 / 终章一律 1f（formalMainRun 门禁）。
    /// 真源唯一，改回 1f 即完全回滚；与 MONSTER_OVERALL_STAT_MUL 同层级，不插进中间乘区、不改表。
    /// 【2027-01-01 主人报「怪太简单、一个法球全都打死、第 5 关 Boss 扛不了几下」】0.55 → 1.4：
    /// 第一章正式关整体回抬（相对 12-31 口径 ×2.545）；12-31 的 0.55 砍过头，普通怪落到 1~3 血、被开局法球清屏。
    /// 脆皮（1 号）仍 1 刀；耐打（2 号，见 mob_durability = 3.3）变成要打 2~3 下的厚血怪；1-5 小 Boss 约占 467→1188。
    /// </summary>
    public const float CH1_HP_MUL = 1.4f;
    /// <summary>【2026-12-31 主人拍板】第一章主线正式关攻击/魔攻/防御/魔防再降 20%。</summary>
    public const float CH1_ATK_MUL = 0.80f;

    /// <summary>
    /// 第一章血量整体乘子（唯一出口）：仅 chapter==1 且主线正式关（formalMainRun）生效，其余恒 1f。
    /// 实战 Monster.Init 与战力 EnemyPowerCalc 必须调本函数（同源）。
    /// 【2027-01-01】关 10 大 Boss 不再排除：CH1_HP_MUL 由降血改为抬血后，继续排除会让大 Boss（545）比
    /// 小 Boss（1-5 ≈1188）还薄，故 Monster.Init / EnemyPowerCalc 两处同步取消 finalStage 排除。
    /// </summary>
    public static float ChapterHpMul(int chapter, bool formalMainRun)
        => chapter == 1 && formalMainRun ? CH1_HP_MUL : 1f;

    /// <summary>
    /// 第一章攻击/防御整体乘子（唯一出口）：仅 chapter==1 且主线正式关生效，其余恒 1f。
    /// 注意与 ChapterAtkMul（章级攻减免表，另一套数）区分，不要混用。
    /// </summary>
    public static float ChapterStatAtkMul(int chapter, bool formalMainRun)
        => chapter == 1 && formalMainRun ? CH1_ATK_MUL : 1f;

    /// <summary>
    /// 怪物重叠时头顶是否显示 ×N 角标。
    /// 关闭原因：①实际没有重叠也会亮（不同车道只比 X 不比 Y）；②每个角标 = 5 个 TextMesh
    /// （1 填充 + 4 描边），手机上 DrawCall 与 GC 都吃不消，小游戏端更是直接掉帧。
    /// 需要该提示时改为 true 即可（判定已修：同时比较 X 与车道 Y，且只有真正同簇才亮）。
    /// </summary>
    public const bool SHOW_MONSTER_STACK_LABEL = false;

    // 2026-09-18：数值一律以表为准，这里保持原值不再跟表一起缩放。
    // 注意 Monster.cs 的 Boss 兜底：表内 Boss 攻击 < 本值×0.5(27.5) 会被抬回 55，
    // 所以 monster_stats 里 Boss 的 baseAttack 必须 >= 28（已按此填表）。
    public const float MONSTER_NORMAL_ATK = 12f;
    public const float MONSTER_NORMAL_DEF = 2f;
    public const float MONSTER_NORMAL_ATK_INTERVAL = 1.5f;
    public const float MONSTER_ELITE_HP = 105f;   // 2026-09-14：精英 91~133（玻璃/坦克分档），初始装备 3~6 刀、稀有武器 2~4 刀
    public const float MONSTER_ELITE_ATK = 30f;
    public const float MONSTER_ELITE_DEF = 6f;
    public const float MONSTER_ELITE_ATK_INTERVAL = 1.7f;
    public const float MONSTER_BOSS_HP = 800f;    // 兜底/下限：表内 Boss 血量低于 50%(400) 才抬到本值；第一章 Boss 由 monster_stats 表给 400/525
    public const float MONSTER_BOSS_ATK = 55f;    // 2026-09-14：Boss 伤害上浮，保证坦克（防 35）也会掉血
    public const float MONSTER_BOSS_DEF = 12f;
    /// <summary>
    /// Boss 出招间隔（秒）。最终攻速 = 1/间隔 × <see cref="MONSTER_ATK_SPEED_MUL"/> 0.39 × 表内 baseAttackSpeed。
    /// 【2026-11-25 主人拍板「加难度不要总加血，加攻击等其它属性；血多拖长战斗让人烦」】
    /// 2.2 → 1.0：原值下 Boss 实际每 <b>5.64 秒</b>才出手一次，比普通小怪（1.5 → 3.85 秒）还慢 46% ——
    /// 「重点关没压力」的真凶其实是出招太慢，不是伤害不够。改后 Boss 每 <b>2.56 秒</b>一下，
    /// 短战斗里也能打出 2~3 次压迫，不必靠堆血拖时间。只作用于 Boss，小怪 / 精英走各自的间隔。
    /// </summary>
    public const float MONSTER_BOSS_ATK_INTERVAL = 1.0f;
    /// <summary>
    /// 【2026-11-26 主人拍板「第一章难度还原、精英和 Boss 只稍微提高」】第一章 Boss 专属出招间隔。
    /// 全局 1.0（11-25）让 Boss 约每 2.56 秒出手一次，旧值 2.2 是约 5.64 秒 —— 频率翻 2.2 倍，
    /// 对已还原的第一章来说远超「稍微」。本值 1.6 ⇒ 约 4.1 秒一次，比 11-24 快 37%，有压迫但不碾压。
    /// 只作用于第一章主线正式关的 Boss（含 10 号小 Boss）；第二章起继续吃全局 1.0。
    /// 唯一消费点 = <c>Monster.Init</c> Boss 分支的 atkInterval。
    /// </summary>
    public const float CH1_BOSS_ATK_INTERVAL = 1.6f;
    /// <summary>
    /// 怪物攻速总倍率（最终攻速 = 1/间隔 × 本值 × MonsterConfig.baseAttackSpeed）。
    /// 前期先压低；以后难度高了往 1 调（甚至 &gt;1）。
    /// </summary>
    /// 【0.65 → 0.39】2026-09-28 主人要求「敌人的攻击频率有点快，再减少 40%」：0.65 × 0.6 = 0.39。
    /// 只动这一个数；下面远程怪那档 ÷0.6 会一起跟着降，远近都比原来慢 40%。
    public const float MONSTER_ATK_SPEED_MUL = 0.39f;
    /// <summary>
    /// 2026-09-28 旧口径「远程敌人的攻击要比近战高」。
    /// 【2026-10-22 主人拍板「攻击再减50%」】主人报首波全远程且攻击还很高 → 1.35 × 0.5 = 0.675，
    /// 覆盖旧口径（远程不再上浮，反而比近战低一截）。只作用于敌方远程，Boss 不吃（Boss 有自己的 BOSS_TTK_ATK_MUL）。
    /// 嫌远程太痛/不够痛只改这一个数。
    /// </summary>
    public const float MONSTER_RANGED_ATK_MUL = 0.675f;
    /// <summary>
    /// 仅敌方弓/法球普攻频率倍率（1=表值；0.5=再降一半）。
    /// 我方（玩家职业表 AttackInterval、佣兵花名册 AtkSpeed）不再叠这个，否则 0.5 秒间隔会变成 1 秒。
    /// 【0.5 → 1.0】2026-10-12 主人报「一大波远程敌人攻速太慢，半天打不了一次」：
    /// 叠满后远程怪实际 = 0.39 ÷0.6 ×0.5 ≈ 0.33 次/秒（3 秒一发）。改 1.0 = 撤掉这半档，
    /// 远程回到 0.65 次/秒（约 1.5 秒一发），仍保留 9-28「全体降 40%」的口径。要再调只动这一个数。
    /// </summary>
    public const float PROJECTILE_ATK_SPEED_MUL = 1.0f;

    /// <summary>
    /// 玩家（Hero）攻击速度倍率，0.8 = 出手间隔变慢 20%。
    /// 只作用于 Hero，佣兵与怪物不受影响（在 UnitBase.GetAttackCooldown 的 is Hero 分支里乘）。
    /// 与武器种族系数、连杀加速、被动攻速是乘法叠加。
    /// 【2026-12-31 主人「攻速有点慢」】0.8 → 1.0：撤掉 Hero 专属 -20% 惩罚，玩家攻速 +25%；
    /// 佣兵（MERC_ATTACK_SPEED_MUL）/ 宠物 / 怪物一律不受影响。
    /// </summary>
    public const float PLAYER_ATTACK_SPEED_MUL = 1.0f;

    /// <summary>
    /// 佣兵（Mercenary）攻击速度倍率，0.29 = 累计出手间隔变慢 71%。
    /// 【2026-11-05 主人拍板「佣兵攻速比玩家快太多」】只给佣兵降，怪物节奏不变
    /// （在 UnitBase.GetAttackCooldown 的 is Mercenary 分支里乘，与玩家 0.8 同口径）。
    /// 【2026-11-23 主人「再减，感觉佣兵比玩家攻速还快」】0.7×0.7=0.49。
    /// 【2026-11-23 主人「我和佣兵都是游侠，我比佣兵慢」→ 拍板方案A压倍率】0.49→0.29：
    ///   玩家游侠稳定态 ≈0.466 次/秒（表间隔1.24→0.806×弓0.85×玩家0.8×游侠0.85）；
    ///   游侠佣兵基础 1.40~1.60 直接是频率，取最高艾拉1.60 → 1.60×0.29=0.464 < 0.466，同游侠玩家略快。
    ///   宠物走 PET_ATTACK_SPEED_MUL 独立分流，不受本值牵连。
    /// 与连杀加速、团队攻速增益技能是乘法叠加。
    /// </summary>
    public const float MERC_ATTACK_SPEED_MUL = 0.29f;

    /// <summary>
    /// 宠物攻击速度倍率：宠物继承 Mercenary 但不吃佣兵的再减，保持 11-23 改前口径 0.7。
    /// 【2026-11-23 主人「我只是让你改佣兵的」】只在 UnitBase.GetAttackCooldown 的 is Mercenary 分支按 Pet 分流。
    /// </summary>
    public const float PET_ATTACK_SPEED_MUL = 0.7f;

    /// <summary>
    /// 【2026-11-25 主人「所有剑盾攻速加10%」】剑盾系攻速倍率：玩家剑盾卫士职业 + 花名册剑盾卫士佣兵统一 ×1.1。
    /// 只作用于 UnitBase.GetAttackCooldown，其他职业 / 怪物 / 宠物不受本值牵连。
    /// </summary>
    public const float SWORD_SHIELD_ATTACK_SPEED_MUL = 1.1f;

    /// <summary>
    /// 【2026-11-28 主人「狂战攻速跟剑盾差不多，应该比剑盾快」】狂战系攻速倍率 ×1.25：
    /// 我方狂战佣兵表攻速 0.95~1.10、剑盾 0.80~1.00 且剑盾已吃 1.1 → 狂战原本几乎无优势。
    /// 乘后我方狂战（最低 0.95×0.29×1.25≈0.345 次/秒）快过最快剑盾（1.00×0.29×1.1≈0.319 次/秒）。
    /// 🔴 只加 isAlly：敌方狂战（含强盗阿刃 kuangzhan201）不吃，避免强盗更难打。
    /// 只作用于 UnitBase.GetAttackCooldown；花名册表值不动，不触 CSV/.bytes/数组三处同值。
    /// </summary>
    public const float BERSERKER_ATTACK_SPEED_MUL = 1.25f;


    /// <summary>
    /// 玩家（Hero）行走/移动速度倍率。2026-09-28 主人要求「玩家行走速度再加快 10%」→ 1.1。
    /// 只作用于 Hero（在 UnitBase.GetCombatMoveSpeed 里乘），佣兵与怪物不受影响，
    /// 避免把整场推进节奏一起带快。再要调只改这一个数。
    /// 注意：摇杆手动移动是在这个值之上再乘 HERO_MANUAL_MOVE_X_MUL，所以手动/自动会同步变快。
    /// 【2026-11-12 更正】摇杆已停用（零活引用），上面这句只剩历史意义；集结走的是 manual 通道
    /// 但现在<b>不乘</b> HERO_MANUAL_MOVE_X_MUL（乘了会滑步，见 Hero.cs 441 行注释）。
    /// </summary>
    public const float PLAYER_MOVE_SPEED_MUL = 1.1f;
    /// <summary>英雄基础攻击（BaseAtk）全局偏移。负值=整体削弱。-10 即各职业基础攻击 -10，用于手感/平衡微调。</summary>
    public const float HERO_BASE_ATTACK_OFFSET = 0f; // 2026-09-14：不再二次扣 10，职业表 baseAtk 即真源

    /// <summary>
    /// 2026-09-29 主人拍板：天赋「流派·物理专精 / 魔法专精」的**跨系折扣**。
    /// 点**本系**流派满额生效；点**另一系**按此系数打折（0.5 = 只拿一半）。
    /// 设计意图：给玩家一个明确的培养目标（专一养物理或法系），但跨系**不是不能玩、只是要花代价**。
    /// 例：法师点满「物理专精 +25%」实际只拿到 +12.5%。
    /// </summary>
    public const float TALENT_CROSS_PATH_RATIO = 0.5f;

    /// <summary>
    /// 裂缝「掉落」装备属性整体加成：掉落生成时每个「非百分比」词条数值 +此值。
    /// 只作用于掉落路径（关卡结算 / 教程宝箱），备战初始装备走默认 0 不受影响。
    /// 百分比/速率类词条（暴击、攻速、吸血、射程等）不加，避免数值爆炸。
    /// </summary>
    public const float RIFT_DROP_ATTR_BONUS = 10f;

    /// <summary>
    /// 装备强化（+1~+10）开关。局内构筑改造后关闭：装备只在单局内有效，
    /// 跨局成长改由「天赋树 + 局内技能/佣兵构筑」承担，避免双轨数值膨胀。
    /// 关闭时 <see cref="CraftStageApply.TryForgeUpgrade"/> 不再走强化石路径，退回升星。
    /// </summary>
    public const bool EquipEnhanceEnabled = false;



    /// <summary>金币副本通关固定金：基数 × 章节 × 难度倍率。2026-09-15 产出去零：300 → 30。</summary>
    public const int GOLD_DUNGEON_CLEAR_BASE = 30;

    /// <summary>
    /// 金币副本通关固定金（2026-10-24 主人拍板「金币副本给的金币是500 800 1200」）：
    /// 三档固定值，只按难度、不随章节 / 难度倍率浮动。diff：0 普通 / 1 困难 / 2 噩梦。
    /// 【2026-12-27 主人「整理到数据表里 不要写死到代码里」】数值真源＝activity_drop.csv
    /// （mode=GoldDungeon, key=难度, dropType=Gold）；改数值只改表。chapter 参数保留（调用点同前）。
    /// </summary>
    public static int GetGoldDungeonClearGold(int chapter, int diff)
    {
        _ = chapter;
        return ActivityDropTable.GetFixed(ActivityDropTable.ModeGoldDungeon,
            Mathf.Clamp(diff, 0, 2).ToString(), ActivityDropTable.DropKind.Gold);
    }

}
