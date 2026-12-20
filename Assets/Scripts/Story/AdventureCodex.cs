using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 冒险日志图鉴遭遇/已读存档。
/// 章解锁 → 该章格子可见；未见过 = 黑影；见过 = 亮图；未见详情 = 红点。
/// </summary>
public static class AdventureCodex
{
    public static bool ChapterUnlocked(int chapter)
    {
        if (chapter <= 1) return true;
        int max = SaveSystem.Instance?.Data?.maxUnlockedChapter ?? 1;
        return chapter <= max;
    }

    /// <summary>
    /// 图鉴条目所属章节 = 素材章（chapter_theme_map 恒等映射）。
    /// 【2026-11-10 主人拍板】原先按 Id 数字推章（M101→2）与 AssetId 前缀（jungle=3）错位：
    /// 第 2 页「幽冥墓园」放着雨林怪、打亡灵怪却点亮第 3 页。改按 AssetId 前缀定章，
    /// 条目 Id 一个都不动，保住 seenMonsterIds / defeatedMonsterIds / viewedMonsterIds 存档。
    /// </summary>
    public static int MonsterChapter(AdventureLogCatalog.MonsterEntry e)
    {
        string asset = e.AssetId ?? "";
        int us = asset.IndexOf('_');
        string prefix = us > 0 ? asset.Substring(0, us) : asset;
        switch (prefix)
        {
            case "forest": return 1;
            case "undead": return 2;
            case "jungle": return 3;
            case "field":  return 4;
            case "sea":    return 5;
            case "cave":   return 6;
            case "devil":  return 7;
            case "ice":    return 8;
        }
        // 未知前缀维持旧的 Id 推章行为（不新增分支、不静默改章号）
        if (string.IsNullOrEmpty(e.Id) || e.Id.Length < 2) return 1;
        if (!int.TryParse(e.Id.Substring(1), out int n)) return 1;
        return n / 100 + 1;
    }

    public static string SceneTitle(AdventureLogCatalog.MonsterEntry e)
    {
        string place = e.Place ?? "";
        int cut = place.IndexOf('·');
        if (cut > 0) return place.Substring(0, cut);
        int ch = MonsterChapter(e);
        return GameConfig.GetChapterMapName(ch);
    }

    public static bool IsSeenMonster(string catalogId)
    {
        var set = SaveSystem.Instance?.Data?.seenMonsterIds;
        return set != null && !string.IsNullOrEmpty(catalogId) && set.Contains(catalogId);
    }

    public static bool IsViewedMonster(string catalogId)
    {
        var set = SaveSystem.Instance?.Data?.viewedMonsterIds;
        return set != null && !string.IsNullOrEmpty(catalogId) && set.Contains(catalogId);
    }

    public static bool IsSeenMerc(string catalogId)
    {
        var set = SaveSystem.Instance?.Data?.seenMercIds;
        return set != null && !string.IsNullOrEmpty(catalogId) && set.Contains(catalogId);
    }

    public static bool IsViewedMerc(string catalogId)
    {
        var set = SaveSystem.Instance?.Data?.viewedMercIds;
        return set != null && !string.IsNullOrEmpty(catalogId) && set.Contains(catalogId);
    }

    public static bool IsDefeatedMonster(string catalogId)
    {
        var set = SaveSystem.Instance?.Data?.defeatedMonsterIds;
        return set != null && !string.IsNullOrEmpty(catalogId) && set.Contains(catalogId);
    }

