using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 冒险界面 partial —— 主线宝箱节点：当前关「头像指示」标记（纯位移拆出，无逻辑改动）
public partial class AdventureUI
{
    // ────────────────────────────────────────────────────
    // 当前关标识（2026-11-01 主人拍板改版）：
    // 行为（主人原话「不管玩家滑动岛到哪 头像在右边显示 箭头指向需要打的当前关卡」；
    // 2026-11-01 晚主人追加「头像放大30% 放到左边 箭头应该指向1-1 现在直直的冲下」）：
    // ① 头像钉在滑动列表视口左侧垂直居中，不随滚动/槽位移动；
    // ② 箭头绕头像中心自由旋转瞄准当前关槽位（不再只上下翻转），尖始终指向该打的关；
    //    箭头图左右不对称（长翅扫左侧），槽位在头像右侧时水平镜像让长翅扫向岛链（2026-11-01 主人）；
    // ③ 跨章后该难度没有可打的关（灰锁章）→ 只有头像没有箭头；
    // ④ 点头像 = 一键滚回该打的关。
    // 节点来源：prefab 根下有「头像指示」→ 以预制体为准；没有 → 代码生成（图走 Adventure 新路径）。
    // ────────────────────────────────────────────────────

    RectTransform _stageMarker;
    RectTransform _stageMarkerArrow;
    RectTransform _stageMarkerArrowRot;   // 「旋转」容器（箭头方向翻转用）
    int _markerCurrentSlot = -1;

    // 【2026-11-01 主人拍板改版】头像/箭头换主人新放的图（Resources/UI/Art/Adventure/）；
    // prefab 里没有「头像指示」节点 → 缺节点时代码生成，样式常量集中在这组，主人要调尺寸只改这里。
    const string MarkerAvatarSpritePath = "UI/Art/Adventure/头像指引";
    const string MarkerArrowSpritePath = "UI/Art/Adventure/指引";
    const float MarkerAvatarW = 143f;     // 头像显示宽（原图 150×169 等比；2026-11-01 主人：放大 30%，110×124 → 143×161）
    const float MarkerAvatarH = 161f;
    const float MarkerArrowW = 55f;       // 箭头原尺寸 55×64
    const float MarkerArrowH = 64f;
    const float MarkerSideMargin = 56f;   // 头像中心距视口左缘（2026-11-01 主人：挪到左边）

