using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 怪物单位 partial —— 预警圈/砸地结算/技能通知/远程弹道（纯位移拆出，无逻辑改动）
public partial class Monster
{
    /// <summary>创建一个红圈：isProgress=true 为深色进度圈（初始缩放 0），false 为浅色范围圈（初始全尺寸）。</summary>
    static GameObject CreateTelegraphDisc(Vector3 center, float radius, bool isProgress, Color? tint = null)
    {
        var go = new GameObject(isProgress ? "SkillTelegraphProgress" : "SkillTelegraphRange");
        go.transform.position = center;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeCircleSprite();
        // 【2026-11-18 主人拍板】二阶段可传深血红；tint 只覆盖 RGB，alpha 仍用各自原值（不让圈变不透明）
        Color rgb = tint.HasValue ? tint.Value : new Color(0.9f, 0.07f, 0.06f, 1f);
        sr.color = new Color(rgb.r, rgb.g, rgb.b,
            isProgress ? GameConfig.TELEGRAPH_PROGRESS_ALPHA : GameConfig.TELEGRAPH_RANGE_ALPHA);
        // 【2026-10-19 主人拍板】红圈不挡玩家：地图(10) 之上、所有单位(15+) 之下。
        // 范围圈 11、进度圈 12、砸下波纹 13，三层依次叠，不互相抢。
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + (isProgress ? 2 : 1);
        float dia = Mathf.Max(1.2f, radius * 2f);
        go.transform.localScale = isProgress
            ? Vector3.zero
            : new Vector3(dia, dia * GameConfig.TELEGRAPH_DISC_Y_RATIO, 1f);
        return go;
    }

    /// <summary>一次建好双圈，返回满尺寸基准缩放（供进度圈逐帧放大）。tint 为 null 时用默认红。</summary>
    static Vector3 CreateTelegraphPair(Vector3 center, float radius, out GameObject rangeDisc, out GameObject progressDisc, Color? tint = null)
    {
        rangeDisc = CreateTelegraphDisc(center, radius, false, tint);
        progressDisc = CreateTelegraphDisc(center, radius, true, tint);
        float dia = Mathf.Max(1.2f, radius * 2f);
        return new Vector3(dia, dia * GameConfig.TELEGRAPH_DISC_Y_RATIO, 1f);
    }

    /// <summary>
    /// 【2026-11-26 主人拍板「预警要读秒」】预警进度进最后窗口时：双圈染醒目色 + 一次短震（幂等）。
    /// <para>两条预警路径（近战 Boss 攒槽圈 / 固定秒数协程）都调这里，标志在本单位内共享，
    /// 每次预警只染一次、震一次；建圈 / 收圈 / 对象池复用时由 <see cref="ResetTelegraphTerminal"/> 清零。</para>
    /// <para>只改 SpriteRenderer 的 RGB，alpha 保持各圈原值（范围圈 0.28 / 进度圈 0.85），
    /// 避免最后一下糊成实心盘挡住地面；不改预警时长 / 圆心 / 判定。</para>
    /// </summary>
    void TryFireTelegraphTerminal(float progress01, GameObject rangeDisc, GameObject progressDisc)
    {
        if (_telegraphTerminalFired) return;
        if (GameConfig.TELEGRAPH_TERMINAL_WINDOW_RATIO <= 0f) return;
        if (progress01 < 1f - GameConfig.TELEGRAPH_TERMINAL_WINDOW_RATIO) return;

        _telegraphTerminalFired = true;
        Color c = GameConfig.TELEGRAPH_TERMINAL_COLOR;
        // 范围圈
        var srRange = rangeDisc != null ? rangeDisc.GetComponent<SpriteRenderer>() : null;
        if (srRange != null)
        {
            Color a = srRange.color;
            srRange.color = new Color(c.r, c.g, c.b, a.a);
        }
        // 进度圈
        var srProg = progressDisc != null ? progressDisc.GetComponent<SpriteRenderer>() : null;
        if (srProg != null)
        {
            Color a = srProg.color;
            srProg.color = new Color(c.r, c.g, c.b, a.a);
        }
        CombatJuice.Shake(GameConfig.TELEGRAPH_TERMINAL_SHAKE_AMP, GameConfig.TELEGRAPH_TERMINAL_SHAKE_DUR);
    }

    /// <summary>新一轮预警开始前清掉临门一脚标志（建圈 / 收圈 / 复用统一走这里）。</summary>
    void ResetTelegraphTerminal() => _telegraphTerminalFired = false;

