using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 职业三选一 —— 白模搭建与节点工具（纯位移拆出，无逻辑改动）
public partial class PlayerJobSelectUI
{
    void BuildRuntimeWhitebox(bool isPrefabBuild)
    {
        EnsureCanvas();

        Transform host = transform;
        // 预制体根即 PlayerJobSelect；运行时补 Root 亦可直接挂 Dim/Panel
        var dim = CreateUi("Dim", host, typeof(Image));
        Stretch(dim.GetComponent<RectTransform>());
        dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
        dim.GetComponent<Image>().raycastTarget = true;

        var panel = CreateUi("Panel", host, typeof(Image));
        var prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(680f, 980f);
        panel.GetComponent<Image>().color = new Color(0.78f, 0.68f, 0.48f, 0.98f);

        var title = CreateText(panel.transform, "Title", "选择职业", 36, TextAnchor.MiddleCenter);
        AnchorTop(title.rectTransform, -28f, 600f, 44f);
        title.color = new Color(0.35f, 0.22f, 0.08f);

        var hint = CreateText(panel.transform, "Hint",
            HintText, HintFontSize, TextAnchor.MiddleCenter);
        AnchorTop(hint.rectTransform, -78f, 600f, 48f);
        hint.color = new Color(0.35f, 0.28f, 0.18f);
        hint.horizontalOverflow = HorizontalWrapMode.Wrap;

        var cardRow = CreateUi("CardRow", panel.transform, typeof(RectTransform)).transform;
        var rowRt = cardRow.GetComponent<RectTransform>();
        rowRt.anchorMin = rowRt.anchorMax = new Vector2(0.5f, 0.5f);
        rowRt.sizeDelta = new Vector2(640f, 520f);
        rowRt.anchoredPosition = new Vector2(0f, 40f);

        float cardW = 196f;
        float gap = 14f;
        float startX = -((cardW + gap));
        for (int i = 0; i < 3; i++)
        {
            var card = CreateUi("JobCard" + i, cardRow, typeof(Image), typeof(Button));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(cardW, 500f);
            crt.anchoredPosition = new Vector2(startX + i * (cardW + gap), 0f);
            card.GetComponent<Image>().color = new Color(0.92f, 0.86f, 0.72f, 1f);

            var frame = CreateUi("Frame", card.transform, typeof(Image));
            Stretch(frame.GetComponent<RectTransform>());
            frame.GetComponent<Image>().color = new Color(0.45f, 0.32f, 0.18f, 0.35f);
            frame.GetComponent<Image>().raycastTarget = false;

            var icon = CreateUi("Icon", card.transform, typeof(Image));
            var irt = icon.GetComponent<RectTransform>();
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 1f);
            irt.pivot = new Vector2(0.5f, 1f);
            irt.sizeDelta = new Vector2(140f, 140f);
            irt.anchoredPosition = new Vector2(0f, -24f);
            icon.GetComponent<Image>().color = new Color(0.55f, 0.5f, 0.42f, 1f);
            icon.GetComponent<Image>().raycastTarget = false;

            var name = CreateText(card.transform, "Name", "职业", 24, TextAnchor.MiddleCenter);
            var nrt = name.rectTransform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0.5f, 1f);
            nrt.pivot = new Vector2(0.5f, 1f);
            nrt.sizeDelta = new Vector2(180f, 36f);
            nrt.anchoredPosition = new Vector2(0f, -176f);
            name.color = new Color(0.2f, 0.12f, 0.06f);
            name.fontStyle = FontStyle.Bold;

            var statsRoot = CreateUi("Stats", card.transform, typeof(RectTransform)).transform;
            var srootRt = statsRoot.GetComponent<RectTransform>();
            srootRt.anchorMin = srootRt.anchorMax = new Vector2(0.5f, 1f);
            srootRt.pivot = new Vector2(0.5f, 1f);
            srootRt.sizeDelta = new Vector2(180f, 100f);
            srootRt.anchoredPosition = new Vector2(0f, -220f);
            CreateStatRow(statsRoot, "血量", "血量 中", 0f);
            CreateStatRow(statsRoot, "攻击", "攻击 中", -32f);
            CreateStatRow(statsRoot, "操控", "操控 中", -64f);

