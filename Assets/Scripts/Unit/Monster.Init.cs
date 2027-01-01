using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// 怪物单位 partial —— 2026-10-17 由 Monster.cs 纯位移拆出（无逻辑改动）
// 职责：出生初始化（Init 数值/风格/索敌定稿）、贴图加载、锚点规范化、精英光环
public partial class Monster
{
    private int _spriteIndex;
    // 【2026-10-16 主人摆的 JY 节点】精英/Boss 脚下光环标识（Monstersmoban 预制体直接子节点）。
    // 缓存一次即可：Visual 进对象池时节点跟着走，不会销毁。
    Transform _eliteRing;

    void ApplyMonsterVisualScaleRules()
    {
        Transform visual = _visualRoot != null ? _visualRoot : transform;
        visual.localScale = Vector3.one;

        Transform monstersChild = transform.Find("Monsters");
        if (monstersChild != null)
        {
            var mp = monstersChild.localPosition;
            mp.z = 0f;
            monstersChild.localPosition = mp;
            // Monsters ?? scale ? ani ????? 1
            monstersChild.localScale = Vector3.one * GameConfig.MONSTER_CHILD_REF_SCALE;
        }
    }

    /// <summary>??/??????????????????LoadSprite ??????/summary>
    void NormalizeMonsterAnchorNodes()
    {
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(MoveRoot.lossyScale.y));
        float localY = 0.55f / rootAbs;
        float localFireX = -0.12f / rootAbs;
        ApplyAnchorPosition(transform.Find("beattack"), 0f, localY);
        ApplyAnchorPosition(transform.Find("fire"), localFireX, localY);
        Transform be = transform.Find("beattack");
        if (be != null)
        {
            hitPoint = be;
            // ???????????????????????????
            TryPlaceHitPointByOpaqueSprite(be);
            StartCoroutine(CalcHitPointCenter(be));
        }
        Transform fire = transform.Find("fire");
        if (fire != null)
        {
            firePoint = fire;
            StartCoroutine(CalcFirePointCenter(fire));
        }