    /// <summary>
    /// 绑定/生成当前关标识节点：prefab 里主人摆了「头像指示」→ 以预制体为准只绑不改样式；
    /// 没有 → 代码生成（2026-11-01 主人拍板：头像钉左边、箭头指当前关，图走 Adventure 新路径）。
    /// </summary>
    void EnsureStageMarkerNode()
    {
        if (_stageMarker != null) return;
        var root = transform.Find(StageMarkerNodeName);
        if (root != null)
        {
            // prefab 路线：真源 = 主人预制体节点（尺寸/摆位全不碰）
            _stageMarker = (RectTransform)root;
            _stageMarkerArrow = FindChildRecursive(_stageMarker, StageMarkerArrowNodeName);
            _stageMarkerArrowRot = _stageMarkerArrow != null ? _stageMarkerArrow.parent as RectTransform : null;
            var avatar = FindChildRecursive(_stageMarker, StageMarkerAvatarNodeName);
            if (avatar != null)
            {
                var btn = avatar.GetComponent<Button>();
                if (btn == null) btn = avatar.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(OnClickStageMarker);
            }
            else
            {
                Debug.LogError($"[AdventureUI] 「{StageMarkerNodeName}」下找不到「{StageMarkerAvatarNodeName}」子节点，点击回位无效（缺真值不兜底）");
            }
            // prefab sprite 空 → 补路径图（prefab 里主人重拖过活引用则以 prefab 为准）
            var avatarImg = avatar != null ? avatar.GetComponent<Image>() : null;
            if (avatarImg != null && avatarImg.sprite == null)
                avatarImg.sprite = LoadMarkerSprite(MarkerAvatarSpritePath, "头像");
            if (_stageMarkerArrow != null)
            {
                var arrowImg = _stageMarkerArrow.GetComponent<Image>();
                if (arrowImg != null && arrowImg.sprite == null)
                    arrowImg.sprite = LoadMarkerSprite(MarkerArrowSpritePath, "箭头");
            }
        }
        else
        {
            _stageMarker = BuildStageMarkerNode();
            if (_stageMarker == null) return;   // Build 内部已 LogError
        }
        // 挪进滑动列表视口（视口先于本方法建好，见 EnsureChestNodes → EnsureChestScrollWrap）；
        // 不进内容节点 → 不随内容滚动，位置每帧由贴位全量接管
        if (_chestScroll != null && _chestScroll.viewport != null && _stageMarker.parent != _chestScroll.viewport)
            _stageMarker.SetParent(_chestScroll.viewport, false);
        // 贴位数学按「视口中心锚点 (0.5,0.5)」写 anchoredPosition（prefab 节点锚点非中心时统一坐标系，不改视觉）
        if (_stageMarker.anchorMin != new Vector2(0.5f, 0.5f) || _stageMarker.anchorMax != new Vector2(0.5f, 0.5f))
        {
            Debug.LogWarning($"[AdventureUI] 「{StageMarkerNodeName}」预制体锚点({_stageMarker.anchorMin.x:0.##},{_stageMarker.anchorMin.y:0.##})非中心，已统一为(0.5,0.5)（贴位坐标系需要，不改视觉）");
            _stageMarker.anchorMin = new Vector2(0.5f, 0.5f);
            _stageMarker.anchorMax = new Vector2(0.5f, 0.5f);
        }
        // 【2026-11-01 主人「头像再整体x轴-1就行」】整个标识（头像立绘+箭头）水平镜像；
        // 箭头瞄准角在 UpdateStageMarkerFollow 里按镜像坐标系补偿（atan2(-dx,-dy)）
        if (_stageMarker.localScale.x > 0f)
            _stageMarker.localScale = new Vector3(-1f, 1f, 1f);
    }

    /// <summary>
    /// 代码生成标识节点（prefab 缺「头像指示」时）：头像（新图「头像指引」，点击一键回当前关）
    /// +「旋转」容器里的「箭头」（新图「指引」，尖朝下为基准态；容器每帧旋转瞄准当前关槽位）。
    /// </summary>
    RectTransform BuildStageMarkerNode()
    {
        var avatarSpr = LoadMarkerSprite(MarkerAvatarSpritePath, "头像");
        var arrowSpr = LoadMarkerSprite(MarkerArrowSpritePath, "箭头");
        if (avatarSpr == null || arrowSpr == null)
        {
            Debug.LogError("[AdventureUI] 头像/箭头贴图路径加载失败，当前关标识不生成（缺真值不兜底）");
            return null;
        }
        var center = new Vector2(0.5f, 0.5f);
        var root = new GameObject(StageMarkerNodeName, typeof(RectTransform));
        var rt = (RectTransform)root.transform;
        rt.anchorMin = center; rt.anchorMax = center; rt.pivot = center;

        var avatarGo = new GameObject(StageMarkerAvatarNodeName, typeof(RectTransform), typeof(Image), typeof(Button));
        var avatarRt = (RectTransform)avatarGo.transform;
        avatarRt.SetParent(rt, false);
        avatarRt.anchorMin = center; avatarRt.anchorMax = center; avatarRt.pivot = center;
        avatarRt.sizeDelta = new Vector2(MarkerAvatarW, MarkerAvatarH);
        avatarRt.anchoredPosition = Vector2.zero;
        var avatarImg = avatarGo.GetComponent<Image>();
        avatarImg.sprite = avatarSpr;
        avatarImg.preserveAspect = true;
        var btn = avatarGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnClickStageMarker);

