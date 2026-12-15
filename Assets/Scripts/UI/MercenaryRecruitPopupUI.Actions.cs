using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 交互与结算：按钮绑定、雇佣按钮、刷新按钮、招募成功处理、概率说明弹窗。
/// 【2026-10-23 主人拍板】原 MercenaryRecruitPopupUI.cs 已 1461 行（项目约定 >600 行必须拆），
/// 按职责切成 5 个 partial，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class MercenaryRecruitPopupUI : MonoBehaviour
{

    void WireOnce()
    {
        if (_wired) return;
        _wired = true;
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (refreshButton != null) refreshButton.onClick.AddListener(OnRefresh);
        if (infoButton != null) infoButton.onClick.AddListener(ShowRecruitOdds);   // 2026-10-17：info 改弹概率公示（口径与实际随机一致）；旧规则面板 ShowInfo 保留未删

        for (int i = 0; i < cards.Length; i++)
        {
            int idx = i;
            var c = cards[i];
            if (c == null || c.root == null) continue;
            // 【2026-10-19 主人拍板】卡上按钮不隐藏，点击必给反馈：
            // 金币钮/卷钮 → 买得起弹「佣兵信息」确认弹窗（购买/取消），不够弹字提示；
            // 点卡其余区域 → 直接看「佣兵信息」弹窗（购买在弹窗里走同一确认口径）。
            if (c.goldButton != null)
            {
                c.goldButton.onClick.RemoveAllListeners();
                c.goldButton.onClick.AddListener(() => OnBuyButtonClicked(idx));
            }
            if (c.scrollButton != null)
            {
                c.scrollButton.onClick.RemoveAllListeners();
                c.scrollButton.onClick.AddListener(() => OnBuyButtonClicked(idx));
            }
            var rootBtn = c.root.GetComponent<Button>();
            if (rootBtn == null) rootBtn = c.root.AddComponent<Button>();
            rootBtn.onClick.RemoveAllListeners();
            rootBtn.onClick.AddListener(() => OnCardClicked(idx));
        }
    }

    /// <summary>
    /// 卡上购买钮点击（2026-10-19 主人拍板）：先按货币口径查够不够 ——
    /// 普通=金币（不够弹「金币不足」）；稀有=普通卷、传奇=稀有卷（不够弹「道具不足」）；
    /// 够才弹「佣兵信息」确认弹窗（是否购买）。购买 = 首次获得永久解锁进「已拥有」；
    /// 【2026-10-25 主人拍板】已拥有的候选也可购买 = 重复获得转本命碎片（获取碎片途径）。
    /// </summary>
    void OnBuyButtonClicked(int index)
    {
        // 【2026-12-15】免费强抽：必须先用掉那一次专属免费刷新，才允许挑人
        // （首屏三张故意不含羁绊候选，教学点是「刷新 → 认出能成羁绊的那张」）。
        if (_freeDraw && !_freeRefreshUsed)
        {
            UIManager.Instance?.ShowToast("先点下方「免费刷新」换一批，再免费挑人", force: true);
            return;
        }
        if (index < 0 || index >= _offers.Count || _offers[index] == null)
        {
            UIManager.Instance?.ShowToast("无效的佣兵");
            return;
        }
        var offer = _offers[index];
        var rarity = MercHireSession.OfferRarity(offer);
        bool isCommon = rarity == MercRosterDefs.MercRarity.Common;
        // 【2026-12-15】免费强抽不查金币/卷轴：本次三选一由第 8 关首通赠送。
        if (!_freeDraw)
        {
            if (isCommon)
            {
                // 【2026-10-31】判定统一走单一出口 MercHireSession.CanAffordOffer（与卡钮变红/弹窗购买钮同源）
                if (!MercHireSession.CanAffordOffer(offer))
                {
                    UIManager.Instance?.ShowToast("金币不足");
                    return;
                }
            }
            else if (!MercHireSession.HasScrollFor(rarity))
            {
                UIManager.Instance?.ShowToast("道具不足");
                return;
            }
        }

        // 买得起 → 弹确认（佣兵信息 + 购买/取消，购买钮带货币价格）
        MercObtainPopupUI.ShowForRecruit(offer, () => TryHireOffer(offer, index), _freeDraw);
    }

    /// <summary>点招募卡：弹佣兵信息弹窗（MercObtainPopupUI），弹窗内「购买」回调 TryHireOffer。</summary>
    void OnCardClicked(int index)
    {
        if (_freeDraw && !_freeRefreshUsed)
        {
            UIManager.Instance?.ShowToast("先点下方「免费刷新」换一批，再免费挑人", force: true);
            return;
        }
        if (index < 0 || index >= _offers.Count || _offers[index] == null) return;
        var offer = _offers[index];
        MercObtainPopupUI.ShowForRecruit(offer, () => TryHireOffer(offer, index), _freeDraw);
    }

    void OnRefresh()
    {
        // 【2026-12-15】免费强抽专属的一次刷新：不扣钻、不占广告、不占每日 2 次，刷新后三张必含羁绊候选。
        if (_freeDraw)
        {
            if (_freeRefreshUsed)
            {
                UIManager.Instance?.ShowToast("免费刷新已经用过了，挑一位吧", force: true);
                return;
            }
            _freeRefreshUsed = true;
            RerollOffers();
            RefreshAll();
            UIManager.Instance?.ShowToast("免费刷新完成：三张里必有一位能组成羁绊", force: true);
            ScheduleNextIdleBanter();
            return;
        }
        // 手动刷新：每天 2 次（免费手动刷新已取消 —— 候选由 3 小时到点自动重掷，见 EnsureOffersFresh）。
        if (!MercHireSession.CanDiamondRefresh(out _, out int cost))
        {
            // 【2026-10-24 主人拍板】钻石/广告次数用光：按钮保持可点，点击弹这句
            UIManager.Instance?.ShowToast("已无刷新次数 请明天再试", force: true);
            return;
        }

        // 【2026-11-25 主人拍板「双通道 · 先广告后钻石」】广告能播 → 看广告免费刷新（不扣钻）；
        // 播不了（未接 / 空广告位 / 远程急停）→ 原样走下面那条钻石确认门，逻辑一行没删。
        if (AdGateway.Ready)
        {
            AdGateway.TryWatch(AdGateway.PlacementMercRefresh, ok =>
            {
                if (!ok)
                {
                    UIManager.Instance?.ShowToast("激励未完成，未刷新", force: true);
                    return;
                }
                // 广告窗口期可能跨天 / 次数被别处吃掉：回调内重对，绝不超发
                if (!MercHireSession.CommitAdRefresh())
                {
                    UIManager.Instance?.ShowToast("已无刷新次数 请明天再试", force: true);
                    return;
                }
                RerollOffers();
                RefreshAll();
                if (!MaybeToastAppearBanter(force: false, avoidLast: true))
                    UIManager.Instance?.ShowToast("看广告免费刷新！");
                ScheduleNextIdleBanter();
                Analytics.AdSlotClick(AdGateway.PlacementMercRefresh, true);
            });
            return;
        }

        // 【2026-10-24 主人拍板】所有花费钻石的地方都要二次确认：
        // 弹确认门（含余额/花费行），点确认才真正扣钻刷新；不足时门内直接 Toast 缺口不弹窗。
        DiamondSpendGate.Request("刷新候选佣兵", "重新随机候选佣兵（钻石刷新，每日 2 次）。", cost, () =>
        {
            if (!MercHireSession.TryDiamondRefresh())
                return;   // 钻不足时 TrySpendDiamond 已弹「钻石不足」，这里不再重复提示

            RerollOffers();
            RefreshAll();
            if (!MaybeToastAppearBanter(force: false, avoidLast: true))
                UIManager.Instance?.ShowToast($"已花 {cost} 钻石刷新候选佣兵");
            ScheduleNextIdleBanter();
        });
    }

    /// <summary>
    /// 购买一名招募候选（2026-10-19 起由「佣兵信息」弹窗的购买钮触发，返回是否成交）。
    /// 【2026-10-19 主人拍板】首次购买 = 永久解锁进「已拥有」——与雇佣队列、战斗内抽奖队列、
    /// 临时出战名单都无关，不再走 MercHireSession.AddHired。
    /// 【2026-10-25 主人拍板】已拥有的候选也可购买 = 重复获得转本命碎片（见 TryBuyDuplicateOffer）。
    /// 支付口径：普通=金币；稀有=普通卷；传奇=稀有卷（高级卷）。
    /// 失败时 Toast 提示并返回 false（弹窗不关，玩家可改点取消）。
    /// </summary>
    bool TryHireOffer(MercenaryData offer, int index)
    {
        if (offer == null)
        {
            UIManager.Instance?.ShowToast("无效的佣兵");
            return false;
        }
        // 【2026-12-15】免费强抽必须挑未拥有的人（强抽批次已排除，这里再守一道）
        if (_freeDraw && MercHireSession.IsMercOwned(offer))
        {
            UIManager.Instance?.ShowToast("本次免费招募请挑一位还没拥有的佣兵", force: true);
            return false;
        }
        // 【2026-10-25 主人拍板】已拥有佣兵可重复购买：不再解锁，扣费后转本命碎片
        if (MercHireSession.IsMercOwned(offer))
            return TryBuyDuplicateOffer(offer, index);

        // 【2026-11-04 主人拍板「先校验后扣费」】解锁前置（存档/hireId）先验，不通过不扣钱
        var data = SaveSystem.Instance?.Data;
        string hid = offer.hireId;
        if (string.IsNullOrEmpty(hid) && MercRosterDefs.TryGetByAssetId(offer.mercId, out var def0))
            hid = def0.HireId;
        if (data == null || string.IsNullOrEmpty(hid))
        {
            Debug.LogError("[MercRecruit] 解锁前置不通过：hireId=" + hid
                + "（data=" + (data != null) + "），未扣费");
            UIManager.Instance?.ShowToast("购买失败");
            return false;
        }

        var rarity = MercHireSession.OfferRarity(offer);
        bool isCommon = rarity == MercRosterDefs.MercRarity.Common;
        int gold = 0;
        // 【2026-12-15】免费强抽：候选已排除已拥有的人，且本次不扣金币/卷轴。
        if (!_freeDraw)
        {
            if (isCommon)
            {
                gold = MercHireSession.GoldCost(offer);
                if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, gold, save: false, notify: true))
                {
                    UIManager.Instance?.ShowToast("金币不足");
                    return false;
                }
                // 【2026-10-24 建立；2026-10-31 商店整体删除后更新】金币消费累计唯一喂食点（S005/S010）：
                // 商店（ShopUI / ShopSystem）已删，酒馆招募是当前唯一活跃的金币出口。
                // 出口唯一 = OnShopGoldSpent（商店已删，这里是唯一喂食点）。
                AdventureLogAchievements.OnShopGoldSpent(gold);
            }
            else if (!MercHireSession.TrySpendScroll(rarity))
            {
                UIManager.Instance?.ShowToast("道具不足");
                return false;
            }
        }

        // 永久解锁（进「已拥有」，下次开酒馆自动按既有口径补进三选一池资格）
        if (!data.UnlockMerc(hid))
        {
            // 【2026-11-04 主人拍板】解锁失败必须退款：扣费与到账同生共死，不许白扣
            // 【2026-12-15】免费强抽根本没扣费，别反向补发金币/卷轴
            if (!_freeDraw)
            {
                if (isCommon)
                    ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold, save: false, notify: false);
                else
                    MercHireSession.RefundScroll(rarity);
            }
            Debug.LogError("[MercRecruit] 解锁佣兵失败：hireId=" + hid + "，已退款（gold=" + gold + "）");
            UIManager.Instance?.ShowToast("购买失败");
            return false;
        }
        AdventureCodex.MarkMercSeen(hid);
        // 【2026-10-31 主人拍板「同样的佣兵每次抽加500」】招募成功记一次：该佣兵下次价格 +500
        // （首次购买与重复购买同一本账，落在 SaveSystem 存档里，跨天/跨局不清零）。
        MercHireSession.NoteRecruit(offer);
        SaveSystem.Instance.Save();
        // 【2026-12-15】免费强抽完成：清掉第 8 关欠账、恢复普通招募态（此后可正常关窗）。
        ExitFreeDraw();

        // 【2026-10-20 主人拍板】酒馆三选一购买完成 = 已拥有 → 弹「获得佣兵」全屏演出（同战斗三选一口径）。
        // 酒馆能买成功的必是首次获得（已拥有灰显不可买）；演出层 11500 盖过 Toast，点任意处关闭回到招募界面。
        MercGainCinematicUI.Show(hid, null);

        string name = !string.IsNullOrEmpty(offer.displayName) ? offer.displayName
            : (!string.IsNullOrEmpty(offer.nickname) ? offer.nickname
            : (MercRosterDefs.TryGetByHireId(hid, out var def1) ? def1.Name : "佣兵"));
        // 【2026-10-19 主人拍板】购买报喜文案 = 恭喜获得XXX实力大增；佣兵台词仍走该卡上方气泡框。
        // force:true —— 购买结果不允许被闲聊气泡压制（主人报「购买后没有提示获得信息」的根因）
        UIManager.Instance?.ShowToast($"恭喜获得{name}实力大增", force: true);
        ShowMercBubble(index, MercLineTable.Pick(OfferBanterKey(offer), MercLineTable.Scene.HireSuccess));
        RefreshAll();
        ScheduleNextIdleBanter();
        return true;
    }

    /// <summary>
    /// 【2026-10-25 主人拍板】重复购买已拥有佣兵 = 扣费后转本命碎片（获取碎片途径）。
    /// 口径与名册解锁 TavernUnlockUI.TryUnlock 的重复分支同源：
    /// ① 满星（OutStarOf ≥ MaxOutStar=4）拦截不扣费；② 支付同首次招募（普通=金币、稀有=普通卷、传奇=稀有卷）；
    /// ③ 转化走统一发碎片入口 MercGrowInventory.ConvertDuplicateMerc（数量 10/5/1，背包优先→溢出邮件，
    ///    其内部已 Save + force Toast）；④ 不解锁、不弹「获得佣兵」演出。
    /// </summary>
    bool TryBuyDuplicateOffer(MercenaryData offer, int index)
    {
        // 先解析花名册 Def（碎片数量/名字都要用），解析不出按 fail-closed 报错不扣费
        string hid = offer.hireId;
        if (string.IsNullOrEmpty(hid) && MercRosterDefs.TryGetByAssetId(offer.mercId, out var def0))
            hid = def0.HireId;
        if (string.IsNullOrEmpty(hid) || !MercRosterDefs.TryGetByHireId(hid, out var def))
        {
            Debug.LogError("[MercRecruit] 重复购买转碎片失败：hireId 解析不出（mercId=" + offer.mercId + "），未扣费");
            UIManager.Instance?.ShowToast("购买失败");
            return false;
        }

        // 【2026-10-22 主人拍板 T10】满星（3星）后重复获得不再给碎片 —— 直接拦下，不扣费
        if (MercStarSystem.OutStarOf(hid) >= MercStarDefs.MaxOutStar)
        {
            UIManager.Instance?.ShowToast($"{def.Name} 已满星，无需再招募");
            return false;
        }

        // 扣费（与首次招募同口径）
        var rarity = MercHireSession.OfferRarity(offer);
        bool isCommon = rarity == MercRosterDefs.MercRarity.Common;
        int gold = 0;
        if (isCommon)
        {
            gold = MercHireSession.GoldCost(offer);
            if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, gold, save: false, notify: true))
            {
                UIManager.Instance?.ShowToast("金币不足");
                return false;
            }
            // 金币消费累计喂食点之一（S005/S010），与首次购买口径一致
            AdventureLogAchievements.OnShopGoldSpent(gold);
        }
        else if (!MercHireSession.TrySpendScroll(rarity))
        {
            UIManager.Instance?.ShowToast("道具不足");
            return false;
        }

        // 转本命碎片（统一发碎片入口：一律进城镇背包；内部已落盘并 force Toast「获得 XX 的本命碎片 ×N」）
        var frag = MercGrowInventory.ConvertDuplicateMerc(def);
        if (frag.bagCount <= 0)
        {
            // 【2026-11-04 主人拍板】零发放必须退款：扣费与到账同生共死，不许白扣
            if (isCommon)
                ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold, save: false, notify: false);
            else
                MercHireSession.RefundScroll(rarity);
            Debug.LogError("[MercRecruit] 重复购买转碎片失败：ConvertDuplicateMerc 零发放（hireId=" + hid + "），已退款（gold=" + gold + "）");
            UIManager.Instance?.ShowToast("购买失败");
            return false;
        }
        Debug.Log($"[MercRecruit] 重复购买 {hid} {def.Name} → 本命碎片 入包{frag.bagCount}");
        // 【2026-10-31 主人拍板「同样的佣兵每次抽加500」】重复购买也算一次招募 → 该佣兵下次价格 +500
        MercHireSession.NoteRecruit(offer);
        SaveSystem.Instance.Save();

        // 【2026-10-25 主人拍板】重复购买要明确提示「该佣兵已拥有，已转换成碎片+X进到背包里」。
        // 碎片一律进城镇背包（无邮件溢出）；2026-11-03 起只保留这一种真实口径，不再写「已放入邮箱」。
        // force:true 替换 GrantFragments 内部的通用碎片 toast（GlobalToastUI 单例后弹覆盖前弹）。
        UIManager.Instance?.ShowToast($"该佣兵已拥有，已转换成碎片+{frag.bagCount}进到背包里", force: true);

        ShowMercBubble(index, MercLineTable.Pick(OfferBanterKey(offer), MercLineTable.Scene.HireSuccess));
        RefreshAll();
        ScheduleNextIdleBanter();
        return true;
    }

    /// <summary>
    /// info 按钮弹出招募概率公示（2026-10-17 主人拍板：info 节点 → 概率弹窗）。
    /// 口径与 MercenaryOfferGenerator 实际掷点完全一致（常量直引，不会公示假数）：
    /// 佣兵 100%；品质 普通 133/200 = 66.5% / 稀有 66/200 = 33% / 传奇 1/200 = 0.5%（2026-10-19 主人拍板）。
    /// 卡面美术随佣兵稀有度实时切换（Card0/1/2 三套稀有度卡牌）。
    /// </summary>
    void ShowRecruitOdds()
    {
        var rows = new List<DraftPool.OddsRow>
        {
            new DraftPool.OddsRow
            {
                Section = DraftPool.SEC_TYPE,
                Label = "佣兵",
                Percent = 100f,
                Color = RarityPalette.Common,
            },
            new DraftPool.OddsRow
            {
                Section = DraftPool.SEC_QUALITY,
                Label = "传奇",
                Percent = MercenaryOfferGenerator.LegendaryWeight * 100f / MercenaryOfferGenerator.RollTotal,
                Color = RarityPalette.Legendary,
            },
            new DraftPool.OddsRow
            {
                Section = DraftPool.SEC_QUALITY,
                Label = "稀有",
                Percent = MercenaryOfferGenerator.RareWeight * 100f / MercenaryOfferGenerator.RollTotal,
                Color = RarityPalette.Rare,
            },
            new DraftPool.OddsRow
            {
                Section = DraftPool.SEC_QUALITY,
                Label = "普通",
                Percent = MercenaryOfferGenerator.CommonWeight * 100f / MercenaryOfferGenerator.RollTotal,
                Color = RarityPalette.Common,
            },
        };
        // 【2026-10-28 主人拍板】卡面已拥有角标只写「已拥有」，「转碎片」规则说明挪进这个 info 公示弹窗（尾注行）
        // 【2026-10-30 竞技场商店】补限定说明：伊芙/莉娜/索尔 摘池改竞技场商店独占产出（§五.8）
        DraftOddsPopupUI.ToggleWith(rows, "已拥有的佣兵将转换成碎片；伊芙 / 莉娜 / 索尔 仅竞技场产出");
    }

    // 【2026-10-23 主人拍板】ShowInfo 已删除：2026-10-17 info 钮改弹概率公示（ShowRecruitOdds）后此面板零调用。

}
