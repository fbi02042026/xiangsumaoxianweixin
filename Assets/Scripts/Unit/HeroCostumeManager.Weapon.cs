using UnityEngine;
using System.Collections.Generic;

// 英雄换装 partial —— 武器外观恢复/绑定/匹配部件应用（纯位移拆出，无逻辑改动）
public partial class HeroCostumeManager
{
    void RestoreEquippedWeaponItemPaths()
    {
        RestoreWeaponItemPathForDir(_handRig.AttackDir, _equippedAttackSpum);
        RestoreWeaponItemPathForDir(_handRig.SecondaryDir, _equippedSecondarySpum);
    }

    void RestoreWeaponItemPathForDir(string dir, string spumName)
    {
        if (string.IsNullOrEmpty(spumName))
        {
            ClearWeaponItemPathsForDir(dir);
            SyncImageElementWeapon(dir, null);
            return;
        }

        if (!TryResolveSpumPath(spumName, out string path)) return;
        SyncImageElementWeapon(dir, spumName);
        SetPrimaryMatchingItemPath(dir, path);
    }

    void SetPrimaryMatchingItemPath(string dir, string path)
    {
        if (_matchingLists == null) return;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != "Weapons" || me.Dir != dir) continue;
                if (!HeroWeaponRig.IsPrimaryWeaponRenderer(me.renderer)) continue;
                me.ItemPath = path;
            }
        }
    }

    void BuildWeaponSpriteBindings()
    {
        _weaponSpriteBindings.Clear();
        AddWeaponSpriteBinding(_attackWeaponSr, _handRig.AttackDir, _attackWeaponSr != null ? _attackWeaponSr.sprite : null);
        AddWeaponSpriteBinding(_secondaryWeaponSr, _handRig.SecondaryDir, _secondaryWeaponSr != null ? _secondaryWeaponSr.sprite : null);
        if (TryGetShieldRenderer(_handRig.AttackDir, out var attackShield))
            AddWeaponSpriteBinding(attackShield, _handRig.AttackDir, attackShield.sprite);
        if (TryGetShieldRenderer(_handRig.SecondaryDir, out var secondaryShield))
            AddWeaponSpriteBinding(secondaryShield, _handRig.SecondaryDir, secondaryShield.sprite);
    }

    bool TryGetShieldRenderer(string dir, out SpriteRenderer renderer)
    {
        renderer = null;
        if (_matchingLists == null) return false;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me?.renderer == null || me.PartType != "Weapons" || me.Dir != dir) continue;
                if (!HeroWeaponRig.IsShieldRenderer(me.renderer)) continue;
                renderer = me.renderer;
                return true;
            }
        }
        return false;
    }

    void AddWeaponSpriteBinding(SpriteRenderer sr, string dir, Sprite expected)
    {
        if (sr == null) return;
        for (int i = 0; i < _weaponSpriteBindings.Count; i++)
        {
            if (_weaponSpriteBindings[i].Renderer == sr)
                return;
        }
        _weaponSpriteBindings.Add(new WeaponSpriteBinding
        {
            Renderer = sr,
            Expected = expected,
            Dir = dir
        });
    }

    void CacheWeaponRenderers()
    {
        _attackWeaponSr = null;
        _secondaryWeaponSr = null;
        if (_matchingLists == null) return;
        HeroWeaponRig.TryGetPrimaryWeaponRenderer(_matchingLists, _handRig.AttackDir, out _attackWeaponSr);
        HeroWeaponRig.TryGetPrimaryWeaponRenderer(_matchingLists, _handRig.SecondaryDir, out _secondaryWeaponSr);
    }

    void CacheEmbeddedWeaponRenderers()
    {
        _embeddedWeaponSrs.Clear();
        var srs = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            var sr = srs[i];
            if (sr == null || sr.gameObject == null) continue;
            string n = sr.gameObject.name;
            if (n.IndexOf("Weapon", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Shield", System.StringComparison.OrdinalIgnoreCase) >= 0)
                _embeddedWeaponSrs.Add(sr);
        }
    }

    static void FixWeaponRendererIfStale(SpriteRenderer sr, Sprite expected, string dir, in HeroWeaponRig.HandRig rig)
    {
        if (sr == null) return;
        if (expected == null)
        {
            if (sr.sprite != null) sr.sprite = null;
            return;
        }
        if (sr.sprite == expected) return;
        sr.sprite = expected;
        HeroWeaponRig.ApplyWeaponPresentation(sr, dir, rig);
    }

    void FixWeaponRendererIfStale(SpriteRenderer sr, Sprite expected, string dir)
        => FixWeaponRendererIfStale(sr, expected, dir, _handRig);

    /// <summary>
    /// 武器按 HandRig 攻击手/副手刷新：先清掉预制体默认武器，再只挂当前装备（避免同手叠两把剑）。
    /// </summary>
    /// <summary>清掉 wanjia 预制体 ImageElement / Matching 里残留的默认武器路径与贴图（编辑器去手武器后仍可能留 ItemPath）。</summary>
    void StripPrefabDefaultWeaponVisuals()
    {
        if (_spum?.ImageElement != null)
        {
            for (int i = 0; i < _spum.ImageElement.Count; i++)
            {
                var ie = _spum.ImageElement[i];
                if (ie == null || ie.PartType != "Weapons") continue;
                ie.ItemPath = "";
            }
        }

        if (_matchingLists != null)
        {
            for (int m = 0; m < _matchingLists.Length; m++)
            {
                var tables = _matchingLists[m]?.matchingTables;
                if (tables == null) continue;
                for (int t = 0; t < tables.Count; t++)
                {
                    var me = tables[t];
                    if (me == null || me.PartType != "Weapons") continue;
                    me.ItemPath = "";
                    if (me.renderer != null)
                    {
                        me.renderer.sprite = null;
                        HeroWeaponRig.ApplyWeaponPresentation(me.renderer, me.Dir, _handRig);
                    }
                }
            }
        }

        StripEmbeddedWeaponSprites();
    }

    /// <summary>清掉预制体上 L_Weapon / R_Weapon / Shield 节点残留的默认贴图（Matching 表外也可能有）。</summary>
    void StripEmbeddedWeaponSprites()
    {
        for (int i = 0; i < _embeddedWeaponSrs.Count; i++)
        {
            var sr = _embeddedWeaponSrs[i];
            if (sr != null) sr.sprite = null;
        }
    }

    void RefreshWeaponLoadout(bool useMatching)
    {
        BattleBagSystem.Instance.RemapWeaponWearSlots(_handRig);

        EquipInstance attackEquip = _handRig.IsValid
            ? BattleBagSystem.Instance.GetEquippedInSlot(_handRig.AttackSlot)
            : BattleBagSystem.Instance.GetEquippedInLogicalSlot(EquipSlotType.MainHand);
        EquipInstance secondaryEquip = _handRig.IsValid
            ? BattleBagSystem.Instance.GetEquippedInSlot(_handRig.SecondarySlot)
            : BattleBagSystem.Instance.GetEquippedInLogicalSlot(EquipSlotType.OffHand);
        bool twoHandEquipped = attackEquip != null && attackEquip.weaponType == WeaponType.TwoHand;
        if (twoHandEquipped)
            secondaryEquip = null;

        string attackSpum = attackEquip != null ? attackEquip.ResolveSpumName() : null;
        string secondarySpum = secondaryEquip != null ? secondaryEquip.ResolveSpumName() : null;
        if (!string.IsNullOrEmpty(attackSpum) && attackSpum == secondarySpum)
            secondarySpum = null;
        _equippedAttackSpum = attackSpum;
        _equippedSecondarySpum = secondarySpum;

        // 【2026-10-06 主人报「我的主武器怎么没了」→ 诊断日志②】
        // 手上空掉只可能是两种：①穿戴槽里查不到武器（看 BattleBagSystem 那条日志①）；
        // ②查到了但 spumName 解析不到贴图路径 —— 下面会先 ClearAllWeaponVisuals 再 return，表现就是「空手」。
        // 这一行把槽位 + 两件 spumName + 贴图路径是否命中一次打全，跑一次就能分清楚是哪种。
        bool attackPathOk = !string.IsNullOrEmpty(attackSpum) && TryResolveSpumPath(attackSpum, out _);
        Debug.Log($"[HeroCostumeManager] 武器外观刷新：rig有效={_handRig.IsValid} " +
                  $"attackSlot={_handRig.AttackSlot} secondarySlot={_handRig.SecondarySlot}｜" +
                  $"攻击件={attackSpum ?? "无"}(贴图{(attackSpum == null ? "—" : (attackPathOk ? "OK" : "路径缺失"))}) " +
                  $"副手件={secondarySpum ?? "无"}");

        ClearAllWeaponVisuals();
        if (useMatching)
        {
            ApplyWeaponToMatchingDir(_handRig.AttackDir, attackSpum);
            ApplyWeaponToMatchingDir(_handRig.SecondaryDir, secondarySpum);
        }
        else
        {
            ApplyWeaponSpritesToDir(_handRig.AttackDir, attackSpum);
            ApplyWeaponSpritesToDir(_handRig.SecondaryDir, secondarySpum);
        }

        CacheWeaponRenderers();
        BuildWeaponSpriteBindings();
    }

    void ApplyWeaponToMatchingDir(string dir, string spumName)
    {
        ClearWeaponItemPathsForDir(dir);
        SyncImageElementWeapon(dir, spumName);
        if (string.IsNullOrEmpty(spumName)) return;

        if (!TryResolveSpumPath(spumName, out string path))
        {
            Debug.LogWarning($"[HeroCostumeManager] 武器路径未缓存: {spumName}");
            return;
        }

        Sprite sprite = LoadSpriteFromResourcePath(path, spumName);
        bool isShield = HeroWeaponRig.IsShieldSpumName(spumName);
        string partSubType = ResolveWeaponPartSubType(spumName, isShield);
        ApplyMatchingWeaponDir(dir, path, sprite, partSubType, isShield);
        Debug.Log($"[HeroCostumeManager] Matching武器 dir={dir} sub={partSubType} ← {spumName}");
    }

    void ApplyArmorViaMatching(EquipSlotType slot, string spumName)
    {
        string partType = ResolveMatchingPartType(slot, spumName);
        if (string.IsNullOrEmpty(partType)) return;
        if (!TryResolveSpumPath(spumName, out string path)) return;
        Sprite[] slices = Resources.LoadAll<Sprite>(path);
        if (slices == null || slices.Length == 0) return;

        if (_spum != null && _spum.ImageElement != null)
        {
            for (int i = 0; i < _spum.ImageElement.Count; i++)
            {
                var ie = _spum.ImageElement[i];
                if (ie == null || ie.PartType != partType) continue;
                ie.ItemPath = path;
            }
        }

        if (_matchingLists == null) return;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != partType || me.renderer == null) continue;
                Sprite slice = PickSlice(slices, spumName, partType, me.Structure, me.Dir);
                if (slice == null) continue;
                me.ItemPath = path;
                me.renderer.sprite = slice;
                EquipRarityMaterials.Apply(me.renderer);
            }
        }
    }

    void ClearEmptyArmorSlot(EquipSlotType slot)
    {
        // 只清预制体默认就是空的部位，避免把默认头发/衣服清成裸模
        if (slot == EquipSlotType.Chest) ClearMatchingPartSprites("Armor");
        else if (slot == EquipSlotType.Cape) ClearMatchingPartSprites("Back");
        else if (slot == EquipSlotType.Head) ClearMatchingPartSprites("Helmet");
    }

    void ClearMatchingPartSprites(string partType)
    {
        if (_matchingLists == null || string.IsNullOrEmpty(partType)) return;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != partType) continue;
                me.ItemPath = "";
                if (me.renderer == null) continue;
                me.renderer.sprite = null;
                EquipRarityMaterials.Apply(me.renderer);
            }
        }
    }

    string ResolveMatchingPartType(EquipSlotType slot, string spumName)
    {
        if (slot == EquipSlotType.Head)
            return IsHelmetAsset(spumName) ? "Helmet" : "Hair";
        return SlotToPartType.TryGetValue(slot, out string partType) ? partType : null;
    }

    bool IsHelmetAsset(string spumName)
    {
        if (TryResolveSpumPath(spumName, out string path) && path != null
            && path.IndexOf("4_Helmet", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        if (string.IsNullOrEmpty(spumName)) return false;
        return spumName.IndexOf("Helmet", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    void SyncImageElementWeapon(string dir, string spumName)
    {
        if (_spum == null || _spum.ImageElement == null) return;
        string path = null;
        if (!string.IsNullOrEmpty(spumName))
            TryResolveSpumPath(spumName, out path);

        for (int i = 0; i < _spum.ImageElement.Count; i++)
        {
            var ie = _spum.ImageElement[i];
            if (ie == null || ie.PartType != "Weapons" || ie.Dir != dir) continue;
            ie.ItemPath = path ?? "";
        }
    }

    void ApplyMatchingWeaponDir(string dir, string path, Sprite sprite, string partSubType, bool isShield)
    {
        if (_matchingLists == null) return;
        SpriteRenderer target = null;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != "Weapons" || me.Dir != dir) continue;
                if (!ShouldTouchWeaponMatchingEntry(me, isShield)) continue;

                me.ItemPath = path;
                if (me.renderer == null) continue;
                if (target == null)
                {
                    me.renderer.sprite = sprite;
                    HeroWeaponRig.ApplyWeaponPresentation(me.renderer, dir, _handRig);
                    EquipRarityMaterials.Apply(me.renderer);
                    target = me.renderer;
                }
                else if (me.renderer != target)
                {
                    me.renderer.sprite = null;
                    EquipRarityMaterials.Apply(me.renderer);
                }
            }
        }

        if (target == null)
            TryApplyPrimaryWeaponRenderer(dir, sprite);
    }

    void ClearWeaponItemPathsForDir(string dir)
    {
        if (_spum?.ImageElement != null)
        {
            for (int i = 0; i < _spum.ImageElement.Count; i++)
            {
                var ie = _spum.ImageElement[i];
                if (ie == null || ie.PartType != "Weapons" || ie.Dir != dir) continue;
                ie.ItemPath = "";
            }
        }

        if (_matchingLists == null) return;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != "Weapons" || me.Dir != dir) continue;
                me.ItemPath = "";
            }
        }
    }

    /// <summary>攻击动画每帧压制 SPUM 在空副手挂出的默认武器。</summary>
    public void SuppressUnequippedSecondaryHand()
    {
        if (!_rigReady || !string.IsNullOrEmpty(_equippedSecondarySpum)) return;
        ClearMatchingWeaponDir(_handRig.SecondaryDir);
    }

    void ClearMatchingWeaponDir(string dir)
    {
        ClearWeaponItemPathsForDir(dir);
        SyncImageElementWeapon(dir, null);
        if (_matchingLists == null) return;
        for (int m = 0; m < _matchingLists.Length; m++)
        {
            var tables = _matchingLists[m]?.matchingTables;
            if (tables == null) continue;
            for (int t = 0; t < tables.Count; t++)
            {
                var me = tables[t];
                if (me == null || me.PartType != "Weapons" || me.Dir != dir) continue;
                me.ItemPath = "";
                if (me.renderer == null) continue;
                me.renderer.sprite = null;
                HeroWeaponRig.ApplyWeaponPresentation(me.renderer, dir, _handRig);
                EquipRarityMaterials.Apply(me.renderer);
            }
        }
        TryApplyPrimaryWeaponRenderer(dir, null);
    }

    void ClearAllWeaponVisuals()
    {
        if (!_rigReady) EnsureRig();
        ClearMatchingWeaponDir(_handRig.AttackDir);
        ClearMatchingWeaponDir(_handRig.SecondaryDir);
        StripEmbeddedWeaponSprites();
        if (spriteList?._weaponList == null) return;
        for (int i = 0; i < spriteList._weaponList.Count; i++)
        {
            var sr = spriteList._weaponList[i];
            if (sr != null) sr.sprite = null;
        }
    }

    static bool ShouldTouchWeaponMatchingEntry(MatchingElement me, bool isShield)
    {
        if (me == null) return false;
        if (isShield) return HeroWeaponRig.IsShieldRenderer(me.renderer);
        if (HeroWeaponRig.IsShieldRenderer(me.renderer)) return false;
        return HeroWeaponRig.IsPrimaryWeaponRenderer(me.renderer);
    }

    void TryApplyPrimaryWeaponRenderer(string dir, Sprite sprite)
    {
        if (!HeroWeaponRig.TryGetPrimaryWeaponRenderer(_matchingLists, dir, out var sr) || sr == null)
            return;
        sr.sprite = sprite;
        HeroWeaponRig.ApplyWeaponPresentation(sr, dir, _handRig);
        EquipRarityMaterials.Apply(sr);
    }

    static string ResolveWeaponPartSubType(string spumName, bool isShield)
    {
        if (isShield) return "Shield";
        if (string.IsNullOrEmpty(spumName)) return "Sword";
        string n = spumName.ToLowerInvariant();
        if (n.Contains("bow")) return "Bow";
        if (n.Contains("wand") || n.Contains("ward") || n.Contains("staff")) return "Wand";
        if (n.Contains("spear")) return "Spear";
        if (n.Contains("axe")) return "Axe";
        if (n.Contains("hammer")) return "Hammer";
        if (n.Contains("dagger")) return "Dagger";
        return "Sword";
    }

    static Sprite LoadSpriteFromResourcePath(string resourcePath, string spumName)
    {
        if (string.IsNullOrEmpty(resourcePath)) return null;
        Sprite[] sprites = Resources.LoadAll<Sprite>(resourcePath);
        if (sprites == null || sprites.Length == 0) return null;
        Sprite found = System.Array.Find(sprites, s => s.name == spumName);
        return found != null ? found : sprites[0];
    }

    /// <summary>
    /// 多切片贴图按 Structure/Dir 选片（Armor/Cloth 有 Body/Left/Right 三片）。
    /// 【2026-10-31】改 public：敌方玩家形象护甲装配（EnemyFigureOutfit）复用同一套选片规则，不写第二份。
    /// </summary>
    public static Sprite PickSlice(Sprite[] all, string fileName, string partType, string structure, string dir)
    {
        if (all == null || all.Length == 0) return null;

        bool hasBody = ContainsSlice(all, "Body");
        bool hasLeft = ContainsSlice(all, "Left");
        bool hasRight = ContainsSlice(all, "Right");
        bool hasSlices = hasBody || hasLeft || hasRight;

        if (hasSlices)
        {
            if (string.Equals(structure, "Body", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(structure, "Left", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(structure, "Right", System.StringComparison.OrdinalIgnoreCase))
                return FindSlice(all, structure);
            return FindSlice(all, fileName) ?? all[0];
        }

        Sprite single = FindSlice(all, fileName) ?? all[0];
        if (string.Equals(partType, "Helmet", System.StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(dir, "Back", System.StringComparison.OrdinalIgnoreCase))
                return FindSlice(all, "Back");
            return single;
        }

        if (string.Equals(structure, "Left", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(structure, "Right", System.StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(partType, "Pant", System.StringComparison.OrdinalIgnoreCase))
                return single;
            return null;
        }

        return single;
    }

    static bool ContainsSlice(Sprite[] all, string name)
    {
        return FindSlice(all, name) != null;
    }

    /// <summary>按切片名找 Sprite（PickSlice 的配套工具，敌方玩家形象护甲装配同样复用）。</summary>
    public static Sprite FindSlice(Sprite[] all, string name)
    {
        if (all == null || string.IsNullOrEmpty(name)) return null;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == name) return all[i];
        }
        return null;
    }
}
