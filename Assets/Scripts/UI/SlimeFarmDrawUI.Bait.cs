using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场「诱饵经营」UI（2026-12-20 改版）：
/// 农场上两个图标按钮（农田升级 / 放置诱饵）→ 点放置诱饵弹背包式网格选择 →
/// 选中后弹确认框（图标 + 属性 + 使用/取消）→ 确认后 10 秒出怪窗口。
/// 核心逻辑（冷却 / 出怪 / 免费抽奖）不变，只改 UI 流程。
/// </summary>
public partial class SlimeFarmDrawUI
{
    // ── 农场底部图标按钮 ──
    Button _btnFarmUpgrade;
    Button _btnPlaceBait;
    Text _farmCountText;

    // ── 诱饵选择弹框（背包式网格）──
    GameObject _baitGridPopup;
    RectTransform _baitGridContent;

    // ── 诱饵确认弹框 ──
    GameObject _baitConfirmPopup;
    FarmBaitDefs.BaitDef? _pendingBait;

    Coroutine _windowCo;
    readonly List<SlimeView> _farmViews = new List<SlimeView>();

    // ============================================================
    // 建树（Open 时调）
    // ============================================================

    void BuildFarmButtons()
    {
        // 农场史莱姆计数（叠在弹窗面板下方）
        var countGo = new GameObject("FarmCount", typeof(RectTransform), typeof(Text), typeof(Outline));
        countGo.transform.SetParent(_panel, false);
        var crt = (RectTransform)countGo.transform;
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(500f, 36f);
        crt.anchoredPosition = new Vector2(0f, -390f);
        _farmCountText = (Text)countGo.transform.GetComponent<Text>();
        _farmCountText.font = GameFonts.GetChinese();
        _farmCountText.fontSize = 22;
        _farmCountText.alignment = TextAnchor.MiddleCenter;
        _farmCountText.color = new Color(1f, 0.95f, 0.7f);
        _farmCountText.raycastTarget = false;
        var ol = countGo.transform.GetComponent<Outline>();
        ol.effectColor = new Color(0f, 0f, 0f, 0.9f);
        ol.effectDistance = new Vector2(1.5f, -1.5f);

        // 【2026-12-23 主人拍板】农田升级 / 放置诱饵移到农场左上角竖向排列（避开草地活动区）
        _btnFarmUpgrade = MakeIconButton("BtnFarmUpgrade", "UI/史莱姆农场/农田升级按钮",
            new Vector2(-258f, 250f), new Vector2(150f, 80f), OnFarmUpgradeClicked);

        _btnPlaceBait = MakeIconButton("BtnPlaceBait", "UI/史莱姆农场/放置诱饵按钮",
            new Vector2(-258f, 142f), new Vector2(150f, 80f), OnPlaceBaitClicked);
    }

    Button MakeIconButton(string name, string resPath, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(_panel, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null) Debug.LogError("[FarmBait] 按钮图标缺失：Resources/" + resPath + "（不造图）");
        img.sprite = sp;
        img.preserveAspect = true;
        img.color = Color.white;
        img.raycastTarget = true;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(onClick);
        return btn;
    }

    // ============================================================
    // 放置诱饵 → 背包式网格弹框
    // ============================================================

    void OnPlaceBaitClicked()
    {
        if (_baitGridPopup != null) { Destroy(_baitGridPopup); _baitGridPopup = null; }
        _baitGridPopup = new GameObject("BaitGridPopup", typeof(RectTransform), typeof(Image));
        var prt = (RectTransform)_baitGridPopup.transform;
        prt.SetParent(_root.transform, false);
        Stretch(prt);
        var bg = _baitGridPopup.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.7f);
        bg.raycastTarget = true;

        // 面板容器
        var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(_baitGridPopup.transform, false);
        var part = (RectTransform)panelGo.transform;
        part.anchorMin = part.anchorMax = new Vector2(0.5f, 0.5f);
        part.pivot = new Vector2(0.5f, 0.5f);
        part.sizeDelta = new Vector2(660f, 520f);
        var pImg = panelGo.GetComponent<Image>();
        pImg.color = new Color(0.08f, 0.06f, 0.12f, 0.95f);
        pImg.raycastTarget = true;

        // 标题
        var title = MakeText(panelGo.transform, "Title", "选择诱饵", 28, TextAnchor.MiddleCenter,
            new Vector2(0f, 230f), new Vector2(600f, 40f));
        title.color = new Color(1f, 0.9f, 0.6f);

