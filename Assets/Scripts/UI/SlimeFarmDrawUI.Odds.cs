using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 史莱姆农场「!」→ 抽奖概率公示入口（2026-12-24 主人拍板：排版复用项目已有资源）。
/// <para>直接复用 <see cref="DraftOddsPopupUI.ToggleWith"/>（预制体 <c>Resources/Prefabs/Battle/DraftOddsPopup</c>，
/// 标题「抽奖概率」、段头 / 行模板 / 尾注 / 自适应高度 / 关闭钮全部沿用），
/// 与酒馆招募公示、局内抽奖公示同款皮肤，不另造弹窗。</para>
/// <para>概率数字<strong>全部直引 <see cref="TownDrawDefs"/> 权重常量</strong>（与 TownDrawSystem 真实掷奖同源），
/// 不写死第二份文案 —— 改权重两边一起变，杜绝「公示的不是真概率」。</para>
/// <para>2026-12-24 主人拍板「只列装备 / 道具 / 金币 / 钻石四类、各一个准确数、加起来正好 100，
/// 不分段、不列品质、不给区间」：四类全部直引 <c>TownDrawDefs.RollCategory</c> 同源常量
/// （装备 55 / 道具 25 / 金币 15 / 钻石 5 = 100）。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    const string ExclaimPath = "UI/Art/Adventure/宝箱/感叹号徽章_64";

    void OnOddsInfoClicked()
    {
        var rows = new List<DraftPool.OddsRow>
        {
            // 一段四类、各一个准确数，与 RollCategory 真实掷奖同源，合计 100
            new DraftPool.OddsRow { Section = DraftPool.SEC_TYPE, Label = "装备", Percent = TownDrawDefs.WeightEquip, Color = RarityPalette.Get(Rarity.Rare) },
            new DraftPool.OddsRow { Section = DraftPool.SEC_TYPE, Label = "道具", Percent = TownDrawDefs.WeightItem, Color = RarityPalette.Get(Rarity.Uncommon) },
            new DraftPool.OddsRow { Section = DraftPool.SEC_TYPE, Label = "金币", Percent = TownDrawDefs.WeightGold, Color = RarityPalette.Gold },
            new DraftPool.OddsRow { Section = DraftPool.SEC_TYPE, Label = "钻石", Percent = TownDrawDefs.WeightDiamond, Color = RarityPalette.Get(Rarity.Legendary) },
        };
        // 农场弹窗层 TownPopup(900)，公示须高于它；尾注写保底 / 洗练石 / 史莱姆王口径（全部直引 TownDrawDefs，与掷奖同源）
        // 【2026-12-31】王改为「好货预告」：保底将触发必出现 / 每次抽完 5% 随机出现；在场时 10 抽内大概率出史诗，抽到史诗后消失
        DraftOddsPopupUI.ToggleWith(rows,
            "每十连保底稀有，累计抽满 " + TownDrawDefs.PityLegendPulls + " 抽必出史诗；道具奖励有几率获得洗练石；"
            + "史莱姆王为好货预告：保底将触发（保底计数≥" + (TownDrawDefs.PityLegendPulls - TownDrawDefs.KingGoodWindowPulls) + "）必出现，"
            + "或每次抽奖后有 " + (TownDrawDefs.KingSpawnChance * 100f).ToString("0.#") + "% 概率出现；"
            + "王在场时单抽每抽 " + (TownDrawDefs.KingSingleGoodChance * 100f).ToString("F0") + "% 走史诗档、十连保底位 "
            + (TownDrawDefs.KingGuaranteeLegendChance * 100f).ToString("F0") + "% 变史诗（" + TownDrawDefs.KingGoodWindowPulls
            + " 抽内大概率出史诗），抽到史诗及以上或预告抽数用完王消失",
            GameConfig.UiSort.TownOddsPopup);
    }
}
