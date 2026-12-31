using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主英雄类
/// </summary>
public class Hero : UnitBase
{
    public static Hero Instance;
    public Transform endPoint;
    public int level = 1;
    public int currentExp = 0;
    public int expToNextLevel = 50;

    /// <summary>
    /// 待结算的升级次数（局内三选一抽卡队列）。
    /// 由 <see cref="AddExp"/> 累加，<c>RunDraftDirector.Tick</c> 在可行动时消费，UI 弹在战斗层。
    /// </summary>
    public int pendingLevelUps;

    // —— 闪避：独立按钮触发，无敌帧 + 飘字，不新增美术 ——
    internal float invincibleUntil;
    private float _dodgeCdUntil;
    private Button _dodgeBtn;
    private Image _dodgeBtnImg;

    // 装备掉落生效期间定身（2026-12-16）：替换确认 → 装备生效吸收之前，玩家不许继续走位（否则弹窗期间还能走位）。
    // 计数式：多件掉落并行也不提前放行。
    // 【2026-12-30】只定「替换确认 → 生效吸收」这一段；落地演出期间必须放玩家自由走位 —— 12-29 起改成
    // 「主角走到掉落旁碰撞才弹窗」，落地那 2.2 秒若还定身，玩家看着装备掉在眼前却走不过去，兜底一到就被吸走。
    int _equipDropHoldCount;
    public bool EquipDropHold => _equipDropHoldCount > 0;
    public void PushEquipDropHold()
    {
        _equipDropHoldCount++;
        if (rb != null) rb.velocity = Vector2.zero;
        if (unitAnim != null) unitAnim.SetMove(false, facingDir);
    }
    public void PopEquipDropHold()
    {
        if (_equipDropHoldCount > 0) _equipDropHoldCount--;
    }

    // 【2026-12-28 主人拍板】「被攻击才自动反击追打」：没操作仍不主动推图（12-25 口径不变），
    // 但主角一旦挨打就自动锁定攻击者追过去打（并道 + 进距 + 射程内普攻），
    // 目标死亡 / 失活 / 超出反击窗口后回归原地，不会自动找下一只怪推图。
    const float RETALIATE_WINDOW = 8f;
    UnitBase _retaliateTarget;
    float _retaliateUntil;

    public override void TakeDamage(float damage, bool isCrit, bool ignoreDefense = false,
        bool showHitVfx = true, int hitVfxFacing = 0, UnitBase source = null,
        bool suppressDamageText = false, float knockbackDistanceOverride = -1f)
    {
        bool wasInvincible = IsInvincibleNow();
        base.TakeDamage(damage, isCrit, ignoreDefense, showHitVfx, hitVfxFacing,
            source, suppressDamageText, knockbackDistanceOverride);
        // 闪避无敌帧 / 友方或关卡机制伤害（source=null）不触发反击；
        // 护盾全额吸收也算「被攻击」，照样锁定攻击者反击。
        // 【2026-12-31 主人拍板】「攻击一个单位时，除非玩家操作位置，否则不要中途来回切换目标」
        // 挨打不再抢走当前锁定（12-28 反击锁降级为：仅在玩家未锁定目标时才生效）。
        // 玩家推摇杆由 SetManualMove 清锁重新索敌；目标死亡/失活由下方 IsTargetValid 清锁。
        if (!wasInvincible && !isDead && source != null && !source.isAlly
            && !source.isDead && source.gameObject.activeInHierarchy
            && !IsTargetValid(target))
        {
            _retaliateTarget = source;
            _retaliateUntil = Time.time + RETALIATE_WINDOW;
        }
    }

    void ClearRetaliate()
    {
        _retaliateTarget = null;
        _retaliateUntil = 0f;
    }

    /// <summary>【2026-12-31】当前锁定目标是否仍可继续打：仅死亡 / 销毁 / 失活 / 阵营变更 / 出屏（超一屏宽）才算失效。</summary>
    bool IsTargetValid(UnitBase t)
    {
        if (t == null || t.isDead || t.isAlly != isAlly) return false;
        if (t.gameObject == null || !t.gameObject.activeInHierarchy) return false;
        // 与 FindNearestEnemyOnField 的屏宽闸同口径：目标被甩出 >1 屏宽即失效，避免主角无限追出屏
        return GetCombatDist(this, t) <= GameConfig.GetCombatScreenWidth();
    }

    /// <summary>
    /// 【2026-12-31 主人拍板】主角攻击锁：锁定后只打这一个，直到目标失效或玩家主动操作位置。
    /// 非自动/手动/松手宽限/自动各分支统一走本口，避免第三只怪更近或挨打时来回切目标。
    /// 嘲讽（TauntForcer）只在重新索敌时生效（本口走 acquire 时由 UnitBase 索敌口返回嘲讽怪），
    /// 不会在已有有效锁时抢锁。
    /// </summary>
    UnitBase ResolveHeroTarget(Func<UnitBase> acquire, bool allowRetaliate = false, bool repickIfOutOfRange = false)
    {
        if (allowRetaliate && _retaliateTarget != null)
        {
            if (IsTargetValid(_retaliateTarget) && Time.time <= _retaliateUntil)
                return _retaliateTarget;
            ClearRetaliate();
        }
        // 站桩分支：旧目标在射程内保持锁定；已出射程则允许改打射程内更近的怪
        if (IsTargetValid(target) && (!repickIfOutOfRange || IsInBasicAttackRange(target)))
            return target;
        var next = acquire();
        if (IsTargetValid(next))
            return next;
        return IsTargetValid(target) ? target : null;   // 没有更好候选仍留旧锁，等怪走近
    }

    [Header("SPUM换装")]
    public HeroCostumeManager costumeManager;

    protected override void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        // 【关键】必须在base.Awake()之前设置，因为base.Awake()中会调用EnsureHitPoint/EnsureFirePoint
        firePointOffset = new Vector3(0.3f, 0.32f, 0f);
        hitPointOffset = new Vector3(0f, 0.55f, 0f);

