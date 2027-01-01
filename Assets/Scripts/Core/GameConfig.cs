using UnityEngine;

/// <summary>
/// 全局游戏配置，所有常量放这里，数值调优直接改这里
/// </summary>
public static partial class GameConfig
{
    [Header("分辨率配置")]
    public const float DESIGN_WIDTH = 720f;
    public const float DESIGN_HEIGHT = 1280f;
    /// <summary>CanvasScaler.matchWidthOrHeight 默认；实际以 BattleViewportFit 按屏比例覆盖</summary>
    public const float UI_MATCH = 1f;
    public const float PIXEL_PER_UNIT = 100f; // 数值表：100像素=1世界单位

    /// <summary>组织全称。主界面标题、图鉴条目等统一用这个，不要再写「冒险者公会」。</summary>
    public const string GUILD_NAME = "皇家冒险者公会";

    // 可行走区上下界不再用常量（2026-10-05 主人拍板）：
    // 真源 = 「BattleUI ▸ map ▸ walk」这个 UI 节点的矩形，由 BattleLaneBounds 把它投影到世界、
    // 减去站立线得到上下偏移。要调范围请在团结里挪 / 缩 walk 框，代码里没有第二个入口。
    public const float BATTLE_LANE_MOVE_SPEED = 1.35f;
    /// <summary>摇杆左右移速倍率（相对 GetCombatMoveSpeed）。
    /// 【2026-11-12 主人拍板「摇杆先注释，不要删」】摇杆自 2026-10-05 起整条链路停用
    /// （BattleJoystick.EnsureOn 已注释，Instance 恒 null），本常量现<b>零引用</b> ——
    /// Hero.cs 里唯一那行 `_manualDir.x * spd * HERO_MANUAL_MOVE_X_MUL` 已注释留档，没删。
    /// ⚠ 恢复摇杆时放开 Hero.cs 那行即可；<b>集结等非摇杆路径不得再乘本倍率</b>：
    /// 位移会被放大到 1.8 倍，而 MOVE 动画速率是固定常量 → 脚频追不上 = 滑步。</summary>
    public const float HERO_MANUAL_MOVE_X_MUL = 1.8f;
    /// <summary>松摇杆后短暂停自动追怪，避免与手动抢方向。</summary>
    public const float HERO_MANUAL_RELEASE_HOLD = 0.25f;
    /// <summary>近战出手允许的车道 Y 误差：走到目标水平对面，上下可略偏，避免错位砍刀光发飘。</summary>
    public const float MELEE_LANE_ALIGN_TOL = 0.22f;
    /// <summary>
    /// 敌方近战「换道追击」的最大幅度（世界单位，Y 方向）。**0 = 不设上限（2026-10-14 生效）**。
    /// 2026-09-28 曾设 0.6（当时主人反馈「最上面的敌人能打到最下面的玩家」）；
    /// 2026-10-14 主人报「第一波上面那个小怪走到一半就等玩家」——根因就是这条：怪锁定目标那一刻
    /// 记锚点（UnitBase.AdjustLaneTowardTarget），之后并道被夹在锚点 ±0.6，上路的怪沉 0.6 就被钳死，
    /// X 走到玩家正上方后近战车道对齐（dy≤0.22）永远不满足 → 站住干等。与 10-14 拍板的
    /// 「怪一出来就朝玩家/佣兵前进」直接冲突，故归零停用；并道仍受 BattleLaneBounds 车道边界约束。
    /// 只作用于敌方（!isAlly）；我方佣兵/玩家从来不受限。
    /// </summary>
    public const float MONSTER_LANE_CHASE_MAX = 0f;
    /// <summary>
    /// 【2026-12-30 主人报「玩家移动的时候敌方也跟着一块上下左右移动」】敌方近战并道只认近距离：
    /// 与目标的水平距离超过「自身攻击射程 + 本值」时只沿 X 追，不再逐帧跟着目标当前车道上下漂
    /// （旧行为：玩家每次上下走位，整屏近战怪的车道都跟着一起挪）。
    /// 贴近到出手距离附近（进入本阈值内）才并道对齐，保证能正常出手；不影响我方（佣兵/英雄）追敌并道。
    /// </summary>
    public const float MONSTER_LANE_TRACK_MAX_DX = 0.6f;

    /// <summary>追敌车道对齐容错开关：true=不严格站到与目标同一条水平线（留随机偏移）；false=完全回退原行为。</summary>
    public const bool ENABLE_LANE_ALIGN_TOLERANCE = true;

