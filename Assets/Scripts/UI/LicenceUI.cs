using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗控制器（2026-12-11 新建，对应 Resources/Prefabs/UI/LicencePopup.prefab）。
/// <para>单一职责：实例化 prefab → 绑节点 → 按 LicenceSystem/LicenceDefs 刷新当前档/考官/考点/奖励 →
/// 接关闭/考核点击。图片装载全在 LicenceUI.Art.cs，横滑列表在 LicenceUI.GradeStrip.cs，
/// 升级特效在 LicenceUI.Promotion.cs，本文件不碰 Resources.Load。</para>
/// <para>考核战已接：点「考核」立 PendingLicenceExam → 切战斗场景打考官，通关结算只记档位
/// （BattleManager.SettleLicenceExam，2027-01-01 起不再当场发奖）；回本弹窗点「领取奖励」才发
/// （LicenceSystem.ClaimPendingRewards → LicenceRewards）；升级特效走 LicenceSystem.Passed 事件。</para>
/// <para>不改 prefab 的美术排版：代码只改 Sprite / Text / 材质 / 显隐 / 滑动位置。</para>
/// </summary>
public partial class LicenceUI : MonoBehaviour
{
    const string PrefabPath = "Prefabs/UI/LicencePopup";
    const int SortOrder = GameConfig.UiSort.TownPopup;

    // 七档显示顺序（与参考图一致：E F D C B A S）；LicenceDefs 表下标是 F E D C B A S。
    static readonly string[] DisplayOrder = { "E", "F", "D", "C", "B", "A", "S" };

    RectTransform _panel;
    Transform _gradeRow;
    Image[] _gradeIcons;
    Image _bigBadge;
    Text _gradeName;
    Text _gradeSub;
    Button _examBtn;
    Text _examLabel;
    Button _closeX;
    Text[] _reqLabels;
    Text[] _reqValues;
    Text _rewardQty;

    /// <summary>
    /// 【2026-12-15 主人拍板】点等级图标后正在预览的表下标（-1 = 未预览，卡片显示当前执照 + 下一档考核）。
    /// 预览只改卡片展示，不改存档、不影响考核按钮（始终报考 LicenceSystem.NextIndex）。
    /// 再点当前档即取消预览、回到默认视图。
    /// </summary>
    int _previewTableIdx = -1;

