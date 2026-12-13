using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险页 Newstage 未解锁章节的「锁定表现」（2026-12-03 主人：未解锁要灰、带锁图标、点了提示未开放）。
/// <para>只做一件事：给每条章节条补一个锁图标节点（运行时建，prefab 不改），按解锁状态显隐。
/// 压灰与点击提示仍归 AdventureUI.NewStage.cs（颜色在那边算、toast 在那边弹），不在这里重复一套判断。</para>
/// <para>锁图标用项目现成的 Resources/UI/Common/锁.png（BossTargetMark / 天赋页同款），不新增美术。</para>
/// <para>节点挂在章节条自身下，所以跟着列表一起滚动、一起被视口裁剪、一起跟着整块缩放变大小。</para>
/// </summary>
public partial class AdventureUI
{
    const string NewStageLockIconPath = "UI/Common/锁";
    const string NewStageLockNodeName = "LockIcon";
    /// <summary>锁图标显示高度（章节条 90 高的约六成；原图 36×55，preserveAspect 不拉伸）。</summary>
    const float NewStageLockHeight = 58f;
    /// <summary>锁图标离章节条右缘的距离，避开图片最右侧的边饰。</summary>
    const float NewStageLockRightPad = 20f;

    Sprite _newStageLockSprite;

    /// <summary>按解锁状态显隐某条章节的锁（幂等；解锁的条不建锁也照样能用）。</summary>
    void ApplyNewStageLock(Image row, bool locked)
    {
        if (row == null) return;
        var icon = EnsureNewStageLockIcon(row.transform);
        if (icon == null) return;
        if (icon.gameObject.activeSelf != locked) icon.gameObject.SetActive(locked);
    }

    /// <summary>章节条下取/建锁图标节点；已有就复用，不重复建。</summary>
    Image EnsureNewStageLockIcon(Transform row)
    {
        var existing = row.Find(NewStageLockNodeName) as RectTransform;
        if (existing != null) return existing.GetComponent<Image>();

        if (_newStageLockSprite == null)
        {
            _newStageLockSprite = Resources.Load<Sprite>(NewStageLockIconPath);
            if (_newStageLockSprite == null)
                Debug.LogError("[AdventureUI] 锁图标缺失：" + NewStageLockIconPath);
        }
        if (_newStageLockSprite == null) return null;

        var go = new GameObject(NewStageLockNodeName, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(row, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);   // 贴章节条右缘、垂直居中
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-NewStageLockRightPad, 0f);
        rt.sizeDelta = new Vector2(
            NewStageLockHeight * _newStageLockSprite.rect.width / _newStageLockSprite.rect.height,
            NewStageLockHeight);

        var img = go.AddComponent<Image>();
        img.sprite = _newStageLockSprite;
        img.preserveAspect = true;
        img.raycastTarget = false;    // 点在锁上也算点这条章节（Button 挂在章节条上）
        img.color = new Color(1f, 1f, 1f, 0.95f);
        return img;
    }
}