    /// <summary>车道对齐容错带（世界单位，Y 方向）：站位最多保留这么多上下偏移，不再收敛到严丝合缝。
    /// 取值依据：车道全高 MAX-MIN≈1.24，角色身高约 1.2 单位，0.10≈身高 8%（肉眼能看出错位、又不散）。
    /// 🔴【2026-12-12 修·剑盾开场第一波原地踏步不出手】英雄与怪物各自都 roll 本偏移（UseLaneAlignTolerance
    /// 双方均 true），英雄稳态站位 dy = |英雄bias − 怪bias|，最坏为 2×本值；原 0.12 → 最坏 0.24 超过
    /// 近战出手闸 MELEE_LANE_ALIGN_TOL(0.22)，IsMeleeLaneAligned 永不满足 → 卡在 Hero.cs「X进距车道未齐」
    /// 分支 velocity=0 却播走路、不出手。改 0.10 → 最坏 0.20 < 0.22，任意 bias 组合都能出手。</summary>
    public const float LANE_ALIGN_TOLERANCE = 0.10f;
    /// <summary>容错偏移幅度下限比例：实际偏移 = TOLERANCE × Random(该值, 1)，避免每场都偏得一模一样。</summary>
    public const float LANE_ALIGN_TOLERANCE_MIN_RATIO = 0.45f;
    /// <summary>左右容错（世界单位）：近战站位比攻击射程再近这么一点（恒更靠内，进距普攻判定不受影响）。
    /// 剑射程 0.96，取 0.08 ≈ 8%；设 0 即取消左右偏移。注意：仅作用于近战站位距离，远程英雄不适用。</summary>
    public const float LANE_ALIGN_TOLERANCE_X = 0.08f;
    /// <summary>车道对齐速度倍率（乘在换道速度上）。1=不改手感；调小更缓更"稳"，调大更快"贴脸"。</summary>
    public const float LANE_ALIGN_SPEED_MUL = 1f;

    /// <summary>
    /// 【2026-10-14 主人拍板】怪物索敌多策略：出场时抽「挑血少的打」（LowHp）的怪占比（0~1）。
    /// 其余按近远程分：近战=按距离（旧行为），远程=先打脆皮职业（法师/牧师/游侠及佣兵奶法牧弓）。
    /// 改这里即可整体调比例；要按怪种逐只配置再加表列。
    /// </summary>
    public const float MONSTER_LOW_HP_TARGET_RATIO = 0.25f;

    /// <summary>
    /// 【2026-10-14 主人拍板】Boss 多段切换索敌策略的间隔（秒）：每隔这么久按
    /// Distance → SquishyJob → LowHp 轮换一种；目标真变了就在新目标头顶弹红色「锁」提示
    /// （BossTargetMark）。改这里调 Boss 换目标的节奏。
    /// </summary>
    public const float BOSS_TARGET_SHIFT_INTERVAL = 10f;

