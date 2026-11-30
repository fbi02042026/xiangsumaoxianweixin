using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// 角色槽位UI（玩家/佣兵头像 + 血条 + 技能能量环）
/// 玩家槽位：点击头像释放技能，能量环显示进度，满时金色描边
/// </summary>
[System.Serializable]
public class CharacterSlotUI
{
    public GameObject root;             // 槽位根对象
    public Image portrait;              // 头像图标（不改头像框）
    /// <summary>
    /// 头像框：预制体里叫 PlayerSlot 的那层（玩家槽 root 本身就是它，佣兵槽是 root 下的子节点）。
    /// 它不是头像图层，别拿它当头像用；这里只换框图，不改尺寸、不新增节点。
    /// </summary>
    public Image frameImage;
    public GameObject portraitPlaceholder; // 占位图
    public Image energyRing;            // 圆形能量环（可选）
    // 【2026-10-07 主人拍板删除】glowBorder（头像外圈那个「技能好了」的金色大圆圈）。
    // 主人原话：「是个金色的大圆圈，如果是技能好的就去掉，不用显示；cd 好了、释放条件允许就自动释放。」
    // 自动释放不需要「就绪提示」——玩家点了也没用，那圈金环只会糊住头像。整条链路删除，不留开关。
    public Text levelLabel;             // 等级标签 "Lv.4"
    /// <summary>
    /// 【2026-11-26 主人拍板】每张佣兵卡（MercSlot1~3）下美术各摆了一个 effect 粒子节点（内含 MagicDust，非循环 2 秒）。
    /// 只用于「佣兵升级」时播一次，绑定后默认收起；不补建，取不到只报错。玩家槽没有这层。
    /// </summary>
    public GameObject levelUpEffect;
    public Text nameText;               // 角色名（签名后延用）
    public Image hpBarFill;             // 血条填充 HPBarFill
    public Text hpText;                 // HP数值 "28/28"
    public Image lanBarFill;            // 蓝条/技能能量 lanBarFill（佣兵槽改作绿色经验条）
    /// <summary>
    /// 【2026-11-28 主人拍板】true = 本槽血条下那条改显佣兵战斗经验（绿条），
    /// SetEnergy 对这类槽整体停写，避免与经验条抢同一个 lanBarFill。
    /// 绑定时按根节点名 MercSlot* 自动置位；玩家槽保持 false。
    /// </summary>
    public bool ExpBarMode { get; set; }
    /// <summary>未解锁/空槽时为 false，蓝条强制保持 0</summary>
    public bool EnergyEnabled { get; private set; } = true;
    public Text lanText;                // 蓝条文字
    public GameObject lockedOverlay;    // 锁定遮罩（预制体没有时运行时补建）
    /// <summary>
    /// 「未解锁 / 没抽中佣兵」遮罩：美术在 MercSlot1 / MercSlot2 下摆的那层，节点名 <c>EmptyMask</c>。
    /// 【2026-10-08 主人拍板】佣兵槽只有两种状态：<b>有佣兵</b> / <b>未解锁</b>，
    /// 没有「已解锁但没佣兵」这一种。所以这层的语义就一句话 ——
    /// <b>没抽中佣兵入队就露出，抽中入队就收掉</b>。
    /// 出口：ShowEmpty / ShowUnavailable / SetLocked(true) 露；UpdateSlot（真有角色）收。
    /// 玩家槽没有这层，取不到就什么都不做，<b>不补建</b>。
    /// </summary>
    public GameObject emptyMask;
    const string EmptyMaskNodeName = "EmptyMask";
    /// <summary>遮罩缺失只报一次：UpdateSlot 每次刷血条都会走到，逐帧 LogError 会刷爆控制台。</summary>
    static bool _emptyMaskMissingLogged;
    /// <summary>右上角技能小图标：佣兵技能的标识，自动释放。</summary>
    public Image skillBadge;

    // ============================================================
    // 常驻战力（玩家头像下面的「战斗力」节点）
    // 【2026-10-08 主人拍板】美术节点由主人在预制体里摆好（BattleUI > … > PlayerSlot > 战斗力），
    // 代码只负责按位换数字图 —— 不再运行时 new GameObject 建树、不再 Resources.Load 图集。
    // 标题「战斗力」三个字是节点 zhandouli 的静态贴图，代码不碰。
    // 佣兵槽没有这层，字段留空（取不到就 LogError，不补建）。
    // ============================================================
    /// <summary>战力数字位：预制体「战斗力」节点下摆好的 6 个 Image（第 0 位是最高位）。</summary>
    public Image[] powerDigitSlots;
    /// <summary>
    /// 战力数字艺术字：<c>[i]</c> 必须是数字 i 的子图（<c>战斗力_0</c> … <c>战斗力_9</c>），
    /// 顺序错一位数字就全错。
    /// </summary>
    public Sprite[] powerDigitSprites;

    // ============================================================
    // 蓝色盾条（抵扣型护盾：先扣盾、再扣血）
    // 【2026-11-28 主人拍板】从「血条下方 4px 的一条」改成<b>直接叠在血条上</b>：
    // 有盾时蓝色条盖住血条，盾量减少蓝色缩短、下面的血条跟着露出来；没盾整层隐藏。
    // 盾条不画底色（否则会把血条整条遮死），只一层半透明蓝。
    // 一键关掉整条盾条：CharacterSlotUI.ShieldBarEnabled = false。
    // ============================================================
    /// <summary>盾条总开关：置 false 则三个角色槽都不再显示盾条。</summary>
    public static bool ShieldBarEnabled = true;
    const string ShieldBarNodeName = "ShieldBar";
    /// <summary>盾条填充色（半透明蓝，能透出底下的血条）。</summary>
    static readonly Color ShieldBarFillColor = new Color(0.30f, 0.68f, 1.00f, 0.82f);

    GameObject _shieldBarRoot;
    Image _shieldBarFill;

    /// <summary>职业图标：预制体节点 xuetiaodi/职业icon（玩家 = 所选职业，佣兵 = 佣兵职业）。</summary>
    public Image jobIcon;

