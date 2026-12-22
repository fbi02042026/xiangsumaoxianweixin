using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// 战斗飘字（世界空间 TextMesh）— 方向规则定死：
/// · 我方受击：前缀「-」+ 白字 → 往左滑（或按 hitVfxFacing 修正侧向攻击）
/// · 敌方受击：红字 → 始终往受害者后方（与怪物 GetVfxFacingDir 相反）
/// · 暴击：前缀「暴击」、亮紫
/// </summary>
public class DamageTextSystem : Singleton<DamageTextSystem>, ICombatBoundSingleton
{
    public enum TextKind
    {
        OutNormal,
        OutCrit,
        InNormal,
        InCrit,
        Heal,
        Dodge,
        Gold,
        Warn
    }

    /// <summary>
    /// 伤害元素（2026-09-26 主人口径）：火焰伤害飘字橙色、冰霜伤害飘字蓝色。
    /// 只有 Fire / Ice 会覆盖飘字颜色，None 走原来的普伤/暴击配色。
    /// </summary>
    public enum DamageElement
    {
        None = 0,
        Fire = 1,
        Ice = 2
    }

    /// <summary>火焰伤害飘字：橙色。</summary>
    public static readonly Color FireTextColor = new Color(1f, 0.55f, 0.12f, 1f);
    /// <summary>冰霜伤害飘字：蓝色。</summary>
    public static readonly Color IceTextColor = new Color(0.42f, 0.80f, 1f, 1f);

    static Color ElementColor(DamageElement element)
    {
        return element == DamageElement.Ice ? IceTextColor : FireTextColor;
    }

    enum MotionPhase { Pop, Slide, Hold, Rise }

    [Header("敌方普伤 — 打在敌人身上（比己方略小 10%）")]
    public Color outNormalColor = new Color(1f, 0.22f, 0.22f, 1f);
    public int outNormalFontSize = 44;
    public float outNormalScale = 1.08f;

    [Header("我方普伤 — 打在我方身上")]
    public Color inNormalColor = new Color(1f, 1f, 1f, 1f);
    public int inNormalFontSize = 37;
    public float inNormalScale = 0.90f;

    [Header("暴击 — 亮紫（敌方暴击另 ×0.9）")]
    public Color critColor = new Color(0.78f, 0.36f, 1f, 1f);
    public int critFontSize = 58;
    public float critScale = 1.3f;
    const float EnemyTextMul = 0.9f;
    // 【2026-11-29 主人要求「战斗飘字再大点」】全套飘字的唯一统一缩放出口：
    // GetStyle 里每一种文字（敌方普伤/我方普伤/暴击/治疗/闪避/金币）的 fontSize 与 scale 都乘这个常量，
    // 改这一处 = 全部飘字等比放大，不需要逐个字段调。0.9 → 1.0（视觉约 +11%，像素字号同步变高不糊）。
    const float GlobalSizeMul = 1.0f;

    [Header("前缀 / 后缀")]
    public string incomingPrefix = "-";
    public string critPrefix = "暴击";
    public string dodgePrefix = "·";

    [Header("闪避")]
    public Color dodgeColor = new Color(0.62f, 0.72f, 0.86f, 1f);

    [Header("治疗 / 金币")]
    public Color healColor = new Color(0.35f, 1f, 0.59f, 1f);
    public int healFontSize = 34;
    public float healScale = 1.05f;
    public Color goldColor = new Color(1f, 0.85f, 0.29f, 1f);

    /// <summary>【2026-12-22 嘲讽重型版】警示飘字色（橙）：「嘲讽！」等机制警示语，比普伤红更醒目。</summary>
    public Color warnColor = new Color(1f, 0.62f, 0.15f, 1f);

    [Header("动画 — 弹出(小→冲大→回弹) / 滑出 / 停 / 上飘")]
    // 【2026-11-29 主人要求「飘字从小瞬间变大带点震动，不要一开始大再变小」】
    // 起始只有基准的 0.32 倍（先出现小字），前 45ms 瞬间冲到过冲峰值并横向压扁（挤压拉伸），
    // 之后阻尼回弹 + 轻微转体——读起来是「砸」而不是「长出来」。
    const float PopStartScaleMul = 0.32f;
    // 【2026-12-20 主人报「飘字没有冲击力」】punch 段时长：0.18s 里前 45ms 完成「瞬间冲到峰值」，
    // 参考 GameFeel punch / Combat Juice squash。总时长仍由 popDuration 控制，可调。
    const float PopPunchTime = 0.045f;
    public float popDuration = 0.18f;
    public float popOvershootNormal = 1.42f;
    public float popOvershootCrit = 1.68f;
    public float popFlashStrength = 0.55f;
    public float slideDuration = 0.11f;
    public float holdDuration = 1f;
    public float riseDuration = 0.42f;
    public float riseSpeed = 1.65f;
    public float slideDistanceNormal = 0.72f;
    public float slideDistanceCrit = 1.02f;
    public float slideDistanceDodge = 0.42f;