        // 圆形×关闭按钮（不要文字）
        MakeCloseButton(panelGo.transform, new Vector2(280f, 230f), CloseBaitGrid);

        // 网格容器（4 列 × N 行）
        var gridGo = new GameObject("Grid", typeof(RectTransform), typeof(Image));
        gridGo.transform.SetParent(panelGo.transform, false);
        var gart = (RectTransform)gridGo.transform;
        gart.anchorMin = gart.anchorMax = new Vector2(0.5f, 0.5f);
        gart.pivot = new Vector2(0.5f, 0.5f);
        gart.sizeDelta = new Vector2(620f, 400f);
        gart.anchoredPosition = new Vector2(0f, -20f);
        var gImg = gridGo.GetComponent<Image>();
        gImg.color = new Color(0.12f, 0.1f, 0.16f, 1f);
        gImg.raycastTarget = false;

        // 用 ScrollRect + Content 实现可滚动网格
        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(gridGo.transform, false);
        var srt = (RectTransform)scrollGo.transform;
        srt.anchorMin = srt.anchorMax = Vector2.zero;
        srt.pivot = new Vector2(0.5f, 0.5f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;
        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.scrollSensitivity = 30f;

        var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewportGo.transform.SetParent(scrollGo.transform, false);
        var vrt = (RectTransform)viewportGo.transform;
        vrt.anchorMin = vrt.anchorMax = Vector2.zero;
        vrt.pivot = new Vector2(0.5f, 0.5f);
        vrt.offsetMin = Vector2.zero;
        vrt.offsetMax = Vector2.zero;
        var vImg = viewportGo.GetComponent<Image>();
        vImg.color = new Color(0, 0, 0, 0);
        vImg.raycastTarget = false;
        var mask = viewportGo.GetComponent<Mask>();
        mask.showMaskGraphic = false;

        var contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(viewportGo.transform, false);
        _baitGridContent = (RectTransform)contentGo.transform;
        _baitGridContent.anchorMin = new Vector2(0f, 1f);
        _baitGridContent.anchorMax = new Vector2(1f, 1f);
        _baitGridContent.pivot = new Vector2(0.5f, 1f);
        scroll.content = _baitGridContent;
        scroll.verticalScrollbar = null;

        BuildBaitGridContent();
    }