    // ========================================================================
    // 怪物小队战术 AI（2026-12-25「AI 进化」；实现见 Combat/MonsterSquadAI.cs + Unit/Monster.Tactics.cs）
    // 只作用于正式战斗的普通怪：引导局 / 精英 / Boss 一律走原逻辑。
    // 关总开关 = 整套回到旧行为；数值全在这里，方便手感调优。
    // ========================================================================
    /// <summary>总开关：false = 分离/令牌/前摇/情绪/喊话/放水整套停用（旧 AI）。</summary>
    public const bool MONSTER_SQUAD_AI_ENABLED = true;
    /// <summary>02 攻击令牌：令牌持有者名单容量（只给喊话/惊慌选人用）。
    /// 【2026-12-27 晚 主人「不要只剩1-2个也在那来回晃，可以上前打然后分散点也行」】
    /// CanEngage 已恒放行，不再用令牌限制出手：普通怪全员上前打，近战在出手车道闸内按槽位散开、远程按槽位分车道。</summary>
    public const int MONSTER_SQUAD_MELEE_TOKENS = 4;
    /// <summary>02 攻击令牌：远程令牌持有者名单容量（同上，仅喊话/选人用，不再限制开火）。</summary>
    public const int MONSTER_SQUAD_RANGED_TOKENS = 3;
    /// <summary>【2026-12-27 主人「近战应该上前包围 远程应该分散」】近战无令牌怪围在目标身前的环距：
    /// 叠在自身普攻射程之上。2026-12-27 晚主人又报「怪不往前上、在距离玩家一定距离来回晃」：
    /// +0.25 让外围怪停在自身射程外半步（≈1.07，正好卡在玩家普攻边缘，被砍退又走回＝来回晃），
    /// 改为 -0.05（≈0.77）压进自身普攻射程内贴身围住；只前进不后退（12-26 红线不变）。
    /// </summary>
    public const float MONSTER_SQUAD_MELEE_RING_PAD = -0.05f;
    /// <summary>近战包围槽位：同一侧每 3 只排满一排（下翼 / 上翼 / 正面），往后每排再退这么多。
    /// 【2026-12-27】0.35 → 0.16：后排别退到射程外（原来第 2 排起就 1.42+，又变回「不往前上」）。</summary>
    public const float MONSTER_SQUAD_SLOT_RANK_GAP = 0.16f;
    /// <summary>近战包围槽位：上/下翼车道偏移（相对目标车道，世界单位）。只给无令牌待命位用 —— 待命不要求出手，
    /// 可以张到目标上下两翼形成包夹；拿到令牌/还手窗口后由 AdjustLaneTowardTarget 自动收回 0.22 出手闸内再出刀。</summary>
    public const float MONSTER_SQUAD_MELEE_FLANK_LANE = 0.32f;
    /// <summary>【2026-12-27】远程无令牌怪保持的额外站距：叠在自身射程之上（2.30 + 0.30 = 2.60）——
    /// 吊在射程外一点点看得出「远程保持距离」，又不至于退太远站着看；主角逼近时按此站距后撤。</summary>
    public const float MONSTER_SQUAD_RANGED_HOVER_PAD = 0.30f;
    /// <summary>远程后排每排再往后拉开的距离（散成 2~3 排，不站成一条线）。</summary>
    public const float MONSTER_SQUAD_RANGED_RANK_GAP = 0.5f;
    /// <summary>【2026-12-27 主人「往前都往前往后都往后」】行进速度个体差异（±比例，按 InstanceID 固定）：
    /// 同一批怪推进/后撤不再齐步同速；只作用于小队战术里的普通怪行进，不影响数值表。</summary>
    public const float MONSTER_SQUAD_SPEED_JITTER = 0.12f;
    /// <summary>外围徘徊移速倍率（相对自身 MoveSpeed）。</summary>
    public const float MONSTER_SQUAD_HOVER_SPEED_MUL = 0.85f;
    /// <summary>【2026-12-25】撤退/后退出屏判定的屏外余量（世界单位）：整只完全出屏再多这么多才判消失，防贴边抖动误杀。</summary>
    public const float MONSTER_SQUAD_RETREAT_OFFSCREEN_MARGIN = 0.6f;
    /// <summary>【2026-12-25】04 还手窗口（秒）：外围无令牌普通怪被普攻命中后，临时允许贴身反击这么久；重复命中刷新。</summary>
    public const float MONSTER_SQUAD_REVENGE_SEC = 1.6f;
    /// <summary>【2026-12-25】逃跑/撤退移速倍率（叠在 07 情绪后撤 0.9× 与外围后退 0.85× 之上）。
    /// 【2026-12-30 主人报「有的时候往回走的时候会速度加速」】1.2 → 1.0：后撤不再比常规追击更快
    /// （覆盖 12-25「加快 20%」旧口径；原 0.9×1.2=1.08× 比追击 1.0× 还快，看着像怪一回头就加速）。</summary>
    public const float MONSTER_SQUAD_FLEE_SPEED_MUL = 1.0f;
    /// <summary>01 分离排斥：X 邻域（世界单位），此范围内且 Y 差小于 SEP_DY 的怪互相推开。
    /// 【2026-12-27 晚】外围近战推力调用已删（槽位已负责分翼分排，再叠推力会上下抖），常量保留备用。</summary>
    public const float MONSTER_SQUAD_SEP_DX = 0.95f;
    /// <summary>01 分离排斥：Y 邻域（世界单位）；也是外围怪之间的目标最小车道差。2026-12-27 晚起保留未用。</summary>
    public const float MONSTER_SQUAD_SEP_DY = 0.42f;
    /// <summary>03 快刀前摇（秒）：头顶黄色「!」，到点仍在射程内才落刀。</summary>
    public const float MONSTER_SQUAD_FAST_WINDUP = 0.28f;
    /// <summary>06 重刀前摇（秒）：头顶红色「!!」，给玩家读招走位窗口。</summary>
    public const float MONSTER_SQUAD_HEAVY_WINDUP = 0.80f;
    /// <summary>06 重刀伤害倍率（走 UnitBase.Attack 的 GetBasicAttackDamageMul 钩子）。</summary>
    public const float MONSTER_SQUAD_HEAVY_DAMAGE_MUL = 1.5f;
    /// <summary>06 每第 N 刀为重刀（快-快-重循环）；0 = 不加重刀、全快刀。</summary>
    public const int MONSTER_SQUAD_HEAVY_EVERY = 3;
    /// <summary>07 同伴阵亡惊慌后撤时长（秒）。</summary>
    public const float MONSTER_SQUAD_PANIC_SEC = 0.7f;
    /// <summary>07 同伴阵亡惊慌的波及半径（X，世界单位）。</summary>
    public const float MONSTER_SQUAD_PANIC_RADIUS = 2.2f;
    /// <summary>【2026-12-27 主人「往后都往后」】07 一次阵亡最多吓退几只：只挑最近的「非令牌」外围怪（前排继续打），
    /// 第二只后退时长按 0.65 缩短，不再半径内整片同帧一起后退。</summary>
    public const int MONSTER_SQUAD_PANIC_MAX = 2;
    /// <summary>07 自身残血后撤触发线（当前血量比例）。</summary>
    public const float MONSTER_SQUAD_SELF_RETREAT_HP_RATIO = 0.3f;
    /// <summary>07 自身残血后撤时长（秒）。</summary>
    public const float MONSTER_SQUAD_SELF_RETREAT_SEC = 1.0f;
    /// <summary>07 自身残血后撤冷却（秒）。</summary>
    public const float MONSTER_SQUAD_SELF_RETREAT_CD = 8f;
    /// <summary>08 暗中放水：主角血量比例低于此值时武装一次「打偏」（每场只放一次）。</summary>
    public const float MONSTER_SQUAD_MERCY_HP_RATIO = 0.12f;
    /// <summary>05 战术喊话总开关（纯演出；关掉不影响其它战术行为）。</summary>
    public const bool MONSTER_SQUAD_CALLOUT_ENABLED = true;
    /// <summary>05 喊话全局最小间隔（秒），与气泡 1.5s 停留配套防刷屏。</summary>
    public const float MONSTER_SQUAD_CALLOUT_GAP = 5f;