    [Header("弹出位置（固定槽位 + 抖动）")]
    // 【2026-12-20 主人报「弹出的范围比较零散」】纯随机散开读起来是满屏乱飘。
    // 改参考 Mytheria（cobomakesgames/blog/damage-numbers）的固定槽位法：
    // 13 个固定槽位（正上优先 → 两侧 → 下方 → 外圈），新字占「附近没有活字」的最近空槽，
    // 连击读起来是贴着受害者的一簇；13 个全满才退回小随机抖动兜底。
    public float spreadRadiusX = 0.08f;   // 槽位落定后的水平抖动幅度（世界单位）
    public float spreadRadiusY = 0.05f;   // 槽位落定后的垂直抖动幅度（世界单位）
    const float PileRadius = 0.45f;       // 槽位占用半径：槽点附近有活字即视为占用（随槽位收紧同步缩小）
    public float worldTextScale = 1.188f;

    [Header("通用")]
    public GameObject damageTextPrefab;

    Queue<DamageTextInstance> _pool = new Queue<DamageTextInstance>();
    List<DamageTextInstance> _active = new List<DamageTextInstance>();
    int _spawnSeq;   // 新字 sortingOrder 递增圈号（0~7 循环），见 SpawnDirectional
    static float _nextTextScaleMul = 1f;
    // 【2026-11-26 主人拍板「连杀 10 档飘字换色，做质变不做量变」】下一跳飘字的颜色覆盖（用后即清）。
    // null = 不覆盖，走原 GetStyle 颜色；只在 CombatJuice 连杀 10 档设置，不改变平时伤害字。
    static Color? _nextTextColorOverride;

    /// <summary>连杀等临时放大下一跳飘字（用后自动复位 1）。</summary>
    public static void SetNextTextScaleMul(float mul)
    {
        _nextTextScaleMul = Mathf.Max(1f, mul);
    }

    /// <summary>连杀等临时改下一跳飘字颜色（用后自动复位为 null）。</summary>
    public static void SetNextTextColorOverride(Color color)
    {
        _nextTextColorOverride = color;
    }

    class DamageTextInstance
    {
        public GameObject go;
        public TextMesh textMesh;
        public MeshRenderer meshRenderer;
        public TextKind kind;
        public MotionPhase phase;
        public float phaseTime;
        public float baseScale;
        public float popPeakMul;   // 过冲峰值倍率（相对 baseScale），弹出后阻尼回弹到 1
        public float slideDistance;
        public float slideDir;
        public float rotZ;         // 弹出回弹段的转体微震角度（度），出 Pop 阶段即归零
        public Vector3 origin;
        public Vector3 anchor;
        public Color baseColor;
        public Color flashColor;
        public float totalDuration;
        public float timer;
        public TextMesh outlineMesh;
        public SpriteRenderer goldIcon;   // Gold 专用：+N 右侧的抽奖币小图标（懒创建，池化复用）
        public Sprite goldIconSprite;     // 图标加载缓存（实例各存一份，防止回收后引用丢失）
    }

    public void SpawnDamageText(Vector3 pos, int damage, bool isCrit, bool victimIsAlly, int hitVfxFacing = 0)
    {
        SpawnDamageText(pos, damage, isCrit, victimIsAlly, hitVfxFacing, DamageElement.None);
    }

    /// <summary>
    /// 我方打出的暴击飘字节流计数。
    /// 【2026-10-10 主人反馈「暴击999 紫色太多」】我方暴击每 2 次只显示 1 次；
    /// 普通伤害 / 我方受击（含敌方暴击我方）不受影响，照常显示。
    /// </summary>
    static int _critShowCounter;

