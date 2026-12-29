using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 宠物系统读写（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// 解锁、喂养次数、属性加成。
/// </summary>
public partial class SaveData
{
    /// <summary>宠物是否已解锁（默认狗恒解锁）。</summary>
    public bool IsPetUnlocked(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (petDebugAllUnlocked) return true;   // 测试开关：全部视为已解锁（Release 包不编译此行）
#endif
        if (id == "dog") return true;
        if (petUnlocked == null) return false;
        for (int i = 0; i < petUnlocked.Count; i++)
            if (petUnlocked[i] != null && petUnlocked[i].id == id) return true;
        return false;
    }

    /// <summary>解锁一只宠物（幂等；不自动存档，由调用方统一存）。</summary>
    public void UnlockPet(string id)
    {
        if (string.IsNullOrEmpty(id) || IsPetUnlocked(id)) return;
        petUnlocked ??= new List<StringIdEntry>();
        petUnlocked.Add(new StringIdEntry { id = id });
    }

    /// <summary>某本体已喂养次数（皮肤与本体共享，键统一用本体 id）。</summary>
    public int GetPetFeedCount(string bodyId)
    {
        if (string.IsNullOrEmpty(bodyId) || petFeedCounts == null) return 0;
        for (int i = 0; i < petFeedCounts.Count; i++)
            if (petFeedCounts[i] != null && petFeedCounts[i].id == bodyId) return petFeedCounts[i].value;
        return 0;
    }

    public void SetPetFeedCount(string bodyId, int n)
    {
        if (string.IsNullOrEmpty(bodyId)) return;
        petFeedCounts ??= new List<StringIntEntry>();
        for (int i = 0; i < petFeedCounts.Count; i++)
            if (petFeedCounts[i] != null && petFeedCounts[i].id == bodyId) { petFeedCounts[i].value = n; return; }
        petFeedCounts.Add(new StringIntEntry { id = bodyId, value = n });
    }

    /// <summary>某本体的喂养随机属性加成（只读；无记录返回空条目，调用方不持有引用）。</summary>
    public PetAttrBonusEntry GetPetAttrBonus(string bodyId)
    {
        if (string.IsNullOrEmpty(bodyId) || petAttrBonuses == null) return null;
        for (int i = 0; i < petAttrBonuses.Count; i++)
            if (petAttrBonuses[i] != null && petAttrBonuses[i].id == bodyId) return petAttrBonuses[i];
        return null;
    }

    /// <summary>
    /// 累加某本体的喂养属性加成（2026-11-22）。hp/atk/def 传增量（可为 0），皮肤与本体共享键由调用方保证。
    /// </summary>
    public void AddPetAttrBonus(string bodyId, int hp, int atk, int def)
    {
        if (string.IsNullOrEmpty(bodyId)) return;
        petAttrBonuses ??= new List<PetAttrBonusEntry>();
        var e = GetPetAttrBonus(bodyId);
        if (e == null)
        {
            e = new PetAttrBonusEntry { id = bodyId };
            petAttrBonuses.Add(e);
        }
        e.hp += hp;
        e.atk += atk;
        e.def += def;
    }
}