    void BuildBaitGridContent()
    {
        if (_baitGridContent == null) return;
        for (int i = _baitGridContent.childCount - 1; i >= 0; i--)
            Destroy(_baitGridContent.GetChild(i).gameObject);

        // 【2026-12-21 口径统一】诱饵存持久背包 SaveData.townBagItems（与角色页随身仓库同源），
        // 不再读局内 BattleBagSystem——回城时它已被清空，农场里会选不到诱饵。
        var data = SaveSystem.Instance?.Data;
        const float cellW = 140f, cellH = 130f, gap = 10f;
        const int cols = 4;
        int row = 0, col = 0;
        for (int i = 0; i < FarmBaitDefs.Baits.Length; i++)
        {
            var bait = FarmBaitDefs.Baits[i];
            int count = data != null ? data.TownBagCount(bait.id) : 0;
            if (count <= 0) continue;   // 只显示已拥有的

            var cellGo = new GameObject("Cell_" + bait.id, typeof(RectTransform), typeof(Image), typeof(Button));
            cellGo.transform.SetParent(_baitGridContent, false);
            var cellRt = (RectTransform)cellGo.transform;
            cellRt.anchorMin = cellRt.anchorMax = new Vector2(0.5f, 1f);
            cellRt.pivot = new Vector2(0.5f, 1f);
            cellRt.sizeDelta = new Vector2(cellW, cellH);
            cellRt.anchoredPosition = new Vector2((col - (cols - 1) * 0.5f) * (cellW + gap), -row * (cellH + gap));
            var cellImg = cellGo.GetComponent<Image>();
            cellImg.color = new Color(0.2f, 0.16f, 0.26f, 1f);
            cellImg.raycastTarget = true;

            // 诱饵图标
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(cellGo.transform, false);
            var iRt = (RectTransform)iconGo.transform;
            iRt.anchorMin = iRt.anchorMax = new Vector2(0.5f, 0.5f);
            iRt.pivot = new Vector2(0.5f, 0.5f);
            iRt.sizeDelta = new Vector2(80f, 80f);
            iRt.anchoredPosition = new Vector2(0f, 15f);
            var iconImg = iconGo.GetComponent<Image>();
            var sp = Resources.Load<Sprite>("UI/史莱姆农场/诱饵/" + bait.id);
            if (sp == null) Debug.LogError("[FarmBait] 诱饵图标缺失：Resources/UI/史莱姆农场/诱饵/" + bait.id + "（不造图）");
            iconImg.sprite = sp;
            iconImg.preserveAspect = true;
            iconImg.color = Color.white;
            iconImg.raycastTarget = false;

            // 数量
            var cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(cellGo.transform, false);
            var cRt = (RectTransform)cntGo.transform;
            cRt.anchorMin = cRt.anchorMax = new Vector2(0.5f, 0f);
            cRt.pivot = new Vector2(0.5f, 0f);
            cRt.sizeDelta = new Vector2(cellW, 24f);
            var cntTxt = (Text)cntGo.transform.GetComponent<Text>();
            cntTxt.font = GameFonts.GetChinese();
            cntTxt.fontSize = 18;
            cntTxt.alignment = TextAnchor.MiddleCenter;
            cntTxt.color = new Color(1f, 0.9f, 0.6f);
            cntTxt.text = bait.name + " ×" + count;
            cntTxt.raycastTarget = false;

            // 名称（图标下方）
            var nmGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
            nmGo.transform.SetParent(cellGo.transform, false);
            var nRt = (RectTransform)nmGo.transform;
            nRt.anchorMin = nRt.anchorMax = new Vector2(0.5f, 0.5f);
            nRt.pivot = new Vector2(0.5f, 0.5f);
            nRt.sizeDelta = new Vector2(cellW, 22f);
            nRt.anchoredPosition = new Vector2(0f, -32f);
            var nmTxt = (Text)nmGo.transform.GetComponent<Text>();
            nmTxt.font = GameFonts.GetChinese();
            nmTxt.fontSize = 16;
            nmTxt.alignment = TextAnchor.MiddleCenter;
            nmTxt.color = Color.white;
            nmTxt.text = bait.name;
            nmTxt.raycastTarget = false;

            var btn = cellGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = cellImg;
            btn.onClick.RemoveAllListeners();
            int idx = i;
            btn.onClick.AddListener(() => OnBaitCellSelected(idx));

            col++;
            if (col >= cols) { col = 0; row++; }
        }

        int rows = row + 1;
        _baitGridContent.sizeDelta = new Vector2(620f, rows * (cellH + gap) + gap);
    }

    void OnBaitCellSelected(int baitIndex)
    {
        var bait = FarmBaitDefs.Baits[baitIndex];
        var data = SaveSystem.Instance?.Data;
        int count = data != null ? data.TownBagCount(bait.id) : 0;
        if (count <= 0) return;

        // 关掉网格弹框，弹确认框
        if (_baitGridPopup != null) { Destroy(_baitGridPopup); _baitGridPopup = null; }
        _pendingBait = bait;
        OpenBaitConfirm();
    }

    void CloseBaitGrid()
    {
        if (_baitGridPopup != null) { Destroy(_baitGridPopup); _baitGridPopup = null; }
    }

    // ============================================================
    // 确认弹框（图标 + 属性 + 使用/取消）
    // ============================================================

    void OpenBaitConfirm()
    {
        if (_pendingBait == null) return;
        if (_baitConfirmPopup != null) Destroy(_baitConfirmPopup);
        _baitConfirmPopup = new GameObject("BaitConfirm", typeof(RectTransform), typeof(Image));
        var prt = (RectTransform)_baitConfirmPopup.transform;
        prt.SetParent(_root.transform, false);
        Stretch(prt);
        var bg = _baitConfirmPopup.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.75f);
        bg.raycastTarget = true;

        // 面板
        var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(_baitConfirmPopup.transform, false);
        var part = (RectTransform)panelGo.transform;
        part.anchorMin = part.anchorMax = new Vector2(0.5f, 0.5f);
        part.pivot = new Vector2(0.5f, 0.5f);
        part.sizeDelta = new Vector2(560f, 460f);
        var pImg = panelGo.GetComponent<Image>();
        pImg.color = new Color(0.08f, 0.06f, 0.12f, 0.97f);
        pImg.raycastTarget = true;

        // 圆形×关闭按钮（不要文字）
        MakeCloseButton(panelGo.transform, new Vector2(240f, 200f), CloseBaitConfirm);

        var bait = _pendingBait.Value;

