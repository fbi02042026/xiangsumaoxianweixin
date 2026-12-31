using UnityEngine;
using UnityEngine.UI;

/// <summary>冒险日志图鉴：小队段米色金边大底框（从主文件按行数阈值分片出来）。</summary>
public partial class AdventureLogCodexPanel
{
    /// <summary>
    /// 【2026-12-31 主人需求】小队段的米色金边大底框：垫在一段 3 个佣兵格子下面，
    /// 参照设计稿把「一支队伍」包成一整块（横幅在其上，格子在其中）。
    /// 框建在 y（框顶）；out gridStartY = 框顶往下 padTop（调用方再补 BondToGridGap 后即格子行顶）；
    /// out tailReserve = 框底留白（格子底到框底，段末要扣掉让框包住格子）。
    /// 宽度 = 格子行宽 + 左右内边距；高度 = 格子内容高 + 上下内边距。
    /// </summary>
    void SpawnSquadBacker(float y, float rowW, float contentH, out float gridStartY, out float tailReserve)
    {
        // 【2026-12-31 主人「3个头像的底框要大一点」】四边内边距整体放大
        const float padX = 36f;    // 左右内边距（格子外缘到金边内沿）；与 gapX=20 合计底框宽 412，不超出滚动区 439.8
        const float padTop = 36f;  // 上内边距（格子顶到框顶）
        const float padBottom = 36f; // 下内边距（格子底到框底）
        float backW = rowW + padX * 2f;
        float backH = contentH + padTop + padBottom;

        var sp = UiKeyedBackgrounds.LogFrame("佣兵底框");
        var go = new GameObject("SquadBacker", typeof(RectTransform));
        go.transform.SetParent(_content, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(backW, backH);
        rt.anchoredPosition = new Vector2(0f, y);

        var img = go.AddComponent<Image>();
        if (sp != null)
        {
            img.sprite = sp;
            img.type = Image.Type.Sliced;   // 米色框是九宫格，随宽高拉不拉伸四角
            img.preserveAspect = false;
            img.color = Color.white;
        }
        else
        {
            // 缺图不兜底成纯色块（项目铁律：缺图要让人看见），只留一个占位透明节点并报错。
            img.color = new Color(0f, 0f, 0f, 0f);
            Debug.LogError("[Codex] 小队「佣兵底框」缺失：UI/AdventureLog/Frames/佣兵底框.png —— 检查是否随 .meta 入库");
        }
        img.raycastTarget = false;   // 纯垫底装饰，不挡格子点击
        _spawned.Add(go);

        // 格子行顶 = 框顶往下 padTop（调用方再补 BondToGridGap 对齐格子内容顶）。
        // 框底留白 = padBottom（段末排版要扣掉，保证框底边包住格子底）。
        gridStartY = y - padTop;
        tailReserve = padBottom;
    }
}
