using UnityEngine;

/// <summary>
/// Boss 当前目标头顶标记（2026-10-14 主人拍板）：Boss 换索敌策略 / 换目标时，
/// 在新目标头顶挂一把红色「锁」，代表 Boss 现在盯着谁打。
/// 图标用现成 Resources/UI/Common/锁.png（不新增美术）；跟随 / 弹跳 / 呼吸全程序驱动。
/// 生命周期：Boss 死亡 / 目标死亡 / 切场景（单位被销毁）→ 自动隐藏。
///
/// 【2026-12-20 C 档「标记加深」】紫色变体独立于红色锁敌：
/// ShowMarked() 给被标记目标挂紫色「锁」，标记目标受伤 ×2（伤害管线没有敌人侧乘区钩子，
/// 只能在标记侧逐帧轮询实际扣血、额外静默补刀实现），头顶飘紫色「标记」；
/// 标记目标死亡时标记传给最近的其他敌方单位（索敌口径同 FocusMarkSystem）。
/// 红色 Show/Hide 语义不变，两种标记各自独立跟随。
/// </summary>
public class BossTargetMark : MonoBehaviour
{
    const string IconResource = "UI/Common/锁";
    /// <summary>盖过玩家集火箭头(SORT_VFX+5=55)，画在怪物与伤害数字之上。</summary>
    const int SortOrder = GameConfig.SORT_VFX + 6;
    /// <summary>图标基准世界高度（单位）。角色身高约 1.2，锁约半人高醒目又不遮脸。</summary>
    const float BaseWorldScale = 0.5f;
    /// <summary>换目标弹跳：从 1.8 倍缩回 1.0 的时长。</summary>
    const float PopDuration = 0.25f;
    const float BobAmplitude = 0.08f;
    const float BobHz = 3.2f;
    const float HeadGap = 0.18f;

    static readonly Color MarkColor = new Color(1f, 0.28f, 0.22f, 0.95f);
    /// <summary>C 档「标记加深」紫色标记（主人指定 0.6,0.3,0.9）。</summary>
    static readonly Color MarkedColor = new Color(0.6f, 0.3f, 0.9f, 0.95f);
    /// <summary>「标记」飘字紫色（比标记本体亮一档，远距离可读）。</summary>
    static readonly Color MarkedTextColor = new Color(0.72f, 0.42f, 1f, 1f);
    /// <summary>标记目标受伤倍率（×2）。</summary>
    const float MarkedDamageMul = 2.0f;

    public static BossTargetMark Instance { get; private set; }

    SpriteRenderer _sr;
    Transform _iconTf;
    UnitBase _target;
    Monster _boss;
    SpriteRenderer[] _targetSrs;   // 头顶高度用的身体 sprite 列表（Show 时缓存，目标变更才重取）
    float _popT;
    bool _popping;

    // —— C 档「标记加深」私有状态（红色锁敌字段一字不动）——
    UnitBase _markedTarget;
    Monster _markedBoss;
    float _markedLastHp;           // ×2 轮询基线（上一帧标记目标实际血量）
    Transform _markedIconTf;
    SpriteRenderer _markedSr;
    SpriteRenderer[] _markedTargetSrs;
    float _markedPopT;
    bool _markedPopping;

    public static void Ensure()
    {
        if (Instance != null) return;
        var go = new GameObject("BossTargetMark");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<BossTargetMark>();
    }

    /// <summary>Boss 锁定新目标：显示/移动标记并弹一下。同一目标重复调用不重弹。</summary>
    public static void Show(UnitBase target, Monster boss)
    {
        if (target == null || boss == null) return;
        Ensure();
        if (Instance == null) return;
        bool changed = Instance._target != target || Instance._boss != boss;
        Instance._target = target;
        Instance._boss = boss;
        if (changed)
        {
            Instance._popT = 0f;
            Instance._popping = true;
            Instance._targetSrs = null;   // 换目标才重扫身体 sprite
        }
        Instance.EnsureIcon();
        Instance.gameObject.SetActive(true);
    }

    /// <summary>C 档「标记加深」：给目标挂紫色标记（同图换色，不新增美术），
    /// 标记目标受伤 ×2，目标死亡时标记传给最近的其他敌方单位。</summary>
    public static void ShowMarked(UnitBase target, Monster boss)
    {
        if (target == null || boss == null) return;
        Ensure();
        if (Instance == null) return;
        Instance._markedTarget = target;
        Instance._markedBoss = boss;
        Instance._markedLastHp = target.currentHp;
        Instance.EnsureMarkedIcon();
        Instance._markedPopT = 0f;
        Instance._markedPopping = true;
        Instance._markedTargetSrs = null;
        Instance.gameObject.SetActive(true);
        SpawnMarkLabel(target, "标记", MarkedTextColor);
    }