        base.Awake();
        Instance = this;
        isAlly = true;
        // SPUM 资源在 +scale.x 下实际朝左，故标记为 false，facingDir=1 时会镜像成朝右
        spriteDefaultFacesRight = false;
        // 不改 SPUM 人物 Sorting，保留预制体层级；换装走 SPUM 规范

        if (costumeManager == null)
            costumeManager = GetComponent<HeroCostumeManager>();
        KillComboAfterimage.Ensure(this);

        // 2026-09-26 主人拍板：挂载毒 DOT 运行器（游侠武器「中毒」词缀结算点），照抄 Mercenary 挂 PassiveRunner
        if (GetComponent<PoisonDotRunner>() == null)
            gameObject.AddComponent<PoisonDotRunner>();

        // 【2026-12-15 修「走路滑步，攻击瞬间尤其明显」】脚步频率跟实际位移联动，
        // 落点见 TickMoveAnimSpeed（由 Update 每帧驱动，不放协程：死亡回收 SetActive(false) 会停协程，
        // 而 Hero 复活是原地复用同一实例、不会重新 Awake，协程一断复活后就再也不联动）。
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// 玩家受击：播 DAMAGED 受击动画 + 白闪（含移动中；摇杆手动走位只不做脚步硬直）。
    /// 轮到攻击时攻击动画立即打断 DAMAGED（PlayAttack→InterruptDamaged）。
    /// </summary>
    protected override void PlayHitReaction()
    {
        if (unitAnim != null)
            unitAnim.PlayDamaged(playHitAnim: true);
    }

    public void InitNewRun()
    {
        if (BattleBagSystem.Instance != null)
            BattleBagSystem.Instance.InitNewRun();
        else
            Debug.LogWarning("[Hero] InitNewRun: BattleBagSystem 为空，跳过背包重置");

        attr.ResetToBase();
        attr.RecalcAllAttr(); // 现在可以安全调用（Awake已完成）
        level = 1;
        currentExp = 0;
        expToNextLevel = LevelSystem.GetExpForLevel(level);
        pendingLevelUps = 0;
        invincibleUntil = 0f;
        _dodgeCdUntil = 0f;
        ClearLaneAlignBias(); // 换局重新抽对齐偏移
        currentHp = attr.GetAttr(AttrType.MaxHp);
        // 优先用场景 SpawnPoint；无则回退硬编码 X + GROUND_Y
        Vector3 spawnPos = new Vector3(-7f, GROUND_Y, 0f);
        if (BattleManager.Instance != null)
        {
            float z = BattleManager.Instance.unitRoot != null
                ? BattleManager.Instance.unitRoot.position.z
                : 0f;
            if (BattleManager.Instance.spawnPoint != null)
            {
                var sp = BattleManager.Instance.spawnPoint.position;
                spawnPos = new Vector3(sp.x, GROUND_Y, z);
            }
            else
            {
                spawnPos = new Vector3(spawnPos.x, GROUND_Y, z);
            }
        }
        GameConfig.SetWorldPosition(gameObject, spawnPos);
        GameConfig.AttachToUnitRoot(transform);
        transform.localScale = Vector3.one * GameConfig.UNIT_SCALE;
        facingDir = 1;
        ApplyFacing(facingDir); // 默认资源朝左 → 朝右时 scale.x 为负
        gameObject.SetActive(true);

        // 重置死亡状态和动画
        ResetForReuse();
        _acquireLock = null;
        ClearRetaliate();
        _manualReleaseUntil = 0f;

        EnsureDodgeButton();

        // 初始化换装后再按武器刷新攻击距离
        if (costumeManager != null)
            costumeManager.RefreshCostume();
        RecalcAttr();

        Debug.Log($"[Hero] InitNewRun完成 | pos={transform.position} | scale={transform.localScale} | facingDir={facingDir} | range={attr.GetAttr(AttrType.AttackRange)}");
    }

    /// <summary>
    /// 等级/经验已从战斗中移除：属性成长只走城镇天赋（天赋石），战斗内不再获得经验、不再升级。
    /// 保留方法让旧调用点（BattleManager 击杀经验等）仍能编译，调用即空转。
    /// </summary>
    public void AddExp(int exp)
    {
        // 有意空实现：等级系统停用时不做任何处理
    }

    // —— 闪避系统（D2）：独立按钮 + 无敌帧 + 飘字，不新增美术 ——
    // 与技能型无敌（基类 _skillInvulnUntil，SK010 神圣庇佑）叠加：任一生效即无敌
    protected override bool IsInvincibleNow() => Time.time < invincibleUntil || base.IsInvincibleNow();

    // —— 残血加成（R1）：HP 低于阈值时攻速/普攻暴击提升，制造残血反扑 ——
    private bool IsLowHp()
        => attr != null && attr.GetAttr(AttrType.MaxHp) > 0
        && currentHp > 0
        && (float)currentHp / attr.GetAttr(AttrType.MaxHp) < GameConfig.LOW_HP_THRESHOLD;

    protected override float GetLowHpAttackSpeedMul()
        => IsLowHp() ? GameConfig.LOW_HP_ATK_SPEED_MUL : 1f;

    protected override float GetLowHpCritRateBonus()
        => IsLowHp() ? GameConfig.LOW_HP_CRIT_BONUS : 0f;

    /// <summary>独立闪避按钮调用：冷却就绪、战斗中且可行动时触发，返回是否成功。</summary>
    public bool TryDodge()
    {
        if (isDead || !gameObject.activeInHierarchy) return false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || !bm.UnitsCanAct) return false;
        if (Time.time < _dodgeCdUntil) return false;