    /// <summary>像素 → 世界单位（对齐数值表「攻击范围(像素)」）</summary>
    public static float PixelsToUnits(float pixels) => pixels / PIXEL_PER_UNIT;

    /// <summary>
    /// 归一化攻击距离：数值表用像素（通常≥64）；旧配置若已是世界单位（通常&lt;10）则原样返回。
    /// </summary>
    public static float NormalizeAttackRange(float raw)
    {
        if (raw > 10f) return PixelsToUnits(raw);
        return raw;
    }

    /// <summary>是否远程攻击射程（弓）</summary>
    public static bool IsRangedAttackRange(float rangeWorld)
    {
        return rangeWorld >= RangeBow - 0.15f;
    }

    /// <summary>
    /// 战斗索敌范围（世界单位）：与攻击射程无关，约为当前屏幕可见宽度 + 少量边距。
    /// 不要用过大 pad，否则会锁到镜头外的怪并开打。
    /// </summary>
    public const float COMBAT_DETECT_SCREEN_PAD = 0.35f;
    public const float COMBAT_DETECT_FALLBACK = 8f;
    /// <summary>镜头外多少世界单位仍算「在屏上」（索敌/出手允许的边距）。</summary>
    public const float COMBAT_VIEWPORT_MARGIN = 0.35f;

    static float _combatDetectCached = -1f;
    static int _combatDetectCachedFrame = -1;

    /// <summary>
    /// 【2026-11-24 主人拍板「动态视野放大时判定锁现状」】战斗判定的正交半径真源：
    /// 恒等于 BattleViewportFit 算出的适配基准（=队伍动态缩放前的视野），不随相机的
    /// 击杀特写 / 队伍聚散缩放变化。索敌 / 刷怪 / 追敌绳 / 点击落点都读这里，
    /// 保证放大画面时判定范围不漂移（不会出现看得见却打不到 / 刷怪点跟着缩放跑）。
    /// </summary>
    public static float CombatJudgeOrthoSize()
    {
        var cam = Camera.main;
        if (cam != null && cam.orthographic)
            return BattleViewportFit.ResolveOrthoSize();
        return CAMERA_ORTHO_SIZE;
    }

