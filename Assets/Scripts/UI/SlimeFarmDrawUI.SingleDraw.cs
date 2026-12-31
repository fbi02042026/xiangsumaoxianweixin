using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】史莱姆农场单抽入口与按钮状态：
/// 每日首次单抽免费 → 第二次看广告（看完直接抽；广告拉不起来自动改钻石抽）→ 之后 50 钻石抽（先二次确认）。
/// 单抽按钮改用无字底图（<see cref="TownDrawDefs.ArtSingleButton"/>），原「抽奖」位置叠状态字：免费 / 看广告 / 50钻抽奖。
/// </summary>
public partial class SlimeFarmDrawUI
{
    enum SingleStage { Free, Ad, Diamond }

    Text _singleLabel;
    /// <summary>【2026-12-31 主人拍板】「看广告」状态时按钮上的广告图标（与全项目看广告按钮同图）。</summary>
    Image _singleAdIcon;
    /// <summary>看广告受理中（防连点；回调结束复位）。</summary>
    bool _adWaiting;

    /// <summary>在无字单抽按钮上叠状态文字（原「抽奖」二字位置：按钮内 (18, -27.5)）；斜体 + 描边，字号略收小。</summary>
    void BuildSingleLabel()
    {
        if (_btnSingle == null) return;
        _singleLabel = MakeText(_btnSingle.transform, "SingleStateLabel", "", 42, TextAnchor.MiddleCenter,
            new Vector2(18f, -27.5f), new Vector2(176f, 64f));
        _singleLabel.raycastTarget = false;
        _singleLabel.fontStyle = FontStyle.Bold;
        _singleLabel.color = new Color(1f, 0.97f, 0.80f, 1f);
        var ol = _singleLabel.GetComponent<Outline>();
        if (ol != null)
        {
            ol.effectColor = new Color(0.45f, 0.20f, 0.04f, 1f);
            ol.effectDistance = new Vector2(2f, -2f);
        }
        var sh = _singleLabel.GetComponent<Shadow>();
        if (sh != null) sh.enabled = false;
        // fusion-pixel 无斜体字形：用错切效果保证视觉斜体（Outline 已在前，一起错切）
        var skew = _singleLabel.gameObject.AddComponent<TextSkewEffect>();
        skew.angle = 10f;

        // 看广告状态：文字左侧配广告图标（Resources/UI/Art/Common/广告）
        var iconGo = new GameObject("SingleAdIcon", typeof(RectTransform), typeof(Image));
        iconGo.transform.SetParent(_btnSingle.transform, false);
        var irt = (RectTransform)iconGo.transform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.pivot = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(46f, 52f);
        irt.anchoredPosition = new Vector2(-46f, -27f);
        _singleAdIcon = iconGo.GetComponent<Image>();
        _singleAdIcon.sprite = AdIconUI.Sprite;
        if (_singleAdIcon.sprite == null) Debug.LogError("[SlimeFarmDrawUI] 广告图标缺失：Resources/" + AdIconUI.SpritePath);
        _singleAdIcon.preserveAspect = true;
        _singleAdIcon.raycastTarget = false;
        iconGo.SetActive(false);
    }

    /// <summary>今日单抽阶段：每日首抽免费 → 第二次看广告 → 之后钻石。</summary>
    SingleStage CurrentSingleStage()
    {
        var data = SaveSystem.Instance?.Data;
        string today = DayKeyUtil.TodayKey();
        if (data == null || data.townDrawFreeSingleDay != today) return SingleStage.Free;
        if (data.townDrawAdSingleDay != today) return SingleStage.Ad;
        return SingleStage.Diamond;
    }

    /// <summary>刷新单抽按钮状态字（开窗 / 每次抽完 / 阶段变化时调用）。</summary>
    void RefreshSingleButtonLabel()
    {
        if (_singleLabel == null) return;
        bool adStage = CurrentSingleStage() == SingleStage.Ad;
        if (_singleAdIcon != null && _singleAdIcon.gameObject.activeSelf != adStage)
            _singleAdIcon.gameObject.SetActive(adStage);
        var lrt = _singleLabel.rectTransform;
        switch (CurrentSingleStage())
        {
            case SingleStage.Free:
                _singleLabel.text = "免费";
                _singleLabel.fontSize = 42;
                lrt.anchoredPosition = new Vector2(18f, -27.5f);
                lrt.sizeDelta = new Vector2(176f, 64f);
                break;
            case SingleStage.Ad:
                // 文字给左侧广告图标让位
                _singleLabel.text = "看广告";
                _singleLabel.fontSize = 28;
                lrt.anchoredPosition = new Vector2(30f, -27.5f);
                lrt.sizeDelta = new Vector2(130f, 44f);
                break;
            default:
                _singleLabel.text = TownDrawDefs.SingleCostDiamond + "钻抽奖";
                _singleLabel.fontSize = 24;
                lrt.anchoredPosition = new Vector2(18f, -27.5f);
                lrt.sizeDelta = new Vector2(176f, 64f);
                break;
        }
    }

