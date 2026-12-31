using UnityEngine;

/// <summary>
/// 【2026-12-31 主人拍板】压扁上瘾向玩法的隐藏保底状态（纯单机）：
/// 幸运条 UI 已按要求去掉，但幸运值（连续未出暴击累积，满值下一只必出暴击）仍在后台累计并落盘。
/// 【2026-12-31】连击倍率玩法已按主人要求删除。
/// </summary>
public partial class SlimeFarmDrawUI
{
    /// <summary>压扁出暴击 / 大奖重置幸运；普通奖励幸运 +1（封顶 SquashLuckyMax）。</summary>
    void AddSquashLuckyPoint(bool crit)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.farmLuckyPoints = crit
            ? 0
            : Mathf.Min(TownDrawDefs.SquashLuckyMax, Mathf.Max(0, data.farmLuckyPoints) + 1);
    }
}
