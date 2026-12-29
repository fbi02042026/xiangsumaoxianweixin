using UnityEngine;
using System.Collections.Generic;

// 英雄换装 partial —— 精灵加载应用/武器精灵路径与缓存（纯位移拆出，无逻辑改动）
public partial class HeroCostumeManager
{
    /// <summary>
    /// 加载SPUM精灵图并应用到指定部件
    /// 自动处理单切片和多切片（Body/Left/Right）情况
    /// 使用缓存，避免重复 Resources.LoadAll
    /// </summary>
    private void ApplySpriteToPart(string partType, EquipSlotType slot, string spumName)
    {
        if (string.IsNullOrEmpty(spumName)) return;

        List<SpriteRenderer> targetList = GetPartList(partType);
        if (targetList == null || targetList.Count == 0)
        {
            Debug.LogWarning($"[HeroCostumeManager] {partType} 的 SpriteRenderer 列表为空");
            return;
        }

        // 从缓存获取Sprite数组
        Sprite[] sprites = GetCachedSprites(spumName);
        if (sprites == null || sprites.Length == 0)
        {
            Debug.LogWarning($"[HeroCostumeManager] 未找到精灵: slot={slot}, spumName={spumName}");
            return;
        }

        // 主手/副手共用 _weaponList：只改对应侧，禁止整表覆盖把另一只手冲掉
        if (partType == "Weapons")
        {
            ApplyWeaponSprites(slot, sprites, spumName);
            return;
        }

        if (sprites.Length == 1)
        {
            // 单切片：设置列表中所有SpriteRenderer
            foreach (var sr in targetList)
            {
                if (sr != null)
                {
                    sr.sprite = sprites[0];
                    EquipRarityMaterials.Apply(sr);
                }
            }
        }
        else
        {
            // 多切片：按名称匹配 Body/Left/Right → 对应索引 0/1/2
            for (int i = 0; i < targetList.Count && i < MultiSliceNames.Length; i++)
            {
                if (targetList[i] == null) continue;
                Sprite sub = System.Array.Find(sprites, s => s.name == MultiSliceNames[i]);
                if (sub != null)
                {
                    targetList[i].sprite = sub;
                    EquipRarityMaterials.Apply(targetList[i]);
                }
            }
        }

        // 更新路径字符串，防止ResyncData覆盖
        UpdatePathString(partType, spumName);

        Debug.Log($"[HeroCostumeManager] 换装成功: {partType} ← {spumName} ({sprites.Length}切片)");
    }

    void ApplyWeaponSprites(EquipSlotType slot, Sprite[] sprites, string spumName)
    {
        ApplyWeaponSpritesToDir(HeroWeaponRig.DirForSlot(slot, _handRig), sprites, spumName);
    }

    void ApplyWeaponSpritesToDir(string spumDir, string spumName)
    {
        if (string.IsNullOrEmpty(spumName)) return;
        Sprite[] sprites = GetCachedSprites(spumName);
        if (sprites == null || sprites.Length == 0) return;
        ApplyWeaponSpritesToDir(spumDir, sprites, spumName);
    }

    void ApplyWeaponSpritesToDir(string spumDir, Sprite[] sprites, string spumName)
    {
        if (spriteList == null || sprites == null || sprites.Length == 0) return;
        var list = spriteList._weaponList;
        if (list == null || list.Count == 0) return;

        Sprite pick = sprites[0];
        bool wantRight = spumDir == HeroWeaponRig.DirRight;
        bool applied = false;
        for (int i = 0; i < list.Count; i++)
        {
            var sr = list[i];
            if (sr == null || sr.gameObject == null) continue;
            string n = sr.gameObject.name;
            bool isPrimary = wantRight
                ? n.IndexOf("R_Weapon", System.StringComparison.OrdinalIgnoreCase) >= 0
                : n.IndexOf("L_Weapon", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isPrimary) continue;
            if (applied)
            {
                sr.sprite = null;
                EquipRarityMaterials.Apply(sr);
                continue;
            }
            sr.sprite = pick;
            EquipRarityMaterials.Apply(sr);
            HeroWeaponRig.ApplyWeaponPresentation(sr, spumDir, _handRig);
            applied = true;
        }

        UpdatePathString("Weapons", spumName);
        Debug.Log($"[HeroCostumeManager] 武器换装: dir={spumDir} ← {spumName} applied={applied}");
    }

