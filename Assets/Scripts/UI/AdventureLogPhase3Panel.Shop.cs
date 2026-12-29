using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AdventureLogPhase3Panel 里程/金币/钻石商店（2026-12-29 从 AdventureLogPhase3Panel.cs 纯位移拆出，内容原样未改）。
/// 商品行填充、货币兑换、图标/颜色解析、里程升级弹窗。
/// </summary>
public partial class AdventureLogPhase3Panel
{
    /// <summary>商店条目：IsStaff=里程商店暮火之杖（重复购买逐档升阶）、IsWeapon=武器里程奖励（盾/弓），否则为商店商品（ItemIndex）。</summary>
    struct ShopEntry
    {
        public bool IsStaff;
        public bool IsWeapon;
        public int WeaponIndex;
        public int ItemIndex;
        /// <summary>里程商店每日随机传奇礼物（2026-10-27 主人拍板：每日 1 件、限量 1）。</summary>
        public bool IsDailyGift;
        /// <summary>金币/钻石店商品（2026-11-29 上架）：CurrencyItemIndex = 该店 ItemsOf 数组下标（按当前 _shopTab 取）。</summary>
        public bool IsCurrencyItem;
        public int CurrencyItemIndex;
    }

    /// <summary>
    /// 点行 icon：杖 / 盾 / 弓 → 购买 / 升阶通用确认弹窗（与行按钮同一出口）；
    /// 每日礼物 / 普通商品 → 纯介绍信息框（没有升阶语义，维持 11-07 口径不变）。
    /// </summary>
    void OnClickRowIcon(int rowIdx)
    {
        if (rowIdx < 0 || rowIdx >= _rowEntries.Count) return;
        var e = _rowEntries[rowIdx];
        // 【2026-11-29 主人反馈】截图里的「商品信息」介绍框不要了：三把里程武器点图标直接弹购买/升阶窗。
        if (e.IsStaff || e.IsWeapon)
        {
            OpenMileageUpgradePopup(e.IsStaff, e.WeaponIndex);
            return;
        }
        string name, meta, desc;

        if (e.IsCurrencyItem)
        {
            bool isGold = _shopTab == ShopTab.Gold;
            var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
            var ci = goods[e.CurrencyItemIndex];
            string unit = isGold ? "金" : "钻";
            name = ci.Name;
            meta = ci.Price + unit + " · 不限购";
            switch (ci.Kind)
            {
                case AdventureLogCurrencyShop.RewardKind.Gift:
                    desc = "好感礼物 ×" + ci.Amount + "，送给佣兵提升好感度，解锁羁绊地图。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                    desc = "高级招募卷轴 ×1，用于招募传奇品质佣兵。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                    desc = "普通招募卷轴 ×1，在酒馆招募佣兵时消耗。";
                    break;
                case AdventureLogCurrencyShop.RewardKind.Fragment:
                    {
                        string who = MercRosterDefs.TryGetByHireId(ci.DefId, out var fd) ? fd.Name : ci.DefId;
                        desc = $"「{who}」的本命碎片 ×{ci.Amount}，在升星界面为该佣兵升星。";
                    }
                    break;
                case AdventureLogCurrencyShop.RewardKind.Badge:
                    desc = $"{ci.DefId}徽记（{MercStarSystem.BadgeTierDisplayName(ci.Tier)}）×{ci.Amount}，用于对应品质佣兵升星。";
                    break;
                default:
                    desc = "";
                    break;
            }
        }
        else if (e.IsDailyGift)
        {
            var gift = AdventureLogMileageShop.GetDailyLegendaryGift();
            name = gift != null ? gift.Name : "每日传奇礼物";
            meta = AdventureLogMileageShop.DailyLegendaryCost + " 点里程 · 每日限 1";
            desc = "每日刷新的传奇好感礼物，送给佣兵可大幅提升好感度。";
        }
        else
        {
            var item = AdventureLogMileageShop.Items[e.ItemIndex];
            name = item.Name;
            int remain = AdventureLogMileageShop.RemainThisWeek(item);
            meta = item.CostPoints + " 点里程 · 本周余 " + remain + "/" + item.WeeklyLimit;
            desc = ShopItemDesc(item.Id);
        }

        Sprite icon = rowIdx < _icons.Count && _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
        // topTitleOverride / topIconPath 走通用弹窗的自定义头部；不传解锁按钮，点暗带或关闭钮即收
        CodexInfoPopupUI.Show(name, meta, desc, "", icon,
            topTitleOverride: "商品信息", topIconPath: "");
    }

