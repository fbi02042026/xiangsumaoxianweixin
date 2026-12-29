using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GuildHallUI 入口文字/图标描边与左右列对齐（2026-12-29 从 GuildHallUI.cs 纯位移拆出，内容原样未改）。
/// </summary>
public partial class GuildHallUI
{
    /// <summary>
    /// 【2026-12-20 主人「把主界面上的图标的字加上描边」】左右列入口图标下面的名字统一加黑描边。
    /// 运行时补组件、不动预制体排版；已挂 Outline 的不重复加。
    /// </summary>
    void EnsureEntryNameOutlines()
    {
        AddColumnEntryOutlines(transform.Find("LeftBar") as RectTransform);
        AddColumnEntryOutlines(transform.Find("RightBar") as RectTransform);
    }

    /// <summary>
    /// 【2026-12-28 主人「左右两边调好了，name 大小/宽高以预制体效果为准，不要再覆盖」】
    /// false = 不再把左右列入口 Name 强制改成 24 号 / Overflow，字号与溢出以预制体为准（只补黑描边）；
    /// 置 true 恢复 12-20/12-27 的强制字号行为。
    /// </summary>
    const bool EnableEntryNameForceFont = false;

    static void AddColumnEntryOutlines(RectTransform col)
    {
        if (col == null) return;
        for (int i = 0; i < col.childCount; i++)
        {
            var entry = col.GetChild(i);
            // 不跳过隐藏入口：未解锁的解锁后也会显示，描边要提前备好
            if (entry.GetComponent<Button>() == null) continue;
            var nameNode = entry.Find("Name");
            if (nameNode == null) continue;
            var txt = nameNode.GetComponent<Text>();
            if (txt == null) continue;
            // 【2026-12-28 主人「左右两边调好了，name 大小/宽高以预制体效果为准，不要再覆盖」】
            // 不再强制 fontSize=24 / Overflow，字号与溢出方式全以预制体为准；只补黑色描边。
            // 置 EnableEntryNameForceFont=true 恢复 12-20/12-27 的强制 24 号 + Overflow。
            if (EnableEntryNameForceFont)
            {
                if (txt.fontSize != 24) txt.fontSize = 24;
                if (txt.horizontalOverflow != HorizontalWrapMode.Overflow)
                    txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            if (txt.GetComponent<Outline>() != null) continue;
            var ol = txt.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.9f);
            ol.effectDistance = new Vector2(1.2f, -1.2f);
            ol.useGraphicAlpha = true;
        }
    }

    /// <summary>
    /// 【2026-12-27 主人「给主界面的左右两侧的图标加个白色描边」】左右列入口图标统一挂白色外描边材质。
    /// 材质球复用项目自带「Sprite Shaders Ultimate/Standard/Color/Outer Outline」着色器新建的
    /// Resources/Materials/UI_IconWhiteOutline；只改 Icon 的 Image.material，不动 sprite / 颜色 / 排版。
    /// </summary>
    void EnsureEntryIconOutlines()
    {
        var mat = LoadEntryIconOutlineMaterial();
        if (mat == null) return;
        AddColumnEntryIconOutlines(transform.Find("LeftBar") as RectTransform, mat);
        AddColumnEntryIconOutlines(transform.Find("RightBar") as RectTransform, mat);
    }

    static Material _entryIconOutlineMat;
    /// <summary>按源纹理宽度缓存的白描边材质变体（键 = 纹理像素宽），避免每颗图标 new Material。</summary>
    static readonly System.Collections.Generic.Dictionary<int, Material> _entryIconOutlineVariants =
        new System.Collections.Generic.Dictionary<int, Material>();

    /// <summary>基准材质 _OuterOutlineWidth=0.04 是按 100px 源纹理标定的（见 Outer Outline.shader:166-168）。</summary>
    const float EntryIconOutlineBaseTexWidth = 100f;

    static Material LoadEntryIconOutlineMaterial()
    {
        if (_entryIconOutlineMat != null) return _entryIconOutlineMat;
        _entryIconOutlineMat = Resources.Load<Material>("Materials/UI_IconWhiteOutline");
        if (_entryIconOutlineMat == null)
            Debug.LogError("[GuildHall] 左右列图标白描边材质缺失：Resources/Materials/UI_IconWhiteOutline");
        return _entryIconOutlineMat;
    }