    /// <summary>
    /// 带元素色的伤害飘字：火 = 橙、冰 = 蓝。数字已含附加伤害（见 UnitBase.ResolveElementalBonus）。
    /// </summary>
    public void SpawnDamageText(Vector3 pos, int damage, bool isCrit, bool victimIsAlly, int hitVfxFacing, DamageElement element)
    {
        // 【2026-11-24 主人拍板「暴击放大爆屏」】原逻辑把「我方打敌方」的暴击飘字按 %2 节流 ——
        // 一半直接 return 丢掉；暴击率只有 5~8%、一关才 4~5 次暴击，再砍一半几乎看不见。
        // 现改为全部弹出（计数保留，供将来按密度限流用）。敌方暴击我方本就每次全弹，警示不变。
        if (isCrit && !victimIsAlly)
        {
            _critShowCounter++;
        }

        TextKind kind = isCrit
            ? (victimIsAlly ? TextKind.InCrit : TextKind.OutCrit)
            : (victimIsAlly ? TextKind.InNormal : TextKind.OutNormal);
        string text = FormatDamageText(damage, kind);
        // magnitude 传原始伤害值：飘字按量级放大（前期 -10 小字、后期 -1,234 大字）
        SpawnDirectional(pos, text, kind, victimIsAlly, hitVfxFacing: hitVfxFacing, element: element, magnitude: damage);
    }

    string FormatDamageText(int damage, TextKind kind)
    {
        string num = FormatWithThousands(damage);
        bool incoming = kind == TextKind.InNormal || kind == TextKind.InCrit;
        bool crit = kind == TextKind.OutCrit || kind == TextKind.InCrit;
        if (incoming && !string.IsNullOrEmpty(incomingPrefix))
            num = incomingPrefix + num;
        if (crit && !string.IsNullOrEmpty(critPrefix))
            num = critPrefix + num;
        return num;
    }