    /// <summary>
    /// 【2026-11-18 主人拍板「不能卡边、敌人能去的地方我方也能、但不能离怪超出1个屏」】
    /// 当前战斗相机一个屏幕的完整宽度（世界单位），作为我方出屏追敌的牵引绳上限。
    /// 竖屏设计比例下约 6.08 世界单位；无正交相机时回退到索敌兜底距离。
    /// </summary>
    public static float GetCombatScreenWidth()
    {
        var cam = Camera.main;
        if (cam != null && cam.orthographic)
            return CombatJudgeOrthoSize() * cam.aspect * 2f;
        return COMBAT_DETECT_FALLBACK;
    }

    public static float GetCombatDetectRange()
    {
        if (_combatDetectCachedFrame == Time.frameCount && _combatDetectCached > 0f)
            return _combatDetectCached;

        float range = COMBAT_DETECT_FALLBACK;
        var cam = Camera.main;
        if (cam != null && cam.orthographic)
        {
            float screenW = CombatJudgeOrthoSize() * cam.aspect * 2f;
            range = screenW + COMBAT_DETECT_SCREEN_PAD;
        }

        _combatDetectCached = range;
        _combatDetectCachedFrame = Time.frameCount;
        return range;
    }

    /// <summary>单位是否在战斗镜头内（含少量边距）。屏外目标不得被索敌/开打。</summary>
    public static bool IsInCombatViewport(UnitBase unit, float marginWorld = COMBAT_VIEWPORT_MARGIN)
    {
        if (unit == null) return false;
        Transform tf = unit.transform;
        if (unit is Monster mon)
            tf = mon.GetBodyTransform();
        return IsInCombatViewport(tf != null ? tf.position : unit.transform.position, marginWorld);
    }

    public static bool IsInCombatViewport(Vector3 worldPos, float marginWorld = COMBAT_VIEWPORT_MARGIN)
    {
        var cam = Camera.main;
        if (cam == null) return true;
        if (!cam.orthographic)
        {
            Vector3 v = cam.WorldToViewportPoint(worldPos);
            return v.z > 0f && v.x >= -0.02f && v.x <= 1.02f && v.y >= -0.02f && v.y <= 1.02f;
        }
        float halfH = CombatJudgeOrthoSize();
        float halfW = halfH * cam.aspect;
        Vector3 c = cam.transform.position;
        return worldPos.x >= c.x - halfW - marginWorld
            && worldPos.x <= c.x + halfW + marginWorld
            && worldPos.y >= c.y - halfH - marginWorld
            && worldPos.y <= c.y + halfH + marginWorld;
    }

    /// <summary>
    /// 【2026-11-15 主人拍板「即使超出屏幕也应该去寻敌」】索敌专用的视口闸。
    /// 我方（isAlly=true）寻敌不看镜头：冲锋越过头后敌人被甩到相机后方，按旧闸会 target=null
    /// 原地站桩，只能等怪追回来才重新开打。敌方（怪物 / 竞技场机器人）仍走 IsInCombatViewport 原闸，行为一字不变。
    /// ⚠ 只用于「选目标 / 维持锁」；出手、伤害、技能结算一律用 IsInCombatViewport 原闸
    /// （UnitBase.Attack.cs 仍在），屏外目标锁到后由 AI 走回视口内才开打，绝不隔空开砍。
    /// </summary>
    public static bool CanAcquireTarget(UnitBase seeker, UnitBase candidate)
    {
        if (candidate == null) return false;
        if (seeker != null && seeker.isAlly) return true;
        return IsInCombatViewport(candidate);
    }

    /// <summary>
    /// 主手/副手武器射程：一律以 WeaponKind 表为准。
    /// 历史模板大量写死 96 像素，若优先读模板会把弓也锁成近战距。
    /// </summary>
    public static float ResolveWeaponAttackRange(EquipTemplate tpl)
    {
        if (tpl == null) return BASE_ATTACK_RANGE;
        if (tpl.slotType == EquipSlotType.MainHand || tpl.slotType == EquipSlotType.OffHand)
            return WeaponCombatTable.GetAttackRangeWorld(WeaponCombatTable.ResolveKind(tpl));

        float raw = tpl.attackRange;
        if (raw > 10f)
            return NormalizeAttackRange(raw);
        if (raw > 0.1f)
            return raw;
        return BASE_ATTACK_RANGE;
    }

    /// <summary>从装备模板解析基础攻速（次/秒）</summary>
    public static float ResolveWeaponAttackSpeed(EquipTemplate tpl)
    {
        return WeaponCombatTable.GetBaseAttackSpeed(WeaponCombatTable.ResolveKind(tpl));
    }

