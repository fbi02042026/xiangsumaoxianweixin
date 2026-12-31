using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】点击史莱姆王：不能压扁，头顶弹出随机台词气泡（几秒后自动消失，再点换一句）。
/// 气泡复用项目现成米色对话气泡图，跟随史莱姆王走动。
/// </summary>
public partial class SlimeFarmDrawUI
{
    static readonly string[] KingLines =
    {
        "吾乃农场王者是也，嘎咪！",
        "吾降临尔的农场，并赐福于你，嘎咪！",
        "小小史莱姆，还不快给本王让路，嘎咪！",
        "想压扁本王？你还差得远呢，嘎咪！",
        "再抽十连，本王赐你史诗，嘎咪！",
        "这整片农场，都是本王的领地，嘎咪！",
        "哼，凡人，你打扰本王晒太阳了，嘎咪！",
    };

    const string KingBubbleSprite = "UI/Art/Common/像素风空白对话框指针";
    const float KingBubbleShowTime = 2.8f;

    int _kingLineIndex = -1;
    float _kingNextClickTime;
    GameObject _kingBubble;
    RectTransform _kingBubbleRt;
    Coroutine _kingBubbleCo;

    void OnKingClicked(SlimeView v)
    {
        if (v == null || v.Taken || v.Rt == null) return;
        if (_kingBubble != null) return;   // 气泡还在时不重复触发
        float now = Time.unscaledTime;
        if (now < _kingNextClickTime) return;
        _kingNextClickTime = now + TownDrawDefs.KingSpeakCooldown;
        if (Random.value > TownDrawDefs.KingSpeakChance) return;   // 有几率才开口，不是每次都说话

        int idx;
        do { idx = Random.Range(0, KingLines.Length); }
        while (KingLines.Length > 1 && idx == _kingLineIndex);
        _kingLineIndex = idx;
        ShowKingBubble(v.Pos, KingLines[idx]);
        if (Random.value < TownDrawDefs.KingBlessChance) GrantKingBless();
    }

    void ShowKingBubble(Vector2 kingPos, string line)
    {
        HideKingBubble();
        if (_field == null) return;

        var go = new GameObject("KingBubble", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_field, false);
        _kingBubble = go;
        var rt = (RectTransform)go.transform;
        _kingBubbleRt = rt;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(320f, 154f);
        rt.anchoredPosition = kingPos + new Vector2(0f, 150f);

        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(KingBubbleSprite);
        if (sp == null)
            Debug.LogError("[SlimeFarm] 史莱姆王对话气泡缺失：Resources/" + KingBubbleSprite + "（不造图）");
        else
            img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = false;

        var txt = MakeText(go.transform, "Line", line, 22, TextAnchor.MiddleCenter,
            new Vector2(0f, 18f), new Vector2(260f, 92f));
        txt.color = RarityPalette.ParchmentTitle;
        txt.fontStyle = FontStyle.Bold;
        txt.lineSpacing = 1.25f;
        var ol = txt.GetComponent<Outline>();
        if (ol != null) ol.enabled = false;
        var sh = txt.GetComponent<Shadow>();
        if (sh != null) sh.enabled = false;

        _kingBubbleCo = StartCoroutine(CoHideKingBubble(KingBubbleShowTime));
    }

    IEnumerator CoHideKingBubble(float wait)
    {
        float t = 0f;
        while (t < wait)
        {
            if (_kingBubble == null) yield break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        HideKingBubble();
    }

    void FollowKingBubble(Vector2 kingPos)
    {
        if (_kingBubbleRt != null) _kingBubbleRt.anchoredPosition = kingPos + new Vector2(0f, 150f);
    }

    void HideKingBubble()
    {
        if (_kingBubbleCo != null) { StopCoroutine(_kingBubbleCo); _kingBubbleCo = null; }
        if (_kingBubble != null) { Destroy(_kingBubble); _kingBubble = null; }
        _kingBubbleRt = null;
    }
}
