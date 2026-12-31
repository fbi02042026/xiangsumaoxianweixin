using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI Text 斜体错切效果：fusion-pixel 没有斜体字形，靠水平错切让文字呈现斜体（与 Outline 可叠加）。
/// </summary>
[RequireComponent(typeof(Graphic))]
public class TextSkewEffect : BaseMeshEffect
{
    /// <summary>斜切角（度）：正数向右倾斜（字顶偏右）。</summary>
    public float angle = 10f;

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        float k = Mathf.Tan(angle * Mathf.Deg2Rad);
        UIVertex v = default;
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            v.position.x += v.position.y * k;
            vh.SetUIVertex(v, i);
        }
    }
}