    /// <summary>里程商店商品说明（与 ShopIconFor 同范式，按 Id 单一出口；缺文案 LogError 不静默）。</summary>
    static string ShopItemDesc(string id)
    {
        switch (id)
        {
            case "gold_bag":       return "打开可获得 50 金币，用于招募佣兵、强化装备等日常开销。";
            case "mats_3":         return "天赋石 ×3，用于点亮或升级天赋节点。";
            case "stamina_1":      return "使用后恢复 10 点体力，够再进一次冒险。";
            case "scroll_c":       return "普通招募卷轴 ×1，在酒馆招募佣兵时消耗。";
            case "scroll_l":       return "高级招募卷轴 ×1，用于招募传奇品质佣兵。";
            // 2026-11-29 遗忘药水已从里程货架下架（洗点链路退场），本条保留仅为兼容老档/防误调，不再触发
            case "forget_potion":  return "洗点重置天赋时消耗的道具（已下架）。";
            default:
                // 2026-11-13 法系徽记三档（法师/牧师 × 低级20/中级10/高级2）：说明按 id 解析，数量从货架取回
                if (AdventureLogMileageShop.TryParseBadgeItemId(id, out var bJob, out var bRar))
                {
                    string tierName = MercStarSystem.BadgeTierDisplayName(MercStarDefs.BadgeTierOf(bRar));
                    int bAmt = 0;
                    var shop = AdventureLogMileageShop.Items;
                    for (int i = 0; i < shop.Length; i++)
                        if (shop[i].Id == id) { bAmt = shop[i].Amount; break; }
                    return bJob + "徽记（" + tierName + "）×" + bAmt
                        + "，用于" + MercStarDefs.BadgeTierOf(bRar) + "品质佣兵升星。每周补货一次，每周限购 1 次。";
                }
                Debug.LogError($"[Phase3Panel] 里程商店商品 {id} 缺说明文案（ShopItemDesc 未收录）");
                return "";
        }
    }