    [Header("战斗排序")]
    public const string BATTLE_SORTING_LAYER = "Default";
    /// <summary>map 战斗背景 Canvas（用户约定：BattleUI=0，map=10，单位=15，特效=50）</summary>
    public const int SORT_MAPROOT = 10;
    /// <summary>BattleUI 根 Canvas（顶栏/背包/角色栏）</summary>
    public const int SORT_BATTLE_UI = 0;
    /// <summary>人物/怪物/血条</summary>
    public const int SORT_UNIT = 15;
    /// <summary>攻击特效</summary>
    public const int SORT_VFX = 50;
    /// <summary>
    /// 主角外观叠加层（翅膀，2027-01-02）：压在全部战斗单位之上，避免被前面的人挡住。
    /// 单位 order = SORT_UNIT - y*40，车道内最高约 235；取 250 仍低于头顶气泡(260)/弹窗(300)。
    /// 单靠 SortingGroup 内排序出不去（组 order 随 Y 变），故翅膀挂世界根 + 独立 SortingGroup。
    /// </summary>
    public const int SORT_APPEARANCE_OVERLAY = 250;
    /// <summary>
    /// 运行时建的**模态弹窗**层（装备替换确认 / 抽奖概率公示等）。
    /// 必须压在所有战斗 HUD 之上（特效 50 之上），否则玩家点不到按钮。
    /// </summary>
    public const int SORT_POPUP = 200;

    /// <summary>
    /// 默认解锁的背包行数。本期扩容到 4 行，默认全开 3 行，第 4 行由背包扩容天赋 R_BAG 解锁。
    /// </summary>
    public const int BACKPACK_DEFAULT_ROWS = 3;
    /// <summary>
    /// 战斗内背包固定只开放的行数（2026-09-21 主人定）。战斗内场地有限，只给前 2 行 = 8 格，
    /// 第 3 行锁上；城镇 / 角色页不受此限制（仍走 <see cref="GetUnlockedBackpackRows"/> 的 3~4 行）。
    /// 注意：这是**显示与可用行数的上限**，逻辑网格仍按 BACKPACK_HEIGHT_MAX 分配。
    /// </summary>
    public const int BATTLE_BACKPACK_ROWS = 2;

    /// <summary>
    /// 当前存档实际可用的背包行数（钳到 [1, BACKPACK_HEIGHT_MAX]）。
    /// <para>真值来源优先级：</para>
    /// 1) SaveData.backpackRows —— **权威来源**，由 TalentSystem 在 R_BAG 解锁 / 洗点时写回
    ///    （解锁置 4，洗点清掉 R_BAG 后回落 3，见 TalentSystem.SyncBackpackRows）；
    /// 2) 天赋字典兜底（TalentDefs.CountBagRowUnlocks），仅用于旧存档
    ///    「天赋已点但字段还没落盘」时的兼容。
    /// <para>2026-09-21：删除旧天赋 id 常量 TALENT_BACKPACK_ROW4（"backpack_row4"）及其死分支
    /// —— 真天赋 id 早已是 R_BAG，旧 id 永远匹配不到。</para>
    /// </summary>
    public static int GetUnlockedBackpackRows(SaveData data)
    {
        int rows = BACKPACK_DEFAULT_ROWS;
        if (data != null)
        {
            rows = data.backpackRows;
            if (data.talents != null)
                rows = Mathf.Max(rows, BACKPACK_DEFAULT_ROWS + TalentDefs.CountBagRowUnlocks(data.talents));
        }
        return Mathf.Clamp(rows, 1, BACKPACK_HEIGHT_MAX);
    }

    /// <summary>战斗内实际可用的背包行数：在存档真值之上再压 <see cref="BATTLE_BACKPACK_ROWS"/> 的上限。</summary>
    public static int GetBattleBackpackRows(SaveData data) =>
        Mathf.Clamp(Mathf.Min(GetUnlockedBackpackRows(data), BATTLE_BACKPACK_ROWS), 1, BACKPACK_HEIGHT_MAX);

    /// <summary>
    /// 【2026-10-23 主人拍板】背包单格是否已解锁的**唯一判定出口**：
    /// 格子解锁 = 行解锁（gridY &lt; unlockedRows）OR 单格钻石解锁（SaveData.backpackUnlockedCells 含索引）。
    /// index = gridY * logicalColumns + gridX —— 列数与行基线都由调用网格传入：
    /// 角色页是 8 列 × 显示解锁 2 行（HeroVaultGrid），四列弹窗网格才是 GetUnlockedBackpackRows + BACKPACK_WIDTH；
    /// 不写死 BACKPACK_WIDTH 是因为 8 列网格的 gridX 可到 7，按 4 列折算索引会撞车。
    /// data 为 null → 只按行判定且视为未解锁（false）。钻石解过的格独立存列表，洗点不回收。
    /// </summary>
    public static bool IsBackpackCellUnlocked(SaveData data, int gridX, int gridY, int unlockedRows, int logicalColumns)
    {
        if (data == null) return false;
        if (gridY >= 0 && gridY < Mathf.Max(0, unlockedRows)) return true;
        if (gridX < 0 || gridY < 0 || logicalColumns <= 0) return false;
        var unlockedCells = data.backpackUnlockedCells;
        return unlockedCells != null && unlockedCells.Contains(gridY * logicalColumns + gridX);
    }

