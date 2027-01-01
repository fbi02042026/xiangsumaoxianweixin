using UnityEngine;

// 战斗编排器 partial —— 2027-01-01 主人拍板「金币也可以掉落 其他道具也可以掉落 只要是最后战斗胜利界面出现的都可以掉落 看的丰富点」：
// 击杀掉落道具（金币 / 洗练石 / 强化材料 / 钻石 / 招募卷轴）+ 既有击杀奖励的地面掉落表现。
//
// 口径：
//   · 数值真源 = loot_drop.csv（加载器 LootDropTable）；改掉落只改表 + 跑 Tools/sync_table_bytes.py loot_drop。
//   · 模式门 = EquipDropDefs.IsKillDropAllowed（只正式主线；引导 / 竞技场 / 裂隙 / 资源副本 / 支线岛不走本表）。
//   · 表现出口 = EquipGroundDropFx.SpawnForLootItem（与装备掉落同一套演出：怪身蹦出 → 落地光 / 名字 → 停稳自动飞向英雄）；
//     同波多件由 EquipGroundDropFx 自动横向错开，与装备掉落一起出现。
//   · 发放出口：金币走 BattleManager.GrantRunGold；资源走 ResourceWallet.Add；胜利界面展示走 RunStats.AddActivityReward
//     （钻石 / 招募卷轴以前结算不单列，掉落后补进结算奖励格；天赋石 / 洗练石 / 强化材料由钱包快照差自动进结算）。
//   · 既有击杀奖励（精英 / Boss 天赋石、敌对乱入卷轴、金币本逐怪金币）只补演出，不在这里重复发奖。
public partial class BattleManager
{
    // ============================================================
    // 主线击杀：按 loot_drop.csv 掷掉落
    // ============================================================

    /// <summary>击杀掉落道具触发（由 BattleManager.MonsterDeath.OnMonsterDead 调，紧跟 TryDropEquipOnKill）。</summary>
    void TryDropLootOnKill(Monster m)
    {
        if (m == null) return;
        if (!EquipDropDefs.IsKillDropAllowed(this)) return;
        int ch = CurrentChapter;
        string tier = LootDropTierOf(m);
        var rules = LootDropTable.GetRules(ch, tier);
        if (rules == null || rules.Count == 0) return;
        var origin = EquipDropOrigin.From(m);
        for (int i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (r == null || r.rate <= 0f) continue;
            if (r.rate < 1f && Random.value >= r.rate) continue;
            int count = LootDropTable.RollCount(r);
            if (count <= 0) continue;
            GrantLootDrop(r.kind, count, origin);
        }
    }

    /// <summary>怪档字符串（与 loot_drop.csv 的 monsterTier 列同字面量；Boss 优先于精英，与 EquipDropDefs.TierOf 同口径）。</summary>
    static string LootDropTierOf(Monster m)
    {
        if (m == null) return "Normal";
        if (m.IsBossUnit) return "Boss";
        if (m.IsEliteWave) return "Elite";
        return "Normal";
    }

    /// <summary>发放一份掉落（按类型入账 + 地面掉落演出）。洗练石受功能开放闸（与 EnchantStoneSource 同口径）。</summary>
    void GrantLootDrop(LootDropTable.DropKind kind, int count, EquipDropOrigin origin)
    {
        if (count <= 0) return;
        if (kind == LootDropTable.DropKind.EnchantStone
            && (SaveSystem.Instance == null || !FeatureUnlock.RefineOpen(SaveSystem.Instance.Data)))
            return;
        GrantLootReward(kind, count);
        SpawnLootDropFx(kind, count, origin);
    }

    /// <summary>掉落物入账唯一出口（本文件内）。</summary>
    void GrantLootReward(LootDropTable.DropKind kind, int count)
    {
        if (count <= 0) return;
        switch (kind)
        {
            case LootDropTable.DropKind.Gold:
                GrantRunGold(count);
                break;
            case LootDropTable.DropKind.TalentStone:
                ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, count, save: false, notify: false);
                break;
            case LootDropTable.DropKind.EnchantStone:
                ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, count, save: false, notify: false);
                break;
            case LootDropTable.DropKind.DecomposeMat:
                ResourceWallet.Add(ResourceWallet.ResourceType.DecomposeMat, count, save: false, notify: false);
                break;
            case LootDropTable.DropKind.Diamond:
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, count, save: false, notify: false);
                RunStats?.AddActivityReward("钻石", count, CommonIconSprites.Load("icon_diamond_blue"));
                break;
            case LootDropTable.DropKind.ScrollCommon:
                ResourceWallet.Add(ResourceWallet.ResourceType.ScrollCommon, count, save: false, notify: false);
                RunStats?.AddActivityReward("普通招募卷轴", count, CommonIconSprites.Load(LootDropTable.IconKey(kind)));
                break;
            case LootDropTable.DropKind.ScrollLegendary:
                ResourceWallet.Add(ResourceWallet.ResourceType.ScrollLegendary, count, save: false, notify: false);
                RunStats?.AddActivityReward("高级招募卷轴", count, CommonIconSprites.Load(LootDropTable.IconKey(kind)));
                break;
        }
    }

    /// <summary>
    /// 地面掉落演出（只表现、不发奖）：供已由既有发放口发出的击杀奖励（精英 / Boss 天赋石、敌对乱入卷轴、
    /// 金币本逐怪金币）与 <see cref="GrantLootDrop"/> 共用。缺图标只报错不兜底造图。
    /// </summary>
    void SpawnLootDropFx(LootDropTable.DropKind kind, int count, EquipDropOrigin origin)
    {
        if (count <= 0) return;
        string key = LootDropTable.IconKey(kind);
        var icon = CommonIconSprites.Load(key);
        if (icon == null)
        {
            Debug.LogError($"[BattleManager.LootDrop] 掉落道具缺图标：{kind} → Common/{key}，只发奖不出演出");
            return;
        }
        string label = count > 1
            ? LootDropTable.DisplayName(kind) + " ×" + count
            : LootDropTable.DisplayName(kind);
        EquipGroundDropFx.SpawnForLootItem(icon, label, LootDropTable.RarityOf(kind), origin);
    }
}