        // 【2026-10-06 修 · 主人反馈「敌人的影子还是没有」】
        // 根因：预制体 Monstersmoban 里 shadow 节点的 m_LocalPosition.z = -16000，
        // 而战斗相机是正交、far clip plane = 1000 → 影子整个落在视锥外，**压根不渲染**。
        // 同一个预制体里 Monsters / fire / beattack 的 z 都已被本类归零（所以怪能看见），
        // 唯独 shadow 漏了。这里按同一套「归一化 z」口径把它拉回 0。
        // ⚠ 只改深度，主人摆的 x / y / 缩放 / 贴图 / 透明度一个都不动（铁律 2）。
        Transform shadow = FindFootShadowNode(transform);
        if (shadow != null)
        {
            Vector3 lp = shadow.localPosition;
            if (Mathf.Abs(lp.z) > 0.0001f)
            {
                shadow.localPosition = new Vector3(lp.x, lp.y, 0f);
                Debug.Log($"[Monster] 脚底阴影 z 归一化：{shadow.name} z {lp.z} → 0" +
                          $"（原值在正交相机远裁面 1000 之外，影子不会渲染）");
            }
        }
    }

    System.Collections.IEnumerator CalcFirePointCenter(Transform fireTransform)
    {
        yield return null;
        yield return null;
        if (fireTransform == null) yield break;

        // ?????????????????????????????????
        if (!TryGetBodyBounds(out Bounds body))
            yield break;

        Vector3 center = hitPoint != null ? hitPoint.position : GetBodyCenterWorld(body);
        float side = Mathf.Max(0.12f, body.size.x * 0.35f);
        bool toLeft = fireTransform.localPosition.x < 0f;
        fireTransform.position = new Vector3(center.x + (toLeft ? -side : side), center.y, transform.position.z);
        Vector3 lp = fireTransform.localPosition;
        fireTransform.localPosition = new Vector3(lp.x, lp.y, 0f);
    }

    static void ApplyAnchorPosition(Transform t, float x, float y)
    {
        if (t == null) return;
        if (t is RectTransform rt)
            rt.anchoredPosition3D = new Vector3(x, y, 0f);
        else
            t.localPosition = new Vector3(x, y, 0f);
    }

    /// <summary>
    /// 【2026-10-31 B2 落地】取当前该吃的大关号（1 起）。
    /// 只有主线正式关才吃大关爬坡；副本 / 裂隙 / 支线岛 / 竞技场一律返回 1（= ×1，零行为变化）。
    /// </summary>
    static int GrandIndexForStatScale()
    {
        if (BattleManager.Instance == null || !BattleManager.Instance.IsFormalMainRun) return 1;
        return ChapterManager.Instance != null ? ChapterManager.Instance.currentGrand : 1;
    }

    /// <summary>
    /// ?????
    /// </summary>
    /// <param name="scaleMultiplier">????????.0 / ??1.5 / Boss2.0</param>
    /// <param name="spriteIndexOverride">???????1-12?????????????????spriteIndex</param>
    public void Init(MonsterConfig template, int waveNum, int chapter = 1, float scaleMultiplier = 1f, int spriteIndexOverride = 0, string bountySkin = null)
    {
        _chapter = chapter;
        config = template;
        gameObject.name = "Visual";

        ResetForReuse();
        // 【2026-12-18 悬赏狂潮】ResetForReuse 会清掉悬赏皮肤字段，必须在 Reset 之后、LoadSprite 之前
        // 把本次客串皮肤（金币小怪/金币精英/金币boss）灌进去；普通刷怪该参数为 null，行为不变。
        BountySkinOverride = bountySkin;
        EnsureBodyRoot();
        MoveRoot.name = template.id;

        // ?? RectTransform?Visual ??????
        RectTransform rootRT = GetComponent<RectTransform>();
        if (rootRT != null)
        {
            Vector3 worldPos = MoveRoot.position;
            rootRT.anchorMin = new Vector2(0.5f, 0.5f);
            rootRT.anchorMax = new Vector2(0.5f, 0.5f);
            rootRT.pivot = new Vector2(0.5f, 0.5f);
            GameConfig.SetWorldPosition(MoveRoot, worldPos);
            transform.localPosition = Vector3.zero;
        }

        // ?????? Body?Visual ?? 1??????????????
        bool eliteWave = scaleMultiplier >= GameConfig.ELITE_SCALE_MULTIPLIER - 0.05f
                         && scaleMultiplier < GameConfig.BOSS_SCALE_MULTIPLIER - 0.05f;
        bool bossUnit = (template != null && template.isBoss) || scaleMultiplier >= GameConfig.BOSS_SCALE_MULTIPLIER - 0.05f;
        float rootScale = GameConfig.RollMonsterRootScale(eliteWave, bossUnit);
        // Boss 不参与本次缩小（主人 2026-09-26 拍板）：MONSTER_SMALL_SHRINK 已乘进 MONSTER_SCALE_MIN/MAX，
        // 这里对 Boss 除回去以恢复原尺寸；普通怪/精英仍保持 ×0.7（Normal : Elite = 1 : 1.3 不变）。
        if (bossUnit && !GameConfig.MONSTER_BOSS_APPLY_SMALL_SHRINK && GameConfig.MONSTER_SMALL_SHRINK > 0.0001f)
            rootScale /= GameConfig.MONSTER_SMALL_SHRINK;
        GameConfig.AttachToUnitRoot(MoveRoot);
        MoveRoot.localScale = Vector3.one * rootScale;
        ApplyMonsterVisualScaleRules();
        // ??????????????????????????????????offset??
        int effectiveSpriteIndex = spriteIndexOverride > 0 ? spriteIndexOverride : template.spriteIndex;
        _spriteIndex = effectiveSpriteIndex;
        LoadSprite(template, chapter, effectiveSpriteIndex, eliteWave, bossUnit);
        NormalizeMonsterAnchorNodes();

        // ??????????????????????
        if (template != null)
        {
            if (!string.IsNullOrEmpty(template.id))
                AdventureCodex.MarkMonsterSeen(template.id);
            // ?????? ??forest_4xx ??
            int mc = GameConfig.GetMonsterChapter(chapter);
            string guess = AdventureCodex.GuessAssetIdFromSprite(mc, effectiveSpriteIndex);
            if (!string.IsNullOrEmpty(guess))
                AdventureCodex.MarkMonsterSeen(guess);
        }

        // ????????Monsters/ani ?????attack/run/idle/dead??
        if (unitAnim != null)
        {
            unitAnim.EnableMonsterClipAnimator(sr);
            unitAnim.SetFlipXFacing(false);
            unitAnim.RecacheBaseScale();
            ApplyMonsterVisualScaleRules();
            unitAnim.StabilizeMonsterBodyTransform();
        }

        int monsterChapter = GameConfig.GetMonsterChapter(chapter);
        _attackStyle = MonsterAttackStyleTable.Get(monsterChapter, Mathf.Max(1, effectiveSpriteIndex));
        // 【2026-11-05】记下掷骰前的表风格：瞬移遁走按它判近战，不让魔法型近战 Boss 闪现（见 Monster.Skills.cs）。
        _baseAttackStyle = _attackStyle;
        _isBossUnit = bossUnit || effectiveSpriteIndex >= GameConfig.BOSS_SPRITE_START;
        _swingStyle = _attackStyle;

        // ??????????????????/????
        attr.ResetToBase();
        int guildLv = SaveSystem.Instance?.Data?.guildLevel ?? 0;
        // 2026-10-05 主人拍板：难度曲线「每章都上升、章内关卡也要上升」。
        // → 总倍率 = 章倍率 × 章内倍率，**唯一出口是 GameConfig.GetStatScale(章, 章内第几关)**，
        //   绝不在这里自己把两个数乘一遍（那是第二处口径，改表时会漏）。
        int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : 0;
        // 无限裂隙（2026-10-17）：强度只随绝对层数走（+7%/层，缓冲关 9 折），
        // 不用循环映射章的曲线 —— 映射章会 1→8 循环，直接套会出现「第 40 层比第 36 层弱」的跳水。
        bool endlessRift = BattleManager.Instance != null && BattleManager.Instance.IsEndlessRift;
        float statScale = endlessRift
            ? GameConfig.EndlessDifficultyMul(BattleManager.Instance.EndlessRiftStage)
            : GameConfig.GetStatScale(chapter, GrandIndexForStatScale(), stageIdx0);
        // 【2026-11-26 主人拍板「第一章难度还原、只稍微提高精英和 Boss，第二章再整体提高」】
        // 第一章主线正式关的「普通怪」走回 11-24 章内曲线（含旧关5墙 1.10），血/攻同时还原到
        // 「开局木剑剑盾 2 刀一只」；第一章精英/Boss 与第二章起所有怪继续吃现行 11-25 曲线
        // （峰谷更大 = 血略高，属于只稍微提高）。裂隙 / 副本 / 引导 / 支线岛一律不命中。
        if (!endlessRift && chapter == 1 && !eliteWave && !_isBossUnit
            && BattleManager.Instance != null && BattleManager.Instance.IsFormalMainRun)
            statScale = GameConfig.Chapter1LegacyStatScale(stageIdx0);
        float guildScale = 1f + GameConfig.GUILD_SCALE_PER * guildLv;
        float diffScale = BattleManager.Instance != null ? BattleManager.Instance.DifficultyStatScale : 1f;
        float scale = statScale * guildScale * diffScale;
        // 【2026-11-15 主人口径「小怪的属性也要增加」】裂隙普通小怪随绝对层数额外爬坡，
        // 配合「越往后普通怪越少」做少而精。只作用非精英非 BOSS 槽位（精英 4f / 大 BOSS 0.96f 锚点不叠）。
        // mobScale 只喂属性；掉金 / 经验两处仍用 scale，不连带放大经济产出。
        float endlessMobMul = endlessRift && !bossUnit && !eliteWave
            ? GameConfig.EndlessMobStatMul(BattleManager.Instance.EndlessRiftStage) : 1f;
        float mobScale = scale * endlessMobMul;
        // 【2026-11-02 主人拍板「无限裂隙血陡攻缓」】攻击侧单独一条线：血量吃满层数曲线（打不动 = 时间压力），
        // 攻击只吃 45%（EndlessAttackMul），避免深层一刀秒人。非裂隙 atkScale 恒等于 scale，行为零变化。
        float atkScale = endlessRift
            ? GameConfig.EndlessAttackMul(BattleManager.Instance.EndlessRiftStage) * guildScale * diffScale * endlessMobMul
            : scale;

        float baseHp = template != null && template.baseHp > 0 ? template.baseHp : GameConfig.MONSTER_NORMAL_HP;
        float baseAtk = template != null && template.baseAttack > 0 ? template.baseAttack : GameConfig.MONSTER_NORMAL_ATK;
        float baseDef = GameConfig.MONSTER_NORMAL_DEF;
        float atkInterval = GameConfig.MONSTER_NORMAL_ATK_INTERVAL;

        if (bossUnit)
        {
            if (template == null || template.baseHp < GameConfig.MONSTER_BOSS_HP * 0.5f)
                baseHp = GameConfig.MONSTER_BOSS_HP;
            if (template == null || template.baseAttack < GameConfig.MONSTER_BOSS_ATK * 0.5f)
                baseAtk = GameConfig.MONSTER_BOSS_ATK;
            baseDef = GameConfig.MONSTER_BOSS_DEF;
            atkInterval = GameConfig.MONSTER_BOSS_ATK_INTERVAL;
            // 【2026-11-26 主人拍板】第一章 Boss 出招间隔收回 1.6 秒（全局 1.0 频率翻 2.2 倍太狠）；
            // 第二章起与裂隙 / 副本 / 引导仍走全局 1.0，零影响。
            if (chapter == 1 && BattleManager.Instance != null && BattleManager.Instance.IsFormalMainRun)
                atkInterval = GameConfig.CH1_BOSS_ATK_INTERVAL;
        }
        else if (eliteWave)
        {
            // 精英不再写死常量：按本章普通怪平均基准推导，避免「精英比本章杂兵还脆」。
            // 表缺该章数据时回退旧常量（MONSTER_ELITE_HP / ATK）。
            float avgHp, avgAtk;
            if (MonsterStatsTable.TryGetChapterAverage(monsterChapter, out avgHp, out avgAtk) && avgHp > 0f)
            {
                baseHp = avgHp * GameConfig.ELITE_HP_FROM_CHAPTER_AVG;
                baseAtk = avgAtk * GameConfig.ELITE_ATK_FROM_CHAPTER_AVG;
            }
            else
            {
                baseHp = GameConfig.MONSTER_ELITE_HP;
                baseAtk = GameConfig.MONSTER_ELITE_ATK;
            }
            baseDef = GameConfig.MONSTER_ELITE_DEF;
            atkInterval = GameConfig.MONSTER_ELITE_ATK_INTERVAL;
            // 分档：关卡波次奇偶 → 血厚 / 血薄
            _eliteGlass = ((waveNum + monsterChapter) & 1) == 1;
            if (_eliteGlass)
            {
                baseHp *= GameConfig.ELITE_GLASS_HP_MUL;
                baseAtk *= GameConfig.ELITE_GLASS_ATK_MUL;
            }
            else
            {
                baseHp *= GameConfig.ELITE_TANK_HP_MUL;
                baseAtk *= GameConfig.ELITE_TANK_ATK_MUL;
            }
        }

        // 【2026-10-24 主人拍板「章末大Boss 独立档」】B1 后一章 = 一座大关 = 5 小关，
        // 【路线B】关10(stageIdx0=9)=大Boss 吃本档 BOSS_FINAL_STAT_MUL，关5(stageIdx0=4)=xiaoboss 不吃本档 —— 对应旧文 v4.1 的「第 5 关小 Boss ×0.6、第 10 关大 Boss（==9）不乘」
        // 里「不乘」分支当年已死（旧域里没有 ==9），大 Boss 曾被误吃 ×0.6。现改：正式关大 Boss 走
        // 独立档 GameConfig.BOSS_FINAL_STAT_MUL（默认 1.0 = 恢复满配）；无限裂隙不吃（自己两条线），
        // 金币本/徽记/支线岛/终章 stageIdx0 恒 0 不命中，行为不变。旧 MINI_BOSS_STAT_MUL 已随小 Boss 位退役删除。
        bool finalBossStage = bossUnit && !endlessRift
            && BattleManager.Instance != null && BattleManager.Instance.IsFormalMainRun
            && ActProgressionDefs.BossKindOfStage(stageIdx0) == 2;   // 路线B：关10(stageIdx0=9)大Boss档
        float bossStatMul = finalBossStage ? GameConfig.BOSS_FINAL_STAT_MUL : 1f;
        // 【2026-11-23 主人拍板】章末大 Boss 只加血、不动攻：新增独立乘区，避免复用 bossStatMul 把攻击一起抬。
        // 判定与 bossStatMul 同源（finalBossStage 已含 IsFormalMainRun + BossKindOfStage==2），副本/裂隙/小 Boss 恒 1。
        float bossFinalHpMul = finalBossStage ? GameConfig.BOSS_FINAL_HP_MUL : 1f;
        baseHp *= bossStatMul * bossFinalHpMul;
        baseAtk *= bossStatMul;

        float waveMul = 1f + waveNum * 0.05f;
        float ttkMul;
        if (endlessRift)
        {
            ttkMul = GameConfig.EndlessDifficultyMul(BattleManager.Instance.EndlessRiftStage);
            // 【2026-10-19 主人拍板】大 BOSS（10 的倍数层）在小 BOSS 基础上再叠一档血量系数
            if (bossUnit && GameConfig.IsEndlessBigBossStage(BattleManager.Instance.EndlessRiftStage))
                ttkMul *= GameConfig.ENDLESS_BIGBOSS_HP_MUL;
        }
        else if (bossUnit || eliteWave)
            ttkMul = WeaponCombatTable.EliteBossHpMul(monsterChapter, GrandIndexForStatScale(), bossUnit, stageIdx0);
        else
            ttkMul = GameConfig.GetStatScale(chapter, stageIdx0);
        // ?????? chapterScale????Boss ??TTK ????????
        float hpScale = (bossUnit || eliteWave) ? (guildScale * diffScale * ttkMul) : (mobScale);
        // 【2026-10-22 主人拍板「无限裂隙先排除了 分成两条线」】血量分两条线：
        // 主线吃全局砍半（MONSTER_HP_GLOBAL_MUL=0.5）；无尽裂隙不吃全局砍半，
        // 强度只随层数走（EndlessDifficultyMul）。
        // 【2026-11-23 主人拍板「引导和正式关卡数值一致」，覆盖 10-23「引导的不要动」】
        // 引导普通小怪走正式关同一套乘区，只是不吃这记全局砍半 ⇒ 最终血 = 正式关同型怪 ×2，
        // 这就是 11-23「引导怪血量×2、打起来更费劲」的实现点，不要再在别处另加血量倍率。
        // 精英 / Boss 槽位仍按 10-16 那批拍板的表档演出血量（WavePlanner.ApplyTutorialMonsterTuning），
        // 攻击侧也保持原值（见下方 tutorialKeepOriginal），「打不完 → 撤离」整段不受影响。
        bool isTutorialRun = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        // 引导局里只有精英/Boss 保留削弱批次之前的原始攻防；普通小怪与正式关同曲线。
        bool tutorialKeepOriginal = isTutorialRun && (eliteWave || _isBossUnit);
        // 【2026-11-22 自检收口】玩法身份只判一次：下方词缀池(414) 与后期加强(376) 共用本变量，
        // 杜绝两处各读一次 IsFormalMainRun 将来判据漂移。
        bool formalMainRun = BattleManager.Instance != null && BattleManager.Instance.IsFormalMainRun;
        // 【2026-11-22 新增】动态难度唯一出口：整体+10% / 失败3次放水 / 过关橡皮筋 / 强武器送暖
        // 全部由 AdaptiveDifficulty.GetScale 合成（内部自行取关卡上下文），三处最终 attr 写入统一乘它。
        // 引导局恒 1、竞技场不走本生成链，均零影响。
        float adaptiveScale = AdaptiveDifficulty.GetScale();
        // 【2026-12-27 主人「不要只是改数 把关卡按这个数的难度对齐」】关卡难度对齐系数：
        // 与 EnemyPowerCalc 同一套换算模型，把本关全部怪物血/攻统一 ×s，使真实战力 = 对外显示的整十整百 EnemyPower；
        // 引导 / 竞技场 / 未覆盖模式恒 1；只缩放血与攻，不动防御、攻速与其它乘区。
        float stageAlignScale = EnemyPowerCalc.StageAlignScaleForBattle(BattleManager.Instance, stageIdx0);
        float hpGlobalMul = endlessRift || isTutorialRun ? 1f : GameConfig.MONSTER_HP_GLOBAL_MUL;
        // 【2026-11-25 主人拍板】普通小怪按章血量补偿（第1~8章 4.0/3.0/3.2/2.0/1.5/1.2/1.1/1.0）：
        // 只乘普通怪 —— 精英/Boss 血量另走 chapterFirstHpRule + 专属系数，不在这里叠加（注释与代码对齐）。
        // 引导 / 裂隙 / 副本 / 支线岛全部 ×1，零影响。
        if (formalMainRun && !endlessRift && !isTutorialRun && !eliteWave && !bossUnit)
            hpGlobalMul *= GameConfig.EarlyChapterHpCurveMul(chapter, stageIdx0);
        // 【2026-11-05 主人拍板】1-5 及其后所有 Boss：攻击 -40%、血量 x2（真源 GameConfig.BOSS_*_MUL）。
        // 放在最终写 attr 处，物理 / 魔法两条攻击线都吃到；非 Boss 恒 x1。
        // 【2026-10-23 主人拍板「引导的不要动」】引导局 Boss 也不吃本批倍率，保持原数值。
        float bossHpMul = bossUnit && !isTutorialRun ? GameConfig.BOSS_HP_MUL : 1f;
        float bossAtkMul = bossUnit && !isTutorialRun ? GameConfig.BOSS_ATTACK_MUL : 1f;
        // 【2026-11-11】MaxHp 的写入下移到法系/物理判定之后（见下方 _isMagicType 赋值之后），
        // 因为精英/Boss 血量倍数要按 isMagicType 分档，且判定只能掷一次骰、不能重算。
        // ⚠【2026-10-12 整段删除·主人「把关卡的怪物数量回复正常」】
        // 这里原本是流程测试开关 `GameConfig.TEST_BOSS_HP`（Boss 压成 1 滴血，一击通关好验证流程）。
        // 它和 stage_spawn.csv 的「TEST 每关 1 只怪 1 波」是同一批 2026-09-23 测试数据，
        // 主人拍板还原正式数值 → 常量连同这一处唯一调用点一起删掉，不留开关。
        // 之后 Boss 血量照常走上面的 `baseHp × hpScale × waveMul × MONSTER_HP_GLOBAL_MUL`。
        // Boss 原先只有血量 TTK 加成，攻击没有 —— 补上，否则后期 Boss 打人比自家远程杂兵还轻
        float atkTtkMul = bossUnit ? GameConfig.BOSS_TTK_ATK_MUL : 1f;
        // 2026-09-26 主人拍板：怪物只分物理 / 魔法，攻击与防御二选一、不混搭。
        // 魔法型 → 物攻/物防置 0，攻击与防御全部走 MagicAttack / MagicDefense；
        // 物理型 → 魔攻/魔防置 0，只走 Attack / Defense。
        // 【2026-11-16 主人拍板「就按数据表的设定来，不要那个随机远程近战的设定了」】
        // 掷骰整体停用：精英/Boss 与普通小怪同一条判定 —— 魔法型 = 表里 style 就是法师(Ranged)；
        // Melee 纯近战、Bow 物理远程，两者恒物理。stage_spawn 与单怪级的 magicChance 不再参与判定
        // （两列保留、数据不删；以后要恢复随机只需改 MonsterAttackTypeResolver 一处）。
        // ⚠ 下面两个变量另有多处消费（关卡类型判定、章级攻击减免都在用），与技能判定无关，别一起删。
        int gChapter = BattleManager.Instance != null ? BattleManager.Instance.CurrentChapter : monsterChapter;
        StageType gStageType = BattleManager.Instance != null && BattleManager.Instance.currentStage != null
            ? BattleManager.Instance.currentStage.type : StageType.Normal;
        bool isMagicType = MonsterAttackTypeResolver.IsMagicMonster(
            monsterChapter, Mathf.Max(1, effectiveSpriteIndex));
        _isMagicType = isMagicType;

        // 【2026-11-11 主人拍板】精英 / Boss 血量 = 本章第 1 只小怪 baseHp × 类型/角色倍数：
        //   精英 法系 ×10 / 物理 ×15；Boss 法系 ×12 / 物理 ×18（11-11 主人拍板：8 章物理/法系 Boss 统一降 40%）。
        //   章基准 = monster_stats 该章 spriteIndex=1 的普通怪（ch1 26.7 / ch2 30.0 / ch3 35.3 …），
        //   按当前素材章 monsterChapter 取；法系/物理 = 上面 isMagicType（2026-11-16 起只认表内 style=Ranged，不再掷骰）。
        //   作用域：活动副本 + 主线正式关 + 支线岛；无限裂隙 / 竞技场 / 终章 / 引导沿用旧链路。
        //   主人拍板「继续叠现有倍率链」→ 基准×倍数后仍乘 hpScale / waveMul / hpGlobalMul / bossHpMul，
        //   并补回 bossStatMul（章末大 Boss 独立档）。11-10 的「活动副本 ×3」由本口径取代，不再叠加。
        bool chapterFirstHpRule = (eliteWave || bossUnit)
            && BattleManager.Instance != null
            && (BattleManager.Instance.IsActivityDungeon || BattleManager.Instance.IsFormalMainRun || BattleManager.Instance.IsSideIsland);
        if (chapterFirstHpRule)
        {
            var firstMob = MonsterStatsTable.Get(monsterChapter, 1);
            if (firstMob == null || firstMob.isBoss)
            {
                Debug.LogError($"[Monster] 第 {monsterChapter} 章取不到 spriteIndex=1 的普通怪血量基准，精英/Boss 血量沿用旧链路（不套新倍数）");
            }
            else
            {
                const float EliteMagicHpMul = 10f;
                const float ElitePhysicalHpMul = 15f;
                const float BossMagicHpMul = 12f;
                const float BossPhysicalHpMul = 18f;
                float roleMul = bossUnit
                    ? (isMagicType ? BossMagicHpMul : BossPhysicalHpMul)
                    : (isMagicType ? EliteMagicHpMul : ElitePhysicalHpMul);
                baseHp = firstMob.baseHp * roleMul * bossStatMul * bossFinalHpMul;
            }
        }
        // 【2026-11-14 主人拍板「属性分维度爬坡 + 数个小高潮，不要一马平川」】正式主线关逐关属性轮动
        // 偏差层（真源 GameConfig.GetStageStatDev*，叠在既有 章×座×节 曲线上）：
        //   血 = 奇数关 +6%；攻 = 精英关 +10% / Boss 关 +8%（两个小高潮，其余关回落）；防 = 精英 +5% / Boss +6%。
        // 门槛 IsFormalMainRun：裂隙 / 副本 / 支线岛 / 引导一律 1，不吃（只影响主线体感）。
        // 精英/Boss 本体吃攻/防偏差（与既有 statScale 同语义）；血偏差只吃普通怪
        // （精英/Boss 血量走 chapterFirstHpRule 独立链，不与本层叠加）。
        bool stageDevOn = BattleManager.Instance != null && BattleManager.Instance.IsFormalMainRun;
        bool devEliteStage = stageDevOn && gStageType == StageType.Elite;
        bool devFinalStage = stageDevOn && BattleManager.Instance != null
            && ActProgressionDefs.BossKindOfStage(stageIdx0) == 2;   // 路线B：关10大Boss吃攻/防偏差
        float devHp = stageDevOn && !bossUnit && !eliteWave
            ? GameConfig.GetStageStatDevHp(stageIdx0) : 1f;
        float devAtk = stageDevOn ? GameConfig.GetStageStatDevAtk(devEliteStage, devFinalStage) : 1f;
        // 【2026-11-18 主人拍板「尽量血少攻高，这样玩家才有就差一点的感觉，只是运气不好、再多打一下就能过」】
        // 第一章关 10 大 Boss 专属攻加成：只乘攻击（devAtk 只进下方 Attack / MagicAttack 两处写入），
        // 血量侧 devHp 对 Boss 恒 1、血走 chapterFirstHpRule 独立链，故血完全不受本系数影响。
        // devFinalStage 已含 IsFormalMainRun + BossKindOfStage(stageIdx0)==2，副本/裂隙/支线/竞技场零影响。
        if (devFinalStage && bossUnit && gChapter == 1)
            devAtk *= GameConfig.CH1_FINAL_BOSS_ATK_DEV;
        float devDef = stageDevOn ? GameConfig.GetStageStatDevDef(devEliteStage, devFinalStage) : 1f;
        // 【2026-11-18 主人拍板「尽量血少攻高」】第一章关10大Boss专属血量系数（只降血，不动攻）。
        // 判定与上方攻系数同源（devFinalStage 已含 IsFormalMainRun + BossKindOfStage(stageIdx0)==2）。
        float ch1FinalBossHpMul = devFinalStage && bossUnit && gChapter == 1
            ? GameConfig.CH1_FINAL_BOSS_HP_MUL : 1f;

        // 【2026-11-22 主人拍板】1章3关起后期加强：精英/Boss(含10号小BOSS) 血×2 攻×1.5，其余小怪血攻×1.3。
        // 判据与倍率唯一真源 GameConfig.LateGameBuffActive / LATE_*_MUL；isTutorialRun 在上方 288 行已取。
        // 怪类判据与下方挂词缀同源：eliteWave(138) / _isBossUnit(180，含 spriteIndex>=10 的小BOSS)。
        bool lateGameBuff = GameConfig.LateGameBuffActive(
            chapter, stageIdx0, isTutorialRun, endlessRift, formalMainRun);
        bool lateEliteOrBoss = eliteWave || _isBossUnit;
        // 【2026-11-24 主人拍板】主线精英/Boss 的后期系数改按章递增（第1章无台阶 → 第8章 2.05）；
        // 裂隙 / 副本 / 支线岛 / 竞技场仍走常量 LATE_ELITE_BOSS_HP_MUL=2，行为零变化。
        float lateHpMul = !lateGameBuff ? 1f
            : (lateEliteOrBoss
                ? (formalMainRun ? GameConfig.LateEliteBossHpMulForChapter(chapter, _isBossUnit, stageIdx0) : GameConfig.LATE_ELITE_BOSS_HP_MUL)
                : GameConfig.LATE_MOB_HP_MUL);
        float lateAtkMul = !lateGameBuff ? 1f
            : (lateEliteOrBoss ? GameConfig.LATE_ELITE_BOSS_ATK_MUL
                               : (formalMainRun ? GameConfig.LateMobAtkMulForChapter(chapter) : GameConfig.LATE_MOB_ATK_MUL));

        // 【2026-11-15】裂隙精英血量加倍：裂隙不走 chapterFirstHpRule 的大血量档，单独补一档。
        // 只判裂隙 + 精英槽位，Boss / 小怪 / 其它玩法一律 ×1，行为零变化。
        float endlessEliteHpMul = endlessRift && eliteWave ? GameConfig.ENDLESS_ELITE_HP_MUL : 1f;
        // 【2026-11-23 主人拍板】仅第1章第3关精英降血 1/3（×2/3）；不动全局 LATE_ELITE_BOSS_HP_MUL。
        // formalMainRun 门禁排除副本/裂隙/支线/竞技场；eliteWave 自身已排除 Boss；其它关/小怪一律 ×1。
        // 【2026-11-24 主人拍板】上面的按章曲线已把第 1 章压到 1.0（1-3 不再有 ×2 台阶），
        // 11-23 的 ×2/3 补丁若继续生效，1-3 精英会比 1-2 还薄，故停用（恒 1）。
        // 变量保留：要恢复旧手感把 1f 改回 (2f / 3f)。
        float stage3EliteHpMul = 1f;
        // 【2026-11-15 口径】词条判定前移：索敌按「这只怪有没有词条」分流，真源 = monster_stats.affix 列。
        // 表定词条怪 / 精英 / Boss 都会挂上词缀（下方挂词缀与这里共用同一份解析结果，不写第二份判定）；
        // 精英与 Boss 走 RollAndAttach 恒会掷到至少 1 个词缀，其余普通小怪不挂。
        var tableAffixes = MonsterAffixDefs.ParseAffixList(template != null ? template.tableAffix : null);
        // 【2026-11-15 主人口径「让裂隙也刷表定词条怪」】主线正式关与无限裂隙都挂表定词缀；
        // 引导 / 活动副本 / 支线岛 / 竞技场仍不挂（它们没有词条怪配额池，护住原有体验）。
        bool affixRunAllowed = formalMainRun || endlessRift;
        bool hasFixedAffix = !(_isBossUnit || eliteWave) && tableAffixes.Count > 0 && affixRunAllowed;
        bool hasAffix = hasFixedAffix || _isBossUnit || eliteWave;
        // 【2026-11-30 主人拍板】词条怪 / 精英 / Boss（含 10 号小 Boss）强化：血量 ×2、攻击 ×1.5。
        // 判据直接复用上面的 hasAffix（与挂词缀同源，不写第二份判定），与下方 plainMobHalve 互为补集；
        // 引导关不参与（沿用同日「除引导关外」口径）。真源 = GameConfig.AFFIX_ELITE_BOSS_HP_MUL / _ATK_MUL。
        bool affixEliteBossBuff = hasAffix && !isTutorialRun;
        float affixEliteBossHpMul = affixEliteBossBuff ? GameConfig.AFFIX_ELITE_BOSS_HP_MUL : 1f;
        float affixEliteBossAtkMul = affixEliteBossBuff ? GameConfig.AFFIX_ELITE_BOSS_ATK_MUL : 1f;
        // 【2026-11-30 主人拍板】非引导关「无词条普通怪」血量减半；词条怪 / 精英 / Boss（含小 Boss）/ 引导关恒 1。
        // 真源 = GameConfig.NON_TUTORIAL_PLAIN_MOB_HP_MUL；只接在唯一 MaxHp 写入点，不动既有乘区链。
        bool plainMobHalve = !isTutorialRun && !eliteWave && !_isBossUnit && !hasFixedAffix;
        float plainMobHpMul = plainMobHalve ? GameConfig.NON_TUTORIAL_PLAIN_MOB_HP_MUL : 1f;
        // 【2026-12-29 主人「要的是玩的感觉，不是光 UI」】主线正式关的无词缀普通怪按「耐久档」分层：
        // 真源 = mob_durability.csv（hpRatio 相对本章 1 号标准怪 baseHp）；
        // 脆皮 = 一下死、耐打 = 2~3 刀；词缀怪 / 精英 / Boss / 引导关 / 裂隙等其它玩法恒 1（沿用原倍率链）。
        // 只改 MaxHp，不动攻防 / 掉落 / 经验；EnemyPowerCalc.ComputeNormalUnit 同式同步，战力/门禁与实战一致。
        float durabilityMul = 1f;
        if (plainMobHalve && formalMainRun && MobDurabilityTable.TryGetRatio(effectiveSpriteIndex, out float durabilityRatio))
        {
            var stdMob = MonsterStatsTable.Get(monsterChapter, 1);
            float stdHp = stdMob != null && stdMob.baseHp > 0.01f ? stdMob.baseHp : baseHp;
            if (stdHp > 0.01f && baseHp > 0.01f)
                durabilityMul = stdHp * durabilityRatio / baseHp;
        }
        // 【2026-12-31 主人拍板·第一章整体降血/降攻】只对主线正式关第 1 章生效（引导/裂隙/副本/支线/竞技场恒 1）；
        // 攻击仍吃 0.80；血量 2027-01-01 由 0.55 改 1.4（主人报怪太简单），大 Boss 不再排除（见 GameConfig 注释）。
        // 真源 = GameConfig.CH1_HP_MUL / CH1_ATK_MUL；EnemyPowerCalc 三处同源调用。
        // 【2026-12-31 自检修正】引导局 Mode 也是 Normal（IsFormalMainRun 为真），必须显式排除 isTutorialRun，
        // 否则引导关怪物也吃 ×0.55 血 / ×0.80 攻（与 GameConfig 注释「引导关一律 1f」不符）。
        // 【2027-01-01】取消「关 10 大 Boss 排除」：CH1_HP_MUL 由降血改抬血后，大 Boss 吃同倍率才不会比小 Boss 薄。
        bool ch1FormalMain = formalMainRun && !isTutorialRun;
        float ch1HpMul = GameConfig.ChapterHpMul(gChapter, ch1FormalMain);
        float ch1AtkMul = GameConfig.ChapterStatAtkMul(gChapter, ch1FormalMain);
        attr.SetAttr(AttrType.MaxHp, baseHp * hpScale * waveMul * hpGlobalMul * bossHpMul * devHp * endlessEliteHpMul * ch1FinalBossHpMul * lateHpMul * stage3EliteHpMul * adaptiveScale * plainMobHpMul * durabilityMul * affixEliteBossHpMul * stageAlignScale * ch1HpMul);
        // 【2026-10-25 主人拍板「断崖调缓 不要让玩家察觉」】按章攻击减免改 8 章缓坡表
        //（0.35/0.36/0.40/0.42/0.45/0.52/0.62/0.75，旧三档阶梯 0.35/0.6/0.8 废除——
        // 原第2→第5章入口跳档是全曲线唯一断崖）。真源 = GameConfig.ChapterAtkMul(chapter)；
        // 只压攻击/魔攻，血防不动；无尽裂隙不参与（强度只随层数走）。
        // 【2026-11-23 主人拍板「引导和正式关卡数值一致」】引导普通小怪与正式关同吃章级减免；
        // 只有引导局里的精英 / Boss 槽位保留 10-23 的原始攻击（压轴「打不完 → 撤离」靠它撑住压力）。
        // 【2026-11-26 主人拍板】第一章按怪类分流：普通怪 0.35（还原）/ 精英与 Boss 0.45（小幅提高）；
        // 第二章起仍走原表（11-25 的高难度），详见 GameConfig.ChapterAtkMul(chapter, eliteOrBoss)。
        float earlyAtkMul = !endlessRift && !tutorialKeepOriginal
            ? GameConfig.ChapterAtkMul(gChapter, eliteWave || _isBossUnit) : 1f;
        // 魔法型强制改法球弹道(Ranged)→视觉与伤害类型(魔法)一致；物理型保持表内 style。
        // 普通小怪的魔法型本就等于「表里是法师」，这里赋值与表内原值一致；
        // 只有精英/Boss 掷骰命中魔法时，这里才会真的把 Melee/Bow 改成法球。
        if (isMagicType)
            _attackStyle = MonsterAttackStyle.Ranged;
        // 远程（弓/法球）攻击力倍率（真源 = GameConfig.MONSTER_RANGED_ATK_MUL，唯一出口）。
        // 【2026-10-22 主人拍板「攻击再减50%」后该值 0.675：远程不再上浮、比近战低一截。Boss 不吃。】
        // 放在 style 定稿之后、写 attr 之前，魔法型（已强制 Ranged）也一起吃到。
        // 【2026-11-23 主人拍板「引导和正式关卡数值一致」】引导普通远程怪同吃这记削减；
        // 引导精英 / Boss 槽位保留原值（同 earlyAtkMul 的 tutorialKeepOriginal 判据）。
        if (!_isBossUnit && !tutorialKeepOriginal && MonsterAttackStyleTable.IsRanged(_attackStyle))
            baseAtk *= GameConfig.MONSTER_RANGED_ATK_MUL;
        // 【2026-11-15 口径】style 已定稿（含魔法型强制 Ranged），此处抽索敌策略：
        // 无词条的普通小怪恒按范围（谁近打谁）；只有带词条的怪才可能抽到「先打脆皮 / 挑血少的」。
        _targetingPolicy = MonsterTargeting.RollPolicy(MonsterAttackStyleTable.IsRanged(_attackStyle), hasAffix);
        if (_isBossUnit)
        {
            _bossTargetShiftCd = GameConfig.BOSS_TARGET_SHIFT_INTERVAL;
            _lastBossMarkTarget = null;   // 怪体复用/重开时清掉上一局的标记目标
        }
        if (isMagicType)
        {
            attr.SetAttr(AttrType.Attack, 0f);
            attr.SetAttr(AttrType.Defense, 0f);
            // 魔法侧数值：配表(MonsterConfig.baseMagicAttack/Defense)给了就用，没给则等比沿用本单位的 baseAttack / baseDef。
            float baseMagAtk = (template != null && template.baseMagicAttack > 0f)
                ? template.baseMagicAttack
                : baseAtk * GameConfig.MONSTER_MAGIC_ATK_RATIO;
            float baseMagDef = (template != null && template.baseMagicDefense > 0f)
                ? template.baseMagicDefense
                : baseDef * GameConfig.MONSTER_MAGIC_DEF_RATIO;
            attr.SetAttr(AttrType.MagicAttack, baseMagAtk * atkScale * waveMul * GameConfig.MONSTER_DAMAGE_MULTIPLIER * atkTtkMul * earlyAtkMul * bossAtkMul * devAtk * lateAtkMul * adaptiveScale * affixEliteBossAtkMul * stageAlignScale * ch1AtkMul);
            // 【2026-12-30 主人拍板「敌方难度整体降30%，包括攻击防御」】防御/魔防同吃整体旋钮（与血/攻同幅）
            attr.SetAttr(AttrType.MagicDefense, baseMagDef * mobScale * devDef * GameConfig.MONSTER_OVERALL_STAT_MUL * ch1AtkMul);
        }
        else
        {
            attr.SetAttr(AttrType.Attack, baseAtk * atkScale * waveMul * GameConfig.MONSTER_DAMAGE_MULTIPLIER * atkTtkMul * earlyAtkMul * bossAtkMul * devAtk * lateAtkMul * adaptiveScale * affixEliteBossAtkMul * stageAlignScale * ch1AtkMul);
            attr.SetAttr(AttrType.Defense, baseDef * mobScale * devDef * GameConfig.MONSTER_OVERALL_STAT_MUL * ch1AtkMul);
            attr.SetAttr(AttrType.MagicAttack, 0f);
            attr.SetAttr(AttrType.MagicDefense, 0f);
        }
        float atkSpeedMul = GameConfig.MONSTER_ATK_SPEED_MUL;
        if (BattleManager.Instance != null)
            atkSpeedMul *= BattleManager.Instance.runMonsterAtkSpeedMul;
        if (template != null && template.baseAttackSpeed > 0.01f)
            atkSpeedMul *= template.baseAttackSpeed;
        attr.SetAttr(AttrType.AttackSpeed,
            (1f / Mathf.Max(0.2f, atkInterval)) * atkSpeedMul);
        // ??????????40%?????0.6??
        if (!_isBossUnit && MonsterAttackStyleTable.IsRanged(_attackStyle))
        {
            attr.SetAttr(AttrType.AttackSpeed,
                attr.GetAttr(AttrType.AttackSpeed) / 0.6f);
        }
        // 怪物移速统一由表驱动（非 Boss 与 Boss 同一逻辑）。
        // 表 moveSpeed 为「世界前」相对值，需乘 MONSTER_MOVE_SPEED_TO_WORLD 转世界单位；
        // monster_stats 已全体减半(2.2→1.1)，1.1 × 0.3142 = 0.3456 世界单位。
        // 注：原 Boss 走 Mathf.Min(表值, DEFAULT×1.5) 会被钳回 1.0368；减半后表值远低于该上限，
        // 若保留上限会把减半后的速度又钳高，故这里不再设上限。
        // 【2026-11-16 主人拍板】精英不吃 0.8 全局降速（普通怪/Boss 照旧）：eliteWave 取 1f，恢复表值全速。
        float moveSpd = ((template != null && template.baseMoveSpeed > 0.01f)
            ? template.baseMoveSpeed * GameConfig.MONSTER_MOVE_SPEED_TO_WORLD
            : GameConfig.MONSTER_DEFAULT_MOVE_SPEED)
            * (eliteWave ? 1f : GameConfig.MONSTER_GLOBAL_MOVE_SPEED_MUL);
        // 【2026-12-20 主人「整体战斗节奏加快 50%」】怪物移速统一 ×BATTLE_PACE_MUL（入场走速同吃 attr 值）。
        moveSpd *= GameConfig.BATTLE_PACE_MUL;
        float atkRange;
        if (_isBossUnit)
        {
            atkRange = AttackRangeTable.GetMonsterWorld(MonsterAttackStyle.Ranged);
        }
        else
        {
            atkRange = AttackRangeTable.GetMonsterWorld(_attackStyle);
            // 【2026-11-13 主人拍板】远程普通小怪（非精英波 / 非 Boss）攻击距离减 20%；Boss、精英波保持原值。
            if (!eliteWave && MonsterAttackStyleTable.IsRanged(_attackStyle))
                atkRange *= GameConfig.MONSTER_NORMAL_RANGED_RANGE_MUL;
        }
        attr.SetAttr(AttrType.MoveSpeed, moveSpd);
        // 2026-10-26 主人拍板：Boss 自带 10% 闪避、精英 5%（普攻十次约闪半次到一次，添堵不致命）；
        // 普通小怪不加（「不要全家」）。闪避只吃玩家普攻、技能必中；
        // AttrSystem 侧软顶 60% 不影响这两个值。
        if (_isBossUnit)
            attr.SetAttr(AttrType.Dodge, 0.10f);
        else if (eliteWave)
            attr.SetAttr(AttrType.Dodge, 0.05f);
        // 非 Boss：移速小幅岔开，减轻同相位叠走
        if (!_isBossUnit)
        {
            float jitter = Random.Range(0.88f, 1.12f);
            attr.SetAttr(AttrType.MoveSpeed, moveSpd * jitter);
        }
        attr.SetAttr(AttrType.AttackRange, atkRange);
        attr.SetAttr(AttrType.CritRate, 0.05f);

        // 引导关怪物也走正式数值，不再开局 +25% 血 / 减攻速。

        currentHp = attr.GetAttr(AttrType.MaxHp);
        if (currentHp <= 0f)
            currentHp = Mathf.Max(1f, GameConfig.MONSTER_NORMAL_HP);
        isAlly = false; // ??????????
        float goldMul = BattleManager.Instance != null ? BattleManager.Instance.DifficultyGoldMul : 1f;
        // 2026-09-29：正式关的金币改成「每关固定额度」（见 StageGoldDefs），击杀不再掉金，
        // 所以这里乘一个全局倍率（默认 0）。**金币副本是专门刷金的模式，不受影响**，仍按击杀掉金 ×2。
        float killGoldMul = StageGoldDefs.MONSTER_KILL_GOLD_MUL;
        bool goldDungeon = BattleManager.Instance != null && BattleManager.Instance.IsGoldDungeon;
        if (goldDungeon)
        {
            goldMul *= 2f;
            killGoldMul = 1f;
        }
        goldDrop = Mathf.FloorToInt((template != null ? template.baseGoldDrop : 5) * (1 + waveNum * 0.1f) * scale * goldMul * killGoldMul);
        expDrop = Mathf.FloorToInt((template != null ? template.expDrop : 3) * (1 + waveNum * 0.1f) * scale);

        // ??????????????
        facingDir = -1;
        ApplyFacing(-1);

        // 血条挂在 MonsterBody（与 Visual 平级），运行时生成，避免镜像翻转
        EnsureWorldHealthBar();
        StartCoroutine(RefreshHpBarLayoutAfterSpriteReady(rootScale));

        // ??????
        ApplySortingLayer();
        RemovePhysicsCollider();

        // ?? HPBar ???????????
        SetupHPBarSorting();

        _eliteWave = eliteWave;
        if (!eliteWave) _eliteGlass = false;
        _bossPhase2Started = false;

        // V6 词缀：属性全部按表算完之后再叠乘子，避免被后续赋值覆盖。
        // 【2026-10-26 词缀怪】monster_stats.affix 列：普通小怪挂表定词缀。
        // 【2026-11-15】适用范围由「仅正式主线关」放宽到「正式主线关 + 无限裂隙」；
        // 引导局/金币本/徽记本等仍不动，护住演出与 farming 体验。
        // 精英/Boss/签名怪仍走掷骰（签名怪偏好经 pendingBias 进 Roll，优先级高于表定词缀，不能截胡）。
        if (hasFixedAffix)
        {
            MonsterAffix.AttachFixed(this, tableAffixes, _chapter);
            // 【2026-11-03 主人拍板】表定词条怪首次登场提示：屏幕左缘头像 + 黄叹号，
            // 点击弹窗看词条介绍，确认后存档标记永久消失（不强制观看）。
            AffixMonsterNoticeUI.Notify(template, tableAffixes);
        }
        else
            MonsterAffix.RollAndAttach(this, _chapter, _isBossUnit || _eliteWave);
        _bossPhaseShiftBusy = false;
        // 【2026-11-20】对象池复用复位：词条台词进屏武装 + 并道偏移重抽，防上一只残留。
        _affixBanterArmed = false;
        ClearLaneAlignBias();
        _skillId = SkillRegistry.Instance != null
            ? SkillRegistry.Instance.GetMonsterSkillId(template, eliteWave, _isBossUnit, _attackStyle)
            : null;
        // ???????????id????????????????????
        _canUseActiveSkill = !string.IsNullOrEmpty(_skillId);
        bool strong = eliteWave || _isBossUnit;
        bool rangedSkill = _canUseActiveSkill && MonsterAttackStyleTable.IsRanged(_attackStyle);
        // 【2026-11-15 全局口径】精英/Boss 出场不预置半槽能量：头顶充能条只在开打后真攒槽时才亮，
        // 不再「一出场就显示」。普通小怪（含远程 0.88f）逐字不变。
        _skillEnergy = _canUseActiveSkill
            ? (strong ? 0f : (rangedSkill ? 0.88f : 0f))
            : 0f;
        _skillCooldown = _canUseActiveSkill && !strong ? (rangedSkill ? 0f : 3f) : 0f;
        // 【2026-11-16 主人拍板】精英/Boss 的技能改血量触发：首档 = 满血 - STEP（默认 80% 血触发第一发），
        // 之后每触发一次再降一档。普通小怪不走血量触发，这个值只是为了复用/换关时干净。
        _nextSkillHpRatio = 1f - GameConfig.MONSTER_HP_SKILL_STEP;
        _hpSkillCharging = false;   // 池复用/换关：上一次的攒槽窗口不能带过来
        // 【2026-11-18 修复卡死】协程被强停（对象池 SetActive(false)/StopCoroutine）时 finally 不执行，
        // 标志残留 → AI 闸门 (Monster.AI.cs:178) 永久 SetMove(false)。池复用/Init 统一清零。
        // 已有清理：_bossPhaseShiftBusy(528)、_skillEnergy(538)、_hpSkillCharging(上)、
        // _chargeSpent/_chargeFlashT/ClearHpChargeTelegraph(EnsureSkillChargeBar:220-226)。这里只补缺失的三个。
        _skillTelegraphing = false;
        _leaping = false;
        _teleporting = false;
        if (!_skillTelegraphing && !_leaping && !_teleporting && !_bossPhaseShiftBusy)
            _skillBusySince = 0f;

        // 【2026-10-20 主人拍板】远程精英/Boss 弹幕技：首发错开，避免开打瞬间齐射。
        // 携带规则：远程 Boss 两种全带（追踪弹幕要血量降到二阶段线 70% 才解锁，判定在触发把关里）；
        // 远程精英扇形散射恒带、追踪弹幕五五开（2026-11-14 改）。近战怪与远程小怪不带。
        // 【2026-11-13 主人拍板「boss 可以带，但是要有 cd 稍微长点」】Boss 散射保留恒带，
        //   只把首发延到 BOSS_FAN_VOLLEY_FIRST_DELAY(8s)、之后每 BOSS_FAN_VOLLEY_COOLDOWN(40s) 一次
        //   （长 CD 在 Monster.Skills 起手处按「真 Boss」分流，精英仍 20s）。
        // 【2026-11-14 主人「不要总是发射那个散射，但是不能一次不发」】原来精英扇形/追踪二选一，
        //   叠加近战精英不带弹幕，能放散射的精英只剩约 1/4，一场下来可能一次都看不到。
        //   改为远程精英恒带扇形散射、首发 1.2s（入场走位期间 CD 已走完，进射程即放），
        //   之后仍走 MONSTER_FAN_VOLLEY_COOLDOWN(20s) 长 CD，不回到「一直在放」。
        //   Boss 专属 8s/40s 只对「真 Boss」(_isBossUnit && !_eliteWave) 生效：被贴图编号≥11
        //   误判成 _isBossUnit 的精英若吃这一档，整场精英战撑不到首发，就成了零次。
        bool volleyOwner = strong && MonsterAttackStyleTable.IsRanged(_attackStyle);
        _fanVolleyOwned = volleyOwner;
        _homingBarrageOwned = volleyOwner && (!_eliteWave || Random.value < 0.5f);
        _fanVolleyCd = _fanVolleyOwned
            ? (_isBossUnit && !_eliteWave ? GameConfig.BOSS_FAN_VOLLEY_FIRST_DELAY : 1.2f)
            : 0f;
        _homingBarrageCd = _homingBarrageOwned ? 5f : 0f;

        // 【2026-10-16 主人摆的 JY 脚下光环】精英/Boss 出场显示，普通怪隐藏。
        // 光环是 Visual 子节点，精英/Boss 的 rootScale 放大时**自动跟着变大**，代码不碰它的 scale/贴图/位置（铁律 2）。
        // 【2026-12-29】层级真源 + 表驱动：光环显隐读 monster_tier_visual.ring_mode（默认 精英/Boss=1、其余 0，行为同旧）。
        AssignTier(hasFixedAffix);
        ApplyEliteRingVisible(MonsterTierVisualTable.Get(TierValue).ringMode != 0);
        EnsureWorldTierBar();   // 【2026-12-29】常显档（词缀/精英/Boss）立即建世界血条；普通档受击才建（RevealHealthBarOnHit）

        // 【2026-11-05 主人拍板「词条怪的头顶加上词条」】表定词缀怪头顶显示词条名；
        // 普通怪 / 精英 / Boss 在方法内自动隐藏（精英/Boss 的词缀走屏幕 Boss 血条后缀）。
        RefreshAffixHeadLabel();
        EnsureSkillChargeBar();   // 【2026-11-14】只给精英/Boss 头顶挂技能充能条，普通小怪不建

        BattleBossHpBar.RefreshFromField();
    }

    /// <summary>
    /// JY 节点显隐唯一出口（主人 2026-10-16 在 Monstersmoban 摆的精英/Boss 脚下光环标识）：
    /// 精英/Boss 出场显示、普通怪隐藏、回收时关闭。
    /// 只切 active，不动主人在预制体里调好的贴图/缩放/位置/透明度（铁律 2）；
    /// 预制体里没摆 JY 就静默跳过（不兜底造）。
    /// </summary>
    void ApplyEliteRingVisible(bool on)
    {
        if (_eliteRing == null) _eliteRing = transform.Find("JY");
        if (_eliteRing == null) return;
        if (on)
        {
            // 【2026-12-31 主人报「战斗 boss 旁边出现大色块」】Monstersmoban 预制体 JY 节点的 sprite guid 在
            // 10-22 meta 批量重写后已失效（资产不存在）→ SpriteRenderer 拿到空/缺失 sprite 被画成默认方块，
            // 而 JY 只在精英/Boss 亮，所以看起来就是「boss 旁边一块大色」。
            // 兜底按路径补真图（唯一出口），只补 sprite，不动预制体的缩放/位置/颜色（铁律 2）。
            var ringSr = _eliteRing.GetComponent<SpriteRenderer>();
            if (ringSr != null && (ringSr.sprite == null || ringSr.sprite.texture == null))
                ringSr.sprite = Resources.Load<Sprite>("UI/Art/battle/精英光环");
        }
        if (_eliteRing.gameObject.activeSelf != on)
            _eliteRing.gameObject.SetActive(on);
    }

    void RemovePhysicsCollider()
    {
        var box = GetComponent<BoxCollider2D>();
        if (box != null) Destroy(box);
    }

    /// <summary>
    /// ??????????Monsters ??????sprite????????scale??
    /// </summary>
    /// <param name="effectiveSpriteIndex">????????-12??0????</param>
    /// <param name="eliteWave">本怪是否精英槽位（金币副本专用图分流用）</param>
    /// <param name="bossUnit">本怪是否 Boss（金币副本专用图分流用）</param>
    private void LoadSprite(MonsterConfig template, int chapter, int effectiveSpriteIndex = 0,
        bool eliteWave = false, bool bossUnit = false)
    {
        if (sr == null)
        {
            Transform monstersChild = transform.Find("Monsters");
            if (monstersChild != null)
                sr = monstersChild.GetComponent<SpriteRenderer>();
            if (sr == null)
                sr = GetComponentInChildren<SpriteRenderer>(true);
        }
        if (sr == null)
        {
            Debug.LogError($"[Monster] LoadSprite ???? SpriteRenderer id={template?.id}");
            return;
        }

        int monsterChapter = GameConfig.GetMonsterChapter(chapter);
        Sprite monsterSprite = null;

        // 【2026-12-18 悬赏狂潮】主线悬赏客串怪优先用指定金币皮肤（与金币副本共用同一批图，但来源是
        // 主线额外刷出的悬赏目标，不是金币副本）。加载失败打 Error 后继续走下面的章节图回落，不静默。
        if (!string.IsNullOrEmpty(BountySkinOverride))
        {
            monsterSprite = Resources.Load<Sprite>($"Config/MonsterSpriteRegistry/金币/{BountySkinOverride}");
            if (monsterSprite == null)
                Debug.LogError($"[Monster] 悬赏客串精灵加载失败：{BountySkinOverride}（已回落章节图，请检查 Resources/Config/MonsterSpriteRegistry/金币/）");
        }
        // 【2026-10-23 主人拍板】金币副本三种怪统一用「金币」文件夹专属图：小怪/精英/Boss。
        // 按路径 Resources.Load（不走 guid 引用，meta 的 56 字符标识不影响加载）；
        // 加载失败打 Error 回落章节图 —— 不静默吞，主人能在 Console 看见。
        else if (BattleManager.Instance != null && BattleManager.Instance.IsGoldDungeon)
        {
            string goldName = bossUnit ? "金币boss" : eliteWave ? "金币精英" : "金币小怪";
            monsterSprite = Resources.Load<Sprite>($"Config/MonsterSpriteRegistry/金币/{goldName}");
            if (monsterSprite == null)
                Debug.LogError($"[Monster] 金币副本精灵加载失败：{goldName}（已回落章节图，请检查 Resources/Config/MonsterSpriteRegistry/金币/）");
        }
        // 【2026-10-23 主人拍板】徽记副本同款专属图（徽记小怪/徽记精英/徽记boss），波次布局与金币副本一致
        else if (BattleManager.Instance != null && BattleManager.Instance.IsBadgeDungeon)
        {
            string badgeName = bossUnit ? "徽记boss" : eliteWave ? "徽记精英" : "徽记小怪";
            monsterSprite = Resources.Load<Sprite>($"Config/MonsterSpriteRegistry/徽记/{badgeName}");
            if (monsterSprite == null)
                Debug.LogError($"[Monster] 徽记副本精灵加载失败：{badgeName}（已回落章节图，请检查 Resources/Config/MonsterSpriteRegistry/徽记/）");
        }

        // 金币图已拿到就不再走章节图加载链（防止覆盖）
        if (monsterSprite == null)
        {
            var loader = MonsterSpriteLoader.Instance;
            if (loader != null)
            {
                if (effectiveSpriteIndex > 0)
                    monsterSprite = loader.LoadMonsterSprite(monsterChapter, effectiveSpriteIndex - 1);
                else
                    monsterSprite = loader.GetRandomMonsterSprite(monsterChapter);
            }

            // ??????????? Resources ???? PNG
            if (monsterSprite == null)
                monsterSprite = LoadSpriteFromResources(monsterChapter, effectiveSpriteIndex);
        }

        if (monsterSprite != null)
        {
            sr.sprite = monsterSprite;
            sr.enabled = true;
            var c = sr.color;
            c.a = 1f;
            sr.color = c;
        }
        else
            Debug.LogWarning($"[Monster] ???????: ??{monsterChapter}, ??{effectiveSpriteIndex}??????????");

        EnsureFootShadow();
        ApplyAirHoverOffset(bossUnit, eliteWave);
        // 2026-10-06 主人要求：把「运行中的真实尺寸」抄一份给他对照调预制体（只读，每局只做一次）
        // 2026-10-17 上线稳定优先：一次性探针已完成使命，真机不再执行，仅编辑器保留
#if UNITY_EDITOR
        MonsterTemplateProbe.DumpOnce(transform);
#endif
    }

    /// <summary>
    /// 【2026-11-10 主人拍板：空中单位要和阴影有一段空隙（不用太大，能看出来就行）】
    /// 空中怪（monster_stats.airUnit=1）：本体在移动根下上抬 GameConfig.MONSTER_AIR_HOVER，
    /// 脚下阴影按 _airShadowBaseY 基线反向补偿 —— 阴影留在地面、身体浮空。
    /// 陆地怪：本体 y 归零，阴影回到基线、正常贴在脚下。
    /// 【2026-11-20 主人拍板「空中就是空中的」】取消两条历史强制落地例外——
    /// ① 11-10「活动副本里不要空中」；② 11-15「裂隙第10层大 BOSS 落地」。
    /// 现在只要配表 airUnit=1，任何玩法（含活动副本 / 裂隙大 BOSS）都保持浮空；阴影仍按基线反补偿留在地面。
    /// 幂等：阴影按基线绝对定位（不是每次叠加偏移），池化复用多次 Init 不累积。
    /// </summary>
    void ApplyAirHoverOffset(bool bossUnit, bool eliteWave = false)
    {
        // 【2026-11-20「空中就是空中的」】不再按玩法强制落地：配表 airUnit=1 就浮空。
        bool air = config != null && config.airUnit;
        // 2026-11-20 按体型档上移：普通 0.1 / 精英 0.25 / Boss 0.4（世界单位，17:55 减半），阴影不跟着抬。
        float hover = 0f;
        if (air)
        {
            if (bossUnit) hover = GameConfig.MONSTER_AIR_HOVER_BOSS;
            else if (eliteWave) hover = GameConfig.MONSTER_AIR_HOVER_ELITE;
            else hover = GameConfig.MONSTER_AIR_HOVER;
        }

        // 【2026-11-20 修「空中怪打不到、走过去再回头砍」】hover 是【世界单位】的视觉抬升。
        // MoveRoot 根缩放 3~8 倍，旧写法把它当 local 单位直接写 localPosition.y → 世界抬升被放大成
        // 普通 0.63 / 精英 2.6 / Boss 6.5（Boss 整只抬出屏幕，相机半高仅 5.4）；而索敌/出手判定走
        // 未抬高的 _bodyRoot → 视觉在天上、判定在地上，看着就是打不到。这里先除根缩放还原成 world。
        float moveRootLossy = Mathf.Max(0.001f, Mathf.Abs(MoveRoot.lossyScale.y));
        float localHover = hover / moveRootLossy;
        // 本体 y 绝对归位（覆盖 EnsureBodyRoot / RectTransform 分支 / 复用残留的任何值）
        if (Mathf.Abs(transform.localPosition.y - localHover) > 0.0001f)
            transform.localPosition = new Vector3(transform.localPosition.x, localHover, transform.localPosition.z);

        // 【2026-11-20 漂浮缓动】记录基线供 LateUpdate 每帧起伏：世界幅度换 local（各体型一致）；
        // 相位按实例 id 错开（同一波怪不同步）。陆地怪基线置 NaN 关闭浮动。
        if (air)
        {
            _airHoverBobBaseY = localHover;
            _airHoverBobAmpLocal = GameConfig.MONSTER_AIR_BOB_AMP_WORLD / moveRootLossy;
            _airHoverBobPhase = (transform.GetInstanceID() & 0x7fff) * 0.001f;
        }
        else
        {
            _airHoverBobBaseY = float.NaN;
            _airHoverBobAmpLocal = 0f;
        }

        if (!air)
        {
            // 陆地阴影归位：池化复用上一只是浮空怪时，阴影会残留上抬补偿值 → 影子不在脚下。
            // 基线没记录过（这只怪从没浮空过）说明阴影本来就是预制体摆好的位置，一个值不动。
            if (!float.IsNaN(_airShadowBaseY))
            {
                Transform groundShadow = FindFootShadowNode(transform);
                if (groundShadow != null)
                {
                    Vector3 glp = groundShadow.localPosition;
                    if (Mathf.Abs(glp.y - _airShadowBaseY) > 0.0001f)
                        groundShadow.localPosition = new Vector3(glp.x, _airShadowBaseY, glp.z);
                }
            }
            return;
        }

        Transform shadow = FindFootShadowNode(transform);
        if (shadow == null) return; // EnsureFootShadow 已对缺失阴影 fail-closed，这里不重复报
        if (float.IsNaN(_airShadowBaseY)) _airShadowBaseY = shadow.localPosition.y;
        // 阴影反补偿：hover 本身就是世界位移（上面已按根缩放换算），这里按「世界位移 ÷ 阴影父链缩放」
        // 反算回地面，影子贴地不跟着飘。moveRootLossy 在上方本体抬升处已算好，复用。
        float parentLossy = shadow.parent != null ? shadow.parent.lossyScale.y : transform.lossyScale.y;
        float ls = Mathf.Max(0.001f, Mathf.Abs(parentLossy));
        float worldLift = hover;
        Vector3 lp = shadow.localPosition;
        shadow.localPosition = new Vector3(lp.x, _airShadowBaseY - worldLift / ls, lp.z);
    }

    /// <summary>
    /// ????Resources ???????? PNG????????????
    /// </summary>
    Sprite LoadSpriteFromResources(int monsterChapter, int spriteIndex)
    {
        string folderName = null;
        string prefix = null;

        switch (monsterChapter)
        {
            case 1: folderName = "1 Forest"; prefix = "forest_1"; break;
            case 2: folderName = "2 Undead"; prefix = "undead_2"; break;
            case 3: folderName = "3 Jungle"; prefix = "jungle_3"; break;
            case 4: folderName = "4 Field"; prefix = "field_4"; break;
            case 5: folderName = "5 Sea"; prefix = "sea_5"; break;
            case 6: folderName = "6 Cave"; prefix = "cave_6"; break;
            case 7: folderName = "7 Devil"; prefix = "devil_7"; break;
            case 8: folderName = "8 Ice"; prefix = "ice_8"; break;
        }

        if (folderName == null) return null;

        int index = spriteIndex > 0 ? spriteIndex : Random.Range(1, 13);
        string spriteName = $"{prefix}{index:D2}";
        string path = $"Config/MonsterSpriteRegistry/{folderName}/{spriteName}";

        Sprite sprite = Resources.Load<Sprite>(path);

        if (sprite == null)
        {
            Texture2D tex = Resources.Load<Texture2D>(path);
            if (tex != null)
            {
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0f), 200f); // 怪物图 2026-12-25 重置为 64×64，PPU 同步 200 保持世界尺寸不变
            }
        }

        if (sprite != null)
            Debug.Log($"[Monster] ?Resources????: {path}");
        return sprite;
    }

    /// <summary>
    /// 【2026-12-15 主人拍板】按波次抬攻击（关内第二波专用，真源 <see cref="GameConfig.WAVE2_ATTACK_MUL"/>）。
    /// <para>只乘物理 Attack / 魔法 MagicAttack 两条写入线，不动血量 / 防御 / 攻速。
    /// 放在 <see cref="Init"/> 全部乘区算完之后调用，不塞进 Init 以免多一处口径。</para>
    /// </summary>
    public void ApplyWaveAttackBoost(float mul)
    {
        if (mul <= 1f || attr == null) return;
        float atk = attr.GetAttr(AttrType.Attack);
        if (atk > 0f) attr.SetAttr(AttrType.Attack, atk * mul);
        float magic = attr.GetAttr(AttrType.MagicAttack);
        if (magic > 0f) attr.SetAttr(AttrType.MagicAttack, magic * mul);
    }
}
