using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗头像栏 · 好感飘字（2027-01-01）：佣兵战场阵亡扣好感时，在对应头像槽上飘「桃心 -X」。
/// 与经验飘字（BattleUI.CharacterBar 的 PlayMercExpGainEffect）同款：运行时建节点、用完即毁、不动预制体。
/// 桃心图 = 好感界面同款粉色实心爱心（UI/Art/Tavern/好感度/_0002_图层-6，按路径加载）。
/// </summary>
public partial class BattleUI
{
    /// <summary>桃心图路径（好感界面角标同款图，按路径加载）。</summary>
    const string FavorLossHeartSpritePath = "UI/Art/Tavern/好感度/_0002_图层-6";

    /// <summary>飘字配色：桃红，与爱心同色系。</summary>
    static readonly Color FavorLossTextColor = new Color(1f, 0.38f, 0.45f, 1f);

    static Sprite _favorLossHeartSprite;
    static bool _favorLossHeartTried;

    static Sprite LoadFavorLossHeartSprite()
    {
        if (_favorLossHeartTried) return _favorLossHeartSprite;
        _favorLossHeartTried = true;
        _favorLossHeartSprite = Resources.Load<Sprite>(FavorLossHeartSpritePath);
        if (_favorLossHeartSprite == null)
            Debug.LogError("[BattleUI] 好感飘字桃心图加载失败：" + FavorLossHeartSpritePath);
        return _favorLossHeartSprite;
    }

    /// <summary>佣兵阵亡扣好感：在对应头像槽上飘「桃心 -X」。key = hireId 或 mercId。</summary>
    public void PlayMercFavorLossEffect(string hireIdOrMercId, int loss)
    {
        if (loss <= 0 || string.IsNullOrEmpty(hireIdOrMercId)) return;
        int index = -1;
        if (RunLoadout.IsActive)
        {
            var mercs = RunLoadout.Mercs();
            for (int i = 0; i < (mercs != null ? mercs.Count : 0); i++)
            {
                var e = mercs[i];
                if (e == null) continue;
                if (string.Equals(e.hireId, hireIdOrMercId, System.StringComparison.Ordinal)
                    || string.Equals(e.mercId, hireIdOrMercId, System.StringComparison.Ordinal)
                    || string.Equals(MercRosterDefs.ResolveHireId(e.mercId), hireIdOrMercId, System.StringComparison.Ordinal))
                { index = i; break; }
            }
        }
        if (index < 0 || index >= RunLoadout.MaxRunMercs) return;   // 不在出战名单（局外/竞技场）：不飘，不报错
        var slot = MercSlotAt(index);
        if (slot == null || slot.root == null) return;
        StartCoroutine(CoPlayFavorLossFloat(slot.root.transform, loss));
    }

    static IEnumerator CoPlayFavorLossFloat(Transform slotRoot, int loss)
    {
        if (slotRoot == null) yield break;
        var heart = LoadFavorLossHeartSprite();
        if (heart == null) yield break;

        // 同槽重复飘：先清掉上一条残影
        var old = slotRoot.Find("MercFavorLossFloat");
        if (old != null) Destroy(old.gameObject);

        var go = new GameObject("MercFavorLossFloat", typeof(RectTransform));
        go.transform.SetParent(slotRoot, false);
        go.transform.SetAsLastSibling();
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(96f, 30f);
        rt.anchoredPosition = new Vector2(0f, 8f);

        // 桃心（左）
        var iconGo = new GameObject("Heart", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(go.transform, false);
        var iconRt = (RectTransform)iconGo.transform;
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(26f, 24f);
        iconRt.anchoredPosition = new Vector2(-30f, 0f);
        var heartImg = iconGo.GetComponent<Image>();
        heartImg.sprite = heart;
        heartImg.raycastTarget = false;

        // "-X"（右）
        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var textRt = (RectTransform)textGo.transform;
        textRt.anchorMin = textRt.anchorMax = new Vector2(0.5f, 0.5f);
        textRt.pivot = new Vector2(0.5f, 0.5f);
        textRt.sizeDelta = new Vector2(60f, 30f);
        textRt.anchoredPosition = new Vector2(14f, 0f);
        var text = textGo.GetComponent<Text>();
        text.font = GameFonts.GetNumber();
        text.fontSize = 24;
        text.fontStyle = FontStyle.Bold;
        text.color = FavorLossTextColor;
        text.alignment = TextAnchor.MiddleCenter;
        text.text = "-" + loss;
        text.raycastTarget = false;

        const float Life = 1.1f;
        const float RiseUp = 30f;
        float baseY = rt.anchoredPosition.y;
        for (float a = 0f; a < Life; a += Time.unscaledDeltaTime)
        {
            if (rt == null || text == null || heartImg == null) yield break;
            float k = Mathf.Clamp01(a / Life);
            rt.anchoredPosition = new Vector2(0f, baseY + RiseUp * k);
            // 每帧显式写色：阵亡头像槽的 ApplyDim 会把槽内 Graphic 压暗，这里覆盖回亮色 + 淡出
            float alpha = 1f - k;
            text.color = new Color(FavorLossTextColor.r, FavorLossTextColor.g, FavorLossTextColor.b, alpha);
            heartImg.color = new Color(1f, 1f, 1f, alpha);
            yield return null;
        }
        if (go != null) Destroy(go);
    }
}
