using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 统一资源发放：默认上限 9999999；超出不进背包，提示并入邮件。
/// 某个资源可设特殊上限（如体力）。
/// </summary>
public static class ResourceWallet
{
    public const long DEFAULT_MAX = 9999999L;

    public enum ResourceType
    {
        Gold,
        Diamond,
        Stamina,
        DecomposeMat,
        TalentPoint,
        /// <summary>
        /// 抽奖币（2026-09-29 新增）：只用于「进关抽奖」，与城镇金币完全分开。
        /// 战斗通关产出，抽奖消耗；金币该升级建筑还是升级建筑，两边不抢钱。
        /// </summary>
        SlotCoin,
        /// <summary>
        /// 佣兵币（2026-10-07 主人拍板新增）：只用于「佣兵」这一类的定向抽奖。
        /// 主人原话「定向招募改用特殊的金币 也可以叫佣兵币」，与 Gold / SlotCoin 三边不通用。
        /// 产出见 <see cref="GrantMercGold"/>：主人拍板「击杀精英1个 击杀Boss两个」。
        /// </summary>
        MercGold,
        /// <summary>2026-11-18 主人拍板：招募卷轴收编为资源，底层映射存档 mercScrollCommon / mercScrollLegendary（存档零迁移）。</summary>
        ScrollCommon,
        ScrollLegendary,
        /// <summary>
        /// 洗练石（2026-12-27 按安卓端补齐洗炼功能）：装备洗练唯一消耗资源，对外「洗练石」，
        /// 图标 = UI/Art/Icons/Common/icon_weapon_enhance（主人指定「蓝色带锤子那个」）。
        /// 追加在枚举末尾，不改变既有枚举值（28bfdd7c 曾把 EnchantStone 从 Stamina 后删除）。
        /// </summary>
        EnchantStone
    }

    /// <summary>
    /// 佣兵币唯一发放出口（铁律 15：不多入口）。定向招募的花费走
    /// <see cref="TrySpend(ResourceType, long, bool, bool)"/>，发放只走这里。
    /// </summary>
    public static AddResult GrantMercGold(long amount, string reason, bool notify = true)
    {
        if (amount <= 0) return new AddResult();
        // 埋点与钻石/金币分开统计，方便看「定向招募」这条线的产出够不够养活定向招募。
        Analytics.Track("merc_gold_gain", ("amount", amount), ("reason", reason ?? ""));
        return Add(ResourceType.MercGold, amount, save: true, notify: notify);
    }

    public struct AddResult
    {
        public long requested;
        public long added;
        public long overflow;
        public long current;
        public long max;
        public bool hitCap;
    }

