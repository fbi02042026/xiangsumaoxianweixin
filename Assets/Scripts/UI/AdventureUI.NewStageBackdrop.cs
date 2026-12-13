using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-06 主人拍板】冒险页背景只保留预制体原来的那张整页背景（StageNodes/Node_1..8）：
/// <para>去掉运行时另铺的 BackdropRoot 第二层（章节横图），模糊改为把现有材质球直接挂到
/// 原背景 Image 上；两层各露一半的"两个背景"就此消失。</para>
/// <para>prefab 不动；数据入口仍只有 RefreshNewStage 里的 EnsureNewStageBackdrop() 一处。</para>
/// </summary>
public partial class AdventureUI
{
    /// <summary>共享模糊材质（一个就够：参数固定，8 章原背景共用）。</summary>
    static Material _newStageBlurMat;

    internal static Material NewStageBlurMaterial
    {
        get
        {
            if (_newStageBlurMat == null)
            {
                var sh = Shader.Find("PixelTown/UI/BlurBackdrop");
                if (sh == null)
                {
                    // 项目口径：缺资源报错不兜底。材质为 null 时 Image 会以原图直出（无模糊），
                    // 此处 LogError 已能立刻看见，不重复刷屏。
                    Debug.LogError("[AdventureUI] 缺 Shader PixelTown/UI/BlurBackdrop（Assets/Shaders/UIBlurBackdrop.shader），模糊背景不可用");
                    return null;
                }
                var m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                m.SetFloat("_Radius", 3f);     // 模糊半径（源图 texel），沿用原第二层背景的既定参数
                m.SetFloat("_Desat", 0.45f);   // 去饱和，不抢前景
                m.SetFloat("_Darken", 0.55f);  // 压暗，保证行/文字可读
                _newStageBlurMat = m;
            }
            return _newStageBlurMat;
        }
    }

    /// <summary>
    /// 幂等刷新原背景的模糊材质。在 RefreshNewStage 尾部调用（选中章与模式都已就位）。
    /// 只挂材质、不建节点、不改图/尺寸/坐标；切章仍由 RefreshMapLayers 切 Node 显隐。
    /// </summary>
    void EnsureNewStageBackdrop()
    {
        var page = transform;

        // 【12-05 主人「白色遮罩还在」】prefab 根下 mask 节点（全屏白图 alpha 0.78）是压在
        // 原背景上的另一层，继续隐藏；不恢复它，避免第二层灰罩回来。
        var maskNode = page.Find("mask");
        if (maskNode != null && maskNode.gameObject.activeSelf) maskNode.gameObject.SetActive(false);

        // 只在主线模式挂模糊：裂隙/活动副本沿用各自的背景原样显示。
        if (!IsMainMode(_selectedMode)) return;
        var mat = NewStageBlurMaterial;
        if (mat == null) return;   // shader 缺失已 LogError 过，不重复刷屏也不兜底

        var stageNodes = page.Find("StageNodes");
        if (stageNodes == null)
        {
            Debug.LogError("[AdventureUI] 找不到 StageNodes，原背景模糊材质无从挂载");
            return;
        }
        for (int ch = 1; ch <= 8; ch++)
        {
            var img = stageNodes.Find("Node_" + ch)?.GetComponent<Image>();
            if (img == null)
            {
                Debug.LogError("[AdventureUI] StageNodes/Node_" + ch + " 缺 Image，模糊背景挂载失败");
                continue;
            }
            if (img.material != mat) img.material = mat;
        }
    }
}