    private float _lastEnergy = 0f;
    /// <summary>整体压暗前记录的每个 Graphic 原始颜色，解锁时按原样还原。</summary>
    readonly System.Collections.Generic.Dictionary<Graphic, Color> _dimBackup =
        new System.Collections.Generic.Dictionary<Graphic, Color>();
    /// <summary>当前是否已整体压暗（避免每帧重复遍历）。</summary>
    bool _dimmed;
    /// <summary>
    /// 压暗强度：先记录原始色再按系数相乘（不写死颜色），与 DailyLoginUI.EnableCellDim、
    /// SkillAvatarUI.EmptySlotDimK 同款 k=0.45，落在主人给的 0.45~0.5 惯例区间内。
    /// 只影响被压暗的槽（未招募 / 空槽 / 未解锁），已雇佣槽不参与。
    /// </summary>
    const float DimScale = 0.45f;

    /// <summary>
    /// 未招募（未解锁 / 空槽）佣兵槽 =「玩家那一套外观 + 没有头像 + 整体压暗」总开关（2026-09-26 主人最新口径）。
    /// 口径变化记录：
    ///   ① 更早：未雇佣态点亮 portraitPlaceholder（RuntimeUiArt.Disc 深灰圆盘 0.28,0.27,0.32,0.9）当底框；
    ///   ② 2026-09-26 早些时候：主人要求「未雇佣底框用白色」，于是加了 UnhiredFrameWhite +
    ///      PaintUnhiredFrame 把那个盘置白并挡掉整体压暗 —— 该方向已被主人否掉
    ///      （一大块白/灰圆盘太抢眼，像多顶了一个头像）；
    ///   ③ 现在：底框一律不置白，头像位直接留白；血条 / 能量条 / 技能位照抄玩家槽保留；
    ///      「未招募」只靠 ApplyDim 整体压暗 + 锁图标表达。
    /// 一键回退：置 false（回到「点亮占位圆盘」的旧表现）。
    /// </summary>
    public static bool UnhiredShowPlayerLook = true;

    /// <summary>
    /// 更新槽位显示
    /// </summary>
    public void UpdateSlot(string name, int level, float currentHp, float maxHp, bool showLevel = false)
    {
        if (root == null) return;
        root.SetActive(true);
        ApplyDim(false);
        // 槽里真有角色（玩家 / 佣兵 / 阵亡佣兵都走这里）→ 收掉「未解锁、没佣兵」那层遮罩。
        // 挂在这儿最稳：抽中佣兵后任何一处刷新血条 / 名字都会走到，不会漏关。
        SetEmptyMask(false);
        var le = root.GetComponent<UnityEngine.UI.LayoutElement>();
        if (le != null) le.ignoreLayout = false;

        SetName(name);
        if (levelLabel != null)
        {
            levelLabel.gameObject.SetActive(showLevel);
            if (showLevel)
                levelLabel.text = $"Lv{level}";
        }
        if (hpText != null)
        {
            hpText.gameObject.SetActive(true);
            // 【2026-11-11 主人拍板】阵亡当帧伤害溢出会把 currentHp 打成负数（日志实锤 -17/max=336），
            // 血量数字一律钳到 ≥0；唯一出口在这里，主角/佣兵/阵亡占位所有槽共用，别处不再钳。
            hpText.text = $"{Mathf.RoundToInt(Mathf.Max(0f, currentHp))}";
        }
        if (hpBarFill != null)
        {
            float ratio = maxHp > 0 ? currentHp / maxHp : 0;
            hpBarFill.enabled = true;
            hpBarFill.fillAmount = Mathf.Clamp01(ratio);
        }
        if (lanText != null) lanText.gameObject.SetActive(true);
        if (lanBarFill != null) lanBarFill.enabled = true;
    }

    /// <summary>
    /// 角色名的<b>唯一出口</b>：空值清空并隐藏节点，有值则赋值并显示。
    /// 2026-10-06 主人拍板：空槽 / 未解锁 / 未招募这些分支之前只清了等级和血蓝，
    /// 漏清 nameText，导致预制体默认名或上一局残留的名字一直挂着；
    /// 此后任何地方都不许再直接碰 nameText（绑定处除外），一律走这里。
    /// </summary>
    /// <summary>nameText 缺失只报一次：UpdateSlot 每次刷血条都会走到这里，每帧 LogError 会刷爆控制台。</summary>
    static bool _nameTextMissingLogged;

    public void SetName(string name)
    {
        if (nameText == null)
        {
            if (!_nameTextMissingLogged)
            {
                _nameTextMissingLogged = true;
                Debug.LogError("[CharacterSlotUI] SetName 拿不到 nameText，节点缺失，名字无法显示（只报一次）");
            }
            return;
        }
        if (string.IsNullOrEmpty(name))
        {
            nameText.text = "";
            nameText.gameObject.SetActive(false);
            return;
        }
        nameText.text = name;
        nameText.gameObject.SetActive(true);
    }

    /// <summary>
    /// 【2026-10-19 主人拍板「佣兵的名字应该随稀有度」】名字上色出口：只佣兵槽调用，
    /// 色值走 RarityPalette（普通灰白 / 稀有蓝 / 传奇橙金），与头顶名签同一张色表。
    /// 玩家槽不调，保持预制体原色。nameText 缺失静默跳过（SetName 已报过错，这里不重复刷屏）。
    /// </summary>
    public void SetNameColor(Color c)
    {
        if (nameText == null) return;
        nameText.color = c;
    }

    /// <summary>
    /// 设置头像图片（只换图，不动排版）。
    /// 预制体里美术摆的是 sizeDelta 200×200 + localScale 0.7，头像资源本身也是 200×200 —— 直接换图即可，
    /// 不要再改 preserveAspect / 加 AspectRatioFitter / 抹 localScale，否则头像会比预制体明显大一圈。
    /// </summary>
    public void SetPortrait(Sprite icon)
    {
        if (portrait != null)
        {
            portrait.type = Image.Type.Simple;
            portrait.sprite = icon;
            portrait.gameObject.SetActive(icon != null);
            portrait.color = Color.white;
        }
        if (portraitPlaceholder != null && portrait != null && portraitPlaceholder != portrait.gameObject)
            portraitPlaceholder.SetActive(icon == null);
    }

    /// <summary>换头像框（普通灰白 / 稀有蓝 / 传奇橙金）。只换图，不动 rect、不加节点。</summary>
    public void SetFrame(Sprite frame)
    {
        if (frameImage == null) return;
        frameImage.sprite = frame;
        // 不改 preserveAspect：预制体里框设的是 0（填满 170×100），改成 1 会留白、跟美术摆的不一样
        frameImage.enabled = frame != null;
    }