    public static long GetMax(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Stamina:
                long baseMax = GameConfig.STAMINA_MAX;
                int bonus = SaveSystem.Instance?.Data?.staminaBonusMax ?? 0;
                return baseMax + Mathf.Max(0, bonus);
            default:
                return DEFAULT_MAX;
        }
    }

    public static long Get(SaveData data, ResourceType type)
    {
        if (data == null) return 0;
        switch (type)
        {
            case ResourceType.Gold: return data.totalGold;
            case ResourceType.Diamond: return data.diamond;
            case ResourceType.Stamina: return data.stamina;
            case ResourceType.DecomposeMat: return data.decomposeMats;
            case ResourceType.TalentPoint: return data.talentPoints;
            case ResourceType.SlotCoin: return data.slotCoins;
            case ResourceType.MercGold: return data.mercGold;
            case ResourceType.ScrollCommon: return data.mercScrollCommon;
            case ResourceType.ScrollLegendary: return data.mercScrollLegendary;
            case ResourceType.EnchantStone: return data.enchantStones;
            default: return 0;
        }
    }

    static void Set(SaveData data, ResourceType type, long value)
    {
        switch (type)
        {
            case ResourceType.Gold: data.totalGold = value; break;
            case ResourceType.Diamond: data.diamond = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.Stamina: data.stamina = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.DecomposeMat: data.decomposeMats = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.TalentPoint: data.talentPoints = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.SlotCoin: data.slotCoins = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.MercGold: data.mercGold = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.ScrollCommon: data.mercScrollCommon = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.ScrollLegendary: data.mercScrollLegendary = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
            case ResourceType.EnchantStone: data.enchantStones = (int)Mathf.Clamp(value, 0, int.MaxValue); break;
        }
    }

    public static string DisplayName(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Gold: return "金币";
            case ResourceType.Diamond: return "钻石";
            case ResourceType.Stamina: return "体力";
            case ResourceType.DecomposeMat: return "分解材料";
            // 2026-09-18 修正：这两行原为「附魔石 / 强化石」，与 ShopDefs.CurrencyName 正好对调，
            // 导致商店页写"强化石"、领取提示弹"附魔石"。现以 ShopDefs 为准统一。
            // 枚举名沿用 TalentPoint（存档字段 talentPoints），对外统一叫「天赋石」
            case ResourceType.TalentPoint: return "天赋石";
            case ResourceType.SlotCoin: return "抽奖币";
            case ResourceType.MercGold: return "佣兵币";
            case ResourceType.ScrollCommon: return "普通招募卷轴";
            case ResourceType.ScrollLegendary: return "高级招募卷轴";
            case ResourceType.EnchantStone: return "洗练石";
            default: return "资源";
        }
    }

    /// <summary>增加资源；满后溢出进邮件，并 Toast 提示。</summary>
    public static AddResult Add(ResourceType type, long amount, bool save = true, bool notify = true, bool overflowToMail = true)
    {
        var result = new AddResult { requested = amount };
        if (amount <= 0) return result;

        var saveSys = SaveSystem.Instance;
        SaveData data = saveSys != null ? saveSys.Data : null;
        if (data == null)
        {
            Debug.LogWarning("[ResourceWallet] SaveData 为空，无法发放 " + type);
            return result;
        }

        long max = GetMax(type);
        long cur = Get(data, type);
        long room = Math.Max(0L, max - cur);
        long add = Math.Min(amount, room);
        long overflow = amount - add;

        if (add > 0)
            Set(data, type, cur + add);

        result.added = add;
        result.overflow = overflow;
        result.current = Get(data, type);
        result.max = max;
        result.hitCap = overflow > 0 || result.current >= max;
        if (type == ResourceType.Diamond)
            Analytics.DiamondChange("gain", amount, Get(data, type)); // 埋点：钻石收入（不影响返回值）
        if (type == ResourceType.Gold)
            data.CountGoldGain(add);   // 【2026-10-29】每日任务「财源广进」金币收入计数（实到账 add，溢出邮件不计）

        if (overflow > 0 && overflowToMail)
            MailSystem.EnqueueResourceOverflow(type, overflow);

        // 【2026-11-15 主人拍板「战斗中获得的只有战斗结束弹窗」】战斗场景内资源发放只入账、不弹 toast，
        // 反馈统一归战斗结束弹窗；钱照发、上限/溢出/计数/埋点照旧，回城不补弹。
        // 这是「获得 XX +N」的唯一生成出口，一处即覆盖成就/里程/天赋石/钻石/金币全部自动发放。
        if (notify && !GameSceneGate.IsBattle)
        {
            // 统一「获得」反馈：凡是显式要求 notify 的发放都弹一条，玩家不必去看顶部数字。
            // 战斗内逐次结算的发放走 notify:false，不会刷屏。
            if (add > 0)
                UIManager.Instance?.ShowToast($"获得 {DisplayName(type)} +{add}", true);   // 2026-10-06 主人拍板：资源获得 force 弹
            if (overflow > 0)
                UIManager.Instance?.ShowToast($"{DisplayName(type)}已达到最大值");
        }

        if (save && saveSys != null)
            saveSys.Save();

        GuildHallUI.RefreshAllHudStatic();
        return result;
    }

    /// <summary>消耗资源，不足返回 false。
    /// 【2026-10-24 主人拍板】钻石（Diamond）不再允许从这里扣：必须走 <see cref="TrySpendDiamond"/>（fail closed）。</summary>
    public static bool TrySpend(ResourceType type, long amount, bool save = true, bool notify = true)
    {
        if (amount <= 0) return true;

        // 【2026-10-24 主人拍板】所有花费钻石的地方都要二次确认：钻石扣费收口到 TrySpendDiamond 唯一出口
        //（UI 层先经 DiamondSpendGate.Request 弹确认）。fail closed：以后新代码直接 TrySpend(Diamond)
        // 会立刻报错并拒绝扣费，不会静默绕过二次确认。
        if (type == ResourceType.Diamond)
        {
            Debug.LogError($"[ResourceWallet] 钻石扣费必须走 TrySpendDiamond(...)（配 DiamondSpendGate 二次确认），已拒绝本次扣费 amount={amount}");
            return false;
        }

        var saveSys = SaveSystem.Instance;
        SaveData data = saveSys != null ? saveSys.Data : null;
        if (data == null) return false;

        long cur = Get(data, type);
        if (cur < amount)
        {
            if (notify)
                UIManager.Instance?.ShowToast($"{DisplayName(type)}不足");
            return false;
        }

        Set(data, type, cur - amount);
        if (type == ResourceType.Diamond)
            Analytics.DiamondChange("spend", amount, Get(data, type)); // 埋点：钻石支出（不影响返回值）
        if (save) saveSys.Save();
        GuildHallUI.RefreshAllHudStatic();
        return true;
    }

    /// <summary>
    /// 【2026-10-24 主人拍板】钻石扣费唯一出口：所有花钻石的地方必须走这里
    /// （UI 层先经 <see cref="DiamondSpendGate.Request"/> 二次确认，玩家点确认后才进本方法）。
    /// reason 用于日志区分消费场景（如「商店购买」「佣兵升星」）；
    /// 其余行为与 TrySpend 一致：不足时 Toast「钻石不足」并返回 false，扣除成功则埋点 + 存档 + 刷新 HUD。
    /// </summary>
    public static bool TrySpendDiamond(long amount, string reason, bool save = true, bool notify = true)
    {
        if (amount <= 0) return true;
        var saveSys = SaveSystem.Instance;
        SaveData data = saveSys != null ? saveSys.Data : null;
        if (data == null) return false;

        long cur = Get(data, ResourceType.Diamond);
        if (cur < amount)
        {
            if (notify)
                UIManager.Instance?.ShowToast($"钻石不足（持有 {cur} / 需要 {amount}）");
            return false;
        }

        Set(data, ResourceType.Diamond, cur - amount);
        // 【2026-12-11】执照考核进度条件统计：全项目唯一钻石扣费口，成功即累计（供 LicenceSystem 报名门槛读）。
        data.licenceDiamondSpent += (int)Mathf.Min(amount, int.MaxValue - data.licenceDiamondSpent);
        Analytics.DiamondChange("spend", amount, Get(data, ResourceType.Diamond)); // 埋点：钻石支出
        if (save && saveSys != null) saveSys.Save();
        GuildHallUI.RefreshAllHudStatic();
        Debug.Log($"[ResourceWallet] 花钻石 {amount}（{reason ?? ""}），余额 {Get(data, ResourceType.Diamond)}");
        return true;
    }
}
