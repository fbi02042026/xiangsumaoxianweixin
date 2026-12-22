using System;
using UnityEngine;

/// <summary>
/// 技能购买确认框（2026-12-13 主人拍板，2026-12-21 主人拍板重排排版）。
/// 技能选择页点未解锁格 → 弹「购买技能」→ 确认：扣费 → PlayerSkillDefs.Unlock → 存档 →
/// toast「解锁成功」→ 回调刷新（该格转「上阵」并置顶）。
/// <para>【2026-12-21 排版】自上而下：① 技能名称（标题）→ ② 描述属性一句话（正文 FormatDetail）
/// → ③ 购买条件「需 X 金币/钻石」+ 货币图标（价格行，挂按钮上方）→ ④ 购买 / 取消按钮。</para>
///
/// 【硬规则】不新建弹窗 host：底层复用 StaminaConfirmPopup（默认弹窗预制体 EvacuateConfirmPopup 同一套美术），
/// 本类只负责拼文案、挂价格行、扣费落账，态与显隐交给它（Ensure/DDOL/层级都在那边）。
/// 【fail closed】余额不足：不扣、不解锁、窗保持，toast 差额「还差 X」。
/// </summary>
public static class SkillUnlockPopup
{
    /// <summary>
    /// 弹「购买技能」确认框。def 来自 PlayerSkillDefs（unlockSource 必须是 Shop 才有价格）。
    /// onUnlocked 在扣费 + 落账成功后回调（调用方一般传技能页自己的重排 + 刷新）。
    /// </summary>
    public static void Show(PlayerSkillDefs.Def def, Action onUnlocked)
    {
        if (def == null) return;

        // 非商店解锁（章节/天赋/成就）没有购买语义：只告知解锁条件，不弹扣费框。
        if (def.unlockSource != PlayerSkillDefs.UnlockSource.Shop || def.unlockPrice <= 0)
        {
            UIManager.Instance?.ShowToast(PlayerSkillDefs.FormatUnlockHint(def), true);
            return;
        }

        // 已解锁（重复点击竞态）：直接走回调刷新，不再扣费。
        var data = SaveSystem.Instance?.Data;
        if (PlayerSkillDefs.IsUnlocked(def, data))
        {
            onUnlocked?.Invoke();
            return;
        }

        // 【2026-12-21 排版】自上而下：① 技能名称（标题）→ ② 技能图标 + 描述属性一句话（正文 FormatDetail，
        // 图标复用「技能获得弹窗」的构成，走通用弹窗现成 icon 模式，与获得技能弹窗同一视觉语言）
        // → ③ 购买条件「需 X 金币/钻石」+ 货币图标（价格行）→ ④ 购买 / 取消按钮。
        // 不再写「是否花费…」问句 —— 购买条件挪到按钮上方的价格行，条件与按钮贴近、更好扫读。
        string body = PlayerSkillDefs.FormatDetail(def);

        // 价格行：货币图标 + 「需 X 金币/钻石」，挂购买按钮上方（StaminaConfirmPopup.ApplyPriceRow 现成）。
        // 标题跟目标技能品阶走（2026-11-29 口径：白阶就白、橙阶就橙），不一律报喜金。
        StaminaConfirmPopup.ShowChoice(
            def.displayName,
            body,
            "购买",
            "取消",
            onOk: () => ConfirmBuy(def, onUnlocked),
            onCancel: null,
            keepOpenOnOk: true,                    // 成功自己关；失败保持打开（余额不足可直接取消/关窗）
            icon: BattleUI.LoadRunSkillIcon(def.id),   // 技能图标统一出口（与获得技能弹窗同源）
            priceLabel: $"需 {def.unlockPrice} {PlayerSkillDefs.CurrencyName(def.unlockCurrency)}",
            priceIcon: CurrencyIcon(def.unlockCurrency),
            titleColor: SkillRarityUtil.Tint(SkillDraftMeta.Rarity(def.id)));

        // 开窗后按当次余额置灰确认键（不足仍可点 → 点后 toast 差额，不静默）
        StaminaConfirmPopup.SetOkGray(!HasEnough(def, data));
    }

    /// <summary>确认购买：先查余额（不足 toast 差额、保持开窗）→ 扣费 → 落账 → 存档 → toast → 关窗 → 回调。</summary>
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
            StaminaConfirmPopup.Close();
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
            StaminaConfirmPopup.Close();
            onUnlocked?.Invoke();
            return;
        }

        save.Save();
        UIManager.Instance?.ShowToast("解锁成功", true);
        StaminaConfirmPopup.Close();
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