            var desc = CreateText(card.transform, "Desc", "描述", 15, TextAnchor.UpperCenter);
            var drt = desc.rectTransform;
            drt.anchorMin = new Vector2(0.05f, 0.12f);
            drt.anchorMax = new Vector2(0.95f, 0.48f);
            drt.offsetMin = Vector2.zero;
            drt.offsetMax = Vector2.zero;
            desc.color = new Color(0.28f, 0.22f, 0.14f);
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;
            desc.verticalOverflow = VerticalWrapMode.Truncate;

            var rating = CreateUi("Rating", card.transform, typeof(RectTransform)).transform;
            var rrt = rating.GetComponent<RectTransform>();
            rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0f);
            rrt.pivot = new Vector2(0.5f, 0f);
            rrt.sizeDelta = new Vector2(160f, 32f);
            rrt.anchoredPosition = new Vector2(0f, 16f);
            for (int s = 1; s <= 3; s++)
            {
                var full = CreateUi("满星" + s, rating, typeof(Image));
                var frt = full.GetComponent<RectTransform>();
                frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0.5f);
                frt.sizeDelta = new Vector2(28f, 28f);
                frt.anchoredPosition = new Vector2((s - 2) * 34f, 0f);
                full.GetComponent<Image>().color = new Color(0.95f, 0.75f, 0.2f, 1f);
                var empty = CreateUi("空星", full.transform, typeof(Image));
                Stretch(empty.GetComponent<RectTransform>());
                empty.GetComponent<Image>().color = new Color(0.45f, 0.4f, 0.35f, 0.85f);
            }
        }

        var refreshGo = CreateUi("RefreshBtn", panel.transform, typeof(Image), typeof(Button));
        var refrt = refreshGo.GetComponent<RectTransform>();
        refrt.anchorMin = refrt.anchorMax = new Vector2(0.5f, 0f);
        refrt.pivot = new Vector2(0.5f, 0f);
        refrt.sizeDelta = new Vector2(180f, 52f);
        refrt.anchoredPosition = new Vector2(-150f, 40f);
        refreshGo.GetComponent<Image>().color = new Color(0.4f, 0.32f, 0.5f, 1f);
        var refreshLabel = CreateText(refreshGo.transform, "Label", "刷新 (1)", 22, TextAnchor.MiddleCenter);
        Stretch(refreshLabel.rectTransform);

        var enterGo = CreateUi("EnterRiftBtn", panel.transform, typeof(Image), typeof(Button));
        var ert = enterGo.GetComponent<RectTransform>();
        ert.anchorMin = ert.anchorMax = new Vector2(0.5f, 0f);
        ert.pivot = new Vector2(0.5f, 0f);
        ert.sizeDelta = new Vector2(280f, 72f);
        ert.anchoredPosition = new Vector2(110f, 36f);
        enterGo.GetComponent<Image>().color = new Color(0.45f, 0.22f, 0.55f, 1f);
        var enterLabel = CreateText(enterGo.transform, "Label", "进入裂隙", 28, TextAnchor.MiddleCenter);
        Stretch(enterLabel.rectTransform);
        enterLabel.fontStyle = FontStyle.Bold;

        if (isPrefabBuild)
            _built = true;
        _ = isPrefabBuild;
    }
    static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }

    static Text FindText(Transform root, string name)
    {
        var t = FindDeep(root, name);
        return t != null ? t.GetComponent<Text>() : null;
    }

    static Image FindImage(Transform root, string name)
    {
        var t = FindDeep(root, name);
        return t != null ? t.GetComponent<Image>() : null;
    }

    static GameObject CreateUi(string name, Transform parent, params Type[] comps)
    {
        var go = new GameObject(name, comps);
        go.transform.SetParent(parent, false);
        return go;
    }

    static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = CreateUi(name, parent, typeof(Text));
        var t = go.GetComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.font = GameFonts.GetChinese();
        return t;
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }

    static void AnchorTop(RectTransform rt, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(0f, y);
    }
}
