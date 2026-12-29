using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GuildHallUI 看板人物切换与眨眼（2026-12-29 从 GuildHallUI.cs 纯位移拆出，内容原样未改）。
/// Turn 按钮、女性名单、轮换协程、金币/体力刷新与眨眼。
/// </summary>
public partial class GuildHallUI
{
    /// <summary>
    /// 切换人物按钮：主界面预制体 HallScene 下的 Turn 节点（主人 2026-10-16 加的，只摆了 Image+Shadow）。
    /// 运行时补 Button（不改预制体）+ 呼吸挂 PortraitIdleMotion（剧情同款，底部为轴，幅度 0.1）；
    /// 点击在「前台小姐 + 玩家已拥有的女性佣兵」里顺次轮换看板人物。
    /// </summary>
    void EnsureTurnButton()
    {
        if (_turnButton == null)
        {
            Transform t = FindDeepChild(transform, "Turn");
            if (t == null)
            {
                Debug.LogError("[GuildHall] 未找到切换人物按钮节点 Turn（应在主界面预制体 HallScene 下）");
                return;
            }
            _turnButton = t.GetComponent<Button>();
            if (_turnButton == null)
            {
                _turnButton = t.gameObject.AddComponent<Button>();
                _turnButton.transition = Selectable.Transition.None;   // 不改美术颜色反馈
            }
            // 呼吸跟剧情立绘同款（PortraitIdleMotion）：底部为轴、XY 等比、3.2s 周期；幅度主人定 0.05（2026-10-16 由 0.1 减半）
            PortraitIdleMotion.EnsureOn(t as RectTransform, 0.7f, tavernSway: false, breathAmount: 0.05f);
        }
        _turnButton.onClick.RemoveAllListeners();
        _turnButton.onClick.AddListener(OnTurnClicked);
    }

    /// <summary>
    /// 【2026-10-26 主人拍板「记忆上次替换的人物」】进主界面恢复上次看板人物。
    /// 真源 = SaveData.lastBoardCharacterId（"player"/佣兵 HireId；空 = 默认前台小姐，老档天然为空）。
    /// 立绘取不到不兜底：LogError 后保持默认图（铁律 14）；恢复成功后 CurrentBoardId 即生效，
    /// 气泡台词池由 SpeechBubbleTalker.Awake 按它建（Awake 时序：本方法先于 EnsureSpeechBubbleTalker）。
    /// </summary>
    void RestoreBoardCharacter()
    {
        // 捕获预制体默认看板图（=前台小姐），轮换"回到前台"时复用；必须在任何 SetBoardCharacter 之前捕获。
        // 【2026-11-04 修】prefab 的看板/show 节点 sprite guid 悬空（团结 56 字符重签后断链），
        //   按 AGENTS.md §2.3 口径走路径加载 Resources/UI/Icons/MercStand/receptionist。
        if (boardCharacterImage != null && _defaultBoardSprite == null)
        {
            _defaultBoardSprite = boardCharacterImage.sprite;
            if (_defaultBoardSprite == null)
            {
                _defaultBoardSprite = Resources.Load<Sprite>("UI/Icons/MercStand/receptionist");
                if (_defaultBoardSprite != null)
                    boardCharacterImage.sprite = _defaultBoardSprite;
                else
                    Debug.LogError("[GuildHall] 看板默认图（前台小姐）路径加载失败：Resources/UI/Icons/MercStand/receptionist");
            }
        }
        string id = SaveSystem.Instance?.Data?.lastBoardCharacterId;
        if (string.IsNullOrEmpty(id)) return;
        if (boardCharacterImage == null)
        {
            Debug.LogError("[GuildHall] 看板记忆恢复中止：boardCharacterImage 未绑定（看板/show 节点缺失）");
            return;
        }
        Sprite sp = MercPortraitSprites.GetStand(id) ?? MercPortraitSprites.GetHead(id);
        if (sp == null)
        {
            Debug.LogError($"[GuildHall] 看板记忆恢复失败：{id} 的立绘与头像都取不到（Resources/Icons/MercStand|MercHead/{id}），保持默认前台");
            return;
        }
        SetBoardCharacter(sp);
        _turnBoardId = id;
    }