    void ClearWeaponDir(string spumDir)
    {
        if (spriteList == null || spriteList._weaponList == null) return;
        bool wantRight = spumDir == HeroWeaponRig.DirRight;
        var list = spriteList._weaponList;
        for (int i = 0; i < list.Count; i++)
        {
            var sr = list[i];
            if (sr == null) continue;
            string n = sr.gameObject != null ? sr.gameObject.name : sr.name;
            bool isRight = n.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0
                           || n.IndexOf("R_", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool isLeft = n.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0
                          || n.IndexOf("L_", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isRight && !isLeft)
            {
                if ((wantRight && i == 0) || (!wantRight && i == list.Count - 1))
                {
                    sr.sprite = null;
                    EquipRarityMaterials.Apply(sr);
                }
                continue;
            }
            if (wantRight && isRight) { sr.sprite = null; EquipRarityMaterials.Apply(sr); HeroWeaponRig.ApplyWeaponPresentation(sr, spumDir, _handRig); }
            if (!wantRight && isLeft) { sr.sprite = null; EquipRarityMaterials.Apply(sr); HeroWeaponRig.ApplyWeaponPresentation(sr, spumDir, _handRig); }
        }
    }

    void ClearWeaponSide(EquipSlotType slot)
    {
        ClearWeaponDir(HeroWeaponRig.DirForSlot(slot, _handRig));
    }

    /// <summary>
    /// 从缓存获取Sprite数组
    /// 1. 先查 _spumPathCache 获取路径（O(1)）
    /// 2. 再查 _spriteCache 获取已加载的Sprite（O(1)）
    /// 3. 若sprite未缓存，按路径加载一次并存入缓存
    /// </summary>
    private Sprite[] GetCachedSprites(string spumName)
    {
        // 1. 查路径缓存
        if (!_spumPathCache.TryGetValue(spumName, out string fullPath))
        {
            // 缓存未命中：可能扫描时遗漏，尝试直接加载
            return FallbackLoad(spumName);
        }

        // 2. 查sprite缓存（按目录路径）
        // fullPath 格式: "Addons/Legacy/0_Unit/0_Sprite/4_Helmet/Helmet_1"
        // 目录路径 = 去掉最后的文件名
        int lastSlash = fullPath.LastIndexOf('/');
        if (lastSlash <= 0) return FallbackLoad(spumName);

        string dirPath = fullPath.Substring(0, lastSlash);

        // 3. 目录的Sprite数组已缓存就直接用
        if (_spriteCache.TryGetValue(dirPath, out Sprite[] cached))
        {
            // 从目录的所有Sprite中筛选属于该文件的切片
            return FilterSpritesByFile(cached, spumName);
        }

        // 4. 目录未缓存：加载一次
        Sprite[] sprites = Resources.LoadAll<Sprite>(dirPath);
        if (sprites != null && sprites.Length > 0)
        {
            _spriteCache[dirPath] = sprites;
            return FilterSpritesByFile(sprites, spumName);
        }

        return null;
    }

    /// <summary>
    /// 从目录的所有Sprite中筛选属于指定文件的切片
    /// 单切片：返回文件名相同的Sprite
    /// 多切片：返回 Body/Left/Right 三个切片
    /// </summary>
    private Sprite[] FilterSpritesByFile(Sprite[] allSprites, string fileName)
    {
        if (allSprites == null || allSprites.Length == 0) return null;

        // 先找和文件名完全相同的Sprite（单切片情况）
        foreach (Sprite sp in allSprites)
        {
            if (sp.name == fileName) return new Sprite[] { sp };
        }

        // 没找到同名，说明是多切片，收集 Body/Left/Right
        List<Sprite> result = new List<Sprite>();
        foreach (string sliceName in MultiSliceNames)
        {
            Sprite sub = System.Array.Find(allSprites, s => s.name == sliceName);
            if (sub != null) result.Add(sub);
        }

        return result.Count > 0 ? result.ToArray() : null;
    }

    /// <summary>
    /// 缓存未命中时的兜底加载
    /// 直接用spumName作为路径尝试加载
    /// </summary>
    private Sprite[] FallbackLoad(string spumName)
    {
        Sprite[] sprites = Resources.LoadAll<Sprite>(spumName);
        if (sprites != null && sprites.Length > 0)
        {
            _spumPathCache[spumName] = spumName;
            return sprites;
        }
        return null;
    }

    /// <summary>
    /// 获取部件对应的SpriteRenderer列表
    /// </summary>
    private List<SpriteRenderer> GetPartList(string partType)
    {
        if (spriteList == null) return null;

        switch (partType)
        {
            case "Hair":    return spriteList._hairList;
            case "Cloth":   return spriteList._clothList;
            case "Armor":   return spriteList._armorList;
            case "Pant":    return spriteList._pantList;
            case "Back":    return spriteList._backList;
            case "Weapons": return spriteList._weaponList;
            default: return null;
        }
    }

    /// <summary>
    /// 更新路径字符串列表，防止SPUM的ResyncData用旧路径覆盖换装结果
    /// 直接从缓存字典获取路径
    /// </summary>
    private void UpdatePathString(string partType, string spumName)
    {
        if (spriteList == null) return;

        // 从缓存获取实际路径
        string path;
        if (!_spumPathCache.TryGetValue(spumName, out path))
        {
            return; // 缓存中没有，无法更新
        }

        switch (partType)
        {
            case "Hair":
                SetPathStringList(spriteList._hairListString, path);
                break;
            case "Cloth":
                SetPathStringList(spriteList._clothListString, path);
                break;
            case "Armor":
                SetPathStringList(spriteList._armorListString, path);
                break;
            case "Pant":
                SetPathStringList(spriteList._pantListString, path);
                break;
            case "Back":
                SetPathStringList(spriteList._backListString, path);
                break;
            case "Weapons":
                SetPathStringList(spriteList._weaponListString, path);
                break;
        }
    }

    /// <summary>
    /// 安全设置路径字符串列表的第一个元素
    /// </summary>
    private void SetPathStringList(List<string> list, string path)
    {
        if (list == null) return;
        if (list.Count == 0) list.Add(path);
        else list[0] = path;
    }
}
