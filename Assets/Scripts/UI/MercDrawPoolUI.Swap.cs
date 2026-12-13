using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 队列交互：池格点击、付费解锁末位、已拥有详情、换人（点选态 / 换下 / 摆动动效）。
/// 【2026-10-23 主人拍板】原 MercDrawPoolUI.cs 已 818 行（项目约定 >600 行必须拆），
/// 按职责再切一块，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class MercDrawPoolUI : MonoBehaviour
{

    /// <summary>点池格头像 = 看图鉴详情（下架走右上角红「−」，主人设计图口径）；
    /// 替换点选态下点格 = 换下这个佣兵（2026-10-17 二次拍板）。</summary>
    void OnPoolSlotClick(int index)
    {
        // 【2026-10-17 二次拍板】替换点选态：点队列格子 = 换下这个，不弹任何窗体
        if (_swapSelecting)
        {
            HandleSwapSelectClick(index);
            return;
        }
        var data = SaveSystem.Instance?.Data;
        int slots = data != null ? data.DrawPoolSlots : SaveData.DrawPoolDefaultSlots;
        Debug.Log("[MercDrawPoolUI] 点击池格 " + index + "（开放格数=" + slots + "）");
        if (index >= slots)
        {
            // 【2026-12-12 主人拍板「砍到 3 固定」】队列恒 3 格：第 4/5 格解锁口径作废，
            // 点越界格只提示「该格不存在」，不再有付费解锁分支
            UIManager.Instance?.ShowToast("该格不存在", true);
            return;
        }
        var ordered = _picked;
        if (index >= ordered.Count) return;
        if (MercRosterDefs.TryGetByHireId(ordered[index], out var def))
            ShowMercDetail(ordered[index], def);
    }

    /// <summary>
    /// 【2026-10-18 主人拍板】点已获得卡 = 直接弹「获得佣兵」详情弹窗：
    /// 未入队的佣兵 = 「替换雇佣队列」场景，弹窗右下带「替换」钮（回调 <see cref="OnCardSwap"/>：
    /// 池有空位直接入队，池满进入点选态点队列格子换下谁）；已上阵（在队列）的只看详情，只带确认钮。
    /// </summary>
    void ShowOwnedDetail(string hireId)
    {
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def)) return;
        bool inQueue = _picked.Contains(hireId);
        // 【2026-12-13 主人拍板】队列有空位时按钮文案「上阵」（点了直接入队，走 OnCardSwap 的空位分支）；
        // 队列已满才还原「替换」（进点选态换下谁）。文案只认 DrawPoolSlots 这一个真源。
        var data = SaveSystem.Instance?.Data;
        bool hasRoom = data != null && _picked.Count < data.DrawPoolSlots;
        ShowMercDetail(hireId, def, !inQueue,
            inQueue ? null : (System.Action)(() => OnCardSwap(hireId)),
            hasRoom ? "上阵" : null);
    }

    /// <summary>
    /// 卡上「替换」钮：池有空位直接入队；池满【2026-10-17 二次拍板】不弹替换面板——进入点选态，
    /// 上方队列已上阵格子亮「换下」，直接点要换下的那个（同一张卡再点「替换」= 取消）。
    /// </summary>
    void OnCardSwap(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[MercDrawPoolUI] 点替换时存档为空，未处理");
            return;
        }

        // 点选态中再点同一张「替换」= 取消本次替换
        if (_swapSelecting && _replacingInId == hireId)
        {
            ExitSwapSelecting();
            UIManager.Instance?.ShowToast("已取消替换");
            return;
        }

        if (data.AddToDrawPool(hireId))
        {
            // 【2026-11-24 主人拍板】上阵台词从 toast 改战斗剧情气泡：Commit 后按 hireId 找刚上阵的队列格做锚点
            string line = MercRosterDefs.GetDeployLine(hireId);
            Commit();
            PlayDeployBubble(hireId, line);
            return;
        }

        if (_picked.Count < data.DrawPoolSlots)
        {
            Debug.LogError("[MercDrawPoolUI] 入队未成且池未满：hireId=" + hireId
                + "（查 AddToDrawPool 返回 false 的原因）");
            // 【2026-11-04 主人拍板】静默失败要给玩家可见提示，不许点了没反应
            UIManager.Instance?.ShowToast("入队失败，请重开界面再试");
            return;
        }

        // 池满：进入点选态（不弹窗），Refresh 重刷队列格并打「换下」高亮，格子左右晃
        _replacingInId = hireId;
        _swapSelecting = true;
        UIManager.Instance?.ShowToast("请点上方队列中要换下的佣兵");
        Refresh();
        StartSwapSway();
    }

    /// <summary>点选态下点队列格：点谁换下谁，换完即退点选态（改动即时落盘）。</summary>
    void HandleSwapSelectClick(int index)
    {
        var data = SaveSystem.Instance?.Data;
        int slots = data != null ? data.DrawPoolSlots : SaveData.DrawPoolDefaultSlots;
        if (index >= slots)
        {
            UIManager.Instance?.ShowToast("这一格还没开启，点已上阵的佣兵");
            return;
        }
        var ordered = _picked;
        if (index >= ordered.Count)
        {
            UIManager.Instance?.ShowToast("这是空格，点要换下的佣兵");
            return;
        }
        string outId = ordered[index];
        if (data != null && data.SwapInDrawPool(_replacingInId, outId))
        {
            // 【2026-11-24 主人拍板】上阵台词从 toast 改战斗剧情气泡：先存 id 和台词（_replacingInId 即将置空），
            // Commit 刷新出最新队列后再按 id 找刚上阵的队列格做锚点
            string inId = _replacingInId;
            string line = MercRosterDefs.GetDeployLine(inId);
            _swapSelecting = false;
            _replacingInId = null;
            StopSwapSway();   // 先还原格子角度再刷新
            Commit();   // 刷新时点选态已退，SwapSel 标记由 RefreshPrefabPoolSlot 清掉
            // 【2026-11-25 定稿】气泡锚点按存档真源里新人的实际位置取并校验格上名字；
            // 不再用玩家点选格位（那是被换下的人，气泡会贴错人）。
            PlayDeployBubble(inId, line);
        }
        else
        {
            Debug.LogError("[MercDrawPoolUI] 替换失败：换上=" + _replacingInId + " 换下=" + outId);
        }
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】上阵台词从 toast 改用战斗剧情气泡（打字机），贴在刚上阵的队列格上方。
    /// 队列弹窗是 TownPopup(900)，气泡默认 Default/899 会被盖住 → 一次性抬到 TownPopup+40，HideNow 播完还原。
    /// 锚点必须在 Commit() 之后取：按存档真源定位新人所在的队列格。
    /// </summary>
    void PlayDeployBubble(string hireId, string line)
    {
        if (string.IsNullOrEmpty(line))
        {
            Debug.LogError("[MercDrawPoolUI] 上阵气泡台词为空，hireId=" + hireId);
            return;
        }
        // 【2026-11-24 主人报「上阵气泡跑到底部」】锚点从整个 Slot（含名字条的大格子容器）
        // 精确到 Iconmask（可见头像框）顶边——Slot 含边框/内边距/名字牌，用 Slot 顶边气泡会飘太高。
        // 【2026-11-25 复核修正】原取 Iconmask/Icon：那是被 mask 裁掉的整张大图（1171×1345），
        // 其 corners 上沿在可见头顶上方约 54 设计像素＝假头顶，气泡顶屏；改用可见框顶边。
        // 【2026-11-25】Commit() 的 Refresh 与气泡同帧：UGUI 矩形可能还停在上一帧（那格站着旧人），
        // 立刻 GetWorldCorners 会把气泡贴到旧人立绘上。延一帧等布局落定再取锚点。
        StartCoroutine(CoDeployBubble(hireId, line));
    }

    /// <summary>延一帧取锚点；只认上阵队列里显示新人的那一格，找不到报错放弃。</summary>
    System.Collections.IEnumerator CoDeployBubble(string hireId, string line)
    {
        yield return null;
        if (!IsOpen) yield break;
        // 【2026-11-25 主人定稿】气泡只贴上阵队列里「新上阵那一格」的头像：
        // 按新人真名在 _poolSlots 里找（不认玩家点选的格位，也不依赖 _picked 与存档索引同步）。
        string expectName = null;
        if (MercRosterDefs.TryGetByHireId(hireId, out var def)) expectName = def.Name;
        if (string.IsNullOrEmpty(expectName))
        {
            Debug.LogError("[MercDrawPoolUI] 上阵气泡取不到新人真名：hireId=" + hireId);
            yield break;
        }
        GameObject slot = null;
        for (int i = 0; i < _poolSlots.Count; i++)
        {
            var s = _poolSlots[i];
            if (s == null) continue;
            var t = s.transform.Find("namebg/Name")?.GetComponent<Text>();
            if (t != null && t.text == expectName) { slot = s; break; }
        }
        if (slot == null)
        {
            Debug.LogError("[MercDrawPoolUI] 上阵气泡找不到新人所在队列格：hireId=" + hireId
                + " 真名=" + expectName + " slots=" + _poolSlots.Count);
            yield break;
        }
        Transform anchor = slot.transform.Find("Iconmask");
        if (anchor == null) anchor = slot.transform;
        var talk = BattleHeadTalkUI.Ensure();
        talk.SetSortOrderBoostOnce(GameConfig.UiSort.TownPopup + 40);
        talk.PlayLineAt(anchor, line);
    }

    /// <summary>
    /// 点选态标记：队列已上阵格子盖黄底提示（raycast 不拦点击，点格即换）；不写「换下」文字（2026-11-23 主人要求）；
    /// 选择期间收掉红「−」，防误触出队触发自动补位打乱替换。
    /// </summary>
    void ApplySwapSelectMarks()
    {
        var data = SaveSystem.Instance?.Data;
        int slots = data != null ? data.DrawPoolSlots : SaveData.DrawPoolDefaultSlots;
        var ordered = _picked;
        for (int i = 0; i < _poolSlots.Count; i++)
        {
            if (_poolSlots[i] == null) continue;
            var tr = _poolSlots[i].transform;
            var qx = tr.Find("quxiao");
            if (qx != null) qx.gameObject.SetActive(false);
            if (i >= slots || i >= ordered.Count) continue;
            var mark = NewImage(tr, "SwapSel", new Color(1f, 0.80f, 0.25f, 0.45f));
            Stretch(mark.rectTransform);
            mark.transform.SetAsLastSibling();   // 压在立绘最上层
        }
    }

    /// <summary>退点选态：停晃动、清状态并 Refresh 还原常规态（非点选态调用直接返回）。</summary>
    void ExitSwapSelecting()
    {
        if (!_swapSelecting) return;
        _swapSelecting = false;
        _replacingInId = null;
        StopSwapSway();
        Refresh();
    }

    // ---- 点选态晃动动画（绕中心左右旋转，主人 2026-10-18 拍板：不要位移）----

    /// <summary>开始晃队列已上阵格子；重复调用先还原再重采基准角度（切换替换目标时会带着偏转二次进入）。
    /// 2026-10-18 主人拍板：每张卡独立晃（各自相位），不再整排同摆；绕各自中心左右旋转、不位移。</summary>
    void StartSwapSway()
    {
        StopSwapSway();
        var data = SaveSystem.Instance?.Data;
        int slots = data != null ? data.DrawPoolSlots : SaveData.DrawPoolDefaultSlots;
        var ordered = _picked;
        var targets = new List<GameObject>();
        for (int i = 0; i < _poolSlots.Count && i < slots && i < ordered.Count; i++)
        {
            var go = _poolSlots[i];
            if (go == null) continue;
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) continue;
            _swapSwayBase[go] = rt.localEulerAngles.z;   // 基准 = 格子自身旋转 Z（预制体摆的角度）
            _swapSwayPhase[go] = i * 1.7f + 0.6f;      // 每卡错开相位（不整除 2π，避免肉眼同步）
            targets.Add(go);
        }
        if (targets.Count == 0) return;
        _swapSwayCo = StartCoroutine(CoSwapSway(targets));
    }

    /// <summary>停晃动并把格子旋转还原到基准（幂等：没在晃时调用只清缓存）。</summary>
    void StopSwapSway()
    {
        if (_swapSwayCo != null)
        {
            StopCoroutine(_swapSwayCo);
            _swapSwayCo = null;
        }
        foreach (var kv in _swapSwayBase)
        {
            if (kv.Key == null) continue;
            var rt = kv.Key.GetComponent<RectTransform>();
            if (rt != null) rt.localRotation = Quaternion.Euler(0f, 0f, kv.Value);
        }
        _swapSwayBase.Clear();
        _swapSwayPhase.Clear();
    }

    /// <summary>左右旋转协程：每格绕自身中心正弦摆旋转 Z（不位移），相位独立（2026-10-18 主人拍板）；
    /// 仅在点选态运行；用 unscaled 时间防 timescale 异常卡死。</summary>
    System.Collections.IEnumerator CoSwapSway(List<GameObject> targets)
    {
        float t = 0f;
        while (_swapSelecting)
        {
            t += Time.unscaledDeltaTime * SwapSwaySpeed;
            for (int i = 0; i < targets.Count; i++)
            {
                var go = targets[i];
                if (go == null || !_swapSwayBase.TryGetValue(go, out var baseZ)) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null) continue;
                float phase = _swapSwayPhase.TryGetValue(go, out float ph) ? ph : 0f;
                rt.localRotation = Quaternion.Euler(0f, 0f, baseZ + Mathf.Sin(t + phase) * SwapSwayAmpDeg);
            }
            yield return null;
        }
    }

    // 【2026-10-23 主人拍板】RefreshReplacePanel / LayoutReplace / _replaceCards 已删除：
    // 替换弹窗早在 2026-10-17 二次拍板废弃（改直接点队列格子），这两个方法零调用。
    // 节点字段 _replacePanel/_replaceContent/_replaceTitle/_replacingInId 仍在用（点选态与节点绑定），保留。

    /// <summary>
}