    // ────────────────────────────────────────────────────────────────────────
    // 看板轮换池的女性名单（2026-10-26 主人拍板「优先只有女性职业出来 不要男性的」）
    // 性别判定 = 22 张立绘（Resources/Icons/MercStand/H0XX.png）逐一目检，遵守
    // MercRosterDefs.cs:76 教训「定性别必须先看立绘，不许凭名字凭空猜」——
    // 图鉴文案不可靠（AdventureLogCatalog 里路加写"她"，立绘是光头男僧）。
    // ⚠ 图鉴姓名与立绘存在错位（H013 图鉴叫"紫发法师莫娜"、立绘是金发女骑士；H019 同理），
    //   一律以立绘外观为准；以后换立绘要重核这份名单。
    // 边缘（未入池，主人可一句话调整）：H012 塞拉（设定女扮男装、立绘少年样）、
    //   H014 伊芙（兜帽长袍看不出女）；player（红发少年）按「不要男性的」一并出池。
    // ────────────────────────────────────────────────────────────────────────
    // 用 List 而非 HashSet：看板轮换需固定顺序（"轮流"可预期），List 书写顺序即轮换顺序。
    static readonly List<string> BoardFemaleIds = new List<string>
    {
        "H005",   // 米娅位：粉发少女弓手
        "H013",   // 金发女骑士（角盔+高跟鞋）
        "H015",   // 艾拉位：白发马尾女弓手
        "H016",   // 杜娅位：黑长发女战士
        "H017",   // 光头女僧侣
        "H019",   // 艾琳位：紫发女法师
    };

    /// <summary>
    /// 点 Turn：在「前台小姐 + 玩家拥有的女性佣兵」名单里顺次轮换（保证能切回前台），走「旧退新进」过场。
    /// 名单首位固定为前台小姐（空串哨兵），其后按 BoardFemaleIds 书写顺序接玩家已拥有的女性佣兵；
    /// 每次点击取当前人物的下一位（到末尾回到首位），形成闭环，不会再出现"切到佣兵回不了前台"。
    /// </summary>
    void OnTurnClicked()
    {
        if (_turnSwapCo != null) return;   // 上一次过场没播完，忽略连点
        if (boardCharacterImage == null)
        {
            Debug.LogError("[GuildHall] boardCharacterImage 未绑定（看板/show 节点缺失），无法切换看板");
            return;
        }

        // 【2026-10-26 主人拍板「优先只有女性职业出来 不要男性的」】轮换名单只收外观为女性的佣兵；
        // player 立绘是红发少年（男），不进池。前台小姐（空串）永远在首位，保证可切回。
        var roster = new List<string> { "" };   // 空串 = 前台小姐（预制体默认图）
        var unlocked = SaveSystem.Instance?.Data?.unlockedMercIds;
        if (unlocked != null)
        {
            var set = new HashSet<string>(unlocked);
            // 按 BoardFemaleIds 固定顺序收已拥有的女性佣兵，顺序可预期（"轮流"而非随机）
            foreach (string id in BoardFemaleIds)
                if (set.Contains(id)) roster.Add(id);
        }
        if (roster.Count <= 1) return;   // 只有前台（玩家无女性佣兵）时无需切换

        // 当前人物在名单中的位置：前台（_turnBoardId 为 null 或 ""）映射到索引 0，点击后前进到首位佣兵；
        // 当前是名单里的佣兵则取其索引；不在名单里（如老档残留）当作 -1，下一点回到前台重新同步。
        int cur;
        if (string.IsNullOrEmpty(_turnBoardId))
            cur = 0;
        else
        {
            cur = roster.IndexOf(_turnBoardId);
            if (cur < 0) cur = -1;
        }
        int next = (cur + 1) % roster.Count;
        string pick = roster[next];

        Sprite sp;
        string saveId;
        if (string.IsNullOrEmpty(pick))
        {
            // 回到前台小姐：复用捕获的预制体默认图（运行时不依赖资源路径）
            sp = _defaultBoardSprite;
            saveId = "";
        }
        else
        {
            sp = MercPortraitSprites.GetStand(pick) ?? MercPortraitSprites.GetHead(pick);
            if (sp == null)
            {
                Debug.LogError($"[GuildHall] 看板切换失败：{pick} 的立绘与头像都取不到（Resources/Icons/MercStand|MercHead/{pick}），保持当前人物");
                return;
            }
            saveId = pick;
        }
        if (sp == null)
        {
            Debug.LogError("[GuildHall] 看板切换失败：前台小姐默认图未捕获（_defaultBoardSprite 为空），保持当前人物");
            return;
        }
        _turnBoardId = pick;
        // 【2026-10-26 主人拍板「记忆上次替换的人物」】看板选择落存档（立即落盘，中途杀进程不丢），
        // 并让气泡轮播池切成本人物的台词（空串 = 前台御姐池）。
        var save = SaveSystem.Instance;
        if (save?.Data != null)
        {
            save.Data.lastBoardCharacterId = saveId;
            save.Save();
        }
        GetComponent<SpeechBubbleTalker>()?.RefreshLinePool(pick);
        _turnSwapCo = StartCoroutine(TurnSwapRoutine(sp));
    }

