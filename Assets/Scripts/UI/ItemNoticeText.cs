using UnityEngine;

/// <summary>
/// 道具/展示位告知窗文案的**唯一拼装出口**（2026-10-27 主人拍板「排版统一一个模板」）。
/// 载体 = StaminaConfirmPopup.ShowNotice 单按钮告知窗（共用默认弹窗预制体），
/// 统一模板：标题 = 道具名（报喜金）→ 说明短句（每行 ≤16 字手动断行，居中，不靠引擎折行）
/// → 空一行 → 数量行（报喜金加粗「持有 ×N」/ 战斗内口径「本局 ×N」）→ 知道了。
/// 背景：正文 460 宽 / 字号 25 ≈ 每行 18 个全角字，长句让引擎随机折行后居中排版碎成渣
/// （2026-10-27 主人截图：天赋石说明挤三行、「持有 ×1」混在文案里）。
/// 只拼文案，不碰任何布局尺寸；数量行用富文本（预制体 Body m_RichText 已开）。
/// 调用点：HeroVaultSystem（角色页背包展示位六类）、BattleUI.Backpack（战斗背包展示位四处）。
/// </summary>
public static class ItemNoticeText
{
    /// <summary>
    /// 重生护符说明（角色页 / 战斗背包两处同语义共用一份，防止两处文案漂移）。
    /// 【2026-11-13 主人拍板「没有重生护符这个道具了」】道具已下线，两处展示位均已删除，
    /// 本常量保留仅为回退参考，**不得再引用**（引用即等于把已删道具重新暴露给玩家）。
    /// </summary>
    public const string ReviveCharmDesc =
        "佣兵阵亡时原地满血复活，\n点击变灰头像消耗 1 枚。\n战斗内关卡商店有售（50% 上架）。";

    /// <summary>
    /// 天赋石说明（2026-12-27 主人拍板「只说用于升级天赋右侧节点、Boss 关卡掉落，尽量简化」）：
    /// 城镇仓库与战斗背包两处天赋石展示位共用一份，防止文案漂移。
    /// </summary>
    public const string TalentStoneDesc = "用于升级天赋右侧节点。\nBoss 关卡掉落。";

    /// <summary>
    /// 史莱姆农场诱饵说明（2026-12-27 主人拍板「要写明在哪个功能里用」）：
    /// 城镇仓库与战斗背包两处诱饵告知窗共用一份，防止文案漂移。
    /// </summary>
    public const string FarmBaitDesc = "用于史莱姆农场放诱饵。\n主线战斗掉落。";

    /// <summary>
    /// 洗练石说明（2026-12-27 主人拍板三条来源：高品质装备拆解 / 关卡 / 史莱姆农场抽奖；
    /// 2026-12-31 主人嫌过长，压成单行 15 字）：
    /// 城镇仓库洗练石展示位告知窗用。
    /// </summary>
    public const string EnchantStoneDesc = "用于装备洗练。\n装备拆解、关卡、农场抽奖掉落。";

    /// <summary>是否史莱姆农场诱饵（id 前缀 bait_，与 FarmBaitDefs.Baits / item_defs.csv 同源）。</summary>
    public static bool IsFarmBait(string defId)
        => !string.IsNullOrEmpty(defId) && defId.StartsWith("bait_", System.StringComparison.Ordinal);

    /// <summary>道具告知窗说明唯一出口：诱饵写明功能用途，其余沿用道具表 desc。</summary>
    public static string DescForItem(string defId, string fallbackDesc)
        => IsFarmBait(defId) ? FarmBaitDesc : fallbackDesc;

    /// <summary>数量行：深琥珀 + 加粗（2026-12-27 换浅米底框后由报喜金改深琥珀，色值只取 RarityPalette，不抄 hex）。</summary>
    public static string CountLine(string label, long count)
    {
        string hex = ColorUtility.ToHtmlStringRGB(RarityPalette.ParchmentAccent);
        return "<color=#" + hex + "><b>" + label + " ×" + count + "</b></color>";
    }

    /// <summary>
    /// 标准模板：说明（可含 \n 多短行，超长行请调用方自己断）+ 空行 + 数量行。
    /// desc 为空时不再多出空行。
    /// </summary>
    public static string Build(string desc, string countLabel, long count)
    {
        string d = (desc ?? "").TrimEnd('\n', '\r', ' ');
        return (d.Length > 0 ? d + "\n" : "") + "\n" + CountLine(countLabel, count);
    }
}
