using System;
using UnityEngine;

/// <summary>
/// 技能购买（2026-12-13 主人拍板，2026-12-28 主人拍板改为一步到位）。
/// 技能选择页点未解锁格 → <b>直接</b>弹「技能名 + 图标 + 说明 + 获得途径（价格）行 + 居中购买按钮」，
/// 点购买：扣费 → PlayerSkillDefs.Unlock → 存档 → toast「解锁成功」→ 回调刷新（该格转「上阵」并置顶）。
///
/// 【2026-12-28 硬规则】主人「我都说了复用获得技能弹窗你怎么还是运行时新建的」→
/// 底层改为复用 <see cref="SkillObtainPopupUI"/> 的 huodejineng 预制体（同一张皮、同一个 DDOL 实例），
/// 不再走 StaminaConfirmPopup.ShowChoice 的运行时建树 / 价格行 / 双按钮；
/// 取消按钮去掉、点空白（预制体 Dim Button）关闭、购买按钮本就居中（预制体 anchor 0.5,1 / x=0）。
/// 【fail closed】余额不足：不扣、不解锁、toast 差额「还差 X」，窗保持原内容可再点。
/// </summary>
public static class SkillUnlockPopup
{
    /// <summary>
    /// 弹「技能获得途径」窗。def 来自 PlayerSkillDefs。
    /// onUnlocked 在扣费 + 落账成功后回调（调用方一般传技能页自己的重排 + 刷新）。
    /// </summary>
    public static void Show(PlayerSkillDefs.Def def, Action onUnlocked)
    {
        if (def == null) return;

        // 已解锁（重复点击竞态）：直接走回调刷新，不再弹窗 / 扣费。
        var data = SaveSystem.Instance?.Data;
        if (PlayerSkillDefs.IsUnlocked(def, data))
        {
            onUnlocked?.Invoke();
            return;
        }

        // 【2026-12-28 主人「打开只有获得途径 要不是金币购买或者钻石购买要不就是广告」】
        // 商店途径 = 金币 / 钻石价格行 + 居中「购买」按钮（一次到位，不再先点购买再弹确认框）；
        // 非商店途径（章节 / 天赋 / 成就）= 只显示获得途径文案、无按钮，点空白关闭。
        // 途径行写进复用弹窗的「技能属性」标签位，排版一行不碰、不运行时新建节点。
        bool shop = def.unlockSource == PlayerSkillDefs.UnlockSource.Shop && def.unlockPrice > 0;
        string wayLine = shop
            ? $"需 {def.unlockPrice} {PlayerSkillDefs.CurrencyName(def.unlockCurrency)}"
            : PlayerSkillDefs.FormatUnlockHint(def).Replace("未解锁：", "");

        SkillObtainPopupUI.ShowForUnlock(
            def.id,
            "技能详情",
            wayLine,
            "购买",
            onBuy: shop ? (Action)(() => ConfirmBuy(def, onUnlocked)) : null);
    }

    /// <summary>确认购买：先查余额（不足 toast 差额、窗保持）→ 扣费 → 落账 → 存档 → toast → 关窗 → 回调。</summary>
    static void ConfirmBuy(PlayerSkillDefs.Def def, Action onUnlocked)
    {
        var save = SaveSystem.Instance;
        var data = save?.Data;
        if (data == null)
        {
            Debug.LogError("[SkillUnlockPopup] SaveData 为空，无法执行技能解锁");
            return;
        }

        // 竞态/重复确认：已解锁就不再扣费（窗口可能没来得及关）
        if (PlayerSkillDefs.IsUnlocked(def, data))
        {
            SkillObtainPopupUI.CloseIfOpen();
            onUnlocked?.Invoke();
            return;
        }

        // fail closed：余额不足直接中止（不调 TrySpend，避免它内部再弹一条「不足」与差额提示重复）
        if (!HasEnough(def, data))
        {
            long lack = def.unlockPrice - BalanceOf(def.unlockCurrency, data);
            UIManager.Instance?.ShowToast($"还差 {lack} {PlayerSkillDefs.CurrencyName(def.unlockCurrency)}", true);
            return;
        }

        // 扣费走唯一出口：钻石 TrySpendDiamond（收口二次确认）、金币/天赋石 TrySpend；save:false 与落账合并一次存档。
        bool paid;
        switch (def.unlockCurrency)
        {
            case 2:
                paid = ResourceWallet.TrySpendDiamond(def.unlockPrice, "技能解锁", save: false);
                break;
            case 1:
                paid = ResourceWallet.TrySpend(ResourceWallet.ResourceType.TalentPoint, def.unlockPrice, save: false);
                break;
            default:
                paid = ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, def.unlockPrice, save: false);
                break;
        }
        if (!paid) return;   // 理论上已被 HasEnough 拦住；竞态下 TrySpend 内部已 toast

        if (!PlayerSkillDefs.Unlock(def.id, data))
        {
            // 已解锁（竞态重复确认）：不重复扣费语义，直接收窗刷新。
            save.Save();
            SkillObtainPopupUI.CloseIfOpen();
            onUnlocked?.Invoke();
            return;
        }

        save.Save();
        UIManager.Instance?.ShowToast("解锁成功", true);
        SkillObtainPopupUI.CloseIfOpen();
        onUnlocked?.Invoke();
    }

    static long BalanceOf(int currency, SaveData data)
    {
        switch (currency)
        {
            case 2: return ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond);
            case 1: return ResourceWallet.Get(data, ResourceWallet.ResourceType.TalentPoint);
            default: return ResourceWallet.Get(data, ResourceWallet.ResourceType.Gold);
        }
    }

    static bool HasEnough(PlayerSkillDefs.Def def, SaveData data)
        => data != null && BalanceOf(def.unlockCurrency, data) >= def.unlockPrice;

    /// <summary>价格行货币图标：金币 icon_gold / 钻石 icon_diamond_blue（全项目 CommonIconSprites 唯一出口）。</summary>
    static Sprite CurrencyIcon(int currency)
    {
        switch (currency)
        {
            case 2: return CommonIconSprites.Load("icon_diamond_blue");
            case 1: return CommonIconSprites.Load("icon_talent_stone");
            default: return CommonIconSprites.Load("icon_gold");
        }
    }
}
