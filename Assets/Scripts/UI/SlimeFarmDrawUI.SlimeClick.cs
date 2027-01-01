using UnityEngine;

/// <summary>
/// 【2026-12-31 主人拍板】点击普通史莱姆：播放压扁动画 → 按概率给奖励（大部分 10 金币，带暴击/钻石）→ 消失。
/// 联动：幸运保底（满值必暴击）、闪光史莱姆（必出大奖）。
/// 点击史莱姆王不压扁，转 <see cref="SlimeFarmDrawUI.KingTalk"/> 弹随机台词气泡。
/// </summary>
public partial class SlimeFarmDrawUI
{
    void OnSlimeClicked(SlimeView v)
    {
        if (v == null || v.Taken || v.Rt == null) return;
        if (v.IsKing) { OnKingClicked(v); return; }
        if (_busy || _session != null) return;

        v.Taken = true;
        v.Moving = false;
        if (v.Btn != null) v.Btn.interactable = false;
        ConsumeFieldSlot(v);
        GrantSquashReward(v);
        var captured = v;
        v.Anim.PlayOnce(TownDrawDefs.FrameState.Squash, TownDrawDefs.FpsSquash, () => RemoveView(captured));
    }

    void GrantSquashReward(SlimeView v)
    {
        Vector2 pos = v.Pos;
        var data = SaveSystem.Instance?.Data;
        int lucky = data != null ? Mathf.Clamp(data.farmLuckyPoints, 0, TownDrawDefs.SquashLuckyMax) : 0;
        bool forceCrit = lucky >= TownDrawDefs.SquashLuckyMax;

        // 闪光史莱姆 / 幸运满值：必出大奖
        if (v.IsShiny || forceCrit)
        {
            GrantCritReward(pos, v.IsShiny ? "闪光暴击！" : "暴击！");
            FinishSquashReward(true);
            return;
        }

        int critWeight = TownDrawDefs.SquashCritGoldWeight + lucky * TownDrawDefs.SquashLuckyCritBonusWeight;
        int total = TownDrawDefs.SquashGold10Weight + TownDrawDefs.SquashGold20Weight
            + TownDrawDefs.SquashGold50Weight + critWeight
            + TownDrawDefs.SquashItemWeight + TownDrawDefs.SquashDiamondWeight;
        int r = Random.Range(0, total);

        int acc = TownDrawDefs.SquashGold10Weight;
        if (r < acc)
        {
            GrantGold(pos, TownDrawDefs.SquashGoldAmount);
            FinishSquashReward(false);
            return;
        }
        acc += TownDrawDefs.SquashGold20Weight;
        if (r < acc)
        {
            GrantGold(pos, TownDrawDefs.SquashBigGoldAmount);
            FinishSquashReward(false);
            return;
        }
        acc += TownDrawDefs.SquashGold50Weight;
        if (r < acc)
        {
            GrantGold(pos, TownDrawDefs.SquashGold50Amount);
            FinishSquashReward(false);
            return;
        }
        acc += critWeight;
        if (r < acc)
        {
            GrantCritReward(pos, "暴击！");
            FinishSquashReward(true);
            return;
        }
        acc += TownDrawDefs.SquashItemWeight;
        if (r < acc)
        {
            int amount = Random.Range(TownDrawDefs.SquashItemMin, TownDrawDefs.SquashItemMax + 1);
            ItemGrantSystem.GrantItem(TownDrawDefs.SquashItemId, amount);
            SpawnSquashFloat(pos, "强化材料 +" + amount, new Color(0.75f, 0.92f, 1f, 1f));
            FinishSquashReward(false);
            return;
        }
        ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, TownDrawDefs.SquashDiamondAmount, true, false);
        SpawnSquashFloat(pos, "钻石 +" + TownDrawDefs.SquashDiamondAmount, new Color(0.55f, 0.90f, 1f, 1f), 30);
        FinishSquashReward(true);
    }

    void GrantGold(Vector2 pos, int amount)
    {
        ResourceWallet.Add(ResourceWallet.ResourceType.Gold, amount, true, false);
        // 【2027-01-01 主人反馈「金币飘字颜色不明显」】淡金与黄绿草地对比度仅 1.2，改朱红偏橙（约 2.35）
        SpawnSquashFloat(pos, "金币 +" + amount, new Color(1f, 0.28f, 0.14f, 1f), 24);
    }

    /// <summary>暴击 / 闪光大奖：85% 金币 188，15% 钻石 5。</summary>
    void GrantCritReward(Vector2 pos, string prefix)
    {
        int total = TownDrawDefs.ShinyGoldWeight + TownDrawDefs.ShinyDiamondWeight;
        if (Random.Range(0, total) < TownDrawDefs.ShinyGoldWeight)
        {
            int amount = TownDrawDefs.SquashCritGoldAmount;
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, amount, true, false);
            SpawnSquashFloat(pos, prefix + "金币 +" + amount, new Color(1f, 0.55f, 0.15f, 1f), 30);
        }
        else
        {
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, TownDrawDefs.SquashDiamondAmount, true, false);
            SpawnSquashFloat(pos, prefix + "钻石 +" + TownDrawDefs.SquashDiamondAmount, new Color(0.55f, 0.90f, 1f, 1f), 30);
        }
    }

    void FinishSquashReward(bool crit)
    {
        AddSquashLuckyPoint(crit);
        SaveSystem.Instance?.Save();   // 把隐藏幸运保底值一起落盘
    }
}