    /// <summary>
    /// 着色器 UV 偏移 = _OuterOutlineWidth × (100 / _MainTex_TexelSize.zw)，即描边占图标宽度的比例
    /// = _OuterOutlineWidth × 100 / 纹理宽。因此不同源分辨率的图标共用同一材质时描边粗细必然不一致
    /// （64px 图比 100px 图粗 1.56 倍）。这里按纹理宽等比缩放 _OuterOutlineWidth，
    /// 保证所有左右列入口的描边占图标宽度的比例恒等于基准 0.04；100px 图直接复用基准材质不额外建实例。
    /// </summary>
    static Material OutlineMaterialForIcon(Image img, Material baseMat)
    {
        int texW = img != null && img.sprite != null && img.sprite.texture != null
            ? img.sprite.texture.width : 0;
        if (texW <= 0 || texW == (int)EntryIconOutlineBaseTexWidth) return baseMat;
        Material variant;
        if (_entryIconOutlineVariants.TryGetValue(texW, out variant) && variant != null) return variant;
        float baseWidth = baseMat.GetFloat("_OuterOutlineWidth");
        variant = new Material(baseMat);
        variant.name = baseMat.name + "_W" + texW;
        variant.SetFloat("_OuterOutlineWidth", baseWidth * texW / EntryIconOutlineBaseTexWidth);
        _entryIconOutlineVariants[texW] = variant;
        return variant;
    }

    static void AddColumnEntryIconOutlines(RectTransform col, Material mat)
    {
        if (col == null) return;
        for (int i = 0; i < col.childCount; i++)
        {
            var entry = col.GetChild(i);
            // 不跳过隐藏入口：未解锁的解锁后也会显示，描边要提前备好
            if (entry.GetComponent<Button>() == null) continue;
            var icon = entry.Find("Icon");
            if (icon == null) continue;
            var img = icon.GetComponent<Image>();
            if (img == null) continue;
            var target = OutlineMaterialForIcon(img, mat);
            if (img.material == target) continue;
            img.material = target;
        }
    }

    /// <summary>
    /// 【2026-12-29 主人「隐藏补位，位置就按现在的这个高度，像列表一样打开自动排版」】
    /// 左右列按可见入口从上到下自动竖排：隐藏的入口不占位，下方自动上移补位；
    /// 首颗沿用预制体最上槽位 y，格距取该列预制体当前相邻槽位间距（左 135 / 右 134），x 沿用各自预制体值。
    /// 只改 anchoredPosition，不动尺寸/字号/sprite，预制体不动；置 false 即恢复纯预制体摆位。
    /// </summary>
    static bool EnableColumnListLayout = true;   // 用 static bool 不用 const：避免 const 触发 CS0162 不可达警告

    /// <summary>入口节点首次见到的 anchoredPosition（预制体原位 / 克隆时摆好的位置），用于反复打开时幂等重排。</summary>
    readonly Dictionary<int, Vector2> _columnEntryBasePos = new Dictionary<int, Vector2>();

    void ArrangeColumnsAsList()
    {
        if (!EnableColumnListLayout) return;
        ArrangeColumnAsList(transform.Find("LeftBar") as RectTransform);
        ArrangeColumnAsList(transform.Find("RightBar") as RectTransform);
    }