        _dodgeCdUntil = Time.time + GameConfig.DODGE_COOLDOWN;
        invincibleUntil = Time.time + GameConfig.DODGE_IFRAME;
        DamageTextSystem.Instance?.SpawnDodgeText(transform.position, true);
        return true;
    }

    private void EnsureDodgeButton()
    {
        if (_dodgeBtn != null) return;
        var ui = BattleUI.Instance;
        if (ui == null) return;

        var go = new GameObject("DodgeButton", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(ui.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-90f, 96f); // 右下角，避开摇杆与技能区
        rt.sizeDelta = new Vector2(96f, 96f);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.18f, 0.7f, 1f, 0.55f);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(() => { TryDodge(); });

        var txtGo = new GameObject("Label", typeof(Text));
        txtGo.transform.SetParent(go.transform, false);
        var txt = txtGo.GetComponent<Text>();
        txt.text = "闪避";
        txt.fontSize = 30;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        var trt = txtGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.sizeDelta = Vector2.zero;
        trt.anchoredPosition = Vector2.zero;

        _dodgeBtn = btn;
        _dodgeBtnImg = img;
    }

    private void TickDodgeButton()
    {
        if (_dodgeBtn == null)
        {
            // 战斗进行中但按钮尚未创建（如 BattleUI 晚于 InitNewRun 就绪）时自愈
            var bm = BattleManager.Instance;
            if (bm != null && bm.isInBattle && BattleUI.Instance != null)
                EnsureDodgeButton();
            return;
        }
        float remain = _dodgeCdUntil - Time.time;
        bool ready = remain <= 0f;
        _dodgeBtn.interactable = ready;
        if (_dodgeBtnImg != null)
        {
            Color c = _dodgeBtnImg.color;
            c.a = ready ? 0.55f : 0.2f;
            _dodgeBtnImg.color = c;
        }
    }

    public void RecalcAttr()
    {
        // 【2026-11-15 主人拍板】重算前留一份旧上限：换上加体力的装备后要把涨出来的血一起补上。
        float maxHpBefore = attr.GetAttr(AttrType.MaxHp);

        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            Debug.LogWarning("[Hero] RecalcAttr: BattleBagSystem 为空，仅重算基础属性");
            attr.RecalcAllAttr(null);
            SyncCurrentHpOnMaxHpChange(maxHpBefore);
            return;
        }

        List<AttrBonusData> allBonus = EquipStatRollup.BuildBonusList(bag);
        if (BattleManager.Instance != null && BattleManager.Instance.tempBuffs != null)
            allBonus.AddRange(BattleManager.Instance.tempBuffs);
        attr.RecalcAllAttr(allBonus);

        // 【2026-12-27 主人拍板「攻击距离按职业的来定」】玩家射程只读职业档（attack_range 表 job_*），
        // 不再被主手武器档覆盖（旧实现：杖取 max(职业, 武器)、其余直接取武器档 → 法师 1.56、剑盾 0.96）。
        // 武器档只留给佣兵 / 怪物用；换武器不改玩家射程。
        EquipInstance weaponInst = TryGetEquippedWeaponInstance(bag);
        attr.SetAttr(AttrType.AttackRange, AttackRangeTable.GetJobWorld(PlayerJobDefs.GetSelected()));
        if (weaponInst?.template != null)
        {
            float swordSpd = WeaponCombatTable.GetBaseAttackSpeed(WeaponCombatTable.WeaponKind.Sword);
            float kindSpd = WeaponCombatTable.GetBaseAttackSpeed(WeaponCombatTable.ResolveKind(weaponInst));
            float mul = swordSpd > 0.01f ? kindSpd / swordSpd : 1f;
            attr.SetAttr(AttrType.AttackSpeed, Mathf.Max(0.2f, attr.GetAttr(AttrType.AttackSpeed) * mul));
        }
        SyncCurrentHpOnMaxHpChange(maxHpBefore);

        // 属性重算后同步外观（通关穿装 / 战前遗产等路径未必都走 EquipItem）
        if (costumeManager == null)
            costumeManager = GetComponent<HeroCostumeManager>();
        costumeManager?.RefreshCostume();
    }

    /// <summary>
    /// 【2026-11-15 主人拍板】属性重算后同步当前血：上限涨多少就把这部分血补上
    ///（获得加体力的装备 / 天赋 / 赐福 / 强化都走这一个出口）；上限下降仍只钳上限、不回血。
    /// 死亡单位不补，避免绕过复活流程；不飘字、不计入治疗统计。
    /// </summary>
    void SyncCurrentHpOnMaxHpChange(float maxHpBefore)
    {
        float maxHp = attr.GetAttr(AttrType.MaxHp);
        if (currentHp > 0f && maxHp > maxHpBefore)
            currentHp += maxHp - maxHpBefore;
        currentHp = Mathf.Min(currentHp, maxHp);
    }

    protected override void Update()
    {
        _manualActualVx = 0f;
        _manualActualVy = 0f;
        base.Update();
        TickMoveAnimSpeed();
        TickLowHpWarn();
        // 通关只由 BattleManager 在「传送门已激活」后检测，避免未清怪就结算、每帧刷爆 OnStageClear
    }

    /// <summary>
    /// 【2026-12-15 修「走路滑步，攻击瞬间尤其明显」】每帧按实际移动速度 / 移速基准 调 moveAnimSpeedScale。
    /// <para>原因：MOVE 动画速率是固定常量 MOVE_ANIM_SPEED_SCALE(0.4853，按基础移速 0.96 标定)，
    /// 但玩家移速随职业(0.768~1.152)/连杀加速变化，脚频不跟着走 → 身体滑；攻击收招起步那一下最明显。</para>
    /// <para>【2026-12-30 修摇杆滑步】摇杆手动位移是直接改 transform（SetWorldPosition 会把 rb.velocity 清零），
    /// 旧实现只读 rb.velocity.x → 手动走位时恒为 0，倍率永远停在基准；而手动 X 还乘 HERO_MANUAL_MOVE_X_MUL(1.8)，
    /// 脚频只有身体速度的 1/1.8（游侠等慢职业更明显）。现在手动分支按「摇杆方向 × 移速 × 1.8（集结 1 倍）」算实际速度；
    /// 且攻击锁内不再跳过（手动边打边走时 UnitAnimation 已强制播 MOVE，锁内跳过会让倍率停留在旧值继续滑）。</para>
    /// <para>复用 Pet.CoPetMoveAnimSpeed 同一范式：只写 unitAnim 的 public 字段，借 UnitAnimation 每帧现成通道生效，
    /// 不新开第二套 anim.speed 写入；受击锁期间仍跳过，由 DAMAGED 专用倍率接管。</para>
    /// <para>放 Update（不是协程）：Hero 死亡回收 SetActive(false) →复活原地复用同一实例，Update 随 active 自动停/恢复；
    /// 且 Update 必然早于 UnitAnimation.LateUpdate，本帧写入当帧就生效。</para>
    /// <para>基准取 <see cref="GameConfig.BASE_MOVE_SPEED"/>（动画速率当初就是按它标定的），
    /// 基础移速下倍率恒等于 MOVE_ANIM_SPEED_SCALE，与改动前逐帧一致；快/慢职业按比例缩放。</para>
    /// </summary>
    const float MOVE_ANIM_SPEED_MIN = 0.6f;
    const float MOVE_ANIM_SPEED_MAX = 3f;
    // 【2026-12-30】手动走位本帧实测速度（世界单位/秒）：AIUpdate 手动分支里按真实位移算，TickMoveAnimSpeed 读取。
    // 每帧 Update 开头先清零，AIUpdate 早退（定身/读条/死亡）时自然回到 0，不会拿上一帧的残留值继续播跑步。
    float _manualActualVx, _manualActualVy;
    void TickMoveAnimSpeed()
    {
        if (isDead || unitAnim == null) return;
        // 受击锁期间不覆盖：由 UnitAnimation 用 DAMAGED 专用速率接管
        if (unitAnim.InDamagedRecovery()) return;

        float speed;
        if (CareerSkillExecutor.IsCharging)
        {
            // 【2026-12-30】破阵冲锋：位移由冲锋协程直接写 transform、rb.velocity 恒为 0，且速度 = 移速 × 2.72；
            // 旧逻辑读 rb.velocity 得 0 → 倍率停基准，冲锋全程脚频只有身体的 1/2~1/3（滑步）。按冲锋真实速度算。
            float walk = attr != null ? attr.GetAttr(AttrType.MoveSpeed) : GameConfig.BASE_MOVE_SPEED;
            speed = walk * GameConfig.CAREER_CHARGE_SPEED_MUL;
        }
        else if (_manualMove)
        {
            // 摇杆手动位移不走 rb.velocity（SetWorldPosition 每帧清零），改读手动分支实测的「本帧实际位移 / moveDt」：
            // 顶到屏边 / 车道边界被钳住时实际位移为 0 → 不再原地高速踏步（滑步）；顿帧期间位移走 unscaled dt，
            // 实测值也与真实位移一致（旧公式按指令方向算，钳住或顿帧时会偏大）。
            speed = Mathf.Sqrt(_manualActualVx * _manualActualVx + _manualActualVy * _manualActualVy);
        }
        else
        {
            speed = rb != null ? Mathf.Abs(rb.velocity.x) : 0f;
        }
        float refSpeed = Mathf.Max(0.01f, GameConfig.BASE_MOVE_SPEED);
        bool moving = speed >= refSpeed * 0.05f;
        float ratio = Mathf.Clamp(speed / refSpeed, MOVE_ANIM_SPEED_MIN, MOVE_ANIM_SPEED_MAX);
        // 移动中按比例联动；静止/近静止回基准倍率，避免站立态倍率漂移（改回移动时突变）。
        unitAnim.moveAnimSpeedScale = moving
            ? GameConfig.MOVE_ANIM_SPEED_SCALE * ratio
            : GameConfig.MOVE_ANIM_SPEED_SCALE;
    }

    void TickLowHpWarn()
    {
        float maxHp = attr != null ? attr.GetAttr(AttrType.MaxHp) : 0f;
        float ratio = maxHp > 0.01f ? currentHp / maxHp : 1f;
        bool dead = isDead || currentHp <= 0f;
        // 2026-09-28 主人拍板：玩家形象不再身上闪红（残血改屏幕边缘闪红，见 LowHpScreenEdgeFlash）。
        // 这里只负责把历史残留的低血红清掉；佣兵仍保留身上闪红（Mercenary.TickLowHpWarn 未动）。
        if (unitAnim != null)
            unitAnim.CancelLowHpFlash();
        bool low = !dead && ratio <= GameConfig.LOW_HP_WARN_RATIO + 0.0001f;
        LowHpScreenEdgeFlash.Ensure().Tick(low);
    }

    /// <summary>
    /// 根据当前装备的武器返回攻击类型
    /// </summary>
    protected override WeaponAttackType GetAttackType()
    {
        if (BattleBagSystem.Instance == null) return WeaponAttackType.Physical;
        var tpl = TryGetEquippedWeaponTemplate(BattleBagSystem.Instance);
        if (tpl != null)
        {
            foreach (var item in BattleBagSystem.Instance.GetEquippedItems())
            {
                if (item.template == tpl) return item.weaponAttackType;
            }
        }
        return WeaponAttackType.Physical;
    }

    /// <summary>
    /// 是否魔法伤害单位（主人 2026-09-26 口径）：法师（P005）/ 牧师（P006）打出的伤害 = 魔法伤害，
    /// 走目标的魔法防御；其余职业走物理防御。
    /// 按职业判定而不是只看当前武器，避免法师捡了把剑就变物理。
    /// </summary>
    public override bool IsMagicDamageDealer()
    {
        // 2026-09-29：统一按职业判定，不再看当前武器。
        // 原实现法师/牧师按职业、其余职业按武器 —— 不对称，物理职业捡把法杖就会走进
        // magicAttack 分支、而自己的 MagicAttack 恒为 0 → 报 DF-004 并退回物攻结算。
        return PlayerJobBaseStats.IsMagicJob(PlayerJobDefs.GetSelected());
    }

    protected override AttackVfxKit GetAttackVfxKit()
    {
        AttackVfxKit jobKit = SkillNaming.KitFromWeaponKind(
            PlayerJobDefs.Get(PlayerJobDefs.GetSelected()).PrimaryWeapon);

        var bag = BattleBagSystem.Instance;
        EquipInstance inst = TryGetEquippedWeaponInstance(bag);
        if (inst == null)
            return jobKit;

        AttackVfxKit fromWeapon = SkillNaming.KitFromWeaponKind(WeaponCombatTable.ResolveKind(inst));
        // 法师/牧师职业或魔法武器：禁止回退近战刀光。
        // 注：暮火之杖的 spum 已于 2026-09-27 真源对齐为 New_Weapon_03（5_Wand 法杖图，不再需要 Ward_1 补丁），
        // 这里保留判断是因为**其它**魔法武器仍可能被 ResolveKind 判成 MeleeSlash。
        if (fromWeapon == AttackVfxKit.MeleeSlash
            && (jobKit == AttackVfxKit.Orb || inst.weaponAttackType == WeaponAttackType.Magic))
            return AttackVfxKit.Orb;
        return fromWeapon;
    }

    /// <summary>攻击特效以逻辑主手武器为准；无主手则不看副手剑。</summary>
    static EquipTemplate TryGetEquippedWeaponTemplate(BattleBagSystem bag)
        => TryGetEquippedWeaponInstance(bag)?.template;

    // 2026-10-24 主人拍板：供 WeaponVfxVariant 复用（只提可见性，语义不变；铁律 15 不多入口，不另写取主手武器的逻辑）
    internal static EquipInstance TryGetEquippedWeaponInstance(BattleBagSystem bag)
    {
        if (bag == null) return null;
        var main = bag.GetEquippedInLogicalSlot(EquipSlotType.MainHand);
        if (main?.template != null && (main.weaponType != WeaponType.None || main.slotType == EquipSlotType.MainHand))
            return main;
        var off = bag.GetEquippedInLogicalSlot(EquipSlotType.OffHand);
        if (off?.template != null && off.weaponType != WeaponType.None)
            return off;
        return null;
    }

    /// <summary>对外：当前主手武器对应的攻击特效套（技能回退也用）。</summary>
    public AttackVfxKit GetWeaponVfxKit() => GetAttackVfxKit();

    bool _manualMove;
    bool _manualHeld;
    Vector2 _manualDir;
    UnitBase _acquireLock;
    float _manualReleaseUntil;

    // 2026-10-09 主人拍板：单帧最大步长钳制。抽奖励阶段 timeScale=0（战斗冻结），
    // 玩家等待「继续」期间若窗口失焦/编辑器暂停，恢复瞬间首帧 Time.deltaTime 会异常暴涨，
    // 直接乘进坐标 → 单帧位移过大即「瞬移很远」。钳到 0.1f（约 6 帧@60fps 上限）即可消除，
    // 正常帧 dt≈0.016 不受影响，手感无感。
    const float HERO_MAX_FRAME_DT = 0.1f;

    /// <summary>英雄追敌时启用车道对齐容错：不再严丝合缝站到敌人同一条水平线上（怪物/佣兵不受影响）。</summary>
    protected override bool UseLaneAlignTolerance => true;

    public bool IsManualMove => _manualMove;
    /// <summary>摇杆手动方向 X（供佣兵无怪跟队时判断玩家是否正在向右推进，见 FollowHeroOrIdle）。</summary>
    public float ManualDirX => _manualDir.x;

    public void SetManualMove(Vector2 dir)
    {
        _manualHeld = true;
        // 按住期间即使死区也保持手动，避免 AI 抢方向
        _manualMove = true;
        _manualDir = dir;
        _acquireLock = null;
        _manualReleaseUntil = 0f;
        // 玩家主动接管走位时交还行动权：松手后不突然冲回旧攻击者
        ClearRetaliate();
    }

    public void ClearManualMove()
    {
        _manualMove = false;
        _manualHeld = false;
        _manualDir = Vector2.zero;
        _manualReleaseUntil = Time.time + GameConfig.HERO_MANUAL_RELEASE_HOLD;
        ClearRetaliate();
    }

    /// <summary>松摇杆：短冷却后再索敌，一律锁最近怪（不按血量追远处）。</summary>
    public void BeginAutoAcquireOnRelease()
    {
        _manualMove = false;
        _manualHeld = false;
        _manualDir = Vector2.zero;
        _manualReleaseUntil = Time.time + GameConfig.HERO_MANUAL_RELEASE_HOLD;
        _acquireLock = FindNearestEnemyOnField();
        ClearRetaliate();
    }

    protected override void AIUpdate()
    {
        // 【2026-11-26 主人报「剑盾冲锋的时候还是站立动画」】冲锋判定必须早于冻场判定：
        // 剧情 / 过场把 UnitsCanAct 置 false 时，基类 AIUpdate 会 SetMove(false) 把跑步盖回站立；
        // 冲锋协程本就独占行动权，这里提前返回，冻场中只要还在冲锋就保持跑步动画。
        // 【2026-11-14 主人「不要冲锋的时候还在攻击」】破阵冲锋期间行动权归冲锋协程：
        // AI 全停 —— 不索敌、不转身、不出手、不写 rb.velocity（否则协程按帧摆位置、
        // Rigidbody 又按速度推，两边抢同一个 transform，出现「边冲边砍还抖」）。
        // 保持跑步动画只停决策；标记由 CareerSkillExecutor.IsCharging 心跳续期，协程强停后自动解除。
        // ⚠ 放在摇杆判断之前：手动位移同样不能和冲锋抢位置。
        if (CareerSkillExecutor.IsCharging)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(true, facingDir);
            return;
        }

        // 装备掉落 / 替换期间定身：放在冲锋之后（冲锋协程独占行动权），
        // 自动追敌与手动位移都从这里返回，替换完由 PopEquipDropHold 放行。
        // 【2026-12-24 修「玩家移动了一下不自动打身边的怪」】定身只禁移动，不冻结射程内自动普攻：
        // 引导局推摇杆靠近怪自动普攻、打死第 2 只怪当场掉装备时，EquipDropHold 若连出手一起停，
        // 主角就会站着挨打、看着身边的怪不打。这里补一次站立普攻判定（不追击、不改坐标）。
        if (EquipDropHold)
        {
            if (rb != null) rb.velocity = Vector2.zero;
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            var nearHold = ResolveHeroTarget(FindNearestEnemyInDetectRange, repickIfOutOfRange: true);
            if (nearHold != null && IsInBasicAttackRange(nearHold)
                && attackCd <= 0f && (unitAnim == null || !unitAnim.InAttackLock))
            {
                FaceToward(nearHold);
                Attack(nearHold);
                attackCd = GetAttackCooldown();
            }
            return;
        }

        if (BattleManager.Instance != null && !BattleManager.Instance.UnitsCanAct)
        {
            base.AIUpdate();
            return;
        }

        if (!_manualMove && TryHoldDuringAttack())
            return;
        // 手动移动时不做受击脚步硬直（继续走位；DAMAGED 动画照播，UnitAnimation 内部保证播完/被攻击打断）
        if (!_manualMove && TryHoldDuringDamaged())
            return;

        // 2026-10-09 主人拍板：钳制单帧步长，防恢复瞬间 dt 暴涨导致瞬移（见 HERO_MAX_FRAME_DT）。
        float dt = Mathf.Min(Time.deltaTime, HERO_MAX_FRAME_DT);

        // 摇杆优先：手动位移，期间不跑自动追敌（直接改坐标，避免 velocity 被 ApplyLaneY/SetWorldPosition 清掉）
        if (_manualMove)
        {
            // 【2026-12-27 修「推摇杆时每打一下卡一下」】命中顿帧（CombatJuice 把 timeScale 压到 0.01）期间，
            // 手动走位改用未缩放 dt：顿帧只冻住打击瞬间的世界（怪物/特效照常顿），玩家推着摇杆的位移不被冻住，
            // 不会每命中一下就「停半拍」。真暂停（timeScale=0）不走这里：摇杆已被 IsBlockedByOverlay 拦下，
            // 且 IsHitStopping 只在顿帧协程存活时为 true，未命中时 moveDt 与 dt 完全等价。
            float moveDt = CombatJuice.IsHitStopping
                ? Mathf.Min(Time.unscaledDeltaTime, HERO_MAX_FRAME_DT)
                : dt;
            // 【2026-11-09】点击集结：每帧把方向喂给手动位移（不追敌、不推图）；
            // 到点后保持手动态但不播走路动画，等 BattleRally 的 2 秒驻留结束才恢复自动。
            if (BattleRally.Active && BattleRally.TryGetMoveDir(this, out Vector2 rallyDir))
            {
                if (rallyDir.sqrMagnitude > 0.0001f)
                {
                    // 【2026-11-12 修滑步】TryGetMoveDir 给的是 sign(±1,±1) 的轴向分离值，
                    // 斜向合速 √2 倍 → 统一归一化成单位向量，各方向速度一致。
                    _manualDir = rallyDir.normalized;
                    _manualHeld = true;
                }
                else
                {
                    _manualHeld = false;
                    _manualDir = Vector2.zero;
                    _acquireLock = null;
                    _manualReleaseUntil = 0f;
                }
            }
            float spd = GetCombatMoveSpeed();
            // 【2026-12-24 恢复虚拟摇杆】HERO_MANUAL_MOVE_X_MUL(1.8) 只给摇杆手动左右用；
            // 集结（BattleRally.Active）借道手动通道时仍用 1 倍，保住 11-12「集结不滑步」的修复。
            float vx = _manualDir.x * spd * (BattleRally.Active ? 1f : GameConfig.HERO_MANUAL_MOVE_X_MUL);

            if (Mathf.Abs(_manualDir.x) > 0.05f)
            {
                facingDir = _manualDir.x > 0f ? 1 : -1;
                ApplyFacing(facingDir);
            }

            // 车道：上下界由 map 下的 walk 框投影决定（BattleLaneBounds，不再是常量），纵向与横向同基础移速
            if (Mathf.Abs(_manualDir.y) > 0.08f)
            {
                float lane = LaneY + _manualDir.y * spd * moveDt;
                lane = BattleLaneBounds.ClampLaneOffset(lane);
                SetLaneY(lane);
            }

            Vector3 posBefore = transform.position;
            Vector3 p = posBefore;
            p.x += vx * moveDt;
            p.y = Mathf.MoveTowards(p.y, FootY, GameConfig.BATTLE_LANE_MOVE_SPEED * moveDt);
            if (BattleManager.Instance == null || !BattleManager.Instance.PortalWalkMode)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    float halfH = cam.orthographicSize;
                    float halfW = halfH * cam.aspect;
                    float camX = cam.transform.position.x;
                    float margin = 0.3f;
                    p.x = Mathf.Clamp(p.x, camX - halfW + margin, camX + halfW - margin);
                }
            }
            GameConfig.SetWorldPosition(transform, p);
            // 【2026-12-30】实测本帧位移速度（供 TickMoveAnimSpeed 联动脚频）：被屏边/车道钳住时位移≈0，脚频随之停下
            if (moveDt > 0.0001f)
            {
                Vector3 posAfter = transform.position;
                _manualActualVx = (posAfter.x - posBefore.x) / moveDt;
                _manualActualVy = (posAfter.y - posBefore.y) / moveDt;
            }
            RefreshDepthSort();

            // 手动移动也每帧刷新当前目标；没有合法候选时立刻清空，不能等到可攻击才换目标
            // 【2026-11-09】集结期间不索敌、不出手（首人到达 2 秒后才恢复自动）
            if (BattleRally.Active)
            {
                target = null;
            }
            else
            {
                var near = FindNearestEnemyInDetectRange();
                target = near;
                if (near != null && IsInBasicAttackRange(near)
                    && attackCd <= 0f
                    && (unitAnim == null || !unitAnim.InAttackLock))
                {
                    if (Mathf.Abs(_manualDir.x) <= 0.05f)
                        FaceToward(near);
                    Attack(near);
                    attackCd = GetAttackCooldown();
                }
            }

            // 按住摇杆时即使死区也保持走步，避免过中心闪站立
            bool stickWalk = _manualHeld
                || Mathf.Abs(vx) > 0.05f
                || Mathf.Abs(_manualDir.y) > 0.08f;
            if (unitAnim != null)
            {
                unitAnim.SetMove(stickWalk, facingDir);
                // 【2026-12-30 修游侠/手动走位滑步】走位动画优先：攻击锁内 SPUM 停在原地攻击姿势（弓手拉弓站姿），
                // 身体却按摇杆平移 → 滑步。SetMove 的锁内分支只在「静止→移动」时才强制切 MOVE，
                // 一直推着摇杆时 _isMoving 恒 true、stateChanged=false，攻击动画不会被切回跑步。
                // 这里在真的在移动（排除摇杆死区）时显式收回 MOVE；箭矢协程与 attackCd 独立，不受影响。
                bool reallyMoving = Mathf.Abs(vx) > 0.05f || Mathf.Abs(_manualDir.y) > 0.08f;
                if (reallyMoving && unitAnim.InAttackLock)
                    unitAnim.ForceWalkAnim();
            }
            return;
        }

        // 【2026-12-24 主人拍板 / 2026-12-25 收口】「自动」未勾选 / 未通关第 5 关 / 引导局：
        // 主角不自动推图、不自动放技能、不自动追怪——玩家没操作就原地等，让怪自己走过来；
        // 只保留「原地站定 + 射程内自动普攻」。摇杆方向始终优先（_manualMove 分支在上方直接 return）。
        // 勾选自动后松摇杆的 0.25s 短冷却仅站定 + 射程内普攻，冷却完恢复自动打怪/行走。
        // PortalWalkMode 过场走位不拦截，放行原逻辑。
        bool autoWalk = PlayerSkillCastMode.IsAutoEnabled(BattleManager.InstanceQuiet);
        bool portalWalk = BattleManager.Instance != null && BattleManager.Instance.PortalWalkMode;
        if (autoWalk && Time.time < _manualReleaseUntil)
        {
            if (rb != null) rb.velocity = new Vector2(0f, rb.velocity.y);
            var nearGrace = ResolveHeroTarget(FindNearestEnemyInDetectRange, repickIfOutOfRange: true);
            target = nearGrace;
            if (nearGrace != null && IsInBasicAttackRange(nearGrace)
                && attackCd <= 0f
                && (unitAnim == null || !unitAnim.InAttackLock))
            {
                FaceToward(nearGrace);
                Attack(nearGrace);
                attackCd = GetAttackCooldown();
            }
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            if (BattleManager.Instance == null || !BattleManager.Instance.PortalWalkMode)
                ClampToScreen();
            ApplyLaneY(dt);
            return;
        }
        if (!autoWalk && !portalWalk)
        {
            // 【2026-12-28 主人拍板】「被攻击才自动反击追打」：没操作仍不主动推图、不主动找怪
            // （12-25 口径不变）；但一旦挨打就锁定攻击者自动追过去打，打完（目标死亡/窗口到）回原地。
            // 集结期间不抢走位；玩家推摇杆时走上方 _manualMove 分支并已清掉反击锁。
            if (BattleRally.Active
                || _retaliateTarget == null || _retaliateTarget.isDead
                || !_retaliateTarget.gameObject.activeInHierarchy
                || Time.time > _retaliateUntil)
                ClearRetaliate();

            if (_retaliateTarget != null)
            {
                var foe = _retaliateTarget;
                target = foe;
                FaceToward(foe);
                bool inRange = IsInBasicAttackRange(foe);
                // 不够得着，或近战车道未对齐 → 并道追击；与勾选「自动」的追敌分支同口径
                if (!inRange || (UsesMeleeBasicAttack() && !IsMeleeLaneAligned(foe)))
                    AdjustLaneTowardTarget(foe, dt);
                if (inRange)
                {
                    if (rb != null) rb.velocity = new Vector2(0f, rb.velocity.y);
                    if (attackCd <= 0f && (unitAnim == null || !unitAnim.InAttackLock))
                    {
                        Attack(foe);
                        attackCd = GetAttackCooldown();
                    }
                }
                else if (rb != null)
                {
                    rb.velocity = new Vector2(facingDir * GetCombatMoveSpeed(), rb.velocity.y);
                }
                if (unitAnim != null) unitAnim.SetMove(!inRange, facingDir);
                if (BattleManager.Instance == null || !BattleManager.Instance.PortalWalkMode)
                    ClampToScreen();
                ApplyLaneY(dt);
                return;
            }

            // 【2026-12-25 主人拍板】玩家没操作就原地等、让怪自己走过来：
            // 不再自动走向屏幕内的怪、也不自动并道；只保留「原地站定 + 射程内自动普攻」。
            if (rb != null) rb.velocity = new Vector2(0f, rb.velocity.y);
            var nearHold = ResolveHeroTarget(FindNearestEnemyInDetectRange, allowRetaliate: true, repickIfOutOfRange: true);
            // 无合法候选时也要清掉旧目标；有怪且已在普攻射程内才转身出手
            target = nearHold;
            // 【2026-12-26 主人「移动才会攻击、不移动打一下就停」】原地等时补一次并道：
            // 怪压到贴身后若在不同车道，近战 IsMeleeLaneAligned 不满足就打不到 → 玩家以为「不移动就不打」。
            // 只在「水平已进射程 + 近战 + 车道未对齐」时原地并 Y（仍不写 X 速度、不自动追怪/推图）。
            if (nearHold != null && UsesMeleeBasicAttack()
                && Mathf.Abs(GetCombatX(this) - GetCombatX(nearHold)) <= GetEffectiveAttackRange() + 0.12f
                && !IsMeleeLaneAligned(nearHold))
                AdjustLaneTowardTarget(nearHold, dt);
            if (nearHold != null && IsInBasicAttackRange(nearHold)
                && attackCd <= 0f && (unitAnim == null || !unitAnim.InAttackLock))
            {
                FaceToward(nearHold);
                Attack(nearHold);
                attackCd = GetAttackCooldown();
            }
            if (unitAnim != null) unitAnim.SetMove(false, facingDir);
            if (BattleManager.Instance == null || !BattleManager.Instance.PortalWalkMode)
                ClampToScreen();
            ApplyLaneY(dt);
            return;
        }

        // 【2026-12-31】锁定后只打这一个，直到目标失效或玩家操作位置（SetManualMove 清 _acquireLock）。
        // 不再每帧重算最近怪，也不被 COMBO_WINDOW 到期打断 —— 避免出现「打着打着来回切」。
        if (!IsTargetValid(_acquireLock))
            _acquireLock = null;

        bool alliesEngaged = HasAliveEnemyOnField();
        if (_acquireLock != null)
        {
            target = _acquireLock;
        }
        else if (!IsTargetValid(target))
        {
            target = ResolveHeroTarget(
                () => alliesEngaged ? FindNearestEnemyOnField() : FindNearestEnemyInDetectRange());
            _acquireLock = target;
        }
        if (target != null && target.isAlly == isAlly)
            target = null;

        // 复用基类其余逻辑：临时改写后调用会重新选目标，故内联走基类流程太重。
        // 把锁定目标塞进一次「伪 base」：直接复制移动/攻击分支。
        bool isMoving = false;
        if (target != null)
        {
            float distance = Mathf.Abs(GetCombatX(this) - GetCombatX(target));
            float attackRange = GetEffectiveAttackRange();
            bool melee = UsesMeleeBasicAttack();
            // 左右容错：比射程再近一点点才停，不精确卡在射程边缘（恒更靠内，进距普攻判定不受影响）
            float stopDist = attackRange - LaneAlignBiasX;
            if (stopDist < 0f) stopDist = 0f;
            FaceToward(target);
            // 2026-10-09 主人拍板：已进入攻击范围则站桩不并道，抗怪跑动抖动
            if (!ShouldHoldGround(target) && (melee || !alliesEngaged))
                AdjustLaneTowardTarget(target, dt);

            if (IsInBasicAttackRange(target))
            {
                if (rb != null) rb.velocity = Vector2.zero;
                // 受击动画不挡出手：轮到攻击时 PlayAttack 立即打断 DAMAGED
                if (attackCd <= 0 && (unitAnim == null || !unitAnim.InAttackLock))
                {
                    Attack(target);
                    attackCd = GetAttackCooldown();
                }
            }
            else if (melee && distance <= stopDist)
            {
                if (rb != null) rb.velocity = Vector2.zero;
                isMoving = true;
            }
            else
            {
                if (rb != null)
                    rb.velocity = new Vector2(facingDir * GetCombatMoveSpeed(), rb.velocity.y);
                isMoving = true;
            }
        }
        else
        {
            if (alliesEngaged)
            {
                // 【2026-11-23 主人「玩家出屏要能回来找怪继续打、不能怪在屏外看不到」】
                // 旧实现场上有怪却锁不到目标（怪被甩到 >1 屏宽外，被 FindNearestEnemyOnField
                // 的距离闸过滤）时写死朝右站桩 → 相机跟着静止的玩家，怪永远留在屏外。改为朝
                // 全场最近活怪回头走；进到一屏宽内后由正常索敌接管继续打。无怪分支一字不动。
                UnitBase back = null;
                float bestD = float.MaxValue;
                var bmBack = BattleManager.Instance;
                if (bmBack != null && bmBack.monsters != null)
                {
                    for (int i = 0; i < bmBack.monsters.Count; i++)
                    {
                        var m = bmBack.monsters[i];
                        if (m == null || m.isDead || !m.gameObject.activeInHierarchy) continue;
                        float d = Mathf.Abs(GetCombatX(this) - GetCombatX(m));
                        if (d < bestD) { bestD = d; back = m; }
                    }
                }
                if (back != null)
                {
                    target = back; // 让 ClampToScreen 走「离目标一屏宽」分支，允许出屏追回
                    facingDir = GetCombatX(back) >= GetCombatX(this) ? 1 : -1;
                    ApplyFacing(facingDir);
                    if (rb != null)
                        rb.velocity = new Vector2(facingDir * GetCombatMoveSpeed(), rb.velocity.y);
                    isMoving = true;
                }
                else
                {
                    facingDir = 1;
                    ApplyFacing(facingDir);
                    if (rb != null) rb.velocity = Vector2.zero;
                    isMoving = false;
                }
            }
            else
            {
                facingDir = 1;
                ApplyFacing(facingDir);
                // 2026-10-10 主人拍板：清场后不再换道归队（原 AdjustFormationLane 会把玩家
                // 立刻搬回队形车道，看着像「打完敌人又往上走一步」）。保持击杀时的车道继续推图，
                // 下一波索敌时由 AdjustLaneTowardTarget 自然并回。
                if (rb != null)
                    rb.velocity = new Vector2(GetCombatMoveSpeed(), rb.velocity.y);
                isMoving = true;
            }
        }

        if (unitAnim != null)
            unitAnim.SetMove(isMoving, facingDir);
        if (BattleManager.Instance == null || !BattleManager.Instance.PortalWalkMode)
            ClampToScreen();
        ApplyLaneY(dt);
    }

    protected override void Die(bool isCritKill = false)
    {
        base.Die(isCritKill);
        if (BattleManager.Instance != null)
            BattleManager.Instance.OnHeroDead();
        else
            Debug.LogWarning("[Hero] Die: BattleManager 为空，跳过 OnHeroDead");
    }

    /// <summary>
    /// Hero不回对象池，死亡动画播完后直接隐藏。
    /// 【2026-10-24】复活守卫：等待复活选择期间死亡回收定时器到期，若玩家已复活（血量>0）
    /// 则不隐藏 —— 否则复活后本体被延迟回收藏掉。
    /// </summary>
    protected override void OnDeathRelease()
    {
        if (currentHp <= 0f)
            gameObject.SetActive(false);
    }
}