    // === 角色页随身仓库「3 页 × 21 格严格逐格解锁」唯一判定 / 价格出口（2026-12-24 主人拍板）===
    /// <summary>
    /// 角色页仓库已解锁格数 N（严格连续前缀：全局序号 0..N-1 解锁，N..62 锁定）。
    /// 唯一真源 = <see cref="SaveData.heroVaultUnlockedSlots"/>；
    /// 新档/老档缺字段默认 <see cref="HERO_VAULT_FREE_SLOTS"/>(14) —— 老档曾经花 5 钻单格解的零散格
    /// 无法无损映射到逐格前缀，按「不私自改未确认问题」不做迁移，统一从 14 格起，避免把老档判负或凭空多开。
    /// 恒钳在 [HERO_VAULT_FREE_SLOTS, HERO_VAULT_TOTAL_SLOTS]。
    /// </summary>
    public static int GetHeroVaultUnlockedSlots(SaveData data)
    {
        int n = data != null ? data.heroVaultUnlockedSlots : 0;
        if (n <= 0) n = HERO_VAULT_FREE_SLOTS;
        return Mathf.Clamp(n, HERO_VAULT_FREE_SLOTS, HERO_VAULT_TOTAL_SLOTS);
    }

    /// <summary>全局序号 globalSlot 是否已解锁（= globalSlot &lt; 已解锁连续前缀 N）。</summary>
    public static bool IsHeroVaultSlotUnlocked(SaveData data, int globalSlot)
    {
        return globalSlot >= 0 && globalSlot < GetHeroVaultUnlockedSlots(data);
    }

    /// <summary>
    /// 解锁「下一个格」（globalSlot 必须正好等于当前已解锁前缀 N）的价格与货币唯一出口。
    /// 【2027-01-01 v2 5 页】第 1 页全免费（FREE_SLOTS=21）→ 第 2 页 500 金币 / 第 3 页 10 钻 /
    /// 第 4 页 15 钻 / 第 5 页 20 钻；返回 false 表示不合法槽位。
    /// </summary>
    public static bool TryGetHeroVaultUnlockPrice(int globalSlot, out long amount, out bool isDiamond)
    {
        amount = 0;
        isDiamond = false;
        if (globalSlot < HERO_VAULT_FREE_SLOTS || globalSlot >= HERO_VAULT_TOTAL_SLOTS) return false;
        int page = globalSlot / HERO_VAULT_SLOTS_PER_PAGE;
        if (page == 1) { amount = HERO_VAULT_UNLOCK_PAGE1_GOLD; isDiamond = false; return true; }
        if (page == 2) { amount = HERO_VAULT_UNLOCK_PAGE2_DIAMOND; isDiamond = true; return true; }
        if (page == 3) { amount = HERO_VAULT_UNLOCK_PAGE3_DIAMOND; isDiamond = true; return true; }
        if (page == 4) { amount = HERO_VAULT_UNLOCK_PAGE4_DIAMOND; isDiamond = true; return true; }
        return false;
    }

    /// <summary>调试/UI 容量显示用：直接读当前存档解锁的背包行数（无需传参）。</summary>
    public static int UnlockedBackpackRows() => GetUnlockedBackpackRows(SaveSystem.Instance?.Data);

    /// <summary>投普通/精英/Boss 怪物根缩放（子节点已归一为 1）</summary>
    public static float RollMonsterRootScale(bool isElite, bool isBoss)
    {
        float visual = Random.Range(MONSTER_SCALE_MIN, MONSTER_SCALE_MAX);
        if (isBoss) visual *= BOSS_SCALE_MULTIPLIER;
        else if (isElite) visual *= ELITE_SCALE_MULTIPLIER;
        else visual *= MONSTER_NORMAL_SCALE_MUL; // 2026-11-20 普通小怪整体放大20%（精英/Boss 不变）
        return visual;
    }