        // 诱饵图标（大图居中）
        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconGo.transform.SetParent(panelGo.transform, false);
        var iRt = (RectTransform)iconGo.transform;
        iRt.anchorMin = iRt.anchorMax = new Vector2(0.5f, 0.5f);
        iRt.pivot = new Vector2(0.5f, 0.5f);
        iRt.sizeDelta = new Vector2(120f, 120f);
        iRt.anchoredPosition = new Vector2(0f, 130f);
        var iconImg = iconGo.GetComponent<Image>();
        var sp = Resources.Load<Sprite>("UI/史莱姆农场/诱饵/" + bait.id);
        if (sp == null) Debug.LogError("[FarmBait] 诱饵图标缺失：Resources/UI/史莱姆农场/诱饵/" + bait.id + "（不造图）");
        iconImg.sprite = sp;
        iconImg.preserveAspect = true;
        iconImg.color = Color.white;
        iconImg.raycastTarget = false;

        // 名称
        var nameTxt = MakeText(panelGo.transform, "Name", bait.name, 26, TextAnchor.MiddleCenter,
            new Vector2(0f, 65f), new Vector2(500f, 36f));
        nameTxt.color = new Color(1f, 0.9f, 0.6f);

        // 属性信息
        string tierName = bait.tier == FarmBaitDefs.BaitTier.Common ? "普通" :
                          bait.tier == FarmBaitDefs.BaitTier.Fragrant ? "香香" : "蒜味";
        string info = string.Format(
            "品质：{0}\n" +
            "引来史莱姆：{1}~{2} 只\n" +
            "持续时间：{3:F0} 秒\n" +
            "普通 {4:P0} · 稀有 {5:P0} · 史诗 {6:P0}",
            tierName, bait.minSlimes, bait.maxSlimes, bait.windowSec,
            bait.normalRate, bait.rareRate, bait.legendRate);
        var infoTxt = MakeText(panelGo.transform, "Info", info, 18, TextAnchor.MiddleCenter,
            new Vector2(0f, -20f), new Vector2(500f, 120f));
        infoTxt.color = new Color(0.85f, 0.8f, 0.9f);
        infoTxt.lineSpacing = 1.5f;

        // 使用按钮（左）
        MakeButton(panelGo.transform, "BtnUse", "使 用", new Vector2(-120f, -180f),
            new Vector2(180f, 56f), OnConfirmUseBait);

