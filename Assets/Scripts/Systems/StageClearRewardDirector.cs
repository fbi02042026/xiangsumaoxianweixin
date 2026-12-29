using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 通关宝箱流程：按关卡换箱皮 → open1→open2 → 金币飞入 → 三选一 → chuansongmen。
/// 箱皮：普通 mubox（小概率 yinbox）；精英 yinbox（小概率 jinbox）；Boss jinbox。
/// 尺寸：yin=mu×1.2，jin=yin×1.2；粒子跟缩放变大，动画曲线/本地坐标不变。
/// </summary>
public partial class StageClearRewardDirector : MonoBehaviour
{
    public static StageClearRewardDirector Instance { get; private set; }

    const float BoxUpgradeChance = 0.12f;
    const float YinScaleMul = 1.2f;
    const float JinScaleMul = 1.2f * 1.2f; // 相对木箱

    /// <summary>Boss 宝箱额外钻石（2026-10-23 主人拍板：每个 Boss 宝箱 +10 钻）。
    /// 【2026-10-31】除无限裂隙外全部去宝箱后，Boss 钻由
    /// <see cref="BattleManager"/> 的「跳过宝箱」分支直接入账，本常量即那笔的唯一数值出口
    ///（public 供 BattleManager 读，不另写魔数）。</summary>
    public const int BossChestDiamond = 10;

    Transform _boxRoot;
    Transform _boxAnimHost;
    Transform _effectRoot;
    Transform _fxMu;   // 开箱特效：普通木箱（effect 下节点 "1"）
    Transform _fxYin;  // 开箱特效：稀有银箱（effect 下节点 "2"）
    Transform _fxJin;  // 开箱特效：传奇金箱（effect 下节点 "3"）
    SpriteRenderer _closeSr;
    SpriteRenderer _openSr;
    /// <summary>箱底投影（box 下 "shadow"）。2026-09-28 主人反馈「阴影都不见了」—— 以前没人管它的排序。</summary>
    SpriteRenderer _shadowSr;
    Animator _boxAnim;
    Transform _chuansongmen;
    Vector3 _boxBaseScale = Vector3.one;
    Vector3 _effectBaseScale = Vector3.one;
    Vector3 _boxScenePos;
    bool _boxSnapErrorLogged;
    bool _running;

    public bool IsRunning => _running;
    public Transform ChuanSongMen => _chuansongmen;

    /// <summary>教程宝箱世界 X（未放置时退回玩家前方）。</summary>
    public float ChestWorldX
    {
        get
        {
            if (_boxRoot != null && _boxRoot.gameObject.activeInHierarchy)
                return _boxRoot.position.x;
            var hero = Hero.Instance;
            return hero != null ? UnitBase.GetCombatX(hero) + 4f : 0f;
        }
    }

    public bool IsBoxVisible =>
        _boxRoot != null && _boxRoot.gameObject.activeInHierarchy
        && _closeSr != null && _closeSr.enabled;

    /// <summary>清场后把玩家拉回宝箱前，面向宝箱。</summary>
    public void SnapHeroBeforeChest(float standOffset = 2.35f)
    {
        var hero = Hero.Instance;
        if (hero == null || _boxRoot == null) return;
        float boxX = _boxRoot.position.x;
        float targetX = boxX - standOffset;
        float hx = UnitBase.GetCombatX(hero);
        if (Mathf.Abs(hx - targetX) > 1.5f)
        {
            var p = hero.transform.position;
            p.x = targetX;
            GameConfig.SetWorldPosition(hero.gameObject, p);
        }
        hero.Face(1);
        if (hero.rb != null) hero.rb.velocity = Vector2.zero;
    }

