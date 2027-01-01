using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】农场诱饵图标与加速：
/// 点击弹确认框（是否使用诱饵增加史莱姆出现几率）→ 每日阶梯付费（第 1 次看广告 / 第 2 次 300 金币 /
/// 第 3 次 500 金币 / 第 4 次起 50 钻石，每日重置）→ 持续 30 分钟提升史莱姆出现几率（判定间隔缩短一半，10 分钟 → 5 分钟）。
/// 第 1 次广告接入时展示广告（配广告图标），未接入时直接按 500 金币展示，不向玩家提「广告未接入」。
/// </summary>
public partial class SlimeFarmDrawUI
{
    Button _btnBaitBuff;
    /// <summary>【2027-01-01】标题正下方醒目倒计时（仅诱饵加速生效时显示）。</summary>
    Text _baitBuffTimerText;
    GameObject _baitBuffTimerBg;
    long _lastBaitLabelBucket = long.MinValue;

    void BuildBaitBuffButton()
    {
        _btnBaitBuff = MakeArtButton(_panel, "BtnBaitBuff", "UI/史莱姆农场/放置诱饵按钮",
            new Vector2(-258f, 448f), new Vector2(104f, 104f), OnBaitBuffClicked);
        // 【2026-12-31 主人拍板】图标加粗黑描边（2.5 在农场底色上几乎看不见 → 5px 四向描边）
        var baitOl = _btnBaitBuff.gameObject.AddComponent<Outline>();
        baitOl.effectColor = new Color(0f, 0f, 0f, 1f);
        baitOl.effectDistance = new Vector2(5f, -5f);
        baitOl.useGraphicAlpha = true;
        // 图标下只留「诱饵」字样，倒计时挪到标题正下方
        var baitLabel = MakeText(_panel, "BaitBuffLabel", "诱饵", 28, TextAnchor.MiddleCenter,
            new Vector2(-258f, 372f), new Vector2(230f, 40f));
        baitLabel.color = new Color(1f, 0.94f, 0.72f, 1f);
        baitLabel.fontStyle = FontStyle.Bold;
        var labelOl = baitLabel.GetComponent<Outline>();
        if (labelOl != null)
        {
            labelOl.effectColor = new Color(0f, 0f, 0f, 0.95f);
            labelOl.effectDistance = new Vector2(2f, -2f);
        }
        BuildBaitBuffTimer();
    }