    /// <summary>填充第 rowIdx 行（杖 / 武器里程奖励 / 商品条目），行必激活。</summary>
    void FillShopRow(int rowIdx, ShopEntry e)
    {
        if (rowIdx < 0 || rowIdx >= _rowPool.Count || _rowPool[rowIdx] == null) return;
        _rowPool[rowIdx].SetActive(true);
        // 图标信息框按「当前这一行展示的条目」取内容；条目会按已兑/未兑重排，必须每次填行时刷新
        PadRowList(_rowEntries, rowIdx);
        _rowEntries[rowIdx] = e;

        if (e.IsStaff)
        {
            // 【2026-11-29 主人拍板】杖行改成「同一把武器重复购买逐档升阶」：白→绿→蓝→橙。
            // 取消原 Lv2 一次性领取口径；档位真源 = SpecialWeapons.GetStaffTier()，
            // 按钮可点判据与发货出口共用 SpecialWeapons.CanUpgradeStaff，不在面板另写一份。
            int tier = SpecialWeapons.GetStaffTier();
            int nextTier = tier + 1;
            bool maxed = tier >= SpecialWeapons.StaffTierMax;
            bool can = SpecialWeapons.CanUpgradeStaff(out _);
            Rarity shownRarity = SpecialWeapons.RarityForTier(Mathf.Max(1, tier));
            string rarityHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Get(shownRarity));
            string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
            if (_actionLabels[rowIdx] != null)
                // 行内 Label 收窄（prefab 宽 230）：分隔空格用半角，防长行折行被裁
                _actionLabels[rowIdx].text = maxed
                    ? $"<color=#{rarityHex}>{SpecialWeapons.InstanceNameForTier(tier)}</color> <color=#{priceHex}>已满阶</color>"
                    : $"<color=#{rarityHex}>{SpecialWeapons.InstanceNameForTier(Mathf.Max(1, tier))}</color> <color=#{priceHex}>需{SpecialWeapons.CostForTier(nextTier)}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                _countTexts[rowIdx].text = maxed ? "已满阶" : (tier > 0 ? "升阶" : "购买");
                _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null)
            {
                var tpl = SpecialWeapons.EnsureTwilightTemplate();
                var sp = tpl != null ? tpl.icon : null;
                if (sp == null) Debug.LogError("[Phase3Panel] 暮火之杖图标缺失（iconFileName=New_Weapon_03）");
                _icons[rowIdx].sprite = sp;
            }

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, can);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                _exchangeBtns[rowIdx].onClick.AddListener(() => OpenMileageUpgradePopup(true, 0));
            }
            SetRowRedDot(rowIdx, can);   // 可兑换（点数够且未满阶）→ 行红点
            return;
        }

        if (e.IsWeapon)
        {
            // 2026-11-29 主人拍板：盾/弓与法杖同款逐档进化；门槛盾100/弓120 只作首购锚点，
            // 后续每档价格走三把武器共用表。累计里程决定等级，扣的是可消费钱包。
            var m = AdventureLogMileage.WeaponMilestones[e.WeaponIndex];
            int tier = AdventureLogMileage.GetMilestoneTier(m.GrantKey);
            int nextTier = tier + 1;
            bool maxed = tier >= SpecialWeapons.StaffTierMax;
            bool can = AdventureLogMileage.CanUpgradeMilestone(m, out _);

            Rarity shownRarity = SpecialWeapons.RarityForTier(Mathf.Max(SpecialWeapons.StaffTierWhite, tier));
            string shownHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Get(shownRarity));
            string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
            string shownName = WeaponAffixSystem.RarityPrefix(shownRarity) + m.Label;
            if (_actionLabels[rowIdx] != null)
                // 行内 Label 收窄（prefab 宽 230）：分隔空格用半角，防长行折行被裁
                _actionLabels[rowIdx].text = maxed
                    ? $"<color=#{shownHex}>{shownName}</color> <color=#{priceHex}>已满阶</color>"
                    : $"<color=#{shownHex}>{shownName}</color> <color=#{priceHex}>需{SpecialWeapons.CostForTier(nextTier)}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                _countTexts[rowIdx].text = maxed ? "已满阶" : (tier > 0 ? "升阶" : "购买");
                _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null)
            {
                var tpl = ConfigManager.Instance != null ? ConfigManager.Instance.GetEquipTemplate(m.TemplateId) : null;
                if (tpl == null)
                    Debug.LogError($"[Phase3Panel] 武器里程奖励模板缺失：{m.TemplateId}");
                _icons[rowIdx].sprite = tpl != null ? tpl.icon : null;
            }

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, can);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                int weaponIdx = e.WeaponIndex;
                _exchangeBtns[rowIdx].onClick.AddListener(() => OpenMileageUpgradePopup(false, weaponIdx));
            }
            SetRowRedDot(rowIdx, can);   // 同杖行：可进化才亮
            return;
        }

        if (e.IsCurrencyItem)
        {
            FillCurrencyShopRow(rowIdx, e.CurrencyItemIndex);
            return;
        }

        int idx = e.ItemIndex;
        var item = AdventureLogMileageShop.Items[idx];

        if (e.IsDailyGift)
        {
            // 2026-10-27 主人拍板：每日随机传奇礼物行（限量 1，里程点数兑换，发好感礼物仓）
            var gift = AdventureLogMileageShop.GetDailyLegendaryGift();
            bool bought = AdventureLogMileageShop.IsDailyLegendaryBoughtToday();
            bool canBuyDaily = AdventureLogMileageShop.CanBuyDailyLegendaryGift(out _);
            string legHex = MercFavorDefs.QualityColorHex(MercFavorDefs.GiftQuality.Legendary);
            if (_actionLabels[rowIdx] != null && gift != null)
                // 2026-11-01 配合 Label 收窄（prefab 宽 470→230）：分隔空格　→ 半角
                // 【2026-11-29】礼物类商品名统一「礼物·」前缀（与金币/钻石店同口径）
                _actionLabels[rowIdx].text = $"<color=#{legHex}>礼物·{gift.Name}</color> <color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{AdventureLogMileageShop.DailyLegendaryCost}点</color>";

            if (_countTexts[rowIdx] != null)
            {
                // 2026-11-01 主人拍板：按钮只放「购买」（价格已在左边条上），兑完显「已兑」
                _countTexts[rowIdx].text = bought ? "已兑" : "购买";
                _countTexts[rowIdx].color = canBuyDaily ? _countBaseColors[rowIdx] : DisabledColor;
            }

            if (_icons[rowIdx] != null && gift != null && MercFavorDefs.TryGetGift(gift.DefId, out var gdef))
                _icons[rowIdx].sprite = LoadResIcon(gdef.IconPath);

            if (_exchangeBtns[rowIdx] != null)
            {
                SetExchangeState(rowIdx, canBuyDaily);
                _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
                _exchangeBtns[rowIdx].onClick.AddListener(() =>
                {
                    if (!AdventureLogMileageShop.TryBuyDailyLegendaryGift(out string msg))
                    {
                        UIManager.Instance?.ShowToast(msg ?? "无法兑换");
                        return;
                    }
                    // 【2026-11-12】购买也走「获得奖励」窗；图标取本行已填好的那张
                    var icon = _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
                    RewardPopupUI.ShowClaimGoods(icon, "礼物·" + (gift != null ? gift.Name : "传奇礼物") + " ×1");
                    RefreshPanel(false);
                    _host?.RefreshAfterPhase3();   // 补上宿主刷新：里程点数 / 红点跟着变
                });
            }
            SetRowRedDot(rowIdx, canBuyDaily);   // 今天的传奇礼物买得起且未兑 → 行红点
            return;
        }

        bool canBuy = AdventureLogMileageShop.CanBuy(idx, out _);
        int remain = AdventureLogMileageShop.RemainThisWeek(item);

        // Label：只写名称 + 消耗点数 + 本周余量，不含在按钮上（2026-11-01 主人拍板：消耗的点放左边条，按钮只放「购买」）；
        // 名称按稀有度变色（2026-10-24 主人拍板），价格仍走价格亮金
        if (_actionLabels[rowIdx] != null)
        {
            string nameHex = ColorUtility.ToHtmlStringRGB(ShopItemLabelColor(item.Id));
            // 2026-11-01 配合 Label 收窄（prefab 宽 470→230）：分隔空格　→ 半角、「本周余」→「余」，防长行折行被裁
            _actionLabels[rowIdx].text = $"<color=#{nameHex}>{item.Name}</color> <color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{item.CostPoints}点</color> 余{remain}/{item.WeeklyLimit}";
        }

        // 按钮文字：只放「购买」，兑完显「已兑完」；每周领完或点数不足 → 置灰
        if (_countTexts[rowIdx] != null)
        {
            _countTexts[rowIdx].text = remain <= 0 ? "已兑完" : "购买";
            _countTexts[rowIdx].color = canBuy ? _countBaseColors[rowIdx] : DisabledColor;
        }

        // Icon：物品图标
        if (_icons[rowIdx] != null) _icons[rowIdx].sprite = ShopIconFor(item.Id);

        // 兑换按钮：可领可付才可点，否则整钮置灰（点数不足 / 本周限购完都走同一出口）
        if (_exchangeBtns[rowIdx] != null)
        {
            SetExchangeState(rowIdx, canBuy);
            _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
            _exchangeBtns[rowIdx].onClick.AddListener(() =>
            {
                if (!AdventureLogMileageShop.TryBuy(idx, out string msg))
                {
                    UIManager.Instance?.ShowToast(msg ?? "无法兑换");
                    return;
                }
                // 【2026-11-12】购买也走「获得奖励」窗；图标取本行已填好的那张
                var icon = _icons[rowIdx] != null ? _icons[rowIdx].sprite : null;
                RewardPopupUI.ShowClaimGoods(icon, item.Name + " ×" + item.Amount);
                RefreshPanel(false);
                _host?.RefreshAfterPhase3();   // 补上宿主刷新：里程点数 / 红点跟着变
            });
        }
        SetRowRedDot(rowIdx, canBuy);   // 点数够 + 本周有余量 → 行红点
    }

    /// <summary>
    /// 填金币/钻石店商品行（2026-11-29 上架）。逻辑与里程商品行同构，但数据源=AdventureLogCurrencyShop、
    /// 无周限计数、货币=金币/钻石。钻石店扣费走二次确认门（DiamondSpendGate），金币店直接扣。
    /// </summary>
    void FillCurrencyShopRow(int rowIdx, int itemIndex)
    {
        bool isGold = _shopTab == ShopTab.Gold;
        var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
        if (itemIndex < 0 || itemIndex >= goods.Length) return;
        var item = goods[itemIndex];
        string unit = isGold ? "金" : "钻";

        // Label：名称按礼物稀有度变色（复用里程店色板口径）；价格用亮金
        if (_actionLabels[rowIdx] != null)
        {
            string nameHex = ColorUtility.ToHtmlStringRGB(CurrencyItemLabelColor(item));
            _actionLabels[rowIdx].text = $"<color=#{nameHex}>{item.Name}</color> "
                + $"<color=#{ColorUtility.ToHtmlStringRGB(PriceColorHex)}>{item.Price}{unit}</color>";
        }

        // 按钮：只放「购买」（无限购，不会「已兑完」）；余额不足才置灰
        bool can = AdventureLogCurrencyShop.CanBuy(item, out _);
        if (_countTexts[rowIdx] != null)
        {
            _countTexts[rowIdx].text = "购买";
            _countTexts[rowIdx].color = can ? _countBaseColors[rowIdx] : DisabledColor;
        }

        if (_icons[rowIdx] != null) _icons[rowIdx].sprite = CurrencyItemIcon(item);

        if (_exchangeBtns[rowIdx] != null)
        {
            SetExchangeState(rowIdx, can);
            _exchangeBtns[rowIdx].onClick.RemoveAllListeners();
            int idx = itemIndex;   // lambda 捕获当前值，不随循环变
            _exchangeBtns[rowIdx].onClick.AddListener(() => BuyCurrencyItem(idx));
        }
        // 【2026-11-29】行红点：广告接入且还能看广告领该货币、且这件买得起 → 亮（=主人说的「后期可看广告的」）
        SetRowRedDot(rowIdx, AdventureLogCurrencyShop.RowDotAllowed(isGold, item));
    }

    /// <summary>货币店购买：金币直接扣；钻石先过二次确认门、确认回调里才扣费发货（fail-closed）。</summary>
    void BuyCurrencyItem(int itemIndex)
    {
        bool isGold = _shopTab == ShopTab.Gold;
        var goods = AdventureLogCurrencyShop.ItemsOf(isGold);
        if (itemIndex < 0 || itemIndex >= goods.Length) return;
        var item = goods[itemIndex];
        // 商品名本身已含数量（礼物·香蕉×3 / 马库斯碎片×5 / 狂战徽记·低×20），这里不再拼「×N」防重复。
        string nameText = item.Name;

        if (isGold)
        {
            if (!AdventureLogCurrencyShop.TryBuyGold(item, out string goldMsg))
            {
                UIManager.Instance?.ShowToast(goldMsg ?? "购买失败");
                return;
            }
            ShowCurrencyReward(itemIndex, nameText);
            return;
        }

        // 钻石：二次确认门（余额不足直接 Toast 不弹窗；充足弹双按钮，确认后才执行回调）
        DiamondSpendGate.Request(item.Name, $"购买{nameText}。", item.Price, () =>
        {
            if (!AdventureLogCurrencyShop.TryBuyDiamondConfirmed(item, out string dgMsg))
            {
                UIManager.Instance?.ShowToast(dgMsg ?? "购买失败");
                return;
            }
            ShowCurrencyReward(itemIndex, nameText);
        });
    }

    /// <summary>货币店购买成功：弹奖励窗 + 刷新面板（不回顶）+ 宿主刷新余额/红点。</summary>
    void ShowCurrencyReward(int itemIndex, string nameText)
    {
        var goods = AdventureLogCurrencyShop.ItemsOf(_shopTab == ShopTab.Gold);
        var icon = itemIndex >= 0 && itemIndex < _icons.Count && _icons[itemIndex] != null
            ? _icons[itemIndex].sprite : null;
        RewardPopupUI.ShowClaimGoods(icon, nameText);
        RefreshPanel(false);
        _host?.RefreshAfterPhase3();
    }

    /// <summary>货币店商品名颜色：传奇礼物=传奇金、稀有礼物=稀有蓝、卷轴按档；碎片按佣兵稀有度、徽记按档位；其余奶油。</summary>
    static Color CurrencyItemLabelColor(AdventureLogCurrencyShop.ShopItem item)
    {
        switch (item.Kind)
        {
            case AdventureLogCurrencyShop.RewardKind.Gift:
                if (MercFavorDefs.TryGetGift(item.DefId, out var gdef))
                {
                    if (gdef.Quality == MercFavorDefs.GiftQuality.Legendary) return RarityPalette.Legendary;
                    if (gdef.Quality == MercFavorDefs.GiftQuality.Rare) return RarityPalette.Rare;
                }
                break;
            case AdventureLogCurrencyShop.RewardKind.Fragment:
                // 碎片按该佣兵稀有度上色（传奇金 / 稀有蓝 / 普通奶油），与背包碎片格观感一致
                if (MercRosterDefs.TryGetByHireId(item.DefId, out var mdef))
                {
                    if (mdef.Rarity == MercRosterDefs.MercRarity.Legendary) return RarityPalette.Legendary;
                    if (mdef.Rarity == MercRosterDefs.MercRarity.Rare) return RarityPalette.Rare;
                }
                break;
            case AdventureLogCurrencyShop.RewardKind.Badge:
                if (item.Tier == "传奇") return RarityPalette.Legendary;
                if (item.Tier == "稀有") return RarityPalette.Rare;
                break;
            case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                return RarityPalette.Rare;   // 高级招募卷轴
            case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                break;                       // 普通卷轴保持奶油原色
        }
        return CreamColor;
    }

    /// <summary>货币店商品图标：卷轴走通用图；礼物走 MercFavorDefs.IconPath；碎片走碎片底版；徽记走 JobBadge。</summary>
    static Sprite CurrencyItemIcon(AdventureLogCurrencyShop.ShopItem item)
    {
        switch (item.Kind)
        {
            case AdventureLogCurrencyShop.RewardKind.ScrollCommon:
                return CommonIconSprites.Load("icon_hire_scroll");
            case AdventureLogCurrencyShop.RewardKind.ScrollLegendary:
                var adv = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
                return adv != null ? adv : CommonIconSprites.Load("icon_hire_scroll");
            case AdventureLogCurrencyShop.RewardKind.Gift:
                if (MercFavorDefs.TryGetGift(item.DefId, out var gdef))
                    return LoadResIcon(gdef.IconPath);
                break;
            case AdventureLogCurrencyShop.RewardKind.Fragment:
                // 【2026-11-29 主人「本命碎片商品没有佣兵的头像」】先取该佣兵头像（MercPortraitSprites 统一出口），
                // 让玩家一眼认出是谁的碎片；头像缺失才退回碎片底版（按稀有度取色）。
                {
                    var head = MercPortraitSprites.GetHead(item.DefId);
                    if (head != null) return head;
                    string pic = "普通";
                    if (MercRosterDefs.TryGetByHireId(item.DefId, out var mdef2))
                    {
                        if (mdef2.Rarity == MercRosterDefs.MercRarity.Legendary) pic = "传奇";
                        else if (mdef2.Rarity == MercRosterDefs.MercRarity.Rare) pic = "稀有";
                    }
                    return LoadResIcon("UI/Icons/MercFragmentBase/" + pic + "碎片");
                }
            case AdventureLogCurrencyShop.RewardKind.Badge:
                // 徽记图 = JobBadge/{职业}{档位}（普通/稀有/传奇），与里程店徽记同图
                return LoadResIcon(ContentPaths.Icons.JobBadge + "/" + item.DefId + item.Tier);
        }
        Debug.LogError($"[Phase3Panel] 货币店商品 {item.Id} 图标缺失");
        return null;
    }

    /// <summary>
    /// 【2026-11-29 主人反馈「里程商店的数后面加里程点数图标」】运行时在 Body 下挂图标，
    /// 按第一行数字末尾定位；不改 prefab。数字位数变化会随每次刷新重定位。
    /// </summary>
    void EnsureShopMileageIcon(int points)
    {
        var sp = CommonIconSprites.Mileage();
        if (sp == null || _body == null) return;
        if (_shopMileageIcon == null)
        {
            _shopMileageIcon = UiFactory.NewImage(_body.transform, "ShopMileagePointIcon", Color.white);
            var rt = _shopMileageIcon.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);   // Body 中心，与 MiddleLeft 正文同一坐标系
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40f, 40f);   // 【2026-11-29 主人反馈「图标大点」】原 28
            _shopMileageIcon.preserveAspect = true;
            _shopMileageIcon.raycastTarget = false;
        }
        _shopMileageIcon.sprite = sp;
        _shopMileageIcon.gameObject.SetActive(true);

        // 【2026-11-29 主人反馈「图标被数字挡住，应在数字右边」】真根因：上一版量含 <size=36> 富文本的
        // 整行 preferredWidth，TextGenerator 对富文本标签的宽度口径偏小 → 图标落回数字里。
        // 修法：拆两段按各自字号量——前缀「日志里程点数：」用正文 24，数字用 size=36，相加即数字右缘。
        // 不读 TextGenerator 字符表（本引擎无 chars 属性）；只量宽，不写死任何坐标。
        var settings = _body.GetGenerationSettings(new Vector2(99999f, 99999f));
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        var gen = _body.cachedTextGeneratorForLayout;
        float ppu = _body.pixelsPerUnit > 0.01f ? _body.pixelsPerUnit : 1f;
        // 【2026-11-29 主人「图标太靠上」】总量三行文本高（在改 fontSize 前量，保留正文 24 基准），
        // 用于算第一行中心 Y；原代码把「第一行行高」当成「第一行中心」，图标被顶到面板顶。
        float bodyTextH = gen.GetPreferredHeight(_body.text, settings) / ppu;
        float prefixW = gen.GetPreferredWidth("日志里程点数：", settings) / ppu;
        settings.fontSize = 36;   // 与 pointsLine 的 <size=36> 同字号
        float numW = gen.GetPreferredWidth(points.ToString(), settings) / ppu;
        float lineW = prefixW + numW;
        if (lineW <= 0f) lineW = _body.rectTransform.rect.width * 0.77f;   // 字体首帧未就绪兜底
        // 【2026-11-29 主人「图标太靠上」】Body 是 MiddleLeft（垂直居中）：
        // 三行整体居中于 rect，第一行中心 = 总高/2 - 第一行行高/2（不是行高本身）。
        // 原写 firstLineH=36*lineSpacing=54 当 Y → 图标顶到第一行的上沿之上，看着「太靠上」。
        float firstLineH = 36f * Mathf.Max(1f, _body.lineSpacing);
        float firstLineCenterY = bodyTextH > firstLineH
            ? (bodyTextH - firstLineH) * 0.5f : firstLineH * 0.5f;
        float x = lineW - _body.rectTransform.rect.width * 0.5f + 20f + 6f;   // 图标半宽 20 + 6 呼吸
        _shopMileageIcon.rectTransform.anchoredPosition = new Vector2(x, firstLineCenterY);
    }

    /// <summary>
    /// 里程商店三把武器（杖/盾/弓）共用的进化确认弹窗（2026-11-29 主人拍板）。
    /// 内容四块：下一档名字 / 属性 / 「可升阶」 / 花费，按钮首次「购买」、之后「升阶」。
    /// 成功不关窗：图标播一次佣兵升级同款粒子 + 属性原地刷新为下一档，玩家可继续连点；
    /// toast 由发货出口统一弹，满阶或点数不足才关窗。
    /// </summary>
    void OpenMileageUpgradePopup(bool isStaff, int weaponIdx)
    {
        var mile = isStaff ? default(AdventureLogMileage.WeaponMilestone) : AdventureLogMileage.WeaponMilestones[weaponIdx];
        string grantKey = isStaff ? SpecialWeapons.GrantKey : mile.GrantKey;
        int cur = isStaff ? SpecialWeapons.GetStaffTier() : AdventureLogMileage.GetMilestoneTier(grantKey);
        bool can = isStaff ? SpecialWeapons.CanUpgradeStaff(out _)
                           : AdventureLogMileage.CanUpgradeMilestone(mile, out _);
        if (!can)
        {
            UIManager.Instance?.ShowToast(cur >= SpecialWeapons.StaffTierMax ? "已达最高品阶" : "暂不可进化");
            return;
        }

        int next = cur + 1;
        int cost = SpecialWeapons.CostForTier(next);
        Rarity nextRarity = SpecialWeapons.RarityForTier(next);
        // 【2026-11-29 主人反馈「重要字变色、排版别都混在一起」】属性行与花费数字走亮金，
        // 三块信息之间插空行分组（Body 字号 25、行距 1.2 → 4 行），不压到上移后的按钮区。
        // 【2026-11-29 主人反馈「标题已写兑换暮火之杖，图标下面别再写名字」】武器名整行删掉。
        // 富文本预制体已开 m_RichText: 1。
        string goldHex = ColorUtility.ToHtmlStringRGB(RarityPalette.Gold);
        string priceHex = ColorUtility.ToHtmlStringRGB(PriceColorHex);
        // 【2026-11-29 主人反馈「文案有点少 / 把 50 点数放到购买按钮上面」】
        // 正文只留属性（主属性 + 模板副属性 + 下一阶变化）与「兑换后自动装备」；价格行改走 ShowChoice 的
        // priceLabel/priceIcon，挂按钮上方。值与发货实例同源（TierMainValue / 模板 baseAttr），不写死。
        string body = $"<color=#{goldHex}>{UpgradeAttrLine(isStaff, weaponIdx, cur, next)}</color>";

        // 【2026-11-29 主人拍板】里程商店三把武器的弹窗底框换成像素幻想宠物头像框（九宫格切片现成）。
        var frameSp = Resources.Load<Sprite>("UI/Pet/像素幻想宠物头像框");
        if (frameSp == null) Debug.LogError("[Phase3Panel] 里程商店弹窗底框缺图 UI/Pet/像素幻想宠物头像框");
        StaminaConfirmPopup.ShowChoice(
            isStaff ? "兑换暮火之杖" : "兑换里程武器",
            body,
            cur <= 0 ? "购买" : "升阶",
            "取消",
            () =>
            {
                bool ok;
                string msg;
                int newTier;
                if (isStaff) ok = SpecialWeapons.TryUpgradeStaff(out msg, out newTier);
                else ok = AdventureLogMileage.TryUpgradeMilestone(weaponIdx, out msg, out newTier, out _);
                if (!ok) { UIManager.Instance?.ShowToast(msg ?? "进化失败，请稍后重试"); return; }

                // 成功 toast 已在发货出口统一弹；粒子挂在弹窗图标节点上才有弹窗层级。
                var iconRoot = StaminaConfirmPopup.NoticeIconRoot;
                if (iconRoot != null) StartCoroutine(MileageUpgradeFx.PlayOnce(iconRoot));
                RefreshPanel(false);
                _host?.RefreshAfterPhase3();

                bool canNext = isStaff ? SpecialWeapons.CanUpgradeStaff(out _)
                                       : AdventureLogMileage.CanUpgradeMilestone(mile, out _);
                // 还能继续进化就原地刷新弹窗下一档；满阶 / 点数不足才收窗。
                if (newTier < SpecialWeapons.StaffTierMax && canNext)
                    OpenMileageUpgradePopup(isStaff, weaponIdx);
                else
                    StaminaConfirmPopup.Close();
            },
            null, null, keepOpenOnOk: true, icon: NextTierIcon(isStaff, weaponIdx), panelSprite: frameSp,
            // 【2026-11-29 主人「图标和下面正文往下移一行」】图标与正文同一参数整体下移：
            // 30 → 60（正文行高 25×1.2=30，正好一行）；bodyShift 只管正文额外微调，保持 12 不动。
            minPanelHeight: 560f, panelPpu: 0.41f, bodyExtraShift: 60f,
            iconFrame: EquipRarityFrame.SpriteOf(nextRarity), buttonLift: 40f, buttonCenter: 0.30f,
            titleDrop: 50f, priceIcon: CommonIconSprites.Mileage(), bodyShift: 12f,
            priceLabel: $"需 <color=#{priceHex}><b>{cost}</b></color>",
            titleColor: RarityPalette.Get(nextRarity));
    }

    /// <summary>弹窗图标：同一把武器各档位共用模板图标，走模板真源，不手写路径。</summary>
    Sprite NextTierIcon(bool isStaff, int weaponIdx)
    {
        var tpl = isStaff ? SpecialWeapons.EnsureTwilightTemplate()
                          : ConfigManager.Instance?.GetEquipTemplate(AdventureLogMileage.WeaponMilestones[weaponIdx].TemplateId);
        return tpl != null ? tpl.icon : null;
    }

    /// <summary>
    /// 弹窗属性行：直接读档位目标值（<see cref="SpecialWeapons.TierMainValue"/>），
    /// 与发货实例同一真源 —— 不能再用「模板值×稀有度系数」，那样弹窗显示 5→9、实际发 36→46，玩家一眼看出对不上。
    /// 只展示确定性主属性，不展开随机词条。
    /// </summary>
    string UpgradeAttrLine(bool isStaff, int weaponIdx, int cur, int next)
    {
        var tpl = isStaff ? SpecialWeapons.EnsureTwilightTemplate()
                          : ConfigManager.Instance?.GetEquipTemplate(AdventureLogMileage.WeaponMilestones[weaponIdx].TemplateId);
        if (tpl == null) return "属性随品阶提升";
        AttrType main = isStaff ? AttrType.MagicAttack
                      : (weaponIdx == 0 ? AttrType.Defense : AttrType.Attack);
        float newVal = SpecialWeapons.TierMainValue(next, main);
        // 【2026-11-29 主人「第一次购买只显示当前的攻击和属性；已经进阶时显示对比的属性」】
        // 首购 cur=0（还没武器）：只写新武器当前档属性，不写 0 → 36 这种凭空对比；
        // 已拥有后再升阶才写「当前档 → 下一档」的真实对比。
        // 副属性从模板 baseAttr 真源逐条列（暮火之杖 asset 有攻速 5%；盾/弓只有主属性一条，自动不显示）。
        float oldVal = cur <= 0 ? 0f : SpecialWeapons.TierMainValue(cur, main);
        // 【2026-11-29 主人选方案 B「文案太简单」】属性行加语义标签：「当前」指本档位数值，
        // 副属性用 + 表增益；末行「兑换后自动装备」与发货出口一致（两处发货都 TryEquipDirect）。
        string line = cur <= 0
            ? $"当前{EquipUiText.Attr(main)} {newVal:0}"
            : $"当前{EquipUiText.Attr(main)} {oldVal:0} → {newVal:0}";
        if (tpl.baseAttr != null)
        {
            foreach (var b in tpl.baseAttr)
            {
                if (b == null || b.attrType == main) continue;   // 主属性已按档位真源显示，不重复
                // 【2026-11-29 主人「副属性改成按档位显示，跟弹窗一致」】副属性也乘档位稀有度系数
                // （不含随机星级），与发货实例 OverrideTierSubAttrs 同一乘数，弹窗值 = 穿上值。
                float subVal = b.value * SpecialWeapons.TierSubAttrMul(next);
                string extra = $"{EquipUiText.Attr(b.attrType)} +{EquipUiText.Value(b.attrType, subVal, b.isPercent)}";
                // 【2026-11-29 主人「正文都挤到一起」】副属性前插空行分组，与主属性行拉开。
                if (!line.Contains(extra)) line += "\n\n" + extra;
            }
        }
        return line + "\n兑换后自动装备";
    }

    /// <summary>
    /// 里程商店商品名的稀有度文字色（2026-10-24 主人拍板：列表里的字按稀有度变）。
    /// 高级招募卷轴 / 天赋石（主人点名算稀有）与遗忘药水（同档周限 1 高稀有消耗品）= 稀有蓝；
    /// 其余商品保持预制体奶油原色（普通档不改观感）。色值只问 RarityPalette 唯一口径，不在这里抄 hex。
    /// </summary>
    static Color ShopItemLabelColor(string itemId)
    {
        // 【2026-11-13】法系徽记三档按稀有度变色（沿用 10-24 拍板「列表里的字按稀有度变」）：
        // 中级=稀有蓝、高级=传奇金，低级保持奶油原色。
        if (AdventureLogMileageShop.TryParseBadgeItemId(itemId, out _, out var bRar))
        {
            if (bRar == MercRosterDefs.MercRarity.Legendary) return RarityPalette.Legendary;
            if (bRar == MercRosterDefs.MercRarity.Rare) return RarityPalette.Rare;
            return CreamColor;
        }
        switch (itemId)
        {
            case "scroll_l":       // 高级招募卷轴（招募传奇佣兵）
            case "mats_3":         // 天赋石×3
            case "forget_potion":  // 遗忘药水（洗天赋，500 点/周限 1）
                return RarityPalette.Rare;
            default:
                return CreamColor;
        }
    }

    /// <summary>商品图标：按商品 Id 取项目通用图标（取不到报错，不兜底图）。</summary>
    static Sprite ShopIconFor(string id)
    {
        switch (id)
        {
            case "gold_bag": return CommonIconSprites.Load("icon_gold");
            case "mats_3": return CommonIconSprites.Load("icon_talent_stone");
            case "stamina_1": return LoadResIcon("UI/Art/Icons/Common/icon_stamina_potion");
            case "scroll_c": return CommonIconSprites.Load("icon_hire_scroll");
            // 高级招募卷轴：主人 2026-10-17 新图（与战斗掉落同图），缺了回退普通雇佣卷轴
            case "scroll_l":
                var adv = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
                return adv != null ? adv : CommonIconSprites.Load("icon_hire_scroll");
            // 遗忘药水（2026-10-21 主人拍板：洗天赋消耗道具，里程商店 500 点/周限 1）
            case "forget_potion": return LoadResIcon("UI/Art/Icons/Common/yiwangyaoshui");
            default:
                // 2026-11-13 法系徽记三档：图标文件「{职业}{档位}.png」（6 职业 × 3 档已齐），按 id 解析职业+档位
                if (AdventureLogMileageShop.TryParseBadgeItemId(id, out var iJob, out var iRar))
                    return LoadResIcon(ContentPaths.Icons.JobBadge + "/" + iJob + MercStarDefs.BadgeTierOf(iRar));
                Debug.LogError($"[Phase3Panel] 里程商店商品 {id} 缺图标配置（ShopIconFor 未收录）");
                return null;
        }
    }

    static Sprite LoadResIcon(string resPath)
    {
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null) Debug.LogError($"[Phase3Panel] 缺图标 Resources/{resPath}");
        return sp;
    }
}