    static Sprite MakeCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = (x - c) / c;
            float dy = (y - c) / c;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = d <= 1f ? Mathf.Clamp01(1.15f - d) : 0f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        _circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        return _circleSprite;
    }

    /// <summary>预警砸下瞬间的一圈波纹：从中心快速外扩、渐隐（2026-10-16 主人要求「扩散效果」）。</summary>
    IEnumerator CoTelegraphBurst(Vector3 center, float dia)
    {
        var go = new GameObject("SkillTelegraphBurst");
        go.transform.position = center;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeRingSprite();
        sr.color = new Color(0.95f, 0.12f, 0.1f, 0.85f);
        // 【2026-11-09】三层依次叠：范围圈 11 / 进度圈 12 / 波纹 13，都在单位(15+) 之下
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + 3;
        const float dur = 0.35f;
        float t = 0f;
        while (t < dur && sr != null)
        {
            float k = Mathf.Clamp01(t / dur);
            float s = dia * (0.35f + 0.85f * k);
            go.transform.localScale = new Vector3(s, s * 0.35f, 1f);
            var c = sr.color;
            c.a = 0.85f * (1f - k);
            sr.color = c;
            t += Time.deltaTime;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    static Sprite MakeRingSprite()
    {
        if (_ringSprite != null) return _ringSprite;
        const int s = 96;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = (x - c) / c;
            float dy = (y - c) / c;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            // 环带中心 0.82、半宽 0.16，两侧软边（ppu=s → 贴图世界尺寸 1×1，scale=dia 即世界直径）
            float a = d <= 1f ? Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.16f) : 0f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        _ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        return _ringSprite;
    }

    void ExecuteActiveSkillNow(UnitBase primaryTarget, float damage, float radius, AttackVfxKit kit, Vector3? lockedCenter = null)
    {
        // 【2026-10-19 圆心锁定】预警技能（Boss/精英）传入红圈锁定点：伤害/VFX/弹道全部落在红圈位置，
        // 不再取目标「砸下瞬间」的当前位置 —— 预警期跑出圈即真躲开。瞬发技能不传参，保持旧行为。
        Vector3 hitPos = lockedCenter
            ?? (primaryTarget != null ? primaryTarget.GetHitPosition() : GetFirePosition());

        if (unitAnim != null)
            unitAnim.PlaySkillCast(kit, (_isBossUnit || _eliteWave) ? 1.15f : 1f);

        if (kit == AttackVfxKit.Bow || kit == AttackVfxKit.Orb)
        {
            StartCoroutine(CoRangedSkillProjectile(primaryTarget, damage, radius, kit, lockedCenter));
            return;
        }

        // 【2026-12-20 主人报「最后一击的伤害红光跑到人物前面」】技能爆发红光不挂怪物节点：
        // 怪物根带 ApplyUnitSorting 的 SortingGroup(order≈155)，VFX 挂进去会被组接管、
        // 连 SORT_VFX(50) 一起失效被抬到人物前面；改留世界根走 SORT_VFX(50)，稳定排在人物(155)之下，
        // 与红圈本体(11/12/13)同侧。落点用世界坐标 hitPos，不挂父级不影响位置。
        SkillRegistry.Instance?.PlaySkillVfx(_skillId, hitPos, false, GetVfxFacingDir(), null);
        // 右侧镜像技能释放通知：与玩家侧同一模板，x 取反（不翻 scale.x，文字不镜像）
        // 【2026-10-19 主人报白框】怪物技能 id 在玩家图标表里没图 → 白框；改传怪物自身 sprite 当图标
        SkillCastNotifyController.PushEnemySkill(_skillId, SkillNotifyName(), sr != null ? sr.sprite : null);
        // 【2026-11-18 主人拍板】近战 Boss 砸地才眩晕（可打断治疗读条）；远程弹道走上面的协程，不晕。
        ApplySkillDamage(damage, radius, primaryTarget, hitPos, _isBossUnit);
    }

    /// <summary>技能通知上的敌人名：副本专属名 → 模板怪物名 → 模板 id → 节点名。</summary>
    string SkillNotifyName()
    {
        // 【2026-11-09 主人拍板】金币/徽记本按槽位显专属名（宝箱怪/金宝箱/宝箱王等），
        // 修「金币副本宝箱怪放技能显示森野蘑菇」（原逻辑直读章节模板 config.monsterName）。
        string dungeonName = HudDisplayName();
        if (!string.IsNullOrEmpty(dungeonName)) return dungeonName;
        if (config != null)
        {
            if (!string.IsNullOrEmpty(config.monsterName)) return config.monsterName;
            if (!string.IsNullOrEmpty(config.id)) return config.id;
        }
        return name;
    }

    /// <summary>
    /// HUD 显示名（2026-11-09 主人拍板）：金币/徽记本返回 <see cref="ActivityDungeonDefs"/> 专属名，
    /// 其余模式回退模板怪物名（无 config / 无名时返回 null，调用方走自己的回退链）。
    /// 技能通知条（SkillNotifyName）与 Boss/精英血条名牌（BattleBossHpBar.UpdateAffixText）共用本出口。
    /// </summary>
    public string HudDisplayName()
    {
        var bm = BattleManager.Instance;
        if (bm != null)
        {
            string dn = ActivityDungeonDefs.DisplayName(bm.IsGoldDungeon, bm.IsBadgeDungeon, _isBossUnit, _eliteWave);
            if (!string.IsNullOrEmpty(dn)) return dn;
            // 【2026-11-12 主人拍板「都用正式名」】引导局精英贴图固定 Forest-07，模板却是随机抽的普通怪，
            // 血条/技能通知会显示成小怪名。这里按贴图编号回查表的正式名，不硬编码、不换数值与攻击风格。
            if (bm.IsTutorialRun && _eliteWave)
            {
                var rival = MonsterStatsTable.Get(1, GameConfig.TUTORIAL_ELITE_SPRITE_ID);
                if (rival != null && !string.IsNullOrEmpty(rival.monsterName)) return rival.monsterName;
            }
        }
        return config != null && !string.IsNullOrEmpty(config.monsterName) ? config.monsterName : null;
    }

    IEnumerator CoRangedSkillProjectile(
        UnitBase primaryTarget, float damage, float radius, AttackVfxKit kit, Vector3? lockedCenter = null)
    {
        float delay = GameConfig.RANGED_FIRE_RELEASE_DELAY;
        if (delay > 0.001f)
            yield return new WaitForSeconds(delay);
        if (this == null || isDead)
            yield break;

        // 【2026-10-19 圆心锁定】弹道飞向红圈锁定点并原地爆炸；瞬发（无锁定）保持旧行为。
        Vector3 firePos = GetFirePosition();
        Vector3 hitPos = lockedCenter ?? (primaryTarget != null && !primaryTarget.isDead
            ? primaryTarget.GetHitPosition() : firePos);
        GameObject impact = SkillRegistry.Instance?.GetSkillVfxPrefab(_skillId);
        Transform targetTf = primaryTarget != null ? primaryTarget.transform : null;
        if (BattleVFXSystem.Instance != null)
        {
            BattleVFXSystem.Instance.PlaySkillProjectile(
                VfxFaction.Enemy, firePos, hitPos, GetVfxFacingDir(), targetTf, kit,
                impact, SkillProjectileScale, SkillProjectileSpeedMul,
                () => ApplySkillDamage(damage, radius, primaryTarget, hitPos),
                caster: this);
        }
        else
            ApplySkillDamage(damage, radius, primaryTarget, hitPos);
    }

    /// <summary>
    /// 技能结算：AoE 圆心由调用方锁定 —— 预警技能（Boss/精英）= 红圈位置，跑出圈即躲开；
    /// 瞬发技能 = 出手瞬间目标点（2026-10-19 主人拍板「圆心锁定+统一红圈」）。
    /// </summary>
    void ApplySkillDamage(float damage, float radius, UnitBase primaryTarget, Vector3 center, bool stunOnHit = false)
    {
        if (this == null || isDead || !gameObject.activeInHierarchy) return;

        int vfxDir = GetVfxFacingDir();
        // 【2026-11-09 主人拍板】二维距离判定：Y 按扁椭圆视觉比例折算，
        // 上下跑出圈也能真躲开；判定与红圈演出同位（修「只判 X → 点上方照样挨打」）。
        float yr = Mathf.Max(0.01f, GameConfig.TELEGRAPH_DISC_Y_RATIO);
        float r2 = radius * radius;
        var allies = BattleManager.Instance?.allyUnits;
        if (allies != null && allies.Count > 0)
        {
            for (int i = 0; i < allies.Count; i++)
            {
                var u = allies[i];
                if (u == null || u.isDead) continue;
                float dx = u.transform.position.x - center.x;
                float dy = (u.transform.position.y - center.y) / yr;
                if (dx * dx + dy * dy > r2) continue;
                bool crit = Random.value < attr.GetAttr(AttrType.CritRate);
                // 【2026-10-24 主人拍板】与普攻统一暴击倍率（原硬编码 ×1.5 → attr.CritDamage=2.0）
                // 【2026-10-26 词缀怪】补传 source：词缀「暴击/吸血」靠 source 回溯怪物本体。
                u.TakeDamage(crit ? damage * DamageFormula.CritMultiplier(attr) : damage, crit, false, true, vfxDir, this);
                // 【2026-11-18 主人拍板】近战 Boss 砸地命中即眩晕（打断治疗读条）；只晕活着的我方。
                // 眩晕在 TakeDamage 之后施加：被砸死的单位不再晕；读条组件下一帧自检 IsStunned 即取消。
                if (stunOnHit && !u.isDead)
                    u.ApplyStun(GameConfig.BOSS_SLAM_STUN_SEC);
            }
            return;
        }
        if (primaryTarget != null && !primaryTarget.isDead)
        {
            float dx = primaryTarget.transform.position.x - center.x;
            float dy = (primaryTarget.transform.position.y - center.y) / yr;
            if (dx * dx + dy * dy > r2) return;
            primaryTarget.TakeDamage(damage, false, false, true, vfxDir, this);
        }
    }
}