    public void HideBoxVisual()
    {
        StopBoxEffect();
        if (_boxRoot != null) _boxRoot.gameObject.SetActive(false);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void CacheSceneRefs()
    {
        // 每次进战必须按当前场景重采，避免 DDOL 导演沿用上一局坐标/缩放
        InvalidateSceneCache();

        var wr = GameObject.Find("WorldRoot");
        Transform root = wr != null ? wr.transform : null;
        // 外层 WorldRoot/box（缩放挂这里，不动动画本地曲线）
        _boxRoot = null;
        string[] boxNames = { "box", "chest", "treasure", "宝箱", "rewardbox", "clearbox", "chestbox" };
        if (root != null)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                foreach (var bn in boxNames)
                {
                    if (string.Equals(c.name, bn, System.StringComparison.OrdinalIgnoreCase))
                    {
                        _boxRoot = c;
                        break;
                    }
                }
                if (_boxRoot != null) break;
            }
        }
        if (_boxRoot == null)
        {
            foreach (var bn in boxNames)
            {
                _boxRoot = FindChildIgnoreCase(null, bn);
                if (_boxRoot != null) break;
            }
        }
        if (_boxRoot == null)
        {
            string childNames = root != null ? "" : "(无 WorldRoot)";
            if (root != null)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < root.childCount; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(root.GetChild(i).name);
                }
                childNames = sb.ToString();
            }
            Debug.LogError($"[StageClearReward] 未找到宝箱节点（候选名: {string.Join("/", boxNames)}）。WorldRoot 子节点: {childNames}。请在该场景 WorldRoot 下放置名为 box 的宝箱节点（含 close/open 子精灵）。");
        }

        _chuansongmen = FindChildIgnoreCase(root, "chuansongmen") ?? FindChildIgnoreCase(null, "chuansongmen");

        if (_boxRoot != null)
        {
            _boxAnim = _boxRoot.GetComponentInChildren<Animator>(true);
            _boxAnimHost = _boxAnim != null ? _boxAnim.transform : _boxRoot;
            // 箱皮兜底：_boxRoot 在但 close/open 精灵整体缺失（预制体丢失）时，运行时补建渲染节点。
            // 必须在 _closeSr/_openSr/_effectRoot 赋值之前调用，使后面的查找与贴地采样能拿到刚建好的节点。
            EnsureBoxVisualFallback();
            var closeT = FindChildIgnoreCase(_boxAnimHost, "close");
            var openT = FindChildIgnoreCase(_boxAnimHost, "open");
            _closeSr = closeT != null ? closeT.GetComponent<SpriteRenderer>() : null;
            _openSr = openT != null ? openT.GetComponent<SpriteRenderer>() : null;
            // 2026-09-28 主人反馈「阴影都不见了」：root 下还有个 "shadow" 从来没被采样过，
            // 于是它一直留在预制体的默认分层/order 上，被地图整块盖掉。这里补缓存。
            var shadowT = FindChildIgnoreCase(_boxAnimHost, "shadow")
                          ?? FindChildIgnoreCase(_boxRoot, "shadow");
            _shadowSr = shadowT != null ? shadowT.GetComponent<SpriteRenderer>() : null;
            if (_shadowSr == null && shadowT != null)
                _shadowSr = shadowT.GetComponentInChildren<SpriteRenderer>(true);
            // 【2026-10-06 诊断】主人报「宝箱没有 shadow 节点了」—— 只报不改：
            // 拿到就报它现在的数值（ApplyBoxSorting 之后才是最终 order），拿不到就报错说清没找到。
            // 代码从来没删过 box 下的任何节点，这里也不新建、不兜底。
            if (_shadowSr != null)
                Debug.Log($"[StageClearReward] 宝箱阴影：节点={_shadowSr.name} 路径={_shadowSr.transform.parent?.name}/{_shadowSr.name}" +
                          $" alpha={_shadowSr.color.a:F2} 预制体order={_shadowSr.sortingOrder}" +
                          $" 激活={_shadowSr.gameObject.activeInHierarchy} 可见={_shadowSr.enabled}");
            else
                Debug.LogError("[StageClearReward] 宝箱阴影：box 下找不到 shadow 节点（代码不新建、不删节点）。" +
                               "请确认 Resources/Prefabs/Battle/box.prefab 里的 shadow 子节点还在不在。");
            _effectRoot = FindChildIgnoreCase(_boxAnimHost, "effect");
            // 开箱特效按稀有度分节点（effect 下 "1"/"2"/"3"）：缓存并默认全关，
            // 由 ShowTierEffect 按 tier 在播 open1 时只开对应编号节点。
            _fxMu = _fxYin = _fxJin = null;
            if (_effectRoot != null)
            {
                _fxMu = FindChildIgnoreCase(_effectRoot, "1");
                _fxYin = FindChildIgnoreCase(_effectRoot, "2");
                _fxJin = FindChildIgnoreCase(_effectRoot, "3");
                if (_fxMu != null) _fxMu.gameObject.SetActive(false);
                if (_fxYin != null) _fxYin.gameObject.SetActive(false);
                if (_fxJin != null) _fxJin.gameObject.SetActive(false);
            }
            _boxBaseScale = _boxRoot.localScale;
            if (_boxBaseScale == Vector3.zero) _boxBaseScale = Vector3.one;
            _effectBaseScale = _effectRoot != null ? _effectRoot.localScale : Vector3.one;
            if (_effectBaseScale == Vector3.zero) _effectBaseScale = Vector3.one;
            _boxScenePos = _boxRoot.position;
            EnsureBoxController();
            _boxRoot.gameObject.SetActive(false);
        }
        if (_chuansongmen != null)
            _chuansongmen.gameObject.SetActive(false);
    }

    /// <summary>切场景 / 重开战后调用，强制下次 CacheSceneRefs 重新采样。</summary>
    public void InvalidateSceneCache()
    {
        _boxRoot = null;
        _boxAnimHost = null;
        _effectRoot = null;
        _fxMu = null;
        _fxYin = null;
        _fxJin = null;
        _closeSr = null;
        _openSr = null;
        _shadowSr = null;
        _boxAnim = null;
        _chuansongmen = null;
        StopAllCoroutines();
        _running = false;
    }

    /// <summary>宝箱在 map 之上、与角色同层，避免被背景挡住。</summary>
    void EnsureBoxPhysicsDisabled()
    {
        if (_boxRoot == null) return;
        var cols = _boxRoot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            if (cols[i] != null) cols[i].enabled = false;
        var rbs = _boxRoot.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rbs.Length; i++)
        {
            if (rbs[i] == null) continue;
            rbs[i].isKinematic = true;
            rbs[i].velocity = Vector3.zero;
        }
    }



    public void Begin(List<EquipInstance> rewards, int bonusGold, StageType stageType = StageType.Normal)
    {
        if (_running) return;
        CacheSceneRefs();
        StartCoroutine(CoReward(rewards, bonusGold, stageType));
    }

    IEnumerator CoReward(List<EquipInstance> rewards, int bonusGold, StageType stageType)
    {
        _running = true;
        var bm = BattleManager.Instance;

        // 【2026-11-15 主人口径「不是每一层都开宝箱 只有每5和每10是开宝箱」
        //   +「打完直接开 然后弹 toast 然后接着就下一层 不要耽误过多时间」】
        // 无限裂隙唯一结算出口：开箱动画 / 逐枚飞币 / 飞钻 / 0.35s 等待全部跳过，
        // 入账从演出里原样搬到此处（一分不丢），直接进结算 → 一条 toast → 续层。
        // 【2026-11-14 主人拍板「打完获得宝箱后不用进传送门了 进下层」】不开门、不等玩家走进去。
        // 只有 5 的倍数层（精英 5/15/25… + BOSS 10/20/30…）把宝箱直接呈打开态；普通层连箱子都不出现。
        if (bm != null && bm.IsEndlessRift)
        {
            // ⚠ 局部变量名不能与下面演出段里的 goldDrop / bossDiamond 同名：
            // C# 局部声明空间覆盖整个方法块，前后重名会报 CS0136（快速通道是内层块，同样受约束）。
            int fastGold = Mathf.Max(0, bonusGold);
            if (fastGold > 0) bm.GrantRunGold(fastGold);           // 原 CoFlyCoin 逐枚入账之和
            int scrapGold = ScrapRewardEquips(rewards);            // 原宝箱装备折金，内部走 GrantRunGold
            int fastDiamond = GameConfig.EndlessBossDiamond(bm.EndlessRiftStage);
            if (stageType == StageType.Boss && fastDiamond > 0)
            {
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, fastDiamond, save: false, notify: false);
                SaveSystem.Instance?.Save();
                UIManager.Instance?.ShowToast($"Boss宝箱 钻石 +{fastDiamond}", true);   // 原 CoFlyDiamond 末尾那条，跨局货币不并进金币
            }
            bm.EndlessChestChainGold = fastGold + scrapGold;       // 结算只出一条「获得奖励金币 +N」
            if (GameConfig.IsEndlessChestStage(bm.EndlessRiftStage) && _boxRoot != null)
            {
                ApplyBoxVisual(ResolveBoxTier(stageType));
                _boxRoot.gameObject.SetActive(true);
                _boxRoot.position = _boxScenePos;
                SnapBoxRootToGround();
                if (_boxAnim != null) _boxAnim.enabled = false;     // 不播 open1/open2，直接呈打开态
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
            }
            else
                HideBoxVisual();                                    // 普通层不出现宝箱，也不残留上层的箱体
            RunDraftDirector.Instance?.NoteStageProgress();         // 原演出段末尾的局内构筑落档，跳过演出也不能跳
            bm.FinishStageAfterPortalReached();
            _running = false;
            yield break;
        }

        if (bm != null) bm.UnitsCanAct = false;

        ClearBoxTier tier = ResolveBoxTier(stageType);
        ApplyBoxVisual(tier);
        Debug.Log($"[StageClearReward] 宝箱品质={tier} stage={stageType}");

        // —— 宝箱：用场景脚底高度，不再额外抬高 ——
        if (_boxRoot != null)
        {
            _boxRoot.gameObject.SetActive(true);
            var p = _boxScenePos;
            _boxRoot.position = p;
            SnapBoxRootToGround();
            EnsureBoxController();
            if (_boxAnim != null)
            {
                _boxAnim.enabled = true;
                PlayBoxOpenEffect();
                ShowTierEffect(tier); // 按稀有度开对应开箱特效节点（1/2/3）
                _boxAnim.Play("open1", 0, 0f);
                yield return WaitAnimOrSeconds(_boxAnim, "open1", 1.15f);
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
                SnapBoxRootToGround();
                // open2 已在控制器里设为循环；播完 open1 后强制切入并保持循环
                _boxAnim.Play("open2", 0, 0f);
                SnapBoxRootToGround();
                float open2Snap = 0f;
                while (open2Snap < 2.5f)
                {
                    SnapBoxRootToGround();
                    open2Snap += Time.unscaledDeltaTime;
                    yield return null;
                }
                HideBoxVisual();
            }
            else
            {
                // 无 Animator（箱皮丢失兜底补建路径）：手动切到 open 显示并贴地，让玩家看到箱子开了
                if (_closeSr != null) _closeSr.enabled = false;
                if (_openSr != null) _openSr.enabled = true;
                SnapBoxRootToGround();
                PlayBoxOpenEffect();
                yield return new WaitForSecondsRealtime(0.8f);
            }
        }
        else
        {
            Debug.LogWarning("[StageClearReward] 场景缺少 box 节点，跳过开箱动画");
            yield return new WaitForSecondsRealtime(0.35f);
        }

        // —— 掉落金币飞入资源条 ——
        int goldDrop = Mathf.Max(0, bonusGold);
        if (goldDrop > 0)
        {
            int coinCount = Mathf.Clamp(goldDrop / 5, 6, 18);
            int goldPerCoin = Mathf.Max(1, goldDrop / coinCount);
            int goldRemain = goldDrop;
            Vector3 spawnGold = _boxRoot != null ? _boxRoot.position : Vector3.zero;
            spawnGold.y = UnitBase.GROUND_Y;

            for (int i = 0; i < coinCount; i++)
            {
                int add = (i == coinCount - 1) ? goldRemain : goldPerCoin;
                goldRemain -= add;
                Vector3 land = spawnGold + new Vector3(Random.Range(-0.6f, 0.6f), 0f, 0f);
                yield return StartCoroutine(CoFlyCoin(land, add));
                yield return new WaitForSecondsRealtime(0.04f);
            }
        }

        // —— 宝箱装备折金：装备已并入「类型三选一」的装备方向，不再单独挑 ——
        Vector3 spawn = _boxRoot != null ? _boxRoot.position : Vector3.zero;
        spawn.y = UnitBase.GROUND_Y;
        ScrapRewardEquips(rewards);

        // —— Boss 宝箱钻石（2026-10-23 主人拍板 +10 钻）：蓝色钻石从箱口弹出向上飘，直接入钱包 ——
        // 【2026-11-14 主人拍板「每隔10层奖励有个提升」】裂隙按档递增：10 层 10、20 层 15、30 层 20…；
        // 主线 / 活动本 Boss 关维持固定 10（EndlessBossDiamond 只对裂隙 10 的倍数层有意义）。
        int bossDiamond = BossChestDiamond;
        if (bm != null && bm.IsEndlessRift)
            bossDiamond = GameConfig.EndlessBossDiamond(bm.EndlessRiftStage);
        if (stageType == StageType.Boss && bossDiamond > 0)
        {
            yield return StartCoroutine(CoFlyDiamond(spawn, bossDiamond));
            // 【2026-11-24 主人拍板「Boss 钻石也按奖励发放」】宝箱链同样记一格（与跳过宝箱分支同口径）
            if (bm != null)
                bm.RunStats?.AddActivityReward("钻石", bossDiamond, CommonIconSprites.Load("icon_diamond_blue"));
        }

        yield return new WaitForSecondsRealtime(0.35f);

        // —— 局内构筑进度落档（供「继续上一局」）。升级抽卡统一在升级时发生，这里不再额外出三选一 ——
        RunDraftDirector.Instance?.NoteStageProgress();

        // 【2026-10-11 主人拍板】**取消「整理装备 → 点确定」这一拍，宝箱结算完直接出传送门。**
        // 主人原话：「还是没有传送门和继续按钮，我说过了直接出传送门」。
        // 旧流程在这里 `BattleLootMode.Enter` 等玩家点「确定 · 继续」，而那个按钮一度掉到屏幕外
        // （按背包面板底边下方 60 算，面板被竖屏适配贴底后 y≈-60）→ 玩家点不到 →
        // `while (!lootDone)` 一直空转 → 表现为「没有继续按钮、也永远不出传送门」。
        // 现在这一拍整个去掉：金币飞完、装备折金完，直接开门。
        //
        // ⚠ 连带：`BattleLootMode` 全库**已没有 Enter 调用点**，那条链路现在是无源死链
        // （RefreshLootModeChrome 的确认按钮、SkillOrderChip 的拖拽开关等条件恒为 false）。
        // 是否整条删除待主人拍板，奴家先不动别的（铁律 9：改过没问题的不许再私自改）。

        // —— 传送门 ——
        // 无限裂隙已在 CoReward 开头的快速通道结算完毕（零演出、直接续层），不会走到这里。
        // 【2026-10-11 主人拍板】门改用主人新加的预制体 Resources/VFX/other/world/chuansongmen，
        // 挂 BattleUI 下（门是 UI 节点，但 PortalGate 会把它钉在世界坐标上）。
        // 播放顺序：先「传送」节点 → 0.3s 后 door + SpinPortalBlue 一起出来。
        // 场景里那个旧的 chuansongmen 节点不再参与通关流程（不删，保留）。
        var gate = PortalGate.Open(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
        if (gate != null)
        {
            bm?.NotifyChuanSongMenOpened(gate);
        }
        else
        {
            // 门开不出来也不能把玩家锁死在这一屏：报错之后直接走通关结算。
            Debug.LogError("[StageClearReward] 传送门没开出来（详见上面 PortalGate 的报错），直接走通关结算");
            bm?.FinishStageAfterPortalReached();
        }

        if (bm != null) bm.UnitsCanAct = true;
        _running = false;
    }

    /// <summary>宝箱掉落装备直接折金：装备已并入「类型三选一」的装备方向，不再单独挑。
    /// 【2026-11-15】返回折金总额，供裂隙并入「获得奖励金币 +N」一条提示；折金不再单独弹 toast。
    /// 宝箱链现仅无限裂隙在走（其它模式 2026-10-31 已整体下线），改动不波及其它玩法。</summary>
    int ScrapRewardEquips(List<EquipInstance> rewards)
    {
        if (rewards == null || rewards.Count == 0) return 0;
        var bm = BattleManager.Instance;
        if (bm == null) return 0;

        int total = 0;
        for (int i = 0; i < rewards.Count; i++)
            total += ScrapGold(rewards[i]);
        if (total <= 0) return 0;

        bm.GrantRunGold(total);   // 2026-10-18：走进账唯一出口（结算「金币」栏同账）
        return total;
    }

    /// <summary>给 chuansongmen 挂脉动动画（与旧 EndPoint PortalAnimator 同款）。</summary>
    static void EnsurePortalFx(Transform portal)
    {
        if (portal == null) return;
        var anim = portal.GetComponent<PortalAnimator>();
        if (anim == null) anim = portal.GetComponentInChildren<PortalAnimator>(true);
        if (anim == null) anim = portal.gameObject.AddComponent<PortalAnimator>();
        anim.enabled = true;
        anim.Warm();
        // 确保子节点可见
        for (int i = 0; i < portal.childCount; i++)
        {
            var c = portal.GetChild(i);
            if (c != null && !c.gameObject.activeSelf)
                c.gameObject.SetActive(true);
        }
    }

    void ApplyEquipChoice(List<EquipInstance> show, EquipInstance picked, bool doEquip)
    {
        var bm = BattleManager.Instance;
        if (bm == null) return;

        if (picked != null && doEquip)
        {
            if (BattleBagSystem.Instance != null && BattleBagSystem.Instance.TryEquipDirect(picked))
            {
                // 【2026-10-06 主人拍板】统计<b>不在这里调</b>：TryEquipDirect 内部已统一调
                // AchievementSystem.OnObtainEquip + AdventureLogAchievements.OnEquipPicked
                // （见 BattleBagSystem.cs:617-618）。外面再调一次会让成就 / 冒险日志翻倍 ——
                // 铁律 15「同一语义只留一个出口」，这条统计的出口就是 TryEquipDirect 那两行。
                UIManager.Instance?.ShowToast($"已装备：{picked.equipName ?? picked.templateId}", true);   // 2026-10-06 主人拍板：装备获得 force 弹；改走 TryEquipDirect 后「已装备」才名副其实（真的穿进槽里了）
            }
            else
            {
                int g = ScrapGold(picked);
                bm.GrantRunGold(g);
                UIManager.Instance?.ShowToast($"穿装失败，折合金币 +{g}", true);   // 2026-10-06 主人拍板：装备折金 force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
            }
        }
        else if (picked != null)
        {
            int g = ScrapGold(picked);
            bm.GrantRunGold(g);
            UIManager.Instance?.ShowToast($"已丢弃，折合金币 +{g}", true);   // 2026-10-06 主人拍板：装备丢弃（消失）force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
        }

        if (show != null)
        {
            int scrapTotal = 0;
            for (int i = 0; i < show.Count; i++)
            {
                var e = show[i];
                if (e == null || e == picked) continue;
                scrapTotal += ScrapGold(e);
            }
            if (scrapTotal > 0)
            {
                bm.GrantRunGold(scrapTotal);
                UIManager.Instance?.ShowToast($"其余折合金币 +{scrapTotal}", true);   // 2026-10-06 主人拍板：装备折金 force 弹；【2026-10-18 双钱包拆分】折金进「本局获得金币」
            }
        }
    }

    static int ScrapGold(EquipInstance e)
    {
        if (e == null) return 0;
        // 统一走 GameConfig.EquipScrapGold，避免多处各写一份折金公式。
        return GameConfig.EquipScrapGold(e.rarity, e.star);
    }

    IEnumerator CoFlyCoin(Vector3 from, int goldAdd)
    {
        var coin = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        coin.name = "DropCoin";
        coin.transform.position = from;
        coin.transform.localScale = Vector3.one * 0.18f;
        var col = coin.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = coin.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? rend.material.shader);
            rend.material.color = new Color(1f, 0.85f, 0.2f, 1f);
        }

        Vector3 to = from + new Vector3(0f, 2.5f, 0f);
        var goldText = BattleUI.Instance != null ? BattleUI.Instance.goldText : null;
        if (goldText != null)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                RectTransform rt = goldText.rectTransform;
                Vector3 screen = RectTransformUtility.WorldToScreenPoint(null, rt.position);
                // Canvas overlay: use screen point as approximate world ahead of camera
                to = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, Mathf.Abs(cam.transform.position.z)));
                to.z = from.z;
            }
        }

        float t = 0f;
        float dur = 0.45f;
        Vector3 start = from;
        while (t < dur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            float ease = u * u * (3f - 2f * u);
            Vector3 p = Vector3.Lerp(start, to, ease);
            p.y += Mathf.Sin(u * Mathf.PI) * 0.4f;
            coin.transform.position = p;
            yield return null;
        }

        Destroy(coin);
        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.GrantRunGold(goldAdd);
        }
    }

    /// <summary>
    /// Boss 宝箱钻石飞行（2026-10-23 主人拍板）：蓝钻从箱口弹出向上飘散后入钱包。
    /// 战斗场景顶栏没有钻石文本（只有金币），飞行终点退化为向上飘（与金币无目标时同款），
    /// 入账走 ResourceWallet（钻石是跨局货币，不走局内 GrantRunGold）。
    /// </summary>
    IEnumerator CoFlyDiamond(Vector3 from, int diamondAdd)
    {
        const int gemCount = 3;   // 3 颗小钻依次弹出，视觉上比一颗大钻更有「宝箱出货」感
        int per = Mathf.Max(1, diamondAdd / gemCount);
        int remain = diamondAdd;
        for (int i = 0; i < gemCount; i++)
        {
            int add = (i == gemCount - 1) ? remain : per;
            remain -= add;
            if (add <= 0) continue;

            var gem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gem.name = "DropDiamond";
            gem.transform.position = from + new Vector3(0f, 0.6f, 0f);
            gem.transform.localScale = Vector3.one * 0.14f;
            var col = gem.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = gem.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? rend.material.shader);
                rend.material.color = new Color(0.45f, 0.8f, 1f, 1f);   // 亮蓝 = 钻石配色（icon_diamond_blue 同调）
            }

            Vector3 start = gem.transform.position;
            Vector3 to = start + new Vector3(Random.Range(-0.4f, 0.4f), 2.2f, 0f);
            float t = 0f;
            float dur = 0.5f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float ease = u * u * (3f - 2f * u);
                Vector3 p = Vector3.Lerp(start, to, ease);
                p.y += Mathf.Sin(u * Mathf.PI) * 0.35f;
                gem.transform.position = p;
                yield return null;
            }
            Destroy(gem);
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, add, save: false, notify: false);
            if (i < gemCount - 1)
                yield return new WaitForSecondsRealtime(0.12f);
        }
        SaveSystem.Instance?.Save();
        UIManager.Instance?.ShowToast($"Boss宝箱 钻石 +{diamondAdd}", true);
    }

    GameObject CreateGroundDrop(Vector3 pos, EquipInstance eq)
    {
        var go = new GameObject("EquipDrop");
        go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>();
        if (eq != null)
        {
            eq.template?.ResolveIcon();
            if (eq.icon == null && eq.template != null)
                eq.icon = eq.template.icon;
            if (eq.icon == null && eq.template != null)
                eq.icon = EquipIcons.Get(eq.template.iconFileName);
            if (eq.icon != null) sr.sprite = eq.icon;
        }
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_VFX;
        go.transform.localScale = Vector3.one * 0.45f;
        return go;
    }

    static IEnumerator WaitAnimOrSeconds(Animator anim, string state, float fallback)
    {
        float t = 0f;
        while (t < fallback)
        {
            t += Time.unscaledDeltaTime;
            if (anim != null)
            {
                var info = anim.GetCurrentAnimatorStateInfo(0);
                if (info.IsName(state) && info.normalizedTime >= 0.98f)
                    yield break;
            }
            yield return null;
        }
    }

    // 【2026-10-16 已删除】PlayPortalOpenVfx：开门时「另播一次世界特效」的旧 workaround。
    // 它是 10-12 误诊（以为门预制体粒子画到视野外）的补丁——Editor.log 体检行实测粒子位置一直是对的，
    // 看不见的真因是粒子 sortingOrder=1 被地图 Canvas 压住（已在 PortalGate.Bind 统一抬层根治）。
    // 旧补丁留着会跟门自带特效叠播两遍（铁律 15：同一语义只留一个出口），随调用点一起删除。

    static Transform FindChildIgnoreCase(Transform root, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (root == null)
        {
            var all = Object.FindObjectsOfType<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            return null;
        }
        if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase))
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var f = FindChildIgnoreCase(root.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }
}
