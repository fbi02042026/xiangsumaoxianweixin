using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 领取汇总文案（已停用，保留备回退）+ ClaimResult 摘要。
/// 【2026-12-26 主人拍板】领取成功改弹「获得奖励」弹窗（RewardPopupUI），不再发 Toast；
/// 条目构造见 <see cref="ClaimCore"/>，本方法不再调用。
/// </summary>
public static partial class IdleChestSystem
{
    // 【2026-12-26 停用】改走 RewardPopupUI「获得奖励」弹窗，保留备回退。
    static string BuildToast(ClaimResult r)
    {
        var parts = new List<string>();
        if (r.gold > 0) parts.Add("金币+" + r.gold);
        if (r.expEach > 0) parts.Add("经验+" + r.expEach);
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
        return (r.doubled ? "双倍宝箱：" : "宝箱：") + string.Join(" ", parts);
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
        /// <summary>【2026-12-25】是否双倍领取（只翻道具/货币，装备不翻倍）。</summary>
        public bool doubled;
    }
}