    /// <summary>
    /// 看板切换过场（主人口径 2026-10-16）：旧立绘向后变小（缩到基准的 turnSwapShrink 倍）并淡出，
    /// 换图后新立绘从同一倍数放大回基准并淡入。全程以底部为轴（人物原地退去/走回，不往中间缩），
    /// 与 PortraitIdleMotion 呼吸同款位移补偿公式。动画期间停看板呼吸，播完恢复（OnEnable 自动复位基准与相位）。
    /// </summary>
    IEnumerator TurnSwapRoutine(Sprite next)
    {
        var rt = boardCharacterImage.rectTransform;
        var cg = EnsureTurnSwapCanvasGroup();
        var motion = boardCharacterImage.GetComponent<PortraitIdleMotion>();
        if (motion != null) motion.enabled = false;   // 动画期间停呼吸，别和协程抢写 scale/位置

        Vector3 baseScale = rt.localScale;
        Vector2 basePos = rt.anchoredPosition;
        float h = Mathf.Abs(rt.rect.height);   // 底部为轴补偿用（与 PortraitIdleMotion 同款公式）
        float pivotY = rt.pivot.y;

        // ① 旧立绘：缩小到 shrink 倍 + 淡出（加速退去）
        float t = 0f;
        while (t < turnSwapOutSeconds)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.01f, turnSwapOutSeconds));
            float k = Mathf.Lerp(1f, turnSwapShrink, u * u);
            rt.localScale = baseScale * k;
            cg.alpha = 1f - u;
            rt.anchoredPosition = basePos + new Vector2(0f, h * pivotY * baseScale.y * (k - 1f));
            yield return null;
        }
        rt.localScale = baseScale * turnSwapShrink;
        cg.alpha = 0f;

        // ② 换图（SetBoardCharacter 里保比例 + 重采基准）
        SetBoardCharacter(next);

        // ③ 新立绘：从 shrink 倍放大回基准 + 淡入（减速落位）
        t = 0f;
        while (t < turnSwapInSeconds)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.01f, turnSwapInSeconds));
            float ease = 1f - (1f - u) * (1f - u);
            float k = Mathf.Lerp(turnSwapShrink, 1f, ease);
            rt.localScale = baseScale * k;
            cg.alpha = ease;
            rt.anchoredPosition = basePos + new Vector2(0f, h * pivotY * baseScale.y * (k - 1f));
            yield return null;
        }
        rt.localScale = baseScale;
        cg.alpha = 1f;
        rt.anchoredPosition = basePos;

        if (motion != null) motion.enabled = true;   // 恢复呼吸（OnEnable 会重采基准、相位归零，无跳变）
        _turnSwapCo = null;
        // 【2026-10-26 主人拍板「只有换了才知道」】新人物上台开腔说专属台词（没有专属的人物保持安静）
        SpeechBubbleTalker.RevealBoardLine(_turnBoardId);
    }

    /// <summary>看板淡入淡出用的 CanvasGroup，挂 show 节点上，首次切换时补建（不改预制体）。</summary>
    CanvasGroup EnsureTurnSwapCanvasGroup()
    {
        var cg = boardCharacterImage.GetComponent<CanvasGroup>();
        return cg != null ? cg : boardCharacterImage.gameObject.AddComponent<CanvasGroup>();
    }

    /// <summary>
    /// 【预留接口】替换看板人物。后期接人物 / 时装数据后调用本方法即可：只换 sprite，不动节点尺寸与位置（满足「大小不用调」）。
    /// 人物来源、轮换 / 解锁等具体逻辑后期再说，本方法只负责把图贴到「看板/show」节点上。
    /// </summary>
    public void SetBoardCharacter(Sprite sprite)
    {
        if (boardCharacterImage == null)
        {
            Debug.LogError("[GuildHall] boardCharacterImage 未绑定（看板/show 节点缺失）");
            return;
        }
        boardCharacterImage.sprite = sprite;   // 仅替换人物图，rect / size 保持预制体原样
        boardCharacterImage.preserveAspect = true;   // 各佣兵立绘长宽比不同，保比例防拉变形（预制体 show 默认未开）
        boardCharacterImage.GetComponent<PortraitIdleMotion>()?.RefreshBase();   // 重采基准，呼吸基准随新图刷新
    }

    // 2026-09-20 主人要求：离线金币（含城镇主动入口 + 钻石翻倍）已暂停，相关代码已移除，待重设计后重新实现。

    static void SetBtnHidden(Button btn)
    {
        if (btn != null) btn.gameObject.SetActive(false);
    }

    void OnLicenseHall()
    {
        TownSaveAlign.AlignAll();
        var data = SaveSystem.Instance?.Data;
        int guild = data != null ? data.guildLevel : 1;
        int mercs = TownSaveAlign.DeployMercCount();
        int legacy = TownSaveAlign.LegacyPoolCount();
        UIManager.Instance?.ShowToast($"公会 Lv{guild} · 出战佣兵 {mercs} · 遗产 {legacy}");
        AchievementMilestoneUI.Show();
    }

    void OnMailClicked()
    {
        // 2026-10-16 邮件 UI 改造（T8）：点信件按钮打开邮件列表窗（列表/详情/单领/一键领取/删除已读见 MailListUI / MailDetailUI）
        MailListUI.Show();
    }

    public void RefreshGold()
    {
        if (goldText == null) return;
        long gold = SaveSystem.Instance?.Data?.totalGold ?? 0;
        goldText.text = FormatResource(gold);
    }

    public void RefreshStamina()
    {
        StaminaSystem.Tick(save: false);
        int cur = StaminaSystem.Current;
        if (staminaText != null)
            staminaText.text = cur.ToString(); // 只显示当前值，不要 100/100

        if (staminaRegenText != null)
        {
            if (StaminaSystem.IsFull)
            {
                if (staminaRegenText.gameObject.activeSelf)
                    staminaRegenText.gameObject.SetActive(false);
            }
            else
            {
                if (!staminaRegenText.gameObject.activeSelf)
                    staminaRegenText.gameObject.SetActive(true);
                staminaRegenText.text = StaminaSystem.FormatCountdown(StaminaSystem.SecondsToFull);
            }
        }
    }

    /// <summary>资源数字格式化【2026-10-24 提为公共静态唯一出口】：MercAscendUI 克隆顶条的金币/钻石数字同源走这里，不许抄第二份。
    /// 紧凑格式（数字+单位，省字符避免超框）：&lt;1万原样千分位；≥1万带「万」；≥1亿带「亿」。</summary>
    public static string FormatResource(long v)
    {
        if (v >= ResourceWallet.DEFAULT_MAX)
            return ResourceWallet.DEFAULT_MAX.ToString();
        if (v >= 100000000L)
            return (v / 100000000f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "亿";
        if (v >= 10000L)
            return (v / 10000f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "万";
        return v.ToString("N0");
    }

    void StartBlink()
    {
        if (mascotEyes == null) return;
        if (_blinkCo != null) StopCoroutine(_blinkCo);
        _blinkCo = StartCoroutine(BlinkLoop());
    }

    IEnumerator BlinkLoop()
    {
        while (mascotEyes != null)
        {
            float wait = Random.Range(blinkMinInterval, blinkMaxInterval);
            yield return new WaitForSeconds(wait);
            yield return BlinkOnce();
            if (Random.value < 0.22f)
            {
                yield return new WaitForSeconds(0.12f);
                yield return BlinkOnce();
            }
        }
    }

    IEnumerator BlinkOnce()
    {
        if (mascotEyes == null) yield break;
        Vector3 open = _eyesBaseScale;
        Vector3 closed = new Vector3(open.x, open.y * blinkClosedScaleY, open.z);

        float t = 0f;
        while (t < blinkCloseDuration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.0001f, blinkCloseDuration));
            mascotEyes.localScale = Vector3.Lerp(open, closed, u);
            yield return null;
        }
        mascotEyes.localScale = closed;

        t = 0f;
        while (t < blinkOpenDuration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.0001f, blinkOpenDuration));
            mascotEyes.localScale = Vector3.Lerp(closed, open, u);
            yield return null;
        }
        mascotEyes.localScale = open;
    }

    static Transform FindDeepChild(Transform parent, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(parent, name);
    }
}