    public static void Hide()
    {
        if (Instance == null) return;
        Instance._target = null;
        Instance._boss = null;
        // 紫色标记仍有效时不能整体关 GO（它的跟随 / ×2 轮询都在 Update 里跑）；
        // 无紫色时行为与旧版一致（整体隐藏）。
        Instance.gameObject.SetActive(Instance._markedTarget != null && !Instance._markedTarget.isDead);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void EnsureIcon()
    {
        if (_iconTf != null) return;
        var go = new GameObject("Icon");
        _iconTf = go.transform;
        _iconTf.SetParent(transform, false);
        _sr = go.AddComponent<SpriteRenderer>();
        _sr.sprite = Resources.Load<Sprite>(IconResource);
        if (_sr.sprite == null)
            Debug.LogError($"[BossTargetMark] 未找到 Resources/{IconResource}，Boss 锁定标记没有图（不兜底，让我直接看见）");
        _sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        _sr.sortingOrder = SortOrder;
        _sr.color = MarkColor;
    }

    /// <summary>C 档紫色图标：同款锁图换紫色，与红色锁敌各自独立挂载。</summary>
    void EnsureMarkedIcon()
    {
        if (_markedIconTf != null) return;
        var go = new GameObject("IconMarked");
        _markedIconTf = go.transform;
        _markedIconTf.SetParent(transform, false);
        _markedSr = go.AddComponent<SpriteRenderer>();
        _markedSr.sprite = Resources.Load<Sprite>(IconResource);
        _markedSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        _markedSr.sortingOrder = SortOrder;
        _markedSr.color = MarkedColor;
        go.SetActive(false);
    }

    void Update()
    {
        UpdateMarked();

        // —— 原有红色 Boss 锁敌（逻辑不变）——
        if (_boss == null || _boss.isDead || _target == null || _target.isDead)
        {
            // 红色失效：清红色目标（Hide 语义），图标收起。
            // 紫色可能仍占着本 GO → 只收图标，不关 GO。
            _target = null;
            _boss = null;
            if (_iconTf != null) _iconTf.gameObject.SetActive(false);
        }
        else
        {
            if (_iconTf == null || _sr == null) return;

            // 头顶跟随 + 上下呼吸浮动
            float bob = Mathf.Sin(Time.unscaledTime * 6.283185f * BobHz) * BobAmplitude;
            Vector3 pos = HeadTop();
            pos.y += HeadGap + bob;
            _iconTf.position = pos;

            // 换目标弹跳：1.8 倍缩回 1.0
            float s = BaseWorldScale;
            if (_popping)
            {
                _popT += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(_popT / PopDuration);
                s *= 1f + 0.8f * (1f - k);
                if (k >= 1f) _popping = false;
            }
            _iconTf.localScale = new Vector3(s, s, 1f);
        }

        bool redLive = _boss != null && !_boss.isDead && _target != null && !_target.isDead;
        bool purpleLive = _markedTarget != null && !_markedTarget.isDead;
        gameObject.SetActive(redLive || purpleLive);
    }

    /// <summary>
    /// C 档：紫色标记跟随 + 受伤 ×2 轮询 + 死亡传递。
    /// </summary>
    void UpdateMarked()
    {
        if (_markedTarget == null)
        {
            if (_markedSr != null) _markedSr.gameObject.SetActive(false);
            return;
        }
        if (_markedBoss == null || _markedBoss.isDead || _markedTarget.isDead)
        {
            TransferMark();
            return;
        }

        // —— 受伤 ×2（MarkedDamageMul）：逐帧轮询实际扣血 Δ，额外静默补一刀 Δ。
        // ignoreDefense=true → 补刀不吃防御，总受伤 = 原 Δ + 补 Δ = 恰 2×；
        // showHitVfx / 飘字全关 —— 玩家看到的仍是原有那一跳数字，×2 体现在掉血速度上。
        // 伤害管线只在我方侧留乘区钩子（UnitBase），敌人侧无口，只能在标记侧补刀实现。
        float hp = _markedTarget.currentHp;
        float delta = _markedLastHp - hp;
        if (delta >= 1f)
        {
            _markedLastHp = hp;
            _markedTarget.TakeDamage(delta, false, true, false, 0, null, true);
        }
        else if (hp > _markedLastHp)
        {
            _markedLastHp = hp;   // 被治疗：只同步基线，不补伤害
        }

        if (_markedIconTf == null || _markedSr == null) return;

        // 头顶跟随 + 呼吸浮动（与红色同规则）
        float bob = Mathf.Sin(Time.unscaledTime * 6.283185f * BobHz) * BobAmplitude;
        Vector3 pos = HeadTop(_markedTarget, ref _markedTargetSrs);
        pos.y += HeadGap + bob;
        _markedIconTf.position = pos;

        // 换目标弹跳：1.8 倍缩回 1.0
        float s = BaseWorldScale;
        if (_markedPopping)
        {
            _markedPopT += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(_markedPopT / PopDuration);
            s *= 1f + 0.8f * (1f - k);
            if (k >= 1f) _markedPopping = false;
        }
        _markedIconTf.localScale = new Vector3(s, s, 1f);
        _markedSr.color = MarkedColor;
    }

    /// <summary>
    /// 标记传递：标记目标死亡 → 标记传给最近的其他敌方单位（复用 FocusMarkSystem 的索敌逻辑：
    /// 优先英雄当前目标，取不到退回二维最近）；没有可传的 → 清掉紫色标记。
    /// </summary>
    void TransferMark()
    {
        var dead = _markedTarget;
        _markedTarget = null;
        // 考官已死 = 机制结束，标记直接清掉，不再传递
        if (_markedBoss == null || _markedBoss.isDead) return;
        var next = PickNearestOtherEnemy(dead);
        if (next != null) ShowMarked(next, _markedBoss);
        // 无目标可传：_markedTarget 已清，下一帧 UpdateMarked 的 null 分支收起紫色图标
    }

    /// <summary>最近的其他敌方单位（排除 exclude）。口径同 FocusMarkSystem.FindNearestEnemyToHero：
    /// BattleManager.monsters 里活着的、在战场视口内的，按二维距离取最近。</summary>
    UnitBase PickNearestOtherEnemy(UnitBase exclude)
    {
        var hero = Hero.Instance;
        if (hero == null) return null;
        var list = BattleManager.Instance?.monsters;
        if (list == null) return null;

        // 与 FocusMarkSystem.PickMarkTarget 同口径：优先英雄当前目标（自带粘滞，不来回跳）
        var live = hero.CurrentTarget;
        if (live != null && live != exclude && IsLiveEnemy(live)) return live;

        UnitBase best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || e == exclude || !IsLiveEnemy(e)) continue;
            float d = UnitBase.GetCombatDist(hero, e);
            if (d < bestD)
            {
                bestD = d;
                best = e;
            }
        }
        return best;
    }

    static bool IsLiveEnemy(UnitBase e)
    {
        return e != null && !e.isDead && e.gameObject.activeInHierarchy && GameConfig.IsInCombatViewport(e);
    }

    /// <summary>目标头顶世界点：取目标所有 sprite 的最高点（头发顶），没有则 position.y + 1.2 兜底。</summary>
    Vector3 HeadTop() => HeadTop(_target, ref _targetSrs);

    Vector3 HeadTop(UnitBase target, ref SpriteRenderer[] srs)
    {
        float top = target.transform.position.y + 1.2f;
        if (srs == null)
            srs = target.GetComponentsInChildren<SpriteRenderer>(true);
        float best = float.MinValue;
        for (int i = 0; i < srs.Length; i++)
        {
            var sr = srs[i];
            if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy) continue;
            if (sr.bounds.max.y > best) best = sr.bounds.max.y;
        }
        if (best > float.MinValue) top = best;
        return new Vector3(target.transform.position.x, top, target.transform.position.z);
    }

    /// <summary>
    /// 标签型轻量飘字（世界空间 TextMesh）：DamageTextSystem 只有数字飘字入口，
    /// 「标记」这类标签没有现成 API —— 按同一视觉语言现搭一个（与伤害数字同级排序）。
    /// </summary>
    static void SpawnMarkLabel(UnitBase unit, string text, Color color)
    {
        if (unit == null) return;
        var go = new GameObject("MarkLabel");
        go.transform.position = unit.transform.position + Vector3.up * 1.35f;
        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.fontSize = 46;
        tm.characterSize = 0.08f;
        tm.fontStyle = FontStyle.Bold;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.font = GameFonts.GetChinese();
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            mr.sortingOrder = GameConfig.SORT_VFX + 5;
            if (tm.font != null && tm.font.material != null)
                mr.sharedMaterial = tm.font.material;
        }
        var floater = go.AddComponent<MarkLabelFloater>();
        floater.Init(color);
    }
}

/// <summary>「标记」标签飘字：小→大弹出后匀速上飘、淡出，到时自毁（池外一次性对象）。</summary>
class MarkLabelFloater : MonoBehaviour
{
    const float Life = 0.9f;
    const float RiseSpeed = 1.6f;

    Color _color;
    float _t;

    public void Init(Color color)
    {
        _color = color;
        _t = 0f;
    }

    void Update()
    {
        _t += Time.unscaledDeltaTime;
        transform.position += Vector3.up * (RiseSpeed * Time.unscaledDeltaTime);
        float alpha = Mathf.Clamp01(1f - _t / Life);
        var tm = GetComponent<TextMesh>();
        if (tm != null)
        {
            var c = tm.color;
            c.a = alpha * _color.a;
            tm.color = c;
        }
        if (_t >= Life) Destroy(gameObject);
    }
}