    /// <summary>单抽按钮入口：按今日阶段分流（免费 → 看广告 → 钻石）。</summary>
    void OnSingleClick()
    {
        if (_busy || _session != null) return;
        switch (CurrentSingleStage())
        {
            case SingleStage.Free:
            {
                var data = SaveSystem.Instance?.Data;
                if (data != null)
                {
                    data.townDrawFreeSingleDay = DayKeyUtil.TodayKey();
                    SaveSystem.Instance?.Save();
                }
                StartSingleDraw(true);
                break;
            }
            case SingleStage.Ad:
                BeginAdSingle();
                break;
            default:
                RequestDiamondSingle();
                break;
        }
    }

    /// <summary>看激励视频单抽：核验成功直接抽（记今日广告次数）；拉不起来 / 失败自动改钻石抽。</summary>
    void BeginAdSingle()
    {
        if (_adWaiting) return;
        _adWaiting = true;
        SetButtonsEnabled(false);
        AdGateway.TryWatch(AdGateway.PlacementSlimeFarmSingle, ok =>
        {
            _adWaiting = false;
            if (_root == null || !_root.activeSelf) return;
            SetButtonsEnabled(true);
            if (ok)
            {
                var data = SaveSystem.Instance?.Data;
                if (data != null)
                {
                    data.townDrawAdSingleDay = DayKeyUtil.TodayKey();
                    SaveSystem.Instance?.Save();
                }
                StartSingleDraw(true);
            }
            else
            {
                // 广告拉不起来：自动改钻石抽
                RequestDiamondSingle();
            }
        });
    }

    /// <summary>钻石单抽：先经 DiamondSpendGate 二次确认，确认后扣 50 钻开抽。</summary>
    void RequestDiamondSingle()
    {
        if (_busy || _session != null) return;
        DiamondSpendGate.Request("单抽", "史莱姆农场单抽 1 次",
            TownDrawDefs.SingleCostDiamond, () => StartSingleDraw(false), "确认", GameConfig.UiSort.TownConfirm);
    }

    /// <summary>单抽：先在场上一批普通展示只里随机选 1 只（王留在场上只做预告，不抽走）→ 扣费 / 免单预掷 → 抽走选中的那只 → 视频 / 回退结算。</summary>
    void StartSingleDraw(bool free)
    {
        if (_busy || _session != null) return;
        // 先选目标（不先抽走）：扣费失败则场上原样不动
        EnsureFieldForSingle();
        var target = PickNormalFieldSlime();

        TownDrawSession session;
        if (!TownDrawSystem.TryBegin(false, out session, null, free)) return;

        _session = session;
        _busy = true;
        SetButtonsEnabled(false);

        // 先预掷一次（缓存进 session）：视频按普通/史诗选片，发奖与选片必须是同一份奖励。
        session.PreRolledPrizes = TownDrawSystem.Resolve(session);

        // 抽取：抽走选中的那只普通展示只（抽一只少一只；王只做预告不抽走）
        TakeSlimeAway(target);

        // 【2026-12-24】勾选「跳过抽奖视频」：不弹视频，直接发奖 + 弹获得窗（复用视频收尾）。
        if (ShouldSkipDrawVideo())
        {
            OnDrawVideoFinished();
            UpdateHint();
            return;
        }
        bool epic = HasEpicPrizes(session.PreRolledPrizes);
        if (TryPlayDrawVideo(false, epic, OnDrawVideoFinished))
        {
            UpdateHint();
            return;
        }

        // 无视频回退：等抽走动画播完 → 「抽奖完成」横幅 → 获得弹窗
        if (_flowCo == null) _flowCo = StartCoroutine(CoResolveAndPopup(TakeAwayWait));
        UpdateHint();
    }

    /// <summary>单抽目标：从场上普通展示只里随机一只（史莱姆王留在场上只做预告，不参与抽取）。</summary>
    SlimeView PickNormalFieldSlime()
    {
        var normals = new List<SlimeView>();
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v == null || v.Taken || v.Rt == null || v.IsKing) continue;
            normals.Add(v);
        }
        if (normals.Count == 0) return null;
        return normals[Random.Range(0, normals.Count)];
    }
}