    /// <summary>
    /// 职业 icon 不拉伸：在<b>预制体已经给好的框</b>里按 sprite 真实宽高比收敛。
    ///
    /// <para>为什么不能用 <c>SetNativeSize()</c>：它把 RectTransform 直接改成 sprite 的<b>原始像素尺寸</b>，
    /// 等于把主人在预制体里调好的那一框整个盖掉（违铁律 2：预制体有值 → 代码不写），
    /// 图一大就顶出框、再叠上父级缩放，看着就是「被拉伸」。</para>
    ///
    /// <para>这里以预制体（或代码兜底）给的 <c>sizeDelta</c> 当<b>天花板</b>：
    /// 框比图宽就按高定宽，框比图高就按宽定高 —— 图永远完整、比例永远对、也不超出主人摆的位置。</para>
    /// </summary>
    static void FitJobIconNoStretch(Image img)
    {
        if (img == null || img.sprite == null) return;
        var rt = img.rectTransform;

        float boxW = Mathf.Max(1f, rt.sizeDelta.x);
        float boxH = Mathf.Max(1f, rt.sizeDelta.y);
        var r = img.sprite.rect;
        float spr = Mathf.Max(0.01f, r.width / Mathf.Max(1f, r.height));

        float w = boxW, h = boxH;
        if (boxW / boxH > spr) w = boxH * spr;   // 框偏宽 → 以高为准收窄
        else                   h = boxW / spr;   // 框偏高 → 以宽为准收矮

        rt.sizeDelta = new Vector2(w, h);
    }

    static void FitPortraitNoStretch(Image img)
    {
        if (img == null) return;
        var rt = img.rectTransform;
        // 用 FitInParent 保证正方形/矩形框里不横向拉伸像素图
        var fitter = img.GetComponent<AspectRatioFitter>();
        if (fitter == null) fitter = img.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        if (img.sprite != null)
        {
            var r = img.sprite.rect;
            fitter.aspectRatio = Mathf.Max(0.01f, r.width / Mathf.Max(1f, r.height));
        }
        else
            fitter.aspectRatio = 1f;
        rt.localScale = Vector3.one;
    }