        var rotGo = new GameObject("旋转", typeof(RectTransform));
        var rotRt = (RectTransform)rotGo.transform;
        rotRt.SetParent(rt, false);
        rotRt.anchorMin = center; rotRt.anchorMax = center; rotRt.pivot = center;
        rotRt.sizeDelta = new Vector2(MarkerAvatarW, MarkerAvatarH);
        rotRt.anchoredPosition = Vector2.zero;

        var arrowGo = new GameObject(StageMarkerArrowNodeName, typeof(RectTransform), typeof(Image));
        var arrowRt = (RectTransform)arrowGo.transform;
        arrowRt.SetParent(rotRt, false);
        arrowRt.anchorMin = center; arrowRt.anchorMax = center; arrowRt.pivot = center;
        arrowRt.sizeDelta = new Vector2(MarkerArrowW, MarkerArrowH);
        arrowRt.anchoredPosition = new Vector2(0f, -(MarkerAvatarH * 0.5f + StageMarkerGap + MarkerArrowH * 0.5f));
        var arrowImg = arrowGo.GetComponent<Image>();
        arrowImg.sprite = arrowSpr;
        arrowImg.preserveAspect = true;
        arrowImg.raycastTarget = false;

        _stageMarkerArrow = arrowRt;
        _stageMarkerArrowRot = rotRt;
        return rt;
    }

    /// <summary>标记图路径加载（复用 LoadChestSprite 缓存）；失败 Warning 不静默。</summary>
    Sprite LoadMarkerSprite(string path, string label)
    {
        var sp = LoadChestSprite(path);
        if (sp == null)
            Debug.LogWarning($"[AdventureUI] 路径加载「{label}」图失败：Resources/{path}（查文件是否存在且导入类型为 Sprite）");
        return sp;
    }

    /// <summary>点击头像 = 一键回到该打的关卡（滑动列表滚回当前关；灰锁章同样生效）。</summary>
    void OnClickStageMarker()
    {
        ScrollChestToCurrent(_markerCurrentSlot);
    }

    /// <summary>
    /// 刷新标识状态（RefreshChestNodes 调）：记录当前关槽位、灰锁章只隐箭头；
    /// 位置由 <see cref="UpdateStageMarkerFollow"/> 每帧贴。
    /// </summary>
    void UpdateStageMarker(int slotIdx, bool chapterDiffLocked)
    {
        EnsureStageMarkerNode();
        if (_stageMarker == null) return;
        // 绑定时视口可能尚未建好（EnsureStageMarkerNode 只绑一次），每次刷新补挂一次
        if (_chestScroll != null && _chestScroll.viewport != null && _stageMarker.parent != _chestScroll.viewport)
            _stageMarker.SetParent(_chestScroll.viewport, false);
        _markerCurrentSlot = slotIdx;
        bool hasSlot = slotIdx >= 0 && slotIdx < _slotNodes.Count && _slotNodes[slotIdx] != null;
        // 灰锁章（跨章后该难度没有可打的关）：只有头像没有箭头
        if (_stageMarkerArrow != null && _stageMarkerArrow.gameObject.activeSelf == chapterDiffLocked)
            _stageMarkerArrow.gameObject.SetActive(!chapterDiffLocked);
        if (_stageMarker.gameObject.activeSelf != hasSlot)
            _stageMarker.gameObject.SetActive(hasSlot);
        if (hasSlot)
            _stageMarker.SetAsLastSibling();
    }

    /// <summary>
    /// 标识每帧贴位（Update 调，槽位位置写入之后）：
    /// 【2026-11-01 主人拍板改版】头像钉在视口左侧垂直居中（不管滑到哪都不动）；
    /// 箭头绕头像中心旋转，尖始终指向当前关槽位。
    /// </summary>
    void UpdateStageMarkerFollow()
    {
        if (_stageMarker == null || !_stageMarker.gameObject.activeSelf || _chestScroll == null) return;
        var viewport = _chestScroll.viewport;
        // 【2026-11-02】裂隙页会把这颗标识「借」过去挂到 无限/关卡 下（AdventureUI.RiftMarker.cs）：
        // 父节点不是本页滑动视口 → 说明当前归裂隙页管，主线不要抢位置。
        if (viewport != null && _stageMarker.parent != viewport) return;
        var slotRt = _markerCurrentSlot >= 0 && _markerCurrentSlot < _slotNodes.Count
            ? _slotNodes[_markerCurrentSlot] : null;
        if (viewport == null || slotRt == null || !slotRt.gameObject.activeInHierarchy)
        {
            if (_stageMarker.gameObject.activeSelf) _stageMarker.gameObject.SetActive(false);
            return;
        }
        // 槽位世界坐标 → 视口本地坐标：直接用 InverseTransformPoint（含父链缩放），
        // 不再走 ScreenPointToLocalPointInRectangle——那个要的是「屏幕像素点」，
        // 旧代码把 UI 世界坐标当屏幕点喂（UI 已全摄像机模式，铁律 4.6），换算结果是畸变的
        var slotLocal = (Vector2)viewport.transform.InverseTransformPoint(slotRt.position);
        // localPoint 以 viewport.pivot 为原点 → 换到中心系（箭头方向判定按同一坐标系）
        slotLocal += new Vector2((0.5f - viewport.pivot.x) * viewport.rect.width,
                                 (0.5f - viewport.pivot.y) * viewport.rect.height);
        // 头像钉左边：贴视口左缘往里 MarkerSideMargin，y 恒居中（2026-11-01 主人：挪到左边）
        float x = -(viewport.rect.width * 0.5f - MarkerSideMargin);
        var pos = _stageMarker.anchoredPosition;
        if (Mathf.Abs(pos.x - x) > 0.5f || Mathf.Abs(pos.y) > 0.5f)
            _stageMarker.anchoredPosition = new Vector2(x, 0f);
        if (_stageMarkerArrowRot != null)
        {
            // 箭头瞄准当前关（2026-11-01 主人「箭头应该指向1-1 现在直直的冲下」）。
            // 【2026-11-01 主人「头像再整体x轴-1就行」】整个标识根节点 localScale.x=-1 水平镜像
            // （头像立绘朝向 + 箭头长翅一起翻）；镜像后子节点旋转视觉上是反角，
            // 瞄准角要按镜像后的向量算：z = atan2(-dx, -dy)，尖才仍指向槽位。
            float dx = slotLocal.x - x;
            float dy = slotLocal.y;
            if (dx * dx + dy * dy > 1f)   // 槽位与头像几乎重合时不转（避免无意义抖动）
            {
                float z = Mathf.Atan2(-dx, -dy) * Mathf.Rad2Deg;
                float cur = _stageMarkerArrowRot.localEulerAngles.z;
                if (Mathf.Abs(Mathf.DeltaAngle(cur, z)) > 0.5f)
                    _stageMarkerArrowRot.localEulerAngles = new Vector3(0f, 0f, z);
#if UNITY_EDITOR
                if (Time.frameCount % 60 == 0)   // 【临时诊断】滚动跟手性验证，验完删
                    Debug.Log($"[标识DBG] slotLocal=({slotLocal.x:0.0},{slotLocal.y:0.0}) z={z:0.0}° applied={cur:0.0}° scale.x={_stageMarker.localScale.x}");
#endif
            }
        }
    }

    /// <summary>递归找子节点（按名字，主人层级顺序不依赖）。</summary>
    static RectTransform FindChildRecursive(Transform root, string name)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            var c = root.GetChild(i);
            if (c.name == name) return (RectTransform)c;
            var r = FindChildRecursive(c, name);
            if (r != null) return r;
        }
        return null;
    }
}