        // 取消按钮（右）
        MakeButton(panelGo.transform, "BtnCancel", "取 消", new Vector2(120f, -180f),
            new Vector2(180f, 56f), CloseBaitConfirm);
    }

    void CloseBaitConfirm()
    {
        if (_baitConfirmPopup != null) { Destroy(_baitConfirmPopup); _baitConfirmPopup = null; }
        _pendingBait = null;
    }

    void OnFarmUpgradeClicked()
    {
        SlimeFarmUpgradeUI.Show(this);
    }

    // ============================================================
    // 确认使用 → 消耗诱饵 + 10 秒出怪窗口
    // ============================================================

    void OnConfirmUseBait()
    {
        if (_pendingBait == null) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) { CloseBaitConfirm(); return; }

        long now = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        float cdMin = FarmBaitDefs.CooldownMin(data.farmUpCooldown);
        if (data.farmCooldownUnix > now)
        {
            GlobalToastUI.Show("鸡腿还没烤好，再等等");
            CloseBaitConfirm();
            return;
        }

        // 【2026-12-21 口径统一】从持久背包扣诱饵（与角色页同源），不再扣局内背包。
        // TownBagTryConsume 只改内存，下面与冷却时间一起 Save() 一次落盘。
        if (!data.TownBagTryConsume(_pendingBait.Value.id, 1))
        {
            GlobalToastUI.Show("诱饵不够用");
            CloseBaitConfirm();
            return;
        }

        // 先存下诱饵快照再关确认框：CloseBaitConfirm 会把 _pendingBait 置空，之前直接取 .Value 会空引用导致出怪窗口起不来
        var bait = _pendingBait.Value;
        data.farmCooldownUnix = now + (long)(cdMin * 60f);
        SaveSystem.Instance.Save();
        CloseBaitConfirm();

        if (_windowCo != null) StopCoroutine(_windowCo);
        _windowCo = StartCoroutine(CoSpawnWindow(bait));
    }

    /// <summary>出怪窗口：windowSec 秒内按概率出土史莱姆（数量区间 + 农场容量双闸门）。</summary>
    IEnumerator CoSpawnWindow(FarmBaitDefs.BaitDef bait)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) yield break;
        float chance = FarmBaitDefs.SpawnChance(data.farmUpChance);
        int cap = FarmBaitDefs.FarmCap(data.farmUpCap);
        int target = Random.Range(bait.minSlimes, bait.maxSlimes + 1);
        int spawned = 0;
        float t = 0f;
        while (t < bait.windowSec && spawned < target)
        {
            t += Time.unscaledDeltaTime;
            yield return new WaitForSecondsRealtime(0.5f);
            if (data.farmSlimeCount >= cap) break;
            if (Random.value < chance)
            {
                SpawnFarmSlime(bait);
                data.farmSlimeCount = Mathf.Min(cap, data.farmSlimeCount + 1);
                spawned++;
                SaveSystem.Instance.Save();
                RefreshFarmCount();
            }
        }
        RefreshFarmCount();
        UpdateHint();
    }

    void SpawnFarmSlime(FarmBaitDefs.BaitDef bait)
    {
        var color = TownDrawDefs.SlimeColor.Normal;
        if (bait.tier == FarmBaitDefs.BaitTier.Garlick) color = TownDrawDefs.SlimeColor.Rare;
        // 出生点必须在农场容器范围内（之前写死 80~640 是屏幕像素口径，挂到弹窗容器后会跑到图外）
        var v = SpawnSlime(_farmViews.Count, color,
            new Vector2(Random.Range(FieldMinX + 20f, FieldMaxX - 20f), FieldMinY + 60f), true);
        if (v != null)
        {
            v.FarmOwned = true;
            _farmViews.Add(v);
        }
    }

    public void RefreshFarmCount()
    {
        if (_farmCountText == null) return;
        var data = SaveSystem.Instance?.Data;
        int n = data != null ? data.farmSlimeCount : 0;
        _farmCountText.text = "农场史莱姆 ×" + n + "（点它们免费抽奖）";
    }

    // ============================================================
    // 点史莱姆 → 免费抽奖（复用压扁 + 结算链）
    // ============================================================

    void DoFreeDraw(SlimeView v)
    {
        if (_busy || _session != null) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.farmSlimeCount <= 0) return;
        TownDrawSession session;
        if (!TownDrawSystem.TryBeginFree(null, out session)) return;
        _session = session;
        _busy = true;
        SetButtonsEnabled(false);
        SquashSlime(v, OnFreeSquashed);
    }

    void OnFreeSquashed()
    {
        if (_session == null) return;
        _session.MarkSquashed(0);
        var data = SaveSystem.Instance?.Data;
        if (data != null)
        {
            data.farmSlimeCount = Mathf.Max(0, data.farmSlimeCount - 1);
            SaveSystem.Instance.Save();
        }
        for (int i = _farmViews.Count - 1; i >= 0; i--)
        {
            var v = _farmViews[i];
            if (v != null && v.Squashed) { _farmViews.RemoveAt(i); break; }
        }
        RefreshFarmCount();
        if (_flowCo == null) _flowCo = StartCoroutine(CoResolveAndPopup(false));
    }

    // ============================================================
    // 进出场同步
    // ============================================================

    void SyncFarmSlimes()
    {
        for (int i = _farmViews.Count - 1; i >= 0; i--)
        {
            var v = _farmViews[i];
            if (v != null && v.Rt != null) Destroy(v.Rt.gameObject);
            if (v != null) _farmViews.RemoveAt(i);
        }
        var data = SaveSystem.Instance?.Data;
        if (data == null) { RefreshFarmCount(); return; }
        int cap = FarmBaitDefs.FarmCap(data.farmUpCap);
        int n = Mathf.Min(data.farmSlimeCount, cap);
        for (int i = 0; i < n; i++)
            SpawnFarmSlime(FarmBaitDefs.Baits[0]);
        data.farmSlimeCount = n;
        RefreshFarmCount();
    }

    void OnPanelClosed()
    {
        if (_windowCo != null) { StopCoroutine(_windowCo); _windowCo = null; }
        if (_baitGridPopup != null) { Destroy(_baitGridPopup); _baitGridPopup = null; }
        if (_baitConfirmPopup != null) { Destroy(_baitConfirmPopup); _baitConfirmPopup = null; }
        DraftOddsPopupUI.Hide();   // 关农场时一并收掉概率公示弹窗（DDOL，防残留）
        _pendingBait = null;
    }
}