    /// <summary>
    /// 未解锁遮罩：新预制体里没有这个节点，运行时补一个全拉伸的半透明黑底 + 居中文案。
    /// 默认隐藏，由 SetLocked / ShowUnavailable / KeepArtistDefault 决定显隐。
    /// </summary>
    public void EnsureLockedOverlay()
    {
        if (lockedOverlay != null || root == null) return;

        // 【2026-10-08 主人拍板】佣兵槽的「未解锁」已经由美术那层 EmptyMask（黑幕 + suo 锁）表达，
        // 运行时<b>不再补建</b> LockedOverlay —— 否则未解锁态会同时冒出两把锁（运行时一把 + suo 一把）。
        // 玩家槽没有 EmptyMask，仍走下面补建那套，行为不变。
        EnsureEmptyMask();
        if (emptyMask != null) return;

        Transform exist = root.transform.Find("LockedOverlay");
        GameObject go;
        if (exist != null)
        {
            go = exist.gameObject;
            // 旧节点是「半透明黑遮罩 + 未解锁文案」：按需求去掉那层遮罩，只留一把锁。
            var oldImg = go.GetComponent<Image>();
            if (oldImg != null) oldImg.color = new Color(0f, 0f, 0f, 0f);
            ApplyLockIcon(go.transform);
        }
        else
        {
            go = new GameObject("LockedOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(38f, 38f);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.color = Color.white;
            img.sprite = RuntimeLockSprite.Get();
        }
        lockedOverlay = go;
        go.transform.SetAsLastSibling();
        go.SetActive(false);
    }

    /// <summary>
    /// 按名字找回 EmptyMask 节点：<b>先直接子级、再往下深找</b>，命中即缓存。
    /// 取不到只 LogError，<b>不补建</b>（这层是美术摆的，代码不该替它造）。
    /// </summary>
    public void EnsureEmptyMask()
    {
        if (emptyMask != null || root == null) return;
        var t = FindChildByName(root.transform, EmptyMaskNodeName);
        if (t == null)
        {
            // 只有佣兵槽才「应该有」这层（美术摆在 MercSlot1 / MercSlot2 下）；玩家槽本来就没有，
            // 静默跳过即可 —— 否则每局开局都会白刷一条报错。
            bool isMercSlot = root.name.IndexOf("MercSlot", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (isMercSlot && !_emptyMaskMissingLogged)
            {
                _emptyMaskMissingLogged = true;
                Debug.LogError($"[CharacterSlotUI] 佣兵槽 {root.name} 下找不到遮罩节点 {EmptyMaskNodeName}，显隐无法控制（只报一次）");
            }
            return;
        }
        emptyMask = t.gameObject;
    }

    /// <summary>
    /// 遮罩显隐：<paramref name="on"/> = true 露出（未解锁 / 空槽 / 未招募），false 收掉（槽里有佣兵）。
    /// </summary>
    public void SetEmptyMask(bool on)
    {
        EnsureEmptyMask();
        if (emptyMask != null) emptyMask.SetActive(on);
    }

    /// <summary>先找直接子级再递归，避免抓到深层同名节点。</summary>
    static Transform FindChildByName(Transform parent, string nodeName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c != null && string.Equals(c.name, nodeName, System.StringComparison.OrdinalIgnoreCase))
                return c;
        }
        for (int i = 0; i < parent.childCount; i++)
        {
            var hit = FindChildByName(parent.GetChild(i), nodeName);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>把已有 LockedOverlay 节点改造成「居中显示一把锁」。</summary>
    static void ApplyLockIcon(Transform overlay)
    {
        if (overlay == null) return;
        var icon = overlay.Find("LockIcon");
        GameObject iconGo;
        if (icon != null)
        {
            iconGo = icon.gameObject;
        }
        else
        {
            iconGo = new GameObject("LockIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(overlay, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = Vector2.zero;
            irt.sizeDelta = new Vector2(38f, 38f);
        }
        var img = iconGo.GetComponent<Image>();
        if (img != null)
        {
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.color = Color.white;
            img.sprite = RuntimeLockSprite.Get();
        }
        iconGo.SetActive(true);
        // 旧的「未解锁」文案节点不再使用
        for (int i = 0; i < overlay.childCount; i++)
        {
            var child = overlay.GetChild(i);
            if (child != null && child != iconGo.transform && child.name != "LockIcon")
                child.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 整槽「全部暗掉」：把槽里所有 Image/Text 的颜色按 DimScale 压暗，解锁时按备份原样还原。
    /// 2026-09-26 主人最新口径：锁图标（lockedOverlay）也跟着一起压暗 —— 它的语义就是「未招募」，
    /// 跟整槽同一套明暗才协调（0.45 只压暗不隐身，锁仍看得清）。
    /// </summary>
    void ApplyDim(bool dim)
    {
        if (root == null) return;
        if (dim == _dimmed) return;
        _dimmed = dim;
        var graphics = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            var g = graphics[i];
            if (g == null) continue;
            Color origColor;
            if (!_dimBackup.TryGetValue(g, out origColor))
            {
                origColor = g.color;
                _dimBackup[g] = origColor;
            }
            g.color = dim
                ? new Color(origColor.r * DimScale, origColor.g * DimScale, origColor.b * DimScale, origColor.a)
                : origColor;
        }
    }

    /// <summary>
    /// 未招募态的头像位：直接留白 —— 头像关掉，占位盘（那个深灰/白圆盘）也不点亮。
    /// 2026-09-26 主人口径：未招募槽就是「玩家那一套，除了头像没有」，头像位不该再顶一个圆盘。
    /// 已废弃的两个方向：① 点亮 portraitPlaceholder 深灰盘；② 把那个盘置白 —— 都不再使用，底框不置白。
    /// </summary>
    void ApplyUnhiredPortrait()
    {
        if (portrait != null) portrait.gameObject.SetActive(false);
        if (portraitPlaceholder == null) return;
        // 开关关掉 = 回退到「点亮占位圆盘」的旧表现；默认关掉圆盘，头像位留白。
        portraitPlaceholder.SetActive(!UnhiredShowPlayerLook);
    }

    /// <summary>
    /// 未招募态也要「玩家那一套」：血条 / 蓝条（能量条）的条本体保留可见，只是 0 填充 + 空文字，
    /// 不整条隐藏 —— 隐藏了就只剩空框，跟左边玩家槽长得不一样。
    /// </summary>
    void KeepBarGraphicsVisible()
    {
        if (hpBarFill != null)
        {
            hpBarFill.enabled = true;
            hpBarFill.fillAmount = 0f;
        }
        if (lanBarFill != null)
        {
            lanBarFill.enabled = true;
            lanBarFill.fillAmount = 0f;
        }
    }

    /// <summary>
    /// 右上角技能小图标。必须挂在头像的「父节点」上 —— 头像自己被 FitPortraitNoStretch
    /// 加了 AspectRatioFitter，挂在它身上会被按原图比例拉变形。
    /// </summary>
    public void EnsureSkillBadge()
    {
        if (skillBadge != null || portrait == null) return;

        Transform holder = portrait.transform.parent != null ? portrait.transform.parent : root.transform;
        Transform exist = holder.Find("SkillBadge");
        GameObject go;
        if (exist != null)
        {
            go = exist.gameObject;
        }
        else
        {
            go = new GameObject("SkillBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(holder, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-13f, -13f);
            rt.sizeDelta = new Vector2(28f, 28f);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;   // 只按比例缩放，不改原图尺寸
            img.sprite = null;
            img.color = Color.white;
        }
        skillBadge = go.GetComponent<Image>();
        go.transform.SetAsLastSibling();
        go.SetActive(false);
    }

    /// <summary>设置/清除右上角技能图标；给 null 就隐藏。</summary>
    public void SetSkillBadge(Sprite icon)
    {
        if (skillBadge == null) EnsureSkillBadge();
        if (skillBadge == null) return;
        skillBadge.preserveAspect = true;
        skillBadge.sprite = icon;
        skillBadge.color = icon != null ? Color.white : new Color(1f, 1f, 1f, 0f);
        skillBadge.gameObject.SetActive(icon != null);
    }

    /// <summary>
    /// 【2026-11-09】佣兵头像左上角「羁绊」角标。挂点照 EnsureSkillBadge 同款：
    /// 头像自己带 AspectRatioFitter，必须挂它的父节点才不会按原图比例被拉变形。
    /// </summary>
    public void SetBondBadge(string hireId)
    {
        Transform holder = portrait != null && portrait.transform.parent != null
            ? portrait.transform.parent
            : (root != null ? root.transform : null);
        if (holder == null)
        {
            Debug.LogError("[CharacterSlotUI] 头像父节点缺失，羁绊角标挂不上");
            return;
        }
        // 未解锁 / 空槽传 null 是正常状态：只复位显隐，不刷错误日志
        if (string.IsNullOrEmpty(hireId))
        {
            var badge = holder.Find(BondBadge.NodeName);
            if (badge != null) badge.gameObject.SetActive(false);
            return;
        }
        BondBadge.Apply(holder as RectTransform, hireId);
    }

    /// <summary>设置职业图标；给 null 就隐藏节点（不显示占位白块）。</summary>
    public void SetJobIcon(Sprite icon)
    {
        if (jobIcon == null) return;
        jobIcon.preserveAspect = true;
        jobIcon.raycastTarget = false;
        jobIcon.sprite = icon;
        // 【2026-10-07 主人拍板】职业 icon 直接写死 42×50（主人给定），不再按贴图比例 fit。
        // 改前走 FitJobIconNoStretch（按贴图比例收进美术摆的 sizeDelta 框里），主人看到的仍是拉伸。
        // preserveAspect 关掉：贴图本就是 42×50，按这尺寸 1:1 摆即为原比例，留着它反而可能留白。
        if (icon != null)
        {
            jobIcon.rectTransform.sizeDelta = JobIconFixedSize;
            jobIcon.preserveAspect = false;
        }
        jobIcon.color = icon != null ? Color.white : new Color(1f, 1f, 1f, 0f);
        jobIcon.gameObject.SetActive(icon != null);
        // 只打一次：UpdateCharacterSlots 每次刷血条都会调到这里，逐帧打印会刷爆控制台
        if (icon != null && !_jobIconScaleLogged)
        {
            _jobIconScaleLogged = true;
            LogJobIconScale(jobIcon.rectTransform);
        }
    }

    /// <summary>
    /// 【2026-10-07 主人拍板】职业 icon 的<b>固定尺寸</b> 42×50（主人给定的数，改这一个就行）。
    /// 贴图本身就是 42×50，按这个尺寸 1:1 摆正好不拉伸；不再走「按贴图比例收进框」的那套。
    /// </summary>
    static readonly Vector2 JobIconFixedSize = new Vector2(42f, 50f);

    /// <summary>职业 icon 的缩放链日志只打一次（见 SetJobIcon）。</summary>
    static bool _jobIconScaleLogged;

    /// <summary>
    /// 只打印职业 icon 的 sizeDelta 与父链 localScale 供排查（父链非等比缩放会让 SetNativeSize 之后仍旧变形）。
    /// 2026-10-06 主人拍板：只打日志，不擅自改别人的节点。
    /// </summary>
    static void LogJobIconScale(RectTransform rt)
    {
        if (rt == null) return;
        var chain = new System.Text.StringBuilder();
        Transform t = rt;
        while (t != null)
        {
            var s = t.localScale;
            bool nonUniform = Mathf.Abs(s.x - s.y) > 0.0001f || Mathf.Abs(s.y - s.z) > 0.0001f;
            chain.Append(t.name).Append('(').Append(s.x.ToString("F3")).Append(',')
                 .Append(s.y.ToString("F3")).Append(',').Append(s.z.ToString("F3"))
                 .Append(nonUniform ? " 非等比" : "").Append(") <- ");
            t = t.parent;
        }
        Debug.Log($"[CharacterSlotUI] 职业icon sizeDelta={rt.sizeDelta} 父链: {chain}");
    }

    /// <summary>技能能量：底栏 lanBar 显示进度，满时仅显示光边（不改头像框）</summary>
    public void SetEnergy(float energy)
    {
        // 【2026-11-28】佣兵槽那条已是经验条：所有旧能量写入点（UpdateSkillEnergy /
        // TickMercMp / 击杀回调）统一在这里短路，不再另改调用方。
        if (ExpBarMode) return;
        if (!EnergyEnabled) energy = 0f;
        _lastEnergy = energy;
        float e = Mathf.Clamp01(energy);

        if (lanBarFill != null)
        {
            // 蓝条控件与 SetUltCharge 共用：奥义关闭态会把它们藏掉，这里补回显
            lanBarFill.gameObject.SetActive(true);
            lanBarFill.fillAmount = e;
        }
        if (lanText != null)
        {
            lanText.gameObject.SetActive(true);
            lanText.text = e <= 0.001f ? "" : $"{Mathf.RoundToInt(e * 100)}%";
        }
        // 不用头像框/头像当进度条
        if (energyRing != null)
            energyRing.fillAmount = 0f;
        // 【2026-10-07 主人拍板】能量满不再亮金色光环（glowBorder 已删）：技能是自动释放的，
        // 「就绪」这件事不该再往头像上糊一层装饰。能量进度仍然走 lanBarFill / lanText。
    }

    /// <summary>经验条填充色（绿 #7CE07C，与 RarityPalette.PowerGain 同款绿）。</summary>
    static readonly Color MercExpBarColor = new Color(0.486f, 0.878f, 0.486f, 1f);

    /// <summary>
    /// 【2026-11-28 主人拍板】佣兵槽血条下那条 = 绿色经验条：cur/need 为当前级内经验与升级门槛。
    /// 只驱动 lanBarFill + lanText；玩家槽（ExpBarMode=false）不参与。
    /// 满级 need=0 时显示满条 + MAX。
    /// </summary>
    public void SetExpBar(int cur, int need)
    {
        if (!ExpBarMode) return;
        float ratio = need > 0 ? Mathf.Clamp01(cur / (float)need) : 1f;
        if (lanBarFill != null)
        {
            lanBarFill.gameObject.SetActive(true);
            lanBarFill.enabled = true;
            lanBarFill.color = MercExpBarColor;
            lanBarFill.fillAmount = ratio;
        }
        if (lanText != null)
        {
            lanText.gameObject.SetActive(true);
            lanText.text = need > 0 ? $"{cur}/{need}" : "MAX";
        }
    }

    /// <summary>
    /// 玩家头像下第二条 = 雷击奥义充能（HeroThunderUltimate）。
    /// 与佣兵的技能能量是两套语义，**不要复用 SetEnergy**——两者只是共用 lanBarFill / lanText
    /// 这两个显示控件。
    /// 【2026-10-16 主人拍板「0/10 没用就去掉」】功能关闭（THUNDER_ULT_ENABLED=false）时整条隐藏，
    /// 旧口径「关闭也显示空条与 0/N，不隐藏」作废。不改动条的颜色与光边（那套是技能能量就绪的表现，奥义不参与）。
    /// </summary>
    public void SetUltCharge(float ratio, int cur, int need, bool casting)
    {
        // 【2026-10-16 主人拍板「0/10 没用就去掉」】雷击奥义当前整条关（GameConfig.THUNDER_ULT_ENABLED=false，
        // 等后期装备技能再开），这条充能就是死显示 —— 功能关 → 整条隐藏。
        // 旧口径「关闭也显示空条与 0/N」作废。蓝条控件与 SetEnergy 共用，SetEnergy 已补回显，
        // 以后功能重开这里自然恢复显示。
        if (!GameConfig.THUNDER_ULT_ENABLED)
        {
            if (lanBarFill != null) lanBarFill.gameObject.SetActive(false);
            if (lanText != null)
            {
                lanText.text = "";
                lanText.gameObject.SetActive(false);
            }
            return;
        }

        float r = Mathf.Clamp01(ratio);
        if (lanBarFill != null)
        {
            lanBarFill.gameObject.SetActive(true);
            lanBarFill.enabled = true;
            lanBarFill.fillAmount = r;
        }
        if (lanText != null)
        {
            lanText.gameObject.SetActive(true);
            if (casting)
                lanText.text = "雷击中…";
            else if (need > 0)
                lanText.text = r >= 0.999f ? "雷击就绪" : $"{cur}/{need}";
            else
                lanText.text = "0";   // 没数据时也别空着（第二条默认显示 0）
        }
    }

    /// <summary>
    /// 显示护盾（抵扣型）：amount = 当前护盾值，max = 护盾上限。两者任一 ≤ 0 就隐藏盾条。
    /// 条本身只表达「当前 / 上限」的比例，不写数字（条高只有 4px，塞字会糊）。
    /// </summary>
    public void SetShield(float amount, float max)
    {
        if (!ShieldBarEnabled || amount <= 0f || max <= 0f || root == null)
        {
            HideShieldBar();
            return;
        }
        if (!EnsureShieldBar()) return;
        _shieldBarRoot.SetActive(true);
        _shieldBarFill.fillAmount = Mathf.Clamp01(amount / max);
    }

    /// <summary>护盾耗尽 / 过期 / 槽位清空时把盾条收起来。</summary>
    public void HideShieldBar()
    {
        if (_shieldBarRoot != null) _shieldBarRoot.SetActive(false);
    }

    /// <summary>运行时建盾条（幂等）。挂在血条底框里，跟着血条一起缩放平移。</summary>
    bool EnsureShieldBar()
    {
        if (_shieldBarRoot != null && _shieldBarFill != null) return true;
        if (root == null) return false;

        // 血条底框（HPBarBg）是血条的父节点；取不到就退回槽位根，保证不崩
        Transform host = hpBarFill != null && hpBarFill.transform.parent != null
            ? hpBarFill.transform.parent
            : root.transform;

        Transform exist = host.Find(ShieldBarNodeName);
        GameObject go = exist != null ? exist.gameObject
            : new GameObject(ShieldBarNodeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        if (exist == null)
        {
            go.transform.SetParent(host, false);
            // 【2026-11-28】盾条只画一层蓝，不画底色：底色会把血条整条盖死，
            // 主人要的是「盾减少能看到下面的血条」。
            var bgImg = go.GetComponent<Image>();
            bgImg.raycastTarget = false;
            bgImg.color = Color.clear;
            bgImg.enabled = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(go.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.pivot = new Vector2(0.5f, 0.5f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.raycastTarget = false;
            fillImg.sprite = RuntimeUiArt.Bar();
            fillImg.color = ShieldBarFillColor;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 1f;
        }

        var rt = go.GetComponent<RectTransform>();
        var hostRt = host as RectTransform;
        // 布局还没算出来时给一组保底尺寸，避免盾条被压成 0
        float w = hostRt != null && hostRt.rect.width > 1f ? hostRt.rect.width : 100f;
        float h = hostRt != null && hostRt.rect.height > 1f ? hostRt.rect.height : 12f;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        // 【2026-11-28】与血条同尺寸、同中心：盾满盖满血条，盾掉一段露一段血条。
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = Vector2.zero;
        // 放在血条之上（宿主里最后一层），保证蓝色能盖住红/绿血条
        go.transform.SetAsLastSibling();

        _shieldBarRoot = go;
        Transform fillT = go.transform.Find("Fill");
        _shieldBarFill = fillT != null ? fillT.GetComponent<Image>() : null;
        if (_shieldBarFill == null) return false;
        go.SetActive(false);
        return true;
    }

    // 【2026-10-07 主人拍板删除】TickSkillReadyPulse：金色光环的呼吸闪烁，随 glowBorder 一起删。
    // ⚠ 别再补回来 —— 主人要的是「cd 好了、条件允许就自动释放」，头像上不需要任何就绪提示。

    public void SetEnergyEnabled(bool enabled)
    {
        EnergyEnabled = enabled;
        if (!enabled)
            SetEnergy(0f);
    }

    // 【2026-10-07 主人拍板删除】EnsureSkillGlow：运行时往头像外圈补的那个金色大圆环（见字段处说明）。

    // ============================================================
    // 运行时补齐美术未画的装饰件（L）
    // CharacterBar 下的三张角色卡预制体里只有 Portrait + xuetiaodi，
    // 绑定自检会报「NameText / LevelLabel / Glow / PortraitPlaceholder 缺失」。
    // 这里全部运行时新建节点：不动预制体、不动已有节点的 rect，
    // 只是给一份「能看」的占位，等美术/策划确认样式后再调位置和配色。
    // ============================================================

    /// <summary>补齐全部缺失装饰件。幂等，重复调用无副作用。</summary>
    public void EnsureRuntimeDecorations()
    {
        EnsureNameText();
        EnsureLevelLabel();
        EnsurePortraitPlaceholderNode();
        // 【2026-10-07 主人拍板】EnsureSkillGlow() 不再调用：头像外圈金环已删。
    }

    /// <summary>
    /// 名字文字。落在「头像下半部 / 血条面板上方」那条空带上（卡片坐标 y≈8），
    /// 这个位置不被 HP / 蓝条压住。
    /// </summary>
    void EnsureNameText()
    {
        if (nameText != null || root == null) return;
        var t = EnsureRuntimeText("NameText", 20, TextAnchor.MiddleCenter, Color.white);
        var rt = t.rectTransform;
        rt.anchoredPosition = new Vector2(0f, 8f);
        rt.sizeDelta = new Vector2(160f, 24f);
        t.text = "";
        nameText = t;
    }

    /// <summary>
    /// 等级文字（LvX）。【2026-11-25 主人拍板】改为佣兵头像<b>右侧中部</b>、黄色加粗、字号 22（要明显）：
    /// 只给佣兵槽显示（UpdateSlot 传 showLevel:true），玩家槽恒 false。
    /// 位置取值理由：卡片 170×100、头像居中；右侧 y=+14 与星级横排（star 容器 y=-10、三颗星占 y≤0）不重叠，
    /// 同时仍在卡片右边缘内（x+半宽 = 86 ≈ 卡边 85）。要调只改下面两个常量。
    /// </summary>
    static readonly Vector2 LevelLabelAnchoredPos = new Vector2(56f, 14f);
    static readonly Vector2 LevelLabelSize = new Vector2(60f, 26f);
    static readonly Color LevelLabelColor = new Color(1f, 0.90f, 0.20f);   // 亮黄
    const int LevelLabelFontSize = 22;

    void EnsureLevelLabel()
    {
        if (levelLabel != null || root == null) return;
        var t = EnsureRuntimeText("LevelLabel", LevelLabelFontSize, TextAnchor.MiddleCenter, LevelLabelColor);
        t.fontStyle = FontStyle.Bold;
        var rt = t.rectTransform;
        rt.anchoredPosition = LevelLabelAnchoredPos;
        rt.sizeDelta = LevelLabelSize;
        t.text = "";
        levelLabel = t;
    }

    /// <summary>在卡片中心建一个 Text，统一字体 + 描边阴影（压在头像上也看得清）。</summary>
    Text EnsureRuntimeText(string nodeName, int fontSize, TextAnchor align, Color color)
    {
        Transform exist = root.transform.Find(nodeName);
        GameObject go = exist != null ? exist.gameObject
            : new GameObject(nodeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        if (exist == null)
            go.transform.SetParent(root.transform, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(160f, 24f);

        var t = go.GetComponent<Text>();
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var f = GameFonts.GetChinese();
        if (f != null) t.font = f;

        // 名字/等级压在头像上，没有描边会糊成一片
        if (go.GetComponent<Shadow>() == null)
        {
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sh.effectDistance = new Vector2(1f, -1f);
        }
        go.transform.SetAsLastSibling();
        go.SetActive(true);
        return t;
    }

    /// <summary>
    /// 无头像时的占位底盘。垫在头像框里、头像图层之下（SetAsFirstSibling），
    /// 只在 SetPortrait(null) / SetLocked / ShowEmpty 时点亮。
    /// </summary>
    void EnsurePortraitPlaceholderNode()
    {
        if (portraitPlaceholder != null || root == null) return;

        Transform holder = portrait != null && portrait.transform.parent != null
            ? portrait.transform.parent
            : root.transform;

        Transform exist = holder.Find("PortraitPlaceholder");
        GameObject go;
        if (exist != null)
        {
            go = exist.gameObject;
        }
        else
        {
            go = new GameObject("PortraitPlaceholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(holder, false);
            go.transform.SetAsFirstSibling();     // 必须在头像之下
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;   // 跟 Portrait 同一中心
            rt.sizeDelta = portrait != null ? portrait.rectTransform.sizeDelta : new Vector2(140f, 140f);
            // 头像节点自己带 localScale（预制体是 200×200 + scale 0.7），
            // 占位盘是它的兄弟节点，必须跟着缩放，否则会比头像大一圈。
            rt.localScale = portrait != null ? portrait.rectTransform.localScale : Vector3.one;
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.sprite = RuntimeUiArt.Disc();
            img.color = new Color(0.28f, 0.27f, 0.32f, 0.9f);
        }
        portraitPlaceholder = go;
        go.SetActive(false);
    }

    /// <summary>
    /// 设置锁定状态。锁定/空闲时隐藏槽位，但不触发兄弟槽拉伸（需 CharacterBar ForceExpand=false）。
    /// </summary>
    public void SetLocked(bool locked)
    {
        EnsureLockedOverlay();
        if (lockedOverlay != null) lockedOverlay.SetActive(locked);
        // 未招募（locked=true）露出遮罩；招募到（locked=false）收掉
        SetEmptyMask(locked);
        ApplyDim(locked);
        if (root != null)
            root.SetActive(true);
        if (locked)
        {
            // 未招募：头像位留白，其余结构（血条/能量条/技能位）照玩家槽保留可见，只整体压暗。
            // 这里不再 SetEnergyEnabled(false) 把蓝条清零关掉：按主人「用玩家那一套」的口径，
            // 条本体要留着（KeepBarGraphicsVisible），充能仍由 ShowEmpty/ShowUnavailable 那侧负责关。
            ApplyUnhiredPortrait();
            KeepBarGraphicsVisible();
        }
        else
        {
            SetEnergyEnabled(true);
        }
    }

    /// <summary>
    /// 清空槽位（无佣兵时隐藏，不占布局拉伸）
    /// </summary>
    public void Clear()
    {
        SetEnergyEnabled(false);
        SetName(null);                  // 2026-10-06 主人拍板：清空槽位也要把名字收掉，别留上一局的残留
        if (lockedOverlay != null) lockedOverlay.SetActive(false);
        if (root != null)
        {
            root.SetActive(false);
            var le = root.GetComponent<UnityEngine.UI.LayoutElement>();
            if (le != null) le.ignoreLayout = true;
        }
    }

    /// <summary>空槽占位显示（已解锁但无佣兵）：整槽压暗，一眼看出这个位置没人。</summary>
    public void ShowEmpty()
    {
        SetEnergyEnabled(false);
        if (root != null) root.SetActive(true);
        EnsureLockedOverlay();
        ApplyDim(true);
        if (lockedOverlay != null) lockedOverlay.SetActive(false);
        SetEmptyMask(true);             // 已解锁但没佣兵 = 这个位置没人 → 露出遮罩
        SetSkillBadge(null);
        SetJobIcon(null);               // 空槽不显示职业 icon
        ApplyUnhiredPortrait();         // 空槽（未雇佣）：头像位留白，不再点亮/置白占位盘
        SetName(null);                  // 2026-10-06 主人拍板：空槽下面不许残留名字
        HideReviveCharm();
        if (levelLabel != null) levelLabel.text = "";
        ClearNumericDisplays();
        if (UnhiredShowPlayerLook) KeepBarGraphicsVisible();   // 条本体保留，跟玩家槽同一套
    }

    /// <summary>
    /// 未解锁槽：保留锁定遮罩与美术布局，但清掉血量/能量数值（预制体占位数字不要露出来）。
    /// </summary>
    public void KeepArtistDefault()
    {
        SetEnergyEnabled(false);
        if (root == null) return;
        root.SetActive(true);
        EnsureLockedOverlay();
        ApplyDim(true);
        if (lockedOverlay != null)
            lockedOverlay.SetActive(true);
        SetName(null);                  // 2026-10-06 主人拍板：未解锁槽保留美术布局，但清掉占位名字
        ClearNumericDisplays();
        HideReviveCharm();              // 未解锁/占位态收掉护符残留（防上一局阵亡槽的图标留到新局）
    }

    bool _lockedLabelSized;

    /// <summary>未开放槽：保留节点可见，头像关掉，文案显示「未解锁」</summary>
    /// <summary>
    /// 【2026-10-07 主人拍板】佣兵<b>阵亡</b>态：头像 / 职业 icon / 名字<b>全部保留</b>，整槽压暗（变灰）。
    ///
    /// <para>改前阵亡走的是 <see cref="ShowEmpty"/> —— 清成「没有佣兵时的空框」，主人要的是「头像变灰」。</para>
    /// <para>复用 <see cref="ApplyDim"/>：与锁定 / 空槽同一套压暗口径，灰度只由 <c>DimScale</c> 一处控制。</para>
    /// <para>幂等（<see cref="ApplyDim"/> 内有 <c>dim == _dimmed</c> 短路），每帧刷也不怕。</para>
    /// </summary>
    public void SetFallen(bool fallen)
    {
        if (root != null) root.SetActive(true);
        if (lockedOverlay != null) lockedOverlay.SetActive(false);
        ApplyDim(fallen);
        // 【2026-11-13 主人拍板「没有重生护符这个道具了」】阵亡槽只变灰：
        // 不再叠护符闪烁图标、不再暗示「点击复活」（入口已在 BattleUI.CharacterBar 收掉）。
        UpdateReviveCharm(fallen);
    }

    // ============================================================
    // 重生护符闪烁图标（2026-10-21 上线）
    // 【2026-11-13 主人拍板「没有重生护符这个道具了」】整体下线：不再运行时建图标节点、
    // 不再读 item_revive_charm（道具表行已删），阵亡槽只保留变灰，不再有「点击复活」暗示。
    // 方法名保留供 SetFallen / ShowEmpty / KeepArtistDefault / ShowUnavailable 调用（只收不建）。
    // ============================================================
    GameObject _reviveCharmGo;

    void UpdateReviveCharm(bool fallen)
    {
        HideReviveCharm();
    }

    /// <summary>非阵亡态 / 已下线后一律收掉护符图标残留。</summary>
    void HideReviveCharm()
    {
        if (_reviveCharmGo != null && _reviveCharmGo.activeSelf)
            _reviveCharmGo.SetActive(false);
    }

    public void ShowUnavailable(string label = "未解锁")
    {
        SetEnergyEnabled(false);
        if (root == null) return;
        root.SetActive(true);
        EnsureLockedOverlay();
        ApplyDim(true);
        if (lockedOverlay != null) lockedOverlay.SetActive(true);
        SetEmptyMask(true);             // 未解锁 = 这个位置没人 → 露出遮罩
        SetSkillBadge(null);
        SetJobIcon(null);               // 未解锁不显示职业 icon
        ApplyUnhiredPortrait();         // 未解锁（未雇佣）：头像位留白，不再点亮/置白占位盘
        ApplyLockedOverlayText(label ?? "未解锁");
        HideReviveCharm();
        SetName(null);                  // 2026-10-06 主人拍板：未解锁槽下面不许残留名字
        if (levelLabel != null)
            levelLabel.text = "";
        ClearNumericDisplays();
        if (UnhiredShowPlayerLook) KeepBarGraphicsVisible();   // 条本体保留，跟玩家槽同一套
    }

    // =====================================================================
    // 【2026-10-08 主人拍板：先注释掉，不删】
    // 未招募「预览态」：整体压暗（灰掉）+ 佣兵头像 + 血条 + 稀有度头像框，不显示锁图标。
    // 2026-10-05 旧口径：头像栏「跟现在一样灰掉，但应该有佣兵头像和血条，没有锁的图标，
    // 还有跟佣兵稀有度一样的头像框」。
    // 与 ShowUnavailable 的唯一区别：这里拿得到「这个槽将来站的是谁」，
    // 所以把人画出来，而不是留白 + 挂一把锁。拿不到人（普通局未解锁槽）仍旧走 ShowUnavailable。
    //
    // 停用原因：① 口径已改成「抽中入队之后才显示头像」，入队前露灰头像正好相反；
    //          ② 唯一调用点 BattleUI.ApplyTutorialMercPreview（已同步注释掉）本来也没人调。
    // 恢复办法：去掉下面的注释，并把 BattleUI.ApplyTutorialMercPreview 一起恢复。
    // =====================================================================
    // public void ShowLockedPreview(Sprite face, Sprite frame, string displayName, float hp, float maxHp)
    // {
    //     if (root == null) return;
    //     ApplyDim(false);          // 先还原，避免随后新设的颜色逃过压暗
    //     SetEnergyEnabled(false);
    //     root.SetActive(true);
    //     EnsureLockedOverlay();
    //     if (lockedOverlay != null) lockedOverlay.SetActive(false);   // 主人：不要锁的图标
    //     SetPortrait(face);
    //     SetFrame(frame);          // 头像框 = 佣兵稀有度（普通灰白 / 稀有蓝 / 传奇橙金）
    //     SetSkillBadge(null);
    //     SetJobIcon(null);
    //     SetName(displayName);     // 2026-10-06 主人拍板：名字统一走 SetName（空名自动隐藏节点）
    //     if (levelLabel != null)
    //     {
    //         levelLabel.gameObject.SetActive(false);
    //         levelLabel.text = "";
    //     }
    //     if (hpText != null)
    //     {
    //         hpText.gameObject.SetActive(true);
    //         hpText.text = $"{Mathf.RoundToInt(hp)}";
    //     }
    //     if (hpBarFill != null)
    //     {
    //         hpBarFill.enabled = true;
    //         hpBarFill.fillAmount = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
    //     }
    //     if (lanBarFill != null)
    //     {
    //         lanBarFill.enabled = true;
    //         lanBarFill.fillAmount = 0f;
    //     }
    //     if (lanText != null)
    //     {
    //         lanText.text = "";
    //         lanText.gameObject.SetActive(false);
    //     }
    //     HideShieldBar();
    //     ApplyDim(true);           // 最后整体压暗：灰掉
    // }

    void ApplyLockedOverlayText(string text)
    {
        if (lockedOverlay == null) return;
        var texts = lockedOverlay.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            if (t == null) continue;
            t.text = text;
            if (!_lockedLabelSized)
                t.fontSize += 2;
        }
        _lockedLabelSized = true;
    }

    /// <summary>清掉血条/蓝条上的数值与填充，避免未解锁槽露出占位数字。</summary>
    void ClearNumericDisplays()
    {
        HideShieldBar();          // 空槽 / 未解锁槽不该残留盾条
        if (hpText != null)
        {
            hpText.text = "";
            hpText.gameObject.SetActive(false);
        }
        if (lanText != null)
        {
            lanText.text = "";
            lanText.gameObject.SetActive(false);
        }
        if (hpBarFill != null)
        {
            hpBarFill.fillAmount = 0f;
            hpBarFill.enabled = false;
        }
        if (lanBarFill != null)
        {
            lanBarFill.fillAmount = 0f;
            lanBarFill.enabled = false;
        }
    }
}