    void ArrangeColumnAsList(RectTransform col)
    {
        if (col == null) return;
        var entries = new List<Transform>();
        for (int i = 0; i < col.childCount; i++)
        {
            var c = col.GetChild(i);
            if (c.GetComponent<Button>() == null) continue;   // bg / 装饰跳过
            if (!(c is RectTransform rt)) continue;
            int id = c.GetInstanceID();
            if (!_columnEntryBasePos.ContainsKey(id)) _columnEntryBasePos[id] = rt.anchoredPosition;
            entries.Add(c);
        }
        if (entries.Count == 0) return;

        // 从上到下：按记录的原 y 降序，同 y 按兄弟顺序
        entries.Sort((a, b) =>
        {
            float ya = _columnEntryBasePos[a.GetInstanceID()].y;
            float yb = _columnEntryBasePos[b.GetInstanceID()].y;
            if (Mathf.Abs(ya - yb) > 0.5f) return yb.CompareTo(ya);
            return a.GetSiblingIndex().CompareTo(b.GetSiblingIndex());
        });

        // 当前格距：取该列原位置里最上面两个不同槽位的间距（左 135 / 右 134）；只有一个槽位退回 140
        var ys = new List<float>();
        for (int i = 0; i < entries.Count; i++)
        {
            float y = _columnEntryBasePos[entries[i].GetInstanceID()].y;
            bool dup = false;
            for (int k = 0; k < ys.Count; k++)
                if (Mathf.Abs(ys[k] - y) <= 0.5f) { dup = true; break; }
            if (!dup) ys.Add(y);
        }
        ys.Sort((a, b) => b.CompareTo(a));
        float topY = ys[0];
        float step = ys.Count >= 2 ? ys[0] - ys[1] : 140f;
        if (step < 1f) step = 140f;

        int slot = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var c = entries[i];
            if (!c.gameObject.activeSelf) continue;   // 隐藏不占位，下面自动补上
            var rt = (RectTransform)c;
            Vector2 basePos = _columnEntryBasePos[c.GetInstanceID()];
            rt.anchoredPosition = new Vector2(basePos.x, topY - step * slot);
            slot++;
        }
    }

    /// <summary>
    /// 【2026-12-28 主人「左右两侧入口位置提前布好在预制体里，功能开放只显示图标」】
    /// 停用按右列对齐左列：左列槽位以预制体固定位置为准，不再随右列可见按钮变化重排。
    /// 置 true 即恢复 12-20 的左右对齐行为。
    /// </summary>
    const bool EnableAlignLeftColumnToRightColumn = false;

    /// <summary>
    /// 左列入口逐颗对齐右列可见入口（2026-12-20 主人：任务栏挪到左下角后，把左右两边图标高度对齐）。
    /// 口径：从上到下配对——左列第 i 颗入口的中心世界 y = 右列第 i 颗可见按钮的中心世界 y；
    /// 左列比右列多时，多余的接着按右列步距（最后一段，缺省 140）往下排。
    /// 只改入口 anchoredPosition.y（x / 尺寸 / 预制体一律不动），幂等；
    /// 两列同挂 SafeAreaFitter 顶部下移（同一 dy），对齐关系不受影响。
    /// </summary>
    void AlignLeftColumnToRightColumn()
    {
        if (!EnableAlignLeftColumnToRightColumn) return;   // 2026-12-28 左列槽位以预制体为准
        var leftCol = transform.Find("LeftBar") as RectTransform;
        var rightCol = transform.Find("RightBar") as RectTransform;
        if (leftCol == null || rightCol == null) return;
        Canvas.ForceUpdateCanvases();   // 保证画布尺寸/缩放已生效，世界坐标才准

        var leftEntries = ColumnEntries(leftCol);
        // 【2026-12-20 主人「里程商店不排除，农场在商店下面」】农场入口不参与右列配对：
        // 固定在左列列尾（里程商店下方一格，SlimeFarmEntryUI.PlaceAtColumnBottom 的原设计位），
        // 不被拽到右列高度；里程商店照常参与配对。
        leftEntries.RemoveAll(e => e.name == SlimeFarmEntryUI.NodeName);
        var rightEntries = ColumnEntries(rightCol);
        if (leftEntries.Count == 0 || rightEntries.Count == 0) return;

        // 世界 y 高 → 低 = 视觉从上到下
        rightEntries.Sort((a, b) => CenterWorldY(b).CompareTo(CenterWorldY(a)));
        leftEntries.Sort((a, b) => CenterWorldY(b).CompareTo(CenterWorldY(a)));

        float step = 140f;   // 与各入口 OffsetY 同档
        if (rightEntries.Count >= 2)
        {
            float s = Mathf.Abs(CenterWorldY(rightEntries[0]) - CenterWorldY(rightEntries[1]));
            if (s >= 1f) step = s;
        }
        float lastRightY = CenterWorldY(rightEntries[rightEntries.Count - 1]);
        float leftScaleY = leftCol.lossyScale.y;
        if (leftScaleY <= 0f) return;

        for (int i = 0; i < leftEntries.Count; i++)
        {
            float wantWorldY = i < rightEntries.Count
                ? CenterWorldY(rightEntries[i])
                : lastRightY - step * (i - rightEntries.Count + 1);
            float curWorldY = CenterWorldY(leftEntries[i]);
            float dy = (wantWorldY - curWorldY) / leftScaleY;
            if (Mathf.Abs(dy) < 0.01f) continue;
            var rt = (RectTransform)leftEntries[i];
            Vector2 p = rt.anchoredPosition;
            rt.anchoredPosition = new Vector2(p.x, p.y + dy);
        }
    }

    /// <summary>列直属子级里的可见入口：带 Button 且 activeSelf（bg / 装饰 / 任务栏容器不算）。</summary>
    static List<Transform> ColumnEntries(RectTransform col)
    {
        var list = new List<Transform>();
        for (int i = 0; i < col.childCount; i++)
        {
            var c = col.GetChild(i);
            if (!c.gameObject.activeSelf) continue;
            if (c.GetComponent<Button>() == null) continue;
            list.Add(c);
        }
        return list;
    }

    static float CenterWorldY(Transform t)
    {
        if (t is RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            return (c[0].y + c[2].y) * 0.5f;
        }
        return t.position.y;
    }
}