    public static void MarkMonsterSeen(string catalogIdOrAssetId)
    {
        if (string.IsNullOrEmpty(catalogIdOrAssetId)) return;
        string id = ResolveMonsterId(catalogIdOrAssetId);
        if (string.IsNullOrEmpty(id)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.seenMonsterIds ??= new HashSet<string>();
        if (!data.seenMonsterIds.Add(id)) return;
        string kind = "";
        var list = AdventureLogCatalog.Monsters;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Id == id) { kind = list[i].Kind; break; }
        }
        // 【2026-12-19 主人拍板「打怪不给点，只跟相关任务给」】原 GrantMonsterSeen(id, kind) 产点调用删除：
        // 图鉴标记（seenMonsterIds）保留，里程点数不再按遇怪发放；GrantMonsterSeen 函数本体留档备查。
        SaveSystem.Instance.Save();
        RefreshRedDots();
    }

    /// <summary>首次击败：解锁完整图鉴描述（不重复发里程点）。</summary>
    public static void MarkMonsterDefeated(string catalogIdOrAssetId)
    {
        if (string.IsNullOrEmpty(catalogIdOrAssetId)) return;
        string id = ResolveMonsterId(catalogIdOrAssetId);
        if (string.IsNullOrEmpty(id)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.defeatedMonsterIds ??= new HashSet<string>();
        data.seenMonsterIds ??= new HashSet<string>();
        bool firstDefeat = data.defeatedMonsterIds.Add(id);
        bool firstSeen = data.seenMonsterIds.Add(id);
        if (firstSeen)
        {
            // 【2026-12-19 主人拍板】原此处 GrantMonsterSeen(id, kind) 产点调用删除（同 MarkMonsterSeen）：
            // 首次击败仍解锁图鉴描述，不发里程点数。
        }
        if (!firstDefeat && !firstSeen) return;
        SaveSystem.Instance.Save();
        RefreshRedDots();
    }

    public static void MarkMonsterViewed(string catalogId)
    {
        if (string.IsNullOrEmpty(catalogId)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.seenMonsterIds ??= new HashSet<string>();
        data.viewedMonsterIds ??= new HashSet<string>();
        data.seenMonsterIds.Add(catalogId);
        if (!data.viewedMonsterIds.Add(catalogId)) return;
        SaveSystem.Instance.Save();
        RefreshRedDots();
    }

    public static void MarkMercSeen(string catalogIdOrAssetId)
    {
        if (string.IsNullOrEmpty(catalogIdOrAssetId)) return;
        string id = ResolveMercId(catalogIdOrAssetId);
        if (string.IsNullOrEmpty(id)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.seenMercIds ??= new HashSet<string>();
        if (!data.seenMercIds.Add(id)) return;
        AdventureLogCatalog.MercEntry merc = default;
        bool found = false;
        var list = AdventureLogCatalog.Mercs;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Id == id) { merc = list[i]; found = true; break; }
        }
        var rarity = found ? GetMercRarity(merc) : MercRosterDefs.MercRarity.Common;
        AdventureLogMileage.GrantMercSeen(id, rarity);
        SaveSystem.Instance.Save();
        RefreshRedDots();
    }

    public static void MarkMercViewed(string catalogId)
    {
        if (string.IsNullOrEmpty(catalogId)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.seenMercIds ??= new HashSet<string>();
        data.viewedMercIds ??= new HashSet<string>();
        data.seenMercIds.Add(catalogId);
        if (!data.viewedMercIds.Add(catalogId)) return;
        SaveSystem.Instance.Save();
        RefreshRedDots();
    }

    public static string ResolveMonsterId(string catalogOrAsset)
    {
        if (string.IsNullOrEmpty(catalogOrAsset)) return null;
        var list = AdventureLogCatalog.Monsters;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Id == catalogOrAsset || list[i].AssetId == catalogOrAsset)
                return list[i].Id;
        }
        return catalogOrAsset.StartsWith("M") ? catalogOrAsset : null;
    }

    public static string ResolveMercId(string catalogOrAsset)
    {
        if (string.IsNullOrEmpty(catalogOrAsset)) return null;
        var list = AdventureLogCatalog.Mercs;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Id == catalogOrAsset || list[i].AssetId == catalogOrAsset)
                return list[i].Id;
        }
        return catalogOrAsset;
    }

    public static List<AdventureLogCatalog.MonsterEntry> MonstersForChapter(int chapter)
    {
        var result = new List<AdventureLogCatalog.MonsterEntry>();
        var list = AdventureLogCatalog.Monsters;
        for (int i = 0; i < list.Length; i++)
        {
            if (MonsterChapter(list[i]) == chapter)
                result.Add(list[i]);
        }
        return result;
    }

    public static int MaxMonsterChapter()
    {
        int max = 1;
        var list = AdventureLogCatalog.Monsters;
        for (int i = 0; i < list.Length; i++)
            max = Mathf.Max(max, MonsterChapter(list[i]));
        return max;
    }

    public static bool HasUnviewedCodex()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (data.seenMonsterIds != null)
        {
            foreach (string id in data.seenMonsterIds)
            {
                if (data.viewedMonsterIds == null || !data.viewedMonsterIds.Contains(id))
                    return true;
            }
        }
        if (data.seenMercIds != null)
        {
            foreach (string id in data.seenMercIds)
            {
                if (data.viewedMercIds == null || !data.viewedMercIds.Contains(id))
                    return true;
            }
        }
        return false;
    }

    public static bool HasUnviewedMonsters()
    {
        var data = SaveSystem.Instance?.Data;
        if (data?.seenMonsterIds == null) return false;
        foreach (string id in data.seenMonsterIds)
        {
            if (data.viewedMonsterIds == null || !data.viewedMonsterIds.Contains(id))
                return true;
        }
        return false;
    }

    public static bool HasUnviewedMercs()
    {
        var data = SaveSystem.Instance?.Data;
        if (data?.seenMercIds == null) return false;
        foreach (string id in data.seenMercIds)
        {
            if (data.viewedMercIds == null || !data.viewedMercIds.Contains(id))
                return true;
        }
        return false;
    }

    public static void RefreshRedDots()
    {
        // 新账号 / 引导未完成：冒险日志不亮红点
        if (!StoryProgress.TutorialDone)
        {
            RedDot.Set(RedDot.Achievement, false);
            RedDot.Set(RedDot.LogWorld, false);
            RedDot.Set(RedDot.LogMonster, false);
            RedDot.Set(RedDot.LogMerc, false);
            RedDot.Set(RedDot.Log, false);
            return;
        }

        // 2026-10-31 主人报「成就领完标签红点还在」：口径拆开 ——
        // 成就 Tab 只看成就可领；里程等级挂世界页 Tab；日志入口键保持宽口径。
        // 2026-11-13：碎片合成整体下线，worldReward 不再含 HasAnyCraftable。
        bool achReward = AdventureLogAchievements.HasUnclaimed();
        bool worldReward = AdventureLogMileage.HasUnclaimedLevel();
        bool codex = HasUnviewedCodex();
        RedDot.Set(RedDot.Achievement, achReward);
        RedDot.Set(RedDot.LogWorld, worldReward);
        RedDot.Set(RedDot.LogMonster, HasUnviewedMonsters());
        RedDot.Set(RedDot.LogMerc, HasUnviewedMercs());
        RedDot.Set(RedDot.Log, achReward || worldReward || codex);
    }

    public static MercRosterDefs.MercRarity GetMercRarity(AdventureLogCatalog.MercEntry e)
    {
        if (!e.StoryNpc && MercRosterDefs.TryGetByHireId(e.Id, out var def))
            return def.Rarity;
        // 剧情 NPC / 花名册缺失：用条目自带稀有度（艾丽娅=稀有等）
        return e.Rarity;
    }

    /// <summary>已遭遇、已招募或酒馆已解锁才亮彩色头像；否则剪影。
    /// 2026-10-20 主人拍板：默认发放的佣兵（路加/马库斯/米娅/塔克）算已拥有，图鉴要点亮。</summary>
    public static bool IsMercRevealed(AdventureLogCatalog.MercEntry e)
    {
        if (string.IsNullOrEmpty(e.Id)) return false;
        if (IsSeenMerc(e.Id)) return true;
        // 酒馆已解锁 = 已拥有（含默认发放 / 登录补发 / 金币卷轴解锁），图鉴直接点亮
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.IsMercUnlocked(e.Id)) return true;
        if (!string.IsNullOrEmpty(e.AssetId) && AdventureLogCatalog.HasMerc(e.AssetId))
            return true;
        if (MercRosterDefs.TryGetByHireId(e.Id, out var def)
            && !string.IsNullOrEmpty(def.AssetId)
            && AdventureLogCatalog.HasMerc(def.AssetId))
            return true;
        // 剧情 NPC：用剧情遭遇条件（如艾丽娅教程开场），不走酒馆初始池解锁
        if (e.StoryNpc && AdventureLogCatalog.MercUnlocked(e))
            return true;
        return false;
    }

    /// <summary>资源奖（金币）已收归日志里程等级，不再发放。</summary>
    public static int CodexRewardGold(bool bossOrLegendary) => 0;

    /// <summary>
    /// 图鉴首次记录奖励（2026-09-18 用户拍板）：普通怪 10 钻、首领 30 钻。
    /// 每只只发一次，记在 data.claimedCodexRewardIds。
    /// </summary>
    public const int CodexRewardDiamondNormal = 10;
    public const int CodexRewardDiamondBoss = 30;

    public static int CodexRewardDiamond(bool bossOrLegendary) =>
        bossOrLegendary ? CodexRewardDiamondBoss : CodexRewardDiamondNormal;

    public static bool CanClaimCodexReward(string catalogId)
    {
        if (string.IsNullOrEmpty(catalogId)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.claimedCodexRewardIds ??= new HashSet<string>();
        return !data.claimedCodexRewardIds.Contains(catalogId);
    }

    /// <summary>领取图鉴首次记录奖励（钻石）；已领过返回 false。</summary>
    public static bool TryClaimCodexReward(string catalogId, bool bossOrLegendary, out int diamond)
    {
        diamond = 0;
        if (string.IsNullOrEmpty(catalogId)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.claimedCodexRewardIds ??= new HashSet<string>();
        if (!data.claimedCodexRewardIds.Add(catalogId)) return false;

        diamond = CodexRewardDiamond(bossOrLegendary);
        // 【2026-10-20 主人拍板】钻石停发：只记领取标记（防重），不发钻；diamond 返回 0，UI 提示自动跳过
        // ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, diamond, save: true, notify: false);
        diamond = 0;
        if (SaveSystem.Instance != null)
            SaveSystem.Instance.Save();
        return true;
    }

    public static string GuessAssetIdFromSprite(int monsterChapter, int spriteIndex)
    {
        string prefix = null;
        switch (monsterChapter)
        {
            case 1: prefix = "forest_1"; break;
            case 2: prefix = "undead_2"; break;
            case 3: prefix = "jungle_3"; break;
            case 4: prefix = "field_4"; break;
            case 5: prefix = "sea_5"; break;
            case 6: prefix = "cave_6"; break;
            case 7: prefix = "devil_7"; break;
            case 8: prefix = "ice_8"; break;
        }
        if (prefix == null) return null;
        int idx = Mathf.Clamp(spriteIndex > 0 ? spriteIndex : 1, 1, 12);
        return prefix + idx.ToString("D2");
    }

    public static Sprite LoadMonsterSprite(AdventureLogCatalog.MonsterEntry e)
    {
        int gameCh = MonsterChapter(e);
        int packCh = GameConfig.GetMonsterChapter(gameCh);
        int idx = 1;
        if (!string.IsNullOrEmpty(e.AssetId))
        {
            int underscore = e.AssetId.LastIndexOf('_');
            string num = underscore >= 0 ? e.AssetId.Substring(underscore + 1) : e.AssetId;
            if (int.TryParse(num, out int n))
                idx = Mathf.Max(1, n % 100);
        }
        var loader = MonsterSpriteLoader.Instance;
        if (loader != null)
        {
            var sp = loader.LoadMonsterSprite(packCh, idx - 1);
            if (sp != null) return sp;
            sp = loader.LoadMonsterSprite(packCh, idx);
            if (sp != null) return sp;
        }
        // 兜底：城镇/日志场景没有 MonsterSpriteLoader 单例时，直接按素材路径读图
        return LoadMonsterSpriteFromResources(e.AssetId);
    }

    static readonly Dictionary<string, string> MonsterFolderByPrefix = new Dictionary<string, string>
    {
        { "forest", "1 Forest" }, { "undead", "2 Undead" }, { "jungle", "3 Jungle" }, { "field", "4 Field" },
        { "sea", "5 Sea" }, { "cave", "6 Cave" }, { "devil", "7 Devil" }, { "ice", "8 Ice" },
    };

    static Sprite LoadMonsterSpriteFromResources(string assetId)
    {
        if (string.IsNullOrEmpty(assetId)) return null;
        int us = assetId.IndexOf('_');
        string prefix = us > 0 ? assetId.Substring(0, us) : assetId;
        if (!MonsterFolderByPrefix.TryGetValue(prefix, out string folder)) return null;
        return Resources.Load<Sprite>($"Config/MonsterSpriteRegistry/{folder}/{assetId}");
    }

    /// <summary>佣兵图鉴列表格：头像（佣兵头像文件夹 / MercHead，按 H/C 编号）。</summary>
    public static Sprite LoadMercHead(AdventureLogCatalog.MercEntry e)
    {
        if (!string.IsNullOrEmpty(e.Id))
        {
            var sp = MercPortraitSprites.GetHead(e.Id);
            if (sp != null) return sp;
        }
        if (!string.IsNullOrEmpty(e.AssetId))
        {
            var sp = MercPortraitSprites.GetHead(e.AssetId);
            if (sp != null) return sp;
        }
        return null;
    }

    /// <summary>佣兵图鉴详情弹窗：全身立绘。</summary>
    public static Sprite LoadMercStand(AdventureLogCatalog.MercEntry e)
    {
        if (!string.IsNullOrEmpty(e.Id))
        {
            var sp = MercPortraitSprites.GetStand(e.Id);
            if (sp != null) return sp;
        }
        if (!string.IsNullOrEmpty(e.AssetId))
        {
            var sp = MercPortraitSprites.GetStand(e.AssetId);
            if (sp != null) return sp;
        }
        // 无立绘时回退头像，避免弹窗空白
        return LoadMercHead(e);
    }

    /// <summary>兼容旧调用：默认全身立绘。</summary>
    public static Sprite LoadMercSprite(AdventureLogCatalog.MercEntry e) => LoadMercStand(e);

    public static bool UnlockWorld(string worldId)
    {
        if (string.IsNullOrEmpty(worldId)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.unlockedWorldIds ??= new HashSet<string>();
        if (!data.unlockedWorldIds.Add(worldId)) return false;
        AdventureLogMileage.GrantWorld(worldId);
        SaveSystem.Instance.Save();
        return true;
    }

    public static bool CompleteMain(string mainId)
    {
        if (string.IsNullOrEmpty(mainId)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.completedMainIds ??= new HashSet<string>();
        if (!data.completedMainIds.Add(mainId)) return false;
        AdventureLogMileage.GrantMain(mainId);
        SaveSystem.Instance.Save();
        return true;
    }

    public static bool CompleteSide(string sideId)
    {
        if (string.IsNullOrEmpty(sideId)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.completedSideIds ??= new HashSet<string>();
        if (!data.completedSideIds.Add(sideId)) return false;
        AdventureLogMileage.GrantSide(sideId);
        SaveSystem.Instance.Save();
        return true;
    }

    public static bool IsMainCompleted(string mainId)
    {
        var set = SaveSystem.Instance?.Data?.completedMainIds;
        return set != null && !string.IsNullOrEmpty(mainId) && set.Contains(mainId);
    }

    public static bool IsWorldUnlockedFlag(string worldId)
    {
        var set = SaveSystem.Instance?.Data?.unlockedWorldIds;
        return set != null && !string.IsNullOrEmpty(worldId) && set.Contains(worldId);
    }
}
