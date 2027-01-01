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
/// <para>【2026-12-31】主人反馈「简单点，不要这么多、这么乱」：尾注删去史莱姆王 / 洗练石 / 单抽十连等长段说明
/// （农场主界面已有「保底 x/100」与「史莱姆王现身」提示，无需在公示里重复），
/// 只留一行保底结论；且尾注模板行宽仅 331、行高 36，长句会换行盖住概率行。</para>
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
        // 农场弹窗层 TownPopup(900)，公示须高于它；尾注一句话，不换行、不压概率行；【2026-12-31】主人要求尾注居中
        DraftOddsPopupUI.ToggleWith(rows,
            "每 " + TownDrawDefs.PityLegendPulls + " 抽必出史诗",
            GameConfig.UiSort.TownOddsPopup, centerNote: true);
    }
}
