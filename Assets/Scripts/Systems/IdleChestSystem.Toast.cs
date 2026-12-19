using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 领取汇总 Toast 文案 + ClaimResult 摘要。
/// </summary>
public static partial class IdleChestSystem
{
    static string BuildToast(ClaimResult r)
    {
        var parts = new List<string>();
        if (r.gold > 0) parts.Add("金币+" + r.gold);
        if (r.expEach > 0) parts.Add("经验+" + r.expEach + "/人");
        if (r.diamond > 0) parts.Add("钻石+" + r.diamond);
        for (int i = 0; i < r.equips.Count; i++)
            parts.Add("装备×" + r.equips[i]);
        for (int i = 0; i < r.badges.Count; i++)
        {
            string body = r.badges[i];
            int n = 0;
            int mul = body.LastIndexOf('×');
            if (mul > 0)
            {
                n = System.Convert.ToInt32(body.Substring(mul + 1));
                body = body.Substring(0, mul);
            }
            body = body.StartsWith(MercGrowInventory.BadgePrefix)
                ? body.Substring(MercGrowInventory.BadgePrefix.Length) : body;
            int colon = body.IndexOf(':');
            string job = colon > 0 ? body.Substring(0, colon) : body;
            parts.Add(job + "徽记×" + (n > 0 ? n.ToString() : "?"));
        }
        if (r.talentStone > 0) parts.Add("天赋石+" + r.talentStone);
        return "宝箱：" + string.Join(" ", parts);
    }

    /// <summary>本次宝箱领取摘要，UI 展示用。</summary>
    public class ClaimResult
    {
        public int gold;
        public int expEach;
        public int diamond;
        public readonly List<string> equips = new List<string>();
        public readonly List<string> badges = new List<string>();
        public int talentStone;
    }
}