    /// <summary>诱饵时间放到标题（y=462）正下方居中：深色衬底 + 大号亮绿加粗倒计时。</summary>
    void BuildBaitBuffTimer()
    {
        var bgGo = new GameObject("BaitTimerBg", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(_panel, false);
        var bgRt = (RectTransform)bgGo.transform;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
        bgRt.pivot = new Vector2(0.5f, 0.5f);
        bgRt.anchoredPosition = new Vector2(0f, 388f);
        bgRt.sizeDelta = new Vector2(340f, 54f);
        var bgImg = bgGo.GetComponent<Image>();
        bgImg.color = new Color(0.06f, 0.04f, 0.10f, 0.82f);
        bgImg.raycastTarget = false;
        _baitBuffTimerBg = bgGo;

        _baitBuffTimerText = MakeText(_panel, "BaitBuffTimer", "", 32, TextAnchor.MiddleCenter,
            new Vector2(0f, 388f), new Vector2(330f, 48f));
        _baitBuffTimerText.fontStyle = FontStyle.Bold;
        var ol = _baitBuffTimerText.GetComponent<Outline>();
        if (ol != null)
        {
            ol.effectColor = new Color(0f, 0f, 0f, 1f);
            ol.effectDistance = new Vector2(3f, -3f);
        }
        RefreshBaitBuffLabel();
    }

    /// <summary>今日诱饵阶梯已用次数（跨天自动归零）。</summary>
    int BaitStageToday(SaveData data)
    {
        if (data == null) return 0;
        if (data.farmBaitStageDay != DayKeyUtil.TodayKey()) return 0;
        return Mathf.Max(0, data.farmBaitStageCount);
    }

    void OnBaitBuffClicked()
    {
        if (_busy || _session != null) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;

        int stage = BaitStageToday(data);
        const string effect = "30分钟内提升史莱姆出现几率";
        if (stage == 0)
        {
            if (AdGateway.Ready)
            {
                // 广告已接入：展示广告选项 + 广告图标
                string body = effect + "\n费用：观看 1 次广告（今日第1次）";
                StaminaConfirmPopup.ShowChoice("使用诱饵", body, "使用", "取消", OnBaitStageAdConfirm, null,
                    icon: AdIconUI.Sprite);
            }
            else
            {
                // 广告未接入：直接展示金币价，不提广告
                string body = effect
                    + "\n费用：" + TownDrawDefs.BaitFallbackGold + " 金币（今日第1次）";
                StaminaConfirmPopup.Show("使用诱饵", body, "使用",
                    () => TryPayBaitGold(TownDrawDefs.BaitFallbackGold, 0), GameConfig.UiSort.TownConfirm);
            }
        }
        else if (stage == 1)
        {
            string body = effect
                + "\n费用：" + TownDrawDefs.BaitGoldCost2 + " 金币（今日第2次）";
            StaminaConfirmPopup.Show("使用诱饵", body, "使用",
                () => TryPayBaitGold(TownDrawDefs.BaitGoldCost2, 1), GameConfig.UiSort.TownConfirm);
        }
        else if (stage == 2)
        {
            string body = effect
                + "\n费用：" + TownDrawDefs.BaitGoldCost3 + " 金币（今日第3次）";
            StaminaConfirmPopup.Show("使用诱饵", body, "使用",
                () => TryPayBaitGold(TownDrawDefs.BaitGoldCost3, 2), GameConfig.UiSort.TownConfirm);
        }
        else
        {
            DiamondSpendGate.Request("使用诱饵", effect + "\n（今日第4次起）", TownDrawDefs.BaitDiamondCost4,
                OnBaitDiamondConfirmed, "使用", GameConfig.UiSort.TownConfirm);
        }
    }

    void OnBaitStageAdConfirm()
    {
        if (!AdGateway.Ready)
        {
            // 广告临时不可用：直接按兜底金币价扣费（仍算今日第1次，下一次进入第2档 300 金币）
            TryPayBaitGold(TownDrawDefs.BaitFallbackGold, 0);
            return;
        }
        AdGateway.TryWatch(AdGateway.PlacementSlimeFarmBait, ok =>
        {
            if (_root == null || !_root.activeSelf) return;
            if (ok) { ApplyBaitBuff(0); return; }
            UIManager.Instance?.ShowToast("需要看完广告才能使用诱饵");
        });
    }

    void TryPayBaitGold(int cost, int stagePaid)
    {
        if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, cost, true, true))
        {
            GlobalToastUI.Show("金币不足（需要 " + cost + "）");
            return;
        }
        ApplyBaitBuff(stagePaid);
    }

    void OnBaitDiamondConfirmed()
    {
        if (!ResourceWallet.TrySpendDiamond(TownDrawDefs.BaitDiamondCost4, "史莱姆农场诱饵", true, true)) return;
        ApplyBaitBuff(3);
    }

    /// <summary>扣费成功后：记录当日阶梯次数（按已付档位推进）+ 开启/续 30 分钟加速。</summary>
    void ApplyBaitBuff(int stagePaid)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        string today = DayKeyUtil.TodayKey();
        if (data.farmBaitStageDay != today)
        {
            data.farmBaitStageDay = today;
            data.farmBaitStageCount = 0;
        }
        data.farmBaitStageCount = Mathf.Max(data.farmBaitStageCount, stagePaid) + 1;
        long now = NowUnix();
        long baseUntil = data.farmBaitBuffUntilUnix > now ? data.farmBaitBuffUntilUnix : now;
        data.farmBaitBuffUntilUnix = baseUntil + TownDrawDefs.BaitBuffDurationSec;
        SaveSystem.Instance.Save();
        RefreshBaitBuffLabel();
        UIManager.Instance?.ShowToast("诱饵生效：30分钟内史莱姆出现间隔缩短一半");
    }

    /// <summary>【2026-12-31】史莱姆王开口时小概率触发「王之赐福」：免费获得 30 分钟诱饵加速（已有则叠加延长）。</summary>
    void GrantKingBless()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        long now = NowUnix();
        long baseUntil = data.farmBaitBuffUntilUnix > now ? data.farmBaitBuffUntilUnix : now;
        data.farmBaitBuffUntilUnix = baseUntil + TownDrawDefs.BaitBuffDurationSec;
        SaveSystem.Instance.Save();
        RefreshBaitBuffLabel();
        UIManager.Instance?.ShowToast("史莱姆王赐福：30分钟内史莱姆出现间隔缩短一半！");
    }

    void TickBaitBuffLabel()
    {
        long until = SaveSystem.Instance?.Data?.farmBaitBuffUntilUnix ?? 0;
        long now = NowUnix();
        long remain = until > now ? until - now : 0;
        long bucket = remain > 0 ? remain / 1 : -1;   // 每秒刷新一次倒计时
        if (bucket == _lastBaitLabelBucket) return;
        _lastBaitLabelBucket = bucket;
        RefreshBaitBuffLabel();
    }

    void RefreshBaitBuffLabel()
    {
        long until = SaveSystem.Instance?.Data?.farmBaitBuffUntilUnix ?? 0;
        long now = NowUnix();
        long remain = until > now ? until - now : 0;
        bool active = remain > 0;
        if (_baitBuffTimerText != null)
        {
            _baitBuffTimerText.gameObject.SetActive(active);
            if (active)
            {
                _baitBuffTimerText.text = "诱饵加速 " + (remain / 60).ToString("00") + ":" + (remain % 60).ToString("00");
                _baitBuffTimerText.color = new Color(0.60f, 1f, 0.55f, 1f);
            }
        }
        if (_baitBuffTimerBg != null) _baitBuffTimerBg.gameObject.SetActive(active);
    }
}