    /// <summary>打开执照弹窗（角色页入口唯一调用口）。失败返回 null 并 LogError，不静默。</summary>
    public static LicenceUI Show()
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[Licence] 找不到 prefab：" + PrefabPath + "（应在 Resources/Prefabs/UI/）");
            return null;
        }

        var go = Instantiate(prefab);
        go.name = "LicencePopup";
        var rt = go.transform as RectTransform;
        if (rt == null)
        {
            Debug.LogError("[Licence] prefab 根节点不是 RectTransform，弹窗无效");
            Destroy(go);
            return null;
        }
        // prefab 根 RT 归一态（scale=0）：统一展开铺满，交 UICanvasSetup 做摄像机模式适配。
        rt.localScale = Vector3.one;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;

        var ui = go.GetComponent<LicenceUI>();
        if (ui == null)
        {
            Debug.LogError("[Licence] prefab 根缺 LicenceUI 组件");
            Destroy(go);
            return null;
        }
        if (!ui.Bind()) { Destroy(go); return null; }
        ui.Refresh();
        return ui;   // 一次性弹窗：Show 即显示，Close 销毁
    }

    /// <summary>绑定所有节点；缺任一节点即报错返回 false，不兜底。</summary>
    bool Bind()
    {
        _panel = Find<RectTransform>("Panel");
        _gradeRow = Find<Transform>("Panel/GradeRow");
        _bigBadge = Find<Image>("Panel/Card/BigBadge");
        _gradeName = Find<Text>("Panel/Card/GradeName");
        _gradeSub = Find<Text>("Panel/Card/GradeSub");
        _examBtn = Find<Button>("Panel/ExamButton");             // 12:17 新版 prefab：按钮从 Card 移到 Panel
        _examLabel = Find<Text>("Panel/ExamButton/Label");
        _closeX = Find<Button>("Panel/CloseX");
        _rewardQty = Find<Text>("Panel/Card/RewardFrame/Qty");
        if (_panel == null || _gradeRow == null || _bigBadge == null || _gradeName == null ||
            _gradeSub == null || _examBtn == null || _examLabel == null || _closeX == null || _rewardQty == null)
            return false;

        _gradeIcons = new Image[DisplayOrder.Length];
        for (int i = 0; i < DisplayOrder.Length; i++)
        {
            _gradeIcons[i] = Find<Image>("Panel/GradeRow/Viewport/Content/Grade" + DisplayOrder[i]);
            if (_gradeIcons[i] == null) return false;
        }

        _reqLabels = new Text[3];
        _reqValues = new Text[3];
        for (int i = 0; i < 3; i++)
        {
            string row = "Panel/Card/Req" + (i + 1) + "/";
            _reqLabels[i] = Find<Text>(row + "Label");
            _reqValues[i] = Find<Text>(row + "Value");
            if (_reqLabels[i] == null || _reqValues[i] == null) return false;
        }

        _closeX.onClick.RemoveAllListeners();
        _closeX.onClick.AddListener(Close);
        _examBtn.onClick.RemoveAllListeners();
        _examBtn.onClick.AddListener(OnExam);

        // 升级特效节点（主人新摆）平时必须收起：只在 LicenceSystem.Pass 后由 LicencePromotionUI 单独放一遍
        var fx = transform.Find("Panel/执照提升");
        if (fx == null)
            Debug.LogError("[Licence] 缺 Panel/执照提升 特效节点，通过考核后不会播升级特效（不兜底）");
        else
            fx.gameObject.SetActive(false);

        ApplyArt();
        if (!BindGradeStrip()) return false;
        BindGradeClicks();   // 【12-15】等级图标可点：切该档信息/奖励预览

        var canvas = GetComponent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[Licence] prefab 根缺 Canvas，无法接 UICanvasSetup.ApplyPopup");
            return false;
        }
        UICanvasSetup.ApplyPopup(canvas, SortOrder);
        return true;
    }

    T Find<T>(string path) where T : Component
    {
        var t = transform.Find(path);
        if (t == null)
        {
            Debug.LogError("[Licence] 缺节点：" + path + "（prefab 结构被改过？）");
            return null;
        }
        var c = t.GetComponent<T>();
        if (c == null)
        {
            Debug.LogError("[Licence] 节点 " + path + " 缺 " + typeof(T).Name + " 组件");
            return null;
        }
        return c;
    }

    /// <summary>
    /// 【2026-12-15】给 7 个等级图标挂点击：运行时加 Button + 开 Raycast（prefab 里原本没有、RaycastTarget=0），
    /// 不改 prefab 文件。点当前档 = 取消预览回到默认视图。
    /// </summary>
    void BindGradeClicks()
    {
        for (int i = 0; i < _gradeIcons.Length; i++)
        {
            var img = _gradeIcons[i];
            if (img == null) continue;
            img.raycastTarget = true;
            var btn = img.GetComponent<Button>();
            if (btn == null) btn = img.gameObject.AddComponent<Button>();
            btn.onClick.RemoveAllListeners();
            int displayIdx = i;
            btn.onClick.AddListener(() => OnGradeClicked(displayIdx));
        }
    }

    void OnGradeClicked(int displayIdx)
    {
        int idx = TableIndexOf(DisplayOrder[displayIdx]);
        if (idx < 0) return;
        _previewTableIdx = idx == LicenceSystem.Current ? -1 : idx;
        Refresh();
    }

    /// <summary>展示序列代号 → 表下标（LicenceDefs 没有 ById 出口，这里只在 UI 层反查）。</summary>
    static int TableIndexOf(string letter)
    {
        for (int i = 0; i < LicenceDefs.Count; i++)
            if (LicenceDefs.Of(i).Id == letter) return i;
        return -1;
    }

    /// <summary>按 LicenceSystem / LicenceDefs 刷新卡片；有预览档时改显示该档信息/奖励。</summary>
    public void Refresh()
    {
        int cur = LicenceSystem.Current;
        bool preview = _previewTableIdx >= 0;
        int cardIdx = preview ? _previewTableIdx : (cur >= 0 ? cur : LicenceSystem.NextIndex);
        var card = LicenceDefs.Of(cardIdx);
        if (_gradeName != null) _gradeName.text = LicenceDefs.FullOf(cardIdx);
        if (_gradeSub != null) _gradeSub.text = preview ? "档位预览" : (cur < 0 ? "尚未取得执照" : "当前执照");
        if (_bigBadge != null) _bigBadge.sprite = SpriteOf("普通" + card.Id);

        if (preview)
        {
            // 预览态：三行 + 奖励都取所选档；附加奖励塞进 Req3 的 Value（默认态该行为空）
            SetText(_reqLabels[0], "考官 · " + ShortExaminer(card.Examiner));
            SetText(_reqValues[0], card.Kind == LicenceDefs.KindMerc ? "佣兵" : "首领");
            SetText(_reqLabels[1], "考点 · " + card.Point);
            SetText(_reqValues[1], "");
            SetText(_reqLabels[2], "难度锚 · 第 " + card.Chapter + " 章");
            SetText(_reqValues[2], LicenceDefs.RewardExtraOf(cardIdx));
            SetText(_rewardQty, "×" + LicenceDefs.RewardDiamondOf(cardIdx));
        }
        else
        {
            var nextIdx = LicenceSystem.NextIndex;
            var next = LicenceDefs.Of(nextIdx);
            bool hasNext = LicenceSystem.HasNext;
            if (hasNext)
            {
                SetText(_reqLabels[0], "考官 · " + ShortExaminer(next.Examiner));
                SetText(_reqValues[0], next.Kind == LicenceDefs.KindMerc ? "佣兵" : "首领");
                SetText(_reqLabels[1], "考点 · " + next.Point);
                SetText(_reqValues[1], "");
                // 【2027-01-01 主人「执照按等级解锁」】第三行从「难度锚」改成解锁等级：玩家一眼看到差多少级
                SetText(_reqLabels[2], "解锁等级 · " + next.UnlockLevel + " 级");
                SetText(_reqValues[2], "");
                // 定稿奖励：数量 = 待领档（有待领时）/ 下一档（否则）的钻石数
                int rewardIdx = LicenceSystem.HasPendingReward && cur >= 0 ? cur : nextIdx;
                SetText(_rewardQty, "×" + LicenceDefs.RewardDiamondOf(rewardIdx));
            }
            else
            {
                SetText(_reqLabels[0], "已是最高级执照");
                SetText(_reqValues[0], "");
                SetText(_reqLabels[1], "");
                SetText(_reqValues[1], "");
                SetText(_reqLabels[2], "");
                SetText(_reqValues[2], "");
                int rewardIdx = LicenceSystem.HasPendingReward && cur >= 0 ? cur : LicenceSystem.Current;
                SetText(_rewardQty, "×" + LicenceDefs.RewardDiamondOf(Mathf.Max(0, rewardIdx)));
            }
        }

        SelectGrade(cardIdx);   // 高亮/箭头/滑到卡片对应档（显示下标与表下标在这里统一）
        RefreshExamButton();
    }

    /// <summary>
    /// 【2027-01-01 主人「领取执照奖励一定要在考执照的界面领取，战斗按钮变成领取按钮」】
    /// 按钮四态：待领奖 → 「领取奖励」；可考 → 「考 核」；等级未到 → 「未解锁」（仍可点，点后 toast 说明差多少级）；满档 → 「已满级」。
    /// 始终报「当前档的下一档」，与档位预览无关。
    /// </summary>
    void RefreshExamButton()
    {
        if (_examBtn == null || _examLabel == null) return;
        if (LicenceSystem.HasPendingReward)
        {
            _examBtn.interactable = true;
            _examLabel.text = "领取奖励";
            return;
        }
        if (!LicenceSystem.HasNext)
        {
            _examBtn.interactable = false;
            _examLabel.text = "已满级";
            return;
        }
        _examBtn.interactable = true;
        _examLabel.text = LicenceSystem.IsExamAvailable() ? "考 核" : "未解锁";
    }

    static void SetText(Text t, string value)
    {
        if (t == null) return;
        t.text = value;
    }

    /// <summary>考官全名较长（如「见习 · 双刀阿刃」），取「·」后人名塞进窄 Label，避免溢出。</summary>
    static string ShortExaminer(string full)
    {
        if (string.IsNullOrEmpty(full)) return "";
        int p = full.IndexOf('·');
        return p >= 0 && p + 1 < full.Length ? full.Substring(p + 1).Trim() : full;
    }

    int FindGradeIndex(string letter)
    {
        for (int i = 0; i < DisplayOrder.Length; i++)
            if (DisplayOrder[i] == letter) return i;
        Debug.LogError("[Licence] 执照代号不在展示序列：" + letter + "（数据真源与 UI 顺序不一致）");
        return 0;
    }

    void OnExam()
    {
        // 【2027-01-01 主人「领取执照奖励一定要在考执照的界面领取，战斗按钮变成领取按钮」】
        // 有待领奖励时，按钮行为 = 领奖（不发起考核）；领完按钮自动回到「考 核/未解锁」。
        if (LicenceSystem.HasPendingReward)
        {
            // 【2027-01-01 外观系统】领取走宝箱演出（黑遮罩→心跳蓄力→开盖定格等光走完→现成「获得奖励」弹窗→确定自动装备）：
            // 领取动作在演出开场当场完成（防重复触发），本界面 Refresh 由演出关闭回调驱动。
            LicenceChestPopupUI.TryOpen(Refresh);
            return;
        }
        if (!LicenceSystem.HasNext)
        {
            UIManager.Instance?.ShowToast("已是最高级执照", true);
            return;
        }
        // 【2027-01-01 主人「考执照改成按等级解锁」】报名闸：只看玩家等级（数据在 LicenceDefs.UnlockLevel）。
        if (!LicenceSystem.IsExamAvailable())
        {
            UIManager.Instance?.ShowToast(LicenceSystem.ExamBlockReason() ?? "条件未满足", true);
            return;
        }
        // 【2026-12-11 批 2 落地】考核战发起（照竞技场 OnJobPicked「立标记 → 关弹窗 → 进战斗场景」口径）：
        // 考核档下标 = 下一档（只准考下一档，结算侧 LicenceSystem.Pass 再拦一次跳档/重复）。
        int examIdx = LicenceSystem.NextIndex;
        AdventureUI.ResetPendingFlags();   // 先全清再立，防旧标记污染本局
        AdventureUI.PendingLicenceExam = examIdx;
        Close();
        GameSceneManager.Instance?.LoadBattleScene();
    }

    public void Close()
    {
        Destroy(gameObject);
    }
}