    public static float GetUnitScale(bool isElite = false, bool isBoss = false)
    {
        return RollMonsterRootScale(isElite, isBoss);
    }

    /// <summary>解析佣兵档位：npc / junior(1xx) / advanced(2xx)</summary>
    public static MercTier GetMercTier(string mercId)
    {
        if (string.IsNullOrEmpty(mercId)) return MercTier.Junior;
        if (mercId.StartsWith("npc_", System.StringComparison.OrdinalIgnoreCase))
            return MercTier.Npc;
        // 取末尾连续数字：dunbing201 → 201
        int i = mercId.Length - 1;
        while (i >= 0 && char.IsDigit(mercId[i])) i--;
        string num = mercId.Substring(i + 1);
        if (num.Length > 0 && num[0] == '2') return MercTier.Advanced;
        return MercTier.Junior;
    }

    public static bool IsMercAvailable(string mercId, SaveData data)
    {
        MercTier tier = GetMercTier(mercId);
        if (tier == MercTier.Npc) return false; // 剧情 NPC，不进入可雇佣/出战池
        if (tier == MercTier.Advanced)
        {
            int guild = data != null ? data.guildLevel : 1;
            return guild >= ADVANCED_MERC_GUILD_LEVEL;
        }
        return true;
    }

    /// <summary>把单位挂到场景 unit 节点下（保持世界坐标），找不到则不改父级</summary>
    public static void AttachToUnitRoot(Transform t)
    {
        if (t == null) return;
        Transform root = BattleManager.Instance != null ? BattleManager.Instance.unitRoot : null;
        if (root == null)
        {
            GameObject go = GameObject.Find("unit");
            if (go == null) go = GameObject.Find("Unit");
            if (go != null) root = go.transform;
        }
        if (root == null || t.parent == root) return;
        t.SetParent(root, true);
    }

    /// <summary>
    /// 单位前后遮挡的 order 公式 —— <b>全场唯一出口</b>（铁律 15：同一语义只留一个出口）。
    /// Y 越低越靠镜头前。
    /// <para>2026-10-06：宝箱原来在自己那边抄了一条同形公式，两边各改各的，
    /// 结果箱子永远压在怪身上（主人原话「宝箱还是遮挡住怪了 / 不能和怪统一一下吗」）。
    /// 现在怪与箱共用这一个出口，要调前后关系只改这里。</para>
    /// </summary>
    public static int ComputeUnitSortOrder(float worldY)
    {
        return SORT_UNIT + Mathf.RoundToInt(-worldY * 40f);
    }

    /// <summary>
    /// 单位前后遮挡：只改 SortingGroup 的 sortingOrder（随世界 Y）。
    /// 禁止改 SPUM/角色子 Sprite 的 sortingOrder、sortingLayer——部件层级全留预制体。
    /// </summary>
    public static void ApplyUnitSorting(Transform root)
    {
        if (root == null) return;
        ApplyUnitSorting(root, root.position.y);
    }

    public static void ApplyUnitSorting(Transform root, float worldY)
    {
        if (root == null) return;
        int order = ComputeUnitSortOrder(worldY);

        // 优先用已有 SortingGroup（SPUM 常挂在 UnitRoot），禁止再往根上叠一层把部件搞乱
        var sg = root.GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sg == null) sg = root.GetComponentInChildren<UnityEngine.Rendering.SortingGroup>();
        if (sg == null)
            sg = root.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();

        sg.sortingLayerName = BATTLE_SORTING_LAYER;
        sg.sortingOrder = order;
    }
}

/// <summary>佣兵/角色档位</summary>
public enum MercTier
{
    Junior,   // 1xx 初级
    Advanced, // 2xx 高级
    Npc       // npc_* 剧情
}

/// <summary>关卡类型</summary>
public enum StageType
{
    Normal, // 普通关：普通怪，基础奖励
    Elite, // 精英关：精英怪，更多装备/高概率蓝紫装
    Merchant, // 商人关：可以用金币买装备/道具/回血
    Enchant, // 附魔关：给已有装备加随机附魔词条
    Curse, // 诅咒关：三选一buff，每个buff带一个debuff，高风险高收益
    Rest, // 恢复关：回血/分解装备得材料，越往后给的强化材料越多
    Boss, // BOSS关：每章最后一关，必掉紫/橙装，解锁下一章
    Forge // 锻造关：打造/强化装备；与附魔关每章只会出现一种
}

/// <summary>通关宝箱品质：木/银/金</summary>
public enum ClearBoxTier
{
    Mu = 0,
    Yin = 1,
    Jin = 2
}