    /// <summary>
    /// 千分位分隔（1234 → 1,234）。
    /// 【2026-11-24 主人拍板「前期 -10、后期 -356，光看数字就该感到在变强」】
    /// 逗号让位数一眼可数，「破千」那一跳肉眼可见，比纯连排数字更有份量。
    /// </summary>
    static string FormatWithThousands(int v)
    {
        if (v > -1000 && v < 1000) return v.ToString();
        bool neg = v < 0;
        string digits = (neg ? -v : v).ToString();
        var sb = new System.Text.StringBuilder(digits.Length + 3);
        int c = 0;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            sb.Insert(0, digits[i]);
            if (++c % 3 == 0 && i > 0) sb.Insert(0, ',');
        }
        return neg ? "-" + sb : sb.ToString();
    }

    /// <summary>
    /// 伤害量级 → 飘字放大倍率（按位数分档，不连续缩放）。
    /// 【2026-11-24 主人拍板】「后期打一下 -356，虽然打的刀数少，但看到自己一下能掉这么多血也是增长」
    /// —— 数字本身就是成长反馈，所以要让它<b>看得见地变大</b>。
    /// <para>选分档而非对数连续缩放：让「破百 / 破千」成为两次明确可感的跳变，
    /// 同时给 1 位数留出余地（不至于满屏都是巨字把画面盖死）。</para>
    /// <para>幅度刻意收在 1.28 封顶：飘字本身还有 popOvershoot 1.42~1.68 的弹出放大，
    /// 两层叠乘过头会糊屏。传 0（治疗/金币/闪避等非伤害）恒 1。全设 1f 即恢复改动前观感。</para>
    /// </summary>
    static float MagnitudeScale(int damage)
    {
        if (damage <= 0) return 1f;
        if (damage < 10) return 0.80f;
        if (damage < 100) return 0.92f;
        if (damage < 1000) return 1.00f;
        if (damage < 10000) return 1.16f;
        return 1.28f;
    }

    public void SpawnHealText(Vector3 pos, int amount)
    {
        SpawnDirectional(pos, $"+{amount}", TextKind.Heal, victimIsAlly: true, forceUp: true);
    }

    /// <summary>
    /// 【2026-12-22 铁壁机制】自定义文本飘字（如「盾破！」），走敌方普伤样式、正上方弹出。
    /// 现有 SpawnDamageText/SpawnHealText 只认数字，这里补一个认文本的公开口，避免调用方拼数字。
    /// </summary>
    public void SpawnCustomText(Vector3 pos, string text, bool victimIsAlly, bool forceUp = false, TextKind kind = TextKind.OutNormal)
    {
        if (string.IsNullOrEmpty(text)) return;
        SpawnDirectional(pos, text, kind, victimIsAlly, forceUp);
    }

    public void SpawnDodgeText(Vector3 pos, bool victimIsAlly)
    {
        string prefix = string.IsNullOrEmpty(dodgePrefix) ? "" : dodgePrefix;
        SpawnDirectional(pos, prefix + "闪避", TextKind.Dodge, victimIsAlly);
    }

    /// <summary>
    /// 击杀发局内抽奖币的飘字（BattleManager.OnMonsterDead 调）。
    /// 【2026-10-26 主人需求】「+10金」容易误读成局外金币 → 改成「+N」纯数字，
    /// 右侧跟一个缩小的抽奖币图标（icon_draft_coin，见 <see cref="EnsureGoldIcon"/>），
    /// 与顶栏 DraftDisplay 同图，看一眼就知道涨的是抽奖币。
    /// </summary>
    public void SpawnGoldText(Vector3 pos, int amount)
    {
        SpawnDirectional(pos, $"+{amount}", TextKind.Gold, victimIsAlly: false, forceUp: true);
    }

    static bool IsCritDamage(TextKind kind) => kind == TextKind.OutCrit || kind == TextKind.InCrit;

    /// <summary>飘字滑出方向（定死）：己方略左；敌方始终往受害者后方。</summary>
    static float ResolveDamageSlideDir(bool victimIsAlly, int victimFacingDir)
    {
        if (victimIsAlly)
        {
            if (victimFacingDir != 0)
                return victimFacingDir > 0 ? 1f : -1f;
            return -1f;
        }

        int face = victimFacingDir != 0 ? victimFacingDir : 1;
        return face > 0 ? -1f : 1f;
    }

    float ResolvePopOvershootNormal() =>
        GameConfig.COMBAT_JUICE_DAMAGE_TEXT_BOOST ? 1.55f : popOvershootNormal;

    float ResolvePopOvershootCrit() =>
        GameConfig.COMBAT_JUICE_DAMAGE_TEXT_BOOST ? 1.82f : popOvershootCrit;

    float ResolveSlideDistanceNormal() =>
        GameConfig.COMBAT_JUICE_DAMAGE_TEXT_BOOST ? 0.85f : slideDistanceNormal;

    float ResolveSlideDistanceCrit() =>
        GameConfig.COMBAT_JUICE_DAMAGE_TEXT_BOOST ? 1.15f : slideDistanceCrit;

    float ResolvePopFlashStrength() =>
        GameConfig.COMBAT_JUICE_DAMAGE_TEXT_BOOST ? 0.72f : popFlashStrength;

    void SpawnDirectional(Vector3 pos, string text, TextKind kind, bool victimIsAlly, bool forceUp = false, int hitVfxFacing = 0, DamageElement element = DamageElement.None, int magnitude = 0)
    {
        GetStyle(kind, out Color color, out int fontSize, out float scale);
        // 火 / 冰附加伤害：飘字整体换成橙 / 蓝（主人 2026-09-26 口径）
        if (element != DamageElement.None)
            color = ElementColor(element);
        // 【2026-11-26】连杀档位临时换色（用后即清）：优先级高于元素色，只影响这一跳
        if (_nextTextColorOverride.HasValue)
        {
            color = _nextTextColorOverride.Value;
            _nextTextColorOverride = null;
        }

        DamageTextInstance inst = GetOrCreateInstance();
        // 【2026-12-20 主人报「弹出的范围比较零散」】固定槽位排布：正上优先 → 两侧 → 下方 → 外圈，
        // 占「附近没有活字」的第一个空槽；全满才退回小随机抖动兜底。连击是一簇，不是乱飘。
        Vector2 slot;
        bool hasSlot = ResolveFreeSlot(pos, out slot);
        float ox, oy;
        if (hasSlot)
        {
            float jx = spreadRadiusX * (kind == TextKind.Dodge ? 0.55f : 1f);
            float jy = spreadRadiusY * (kind == TextKind.Dodge ? 0.65f : 1f);
            ox = slot.x + Random.Range(-jx, jx);
            oy = slot.y + Random.Range(-jy, jy);
        }
        else
        {
            ox = Random.Range(-spreadRadiusX, spreadRadiusX);
            oy = Random.Range(0f, spreadRadiusY);
        }
        inst.origin = pos + new Vector3(ox, oy, 0f);
        inst.anchor = inst.origin;
        inst.go.transform.position = inst.origin;
        inst.textMesh.text = text;

        Font font = (kind == TextKind.Dodge || kind == TextKind.Gold || kind == TextKind.Warn || kind == TextKind.InNormal || kind == TextKind.InCrit
            || kind == TextKind.OutCrit)
            ? GameFonts.GetChinese()
            : GameFonts.GetNumber();
        if (font != null)
        {
            inst.textMesh.font = font;
            if (inst.meshRenderer != null && font.material != null)
                inst.meshRenderer.sharedMaterial = font.material;
        }

        inst.textMesh.fontSize = fontSize;
        inst.textMesh.fontStyle = FontStyle.Bold;
        inst.textMesh.color = color;
        EnsureDamageChrome(inst, text, fontSize);
        // 抽奖币飘字带小图标；其他类型复用同实例时必须收掉，防止伤害/治疗飘字残留币图
        if (kind == TextKind.Gold) EnsureGoldIcon(inst);
        else if (inst.goldIcon != null) inst.goldIcon.enabled = false;
        inst.baseColor = color;
        inst.flashColor = kind == TextKind.InNormal || kind == TextKind.InCrit
            ? Color.Lerp(color, Color.white, ResolvePopFlashStrength())
            : Color.Lerp(color, Color.white, ResolvePopFlashStrength() * 0.85f);
        inst.baseScale = scale * worldTextScale * _nextTextScaleMul * MagnitudeScale(magnitude);
        _nextTextScaleMul = 1f;
        float popMul = IsCritDamage(kind) ? ResolvePopOvershootCrit() : ResolvePopOvershootNormal();
        inst.popPeakMul = popMul;
        inst.kind = kind;
        inst.phase = MotionPhase.Pop;
        inst.phaseTime = 0f;

        if (forceUp)
            inst.slideDir = 0f;
        else
            inst.slideDir = ResolveDamageSlideDir(victimIsAlly, hitVfxFacing);

        inst.slideDistance = IsCritDamage(kind) ? ResolveSlideDistanceCrit()
            : kind == TextKind.Dodge ? slideDistanceDodge
            : ResolveSlideDistanceNormal();

        inst.totalDuration = popDuration + slideDuration + holdDuration + riseDuration;
        inst.timer = inst.totalDuration;

        inst.go.transform.localScale = Vector3.one * (inst.baseScale * PopStartScaleMul);
        inst.textMesh.color = inst.flashColor;

        // 【2026-12-20】叠字闪烁修复（Seaside Studios 手法）：同深度多条飘字绘制顺序随机会闪，
        // 每条新字 order 递增一圈（0~7 循环），新字永远压在旧字上面；币图跟自己的文字保持 +1。
        int order = GameConfig.SORT_VFX + 5 + (_spawnSeq++ & 7);
        if (inst.meshRenderer != null)
        {
            inst.meshRenderer.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            inst.meshRenderer.sortingOrder = order;
        }
        if (inst.goldIcon != null)
            inst.goldIcon.sortingOrder = order + 1;

        inst.go.SetActive(true);
        _active.Add(inst);
    }

    void EnsureDamageChrome(DamageTextInstance inst, string text, int fontSize)
    {
        if (inst == null || inst.go == null || inst.textMesh == null) return;
        inst.textMesh.fontStyle = FontStyle.Bold;

        if (inst.outlineMesh == null)
        {
            var og = new GameObject("Outline");
            og.transform.SetParent(inst.go.transform, false);
            og.transform.localPosition = new Vector3(0.04f, -0.04f, 0.02f);
            var tm = og.AddComponent<TextMesh>();
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = inst.textMesh.characterSize;
            var mr = og.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                mr.sortingOrder = GameConfig.SORT_VFX + 4;
            }
            inst.outlineMesh = tm;
        }
        inst.outlineMesh.font = inst.textMesh.font;
        inst.outlineMesh.fontSize = fontSize;
        inst.outlineMesh.fontStyle = FontStyle.Bold;
        inst.outlineMesh.text = text;
        inst.outlineMesh.color = new Color(0f, 0f, 0f, 1f);
        if (inst.outlineMesh.font != null && inst.outlineMesh.GetComponent<MeshRenderer>() != null
            && inst.outlineMesh.font.material != null)
            inst.outlineMesh.GetComponent<MeshRenderer>().sharedMaterial = inst.outlineMesh.font.material;
    }

    /// <summary>
    /// 抽奖币飘字的右侧小图标（2026-10-26 主人需求「+10 后面带一个缩小的抽奖币图标」）。
    /// <para>· 挂在飘字节点下 → 自动跟随 Pop/Slide/Rise 动画与整体缩放；</para>
    /// <para>· 尺寸 ≈ 文字渲染高 × 0.85（主人要的「缩小」），按 TextMesh 的 mesh 局部包围盒
    ///   （与节点缩放无关、设 text 后同步可得）贴着文字右缘摆，字符数变化也不会叠字；</para>
    /// <para>· 量不到包围盒（异常）就不显示图标——绝不乱摆一个错位图标。</para>
    /// </summary>
    void EnsureGoldIcon(DamageTextInstance inst)
    {
        if (inst == null || inst.go == null || inst.textMesh == null) return;
        if (inst.goldIconSprite == null)
        {
            // 与 BattleUI.Binding 顶栏 DraftDisplay 同一条加载路径（Resources 直连，真机可用）；
            // 不走 CommonIconSprites（它的 Resources 根目录没有 Art 前缀副本，真机会落空）
            inst.goldIconSprite = Resources.Load<Sprite>("UI/Art/Icons/Common/icon_draft_coin");
            if (inst.goldIconSprite == null)
                Debug.LogError("[DamageTextSystem] 抽奖币图标取不到：Art/UI/Icons/Common/icon_draft_coin —— 飘字只出数字");
        }
        if (inst.goldIconSprite == null)
            return;   // 图取不到就不带图，文字本身仍然可读

        if (inst.goldIcon == null)
        {
            var iconGo = new GameObject("GoldIcon");
            iconGo.transform.SetParent(inst.go.transform, false);
            var sr = iconGo.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            sr.sortingOrder = GameConfig.SORT_VFX + 6;   // 文字 +5、描边 +4，币图盖在最上
            inst.goldIcon = sr;
        }

        var mf = inst.textMesh.GetComponent<MeshFilter>();
        var mb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds();
        if (mb.extents.x <= 0.0001f || mb.extents.y <= 0.0001f)
        {
            inst.goldIcon.enabled = false;
            return;
        }

        float textHeight = mb.extents.y * 2f;
        float iconHeight = textHeight * 0.85f;
        float spriteHeight = inst.goldIconSprite.bounds.size.y;
        if (spriteHeight <= 0.0001f)
        {
            inst.goldIcon.enabled = false;
            return;
        }

        float s = iconHeight / spriteHeight;
        float iconHalfWidth = inst.goldIconSprite.bounds.size.x * s * 0.5f;
        float gap = textHeight * 0.18f;

        inst.goldIcon.sprite = inst.goldIconSprite;
        inst.goldIcon.transform.localScale = Vector3.one * s;
        // mesh.bounds 是局部空间：max.x = 文字右缘、center.y = 文字视觉中线（与 TextMesh anchor 无关）
        inst.goldIcon.transform.localPosition =
            new Vector3(mb.max.x + gap + iconHalfWidth, mb.center.y, 0f);
        inst.goldIcon.enabled = true;
    }

    /// <summary>
    /// 数这个点附近还活着几条飘字（四个阶段全算）。槽位排布用它判「槽点是否被占用」；
    /// 半径取得比怪与怪的间距小，免得把旁边另一只怪的飘字也算进来。
    /// </summary>
    int CountPiledNear(Vector3 pos)
    {
        int n = 0;
        float r2 = PileRadius * PileRadius;
        for (int i = 0; i < _active.Count; i++)
        {
            Vector3 d = _active[i].go.transform.position - pos;
            if (d.x * d.x + d.y * d.y <= r2) n++;
        }
        return n;
    }

    /// <summary>
    /// 固定槽位排布（2026-12-20 主人报「弹出的范围比较零散」）：
    /// 参考 Mytheria（cobomakesgames/blog/damage-numbers）「每个新数字取目标周围 13 个固定位置里
    /// 最近的一个空位：正上优先，然后两侧、下方、外圈」。按 SpawnSlots 顺序找第一个
    /// 「附近没有活字」的空槽；13 个全满返回 false，调用方退回小随机抖动兜底。
    /// </summary>
    bool ResolveFreeSlot(Vector3 pos, out Vector2 slot)
    {
        for (int i = 0; i < SpawnSlots.Length; i++)
        {
            Vector3 slotPos = pos + new Vector3(SpawnSlots[i].x * SlotShrink, SpawnSlots[i].y * SlotShrink, 0f);
            if (CountPiledNear(slotPos) == 0)
            {
                slot = SpawnSlots[i];
                return true;
            }
        }
        slot = default;
        return false;
    }

    /// <summary>
    /// 【2026-12-20 主人「被数量多的敌人打会显示一大片受击伤害，看的别扭，让受击伤害都往一个点飘 / 缩小范围」】
    /// 槽位整体收紧系数：13 槽从 ±0.88 收到 ±0.44，多个敌人同时砸主角时飘字聚成一团，
    /// 弹出后靠滑出动画自然散开；不再铺成一大片。想再收/放只改这一个常量。
    /// </summary>
    const float SlotShrink = 0.5f;

    /// <summary>固定槽位：正上（首选）→ 两侧 → 下方 → 外圈（世界单位，贴着受害者；×SlotShrink 收紧）。</summary>
    static readonly Vector2[] SpawnSlots = new Vector2[]
    {
        new Vector2(0f, 0.55f),                       // 正上（首选）
        new Vector2(-0.42f, 0.30f), new Vector2(0.42f, 0.30f),
        new Vector2(-0.58f, -0.10f), new Vector2(0.58f, -0.10f),
        new Vector2(-0.30f, -0.40f), new Vector2(0.30f, -0.40f),
        new Vector2(0f, -0.62f),
        new Vector2(-0.88f, 0.52f), new Vector2(0.88f, 0.52f),   // 外圈
        new Vector2(-0.88f, -0.22f), new Vector2(0.88f, -0.22f),
        new Vector2(0f, 0.85f),
    };

    void GetStyle(TextKind kind, out Color color, out int fontSize, out float scale)
    {
        switch (kind)
        {
            case TextKind.OutCrit:
                color = critColor;
                fontSize = Mathf.RoundToInt(critFontSize * EnemyTextMul * GlobalSizeMul);
                scale = critScale * EnemyTextMul * GlobalSizeMul;
                break;
            case TextKind.InCrit:
                color = critColor;
                fontSize = Mathf.RoundToInt(critFontSize * 0.8f * GlobalSizeMul);
                scale = critScale * 0.8f * GlobalSizeMul;
                break;
            case TextKind.InNormal:
                color = inNormalColor;
                fontSize = Mathf.RoundToInt(inNormalFontSize * GlobalSizeMul);
                scale = inNormalScale * GlobalSizeMul;
                break;
            case TextKind.Heal:
                color = healColor;
                fontSize = Mathf.RoundToInt(healFontSize * GlobalSizeMul);
                scale = healScale * GlobalSizeMul;
                break;
            case TextKind.Dodge:
                color = dodgeColor;
                fontSize = Mathf.RoundToInt(28 * GlobalSizeMul);
                scale = 0.88f * GlobalSizeMul;
                break;
            case TextKind.Gold:
                color = goldColor;
                fontSize = Mathf.RoundToInt(30 * GlobalSizeMul);
                scale = 0.98f * GlobalSizeMul;
                break;
            case TextKind.Warn:
                color = warnColor;
                fontSize = Mathf.RoundToInt(50 * GlobalSizeMul);
                scale = 1.2f * GlobalSizeMul;
                break;
            default:
                color = outNormalColor;
                fontSize = Mathf.RoundToInt(outNormalFontSize * GlobalSizeMul);
                scale = outNormalScale * GlobalSizeMul;
                break;
        }
    }

    DamageTextInstance GetOrCreateInstance()
    {
        if (_pool.Count > 0)
            return _pool.Dequeue();

        if (damageTextPrefab != null)
        {
            GameObject go = Instantiate(damageTextPrefab, transform);
            TextMesh tm = go.GetComponent<TextMesh>() ?? go.GetComponentInChildren<TextMesh>();
            return new DamageTextInstance
            {
                go = go,
                textMesh = tm,
                meshRenderer = go.GetComponent<MeshRenderer>()
            };
        }

        GameObject fallbackGo = new GameObject("DamageText");
        fallbackGo.transform.SetParent(transform);
        TextMesh fallbackTm = fallbackGo.AddComponent<TextMesh>();
        fallbackTm.anchor = TextAnchor.MiddleCenter;
        fallbackTm.alignment = TextAlignment.Center;
        fallbackTm.font = GameFonts.GetNumber();
        fallbackTm.fontSize = 42;
        fallbackTm.fontStyle = FontStyle.Bold;
        fallbackTm.characterSize = 0.08f;
        fallbackTm.color = Color.white;
        MeshRenderer mr = fallbackGo.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            if (fallbackTm.font != null && fallbackTm.font.material != null)
                mr.sharedMaterial = fallbackTm.font.material;
            mr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            mr.sortingOrder = GameConfig.SORT_VFX + 5;
        }
        return new DamageTextInstance { go = fallbackGo, textMesh = fallbackTm, meshRenderer = mr };
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            DamageTextInstance inst = _active[i];
            inst.timer -= dt;
            inst.phaseTime += dt;
            // 位移从生成起累计（Pop 阶段就开滑），不再第一帧停在单位身上等 popDuration。
            // 与 Slide 共用这条时间轴，阶段切换时位置连续、不回跳。
            float moveElapsed = inst.totalDuration - inst.timer;

            Vector3 pos = inst.anchor;
            float alpha = 1f;
            float scale = inst.baseScale;
            float squashX = 1f, squashY = 1f;

            switch (inst.phase)
            {
                case MotionPhase.Pop:
                {
                    float u = popDuration <= 0.0001f ? 1f : Mathf.Clamp01(inst.phaseTime / popDuration);
                    // 【2026-12-20 主人报「飘字没有冲击力」】参考 GameFeel punch / Combat Juice squash：
                    // 前 PopPunchTime 内「啪」地瞬间冲到过冲峰值并横向压扁（挤压拉伸），
                    // 之后阻尼回弹 + 轻微转体——读起来是「砸」而不是「长出来」。
                    if (inst.phaseTime < PopPunchTime)
                    {
                        float punchT = Mathf.Clamp01(inst.phaseTime / PopPunchTime);
                        scale = inst.baseScale * inst.popPeakMul;
                        squashX = 1f + 0.06f * (1f - punchT);   // 横向先压后松
                        squashY = 1f - 0.06f * (1f - punchT);   // 纵向先拉后松
                        inst.rotZ = 0f;
                    }
                    else
                    {
                        float t = Mathf.Clamp01((inst.phaseTime - PopPunchTime) / Mathf.Max(popDuration - PopPunchTime, 0.0001f));
                        float wobble = Mathf.Exp(-4.5f * t) * Mathf.Cos(t * Mathf.PI * 2f);
                        scale = inst.baseScale * (1f + (inst.popPeakMul - 1f) * wobble);
                        // 转体微震：过冲回弹段 ±3°（暴击 ±4.5°），出 Pop 即归零
                        inst.rotZ = wobble * (IsCritDamage(inst.kind) ? 4.5f : 3f);
                        squashX = 1f;
                        squashY = 1f;
                    }
                    float ease = 1f - (1f - u) * (1f - u);
                    inst.textMesh.color = Color.Lerp(inst.flashColor, inst.baseColor, ease);
                    float su = slideDuration <= 0.0001f ? 1f : Mathf.Clamp01(moveElapsed / slideDuration);
                    float slideEase = 1f - (1f - su) * (1f - su);
                    pos = inst.slideDir == 0f
                        ? inst.origin + Vector3.up * (inst.slideDistance * 0.35f * slideEase)
                        : inst.origin + Vector3.right * (inst.slideDir * inst.slideDistance * slideEase);
                    if (inst.phaseTime >= popDuration)
                    {
                        inst.phase = MotionPhase.Slide;
                        inst.phaseTime = 0f;
                    }
                    break;
                }
                case MotionPhase.Slide:
                {
                    float u = slideDuration <= 0.0001f ? 1f : Mathf.Clamp01(moveElapsed / slideDuration);
                    float ease = 1f - (1f - u) * (1f - u);
                    if (inst.slideDir == 0f)
                        pos = inst.origin + Vector3.up * (inst.slideDistance * 0.35f * ease);
                    else
                        pos = inst.origin + Vector3.right * (inst.slideDir * inst.slideDistance * ease);
                    if (inst.phaseTime >= slideDuration)
                    {
                        inst.anchor = pos;
                        inst.phase = MotionPhase.Hold;
                        inst.phaseTime = 0f;
                    }
                    break;
                }
                case MotionPhase.Hold:
                    pos = inst.anchor;
                    if (inst.phaseTime >= holdDuration)
                    {
                        inst.phase = MotionPhase.Rise;
                        inst.phaseTime = 0f;
                    }
                    break;
                case MotionPhase.Rise:
                {
                    float u = riseDuration <= 0.0001f ? 1f : Mathf.Clamp01(inst.phaseTime / riseDuration);
                    pos = inst.anchor + Vector3.up * (riseSpeed * inst.phaseTime);
                    alpha = 1f - u;
                    break;
                }
            }

            inst.go.transform.position = pos;
            inst.go.transform.localScale = new Vector3(scale * squashX, scale * squashY, scale);
            if (inst.phase != MotionPhase.Pop) inst.rotZ = 0f;
            inst.go.transform.rotation = Quaternion.Euler(0f, 0f, inst.rotZ);

            Color c = inst.textMesh.color;
            c.a = Mathf.Clamp01(alpha) * inst.baseColor.a;
            inst.textMesh.color = c;
            if (inst.outlineMesh != null)
            {
                var oc = inst.outlineMesh.color;
                oc.a = c.a;
                inst.outlineMesh.color = oc;
            }
            if (inst.goldIcon != null)
            {
                var ic = inst.goldIcon.color;
                ic.a = c.a;   // 淡出节奏与文字完全一致（c.a 已含 baseColor.a）
                inst.goldIcon.color = ic;
            }

            if (inst.timer <= 0f)
            {
                inst.go.SetActive(false);
                _active.RemoveAt(i);
                _pool.Enqueue(inst);
            }
        }
    }
}
