using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练弹窗唯一出口（2026-12-11）：加载 EquipRefinePopup.prefab → 挂 Binder → 注入数据 → 接洗练回调。
/// <para>职责：把 EquipReforgeSystem（数值/扣费/存档）和 EquipRefineUIBinder（纯显示）接起来。
/// 本类不造数值、不碰节点，只做数据快照翻译和回调转发。</para>
/// <para>装备来源：默认取局外仓库 legacyEquipPool 里当前职业第一件装备（【2026-12-27 主人拍板「按每个装备都能洗炼」】
/// 不再要求「有随机词条」）；也可用 <see cref="Create(Transform, int)"/> 指定仓库下标。
/// 洗练成功后把词条段写回 legacyEquipPool 记录并落盘（无随机词条的装备洗练后会新增 1 条，占位行随之变成真实词条）。</para>
/// </summary>
public static class EquipRefinePopup
{
    public const string PrefabPath = "Prefabs/UI/EquipRefinePopup";

    // 当前正在洗的装备 + 词条的原始下标映射（行 i → attrBonus 真实下标；-1 = 该装备暂无随机词条的占位行）
    static EquipInstance _target;
    /// <summary>目标装备在 SaveData.legacyEquipPool 里的下标（-1 = 无对应存档记录，仅内存实例）。</summary>
    static int _poolIndex = -1;
    static readonly List<int> _rowToAttrIndex = new List<int>();
    static readonly List<bool> _locked = new List<bool>();
    static EquipRefineUIBinder _binder;
    /// <summary>当前弹窗实例（Close 必须销毁它，否则点取消/关闭只清状态、窗还留在屏幕上）。</summary>
    static GameObject _instance;
    /// <summary>弹窗宿主（DDOL Canvas）：从装备信息框等无稳定父级处打开时用，不随信息框 Hide 被隐藏。</summary>
    static Transform _host;

    /// <summary>创建并显示洗练弹窗（默认目标：当前职业仓库第一件装备）；无可洗装备时返回 null 并提示（不静默）。</summary>
    public static EquipRefineUIBinder Create(Transform parent) => Create(parent, -1);

    /// <summary>
    /// 创建并显示洗练弹窗并指定目标装备（poolIndex = legacyEquipPool 下标；-1 = 自动取第一件）。
    /// parent 为 null 时挂到自建 DDOL 宿主（装备信息框点击「洗炼」走这条路，避免父级 Hide 把弹窗一起隐藏）。
    /// </summary>
    public static EquipRefineUIBinder Create(Transform parent, int poolIndex)
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[EquipRefinePopup] 找不到预制体：" + PrefabPath + "（不兜底）");
            return null;
        }

        // 已有旧弹窗实例先销毁，避免重复 Create 叠窗（静态状态只保留一份）
        if (_instance != null)
        {
            UnityEngine.Object.Destroy(_instance);
            _instance = null;
        }
        if (parent == null) parent = EnsureHost();
        var go = UnityEngine.Object.Instantiate(prefab, parent);
        _instance = go;
        var canvas = go.GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);

        // prefab 根节点没挂 Binder（56 字符 guid 脚本不进编译链路），运行时 AddComponent 挂上去，不改 prefab。
        var binder = go.GetComponent<EquipRefineUIBinder>();
        if (binder == null) binder = go.AddComponent<EquipRefineUIBinder>();
        binder.Bind();
        _binder = binder;

        if (!TryPickTarget(poolIndex, out _target, out _poolIndex))
        {
            _target = null;
            _poolIndex = -1;
            GlobalToastUI.Show("暂无可洗练的装备");
            UnityEngine.Object.Destroy(go);
            _instance = null;
            _binder = null;
            return null;
        }

        BuildRows(null);
        Refresh(binder);

        binder.OnLockToggled = OnLockToggled;
        binder.OnRefine = OnRefine;
        binder.OnClose = Close;
        binder.OnCancel = Close;
        return binder;
    }

    /// <summary>DDOL 宿主（首次从无稳定父级处打开时创建）：Root 铺满 + 弹窗层 sortOrder。</summary>
    static Transform EnsureHost()
    {
        if (_host != null) return _host;
        var go = new GameObject("EquipRefinePopupHost", typeof(RectTransform));
        UnityEngine.Object.DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);
        _host = go.transform;
        return _host;
    }

    /// <summary>
    /// 在 SaveData.legacyEquipPool 里定位装备实例对应的下标（装备栏/装备信息框点哪件就洗哪件）。
    /// FromPersistent 与 rec.attrBonus 共享引用 → 先按引用相等；实例被重建时回退按字段指纹匹配。
    /// </summary>
    public static int FindPoolIndex(EquipInstance eq)
    {
        if (eq == null) return -1;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var pool = data != null ? data.legacyEquipPool : null;
        if (pool == null) return -1;
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec != null && eq.attrBonus != null && ReferenceEquals(rec.attrBonus, eq.attrBonus)) return i;
        }
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec == null) continue;
            if (rec.equipId == eq.templateId && rec.rarity == (int)eq.rarity && rec.enhanceLevel == eq.enhanceLevel
                && rec.star == eq.star && rec.reforgeCount == eq.reforgeCount && rec.baseAttrCount == eq.baseAttrCount)
                return i;
        }
        return -1;
    }

    /// <summary>
    /// 选目标装备：指定 poolIndex 合法就直接用它（装备栏点哪件洗哪件，跨职业标签的装备也照洗——归属职业由 rec.job 决定）；
    /// 否则取当前职业仓库里第一件装备。2026-12-27 起不再要求「有随机词条」——每件装备都能洗。
    /// </summary>
    static bool TryPickTarget(int poolIndex, out EquipInstance target, out int index)
    {
        target = null;
        index = -1;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var pool = data != null ? data.legacyEquipPool : null;
        if (pool == null) return false;

        if (poolIndex >= 0 && poolIndex < pool.Count)
        {
            var rec = pool[poolIndex];
            if (rec != null)
            {
                var inst = PersistentEquipConverter.FromPersistent(rec);
                if (inst != null)
                {
                    target = inst;
                    index = poolIndex;
                    return true;
                }
            }
        }

        PlayerJobId job = PlayerJobDefs.GetSelected();
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec == null || (rec.job >= 0 && (PlayerJobId)rec.job != job)) continue;
            var inst = PersistentEquipConverter.FromPersistent(rec);
            if (inst == null) continue;
            target = inst;
            index = i;
            return true;
        }
        return false;
    }

    /// <summary>
    /// 把装备的随机词条段翻译成 UI 行（最多 Binder.MAX_ROWS 行）。行只显示当前值——洗练即整条重洗。
    /// 【2026-12-27】没有随机词条段的装备摆 1 行占位（下标 -1，不可锁），洗练成功后由 Refresh 前的重建变成真实词条行。
    /// </summary>
    /// <param name="keepLocks">重建时要保留的已锁定 attrBonus 下标集合（null = 全不锁）。</param>
    static void BuildRows(HashSet<int> keepLocks)
    {
        _rowToAttrIndex.Clear(); _locked.Clear();
        int start = Mathf.Max(0, _target.baseAttrCount);
        for (int i = start; i < _target.attrBonus.Count && _rowToAttrIndex.Count < EquipRefineUIBinder.MAX_ROWS; i++)
        {
            var b = _target.attrBonus[i];
            if (b == null) continue;
            _rowToAttrIndex.Add(i);
            _locked.Add(keepLocks != null && keepLocks.Contains(i));
        }
        if (_rowToAttrIndex.Count == 0)
        {
            // 无随机词条段：占位行（不可锁、不可单独洗），提示玩家洗练后获得 1 条随机词条
            _rowToAttrIndex.Add(-1);
            _locked.Add(false);
        }
    }

    static void OnLockToggled(int row)
    {
        if (row < 0 || row >= _locked.Count) return;
        if (_rowToAttrIndex[row] < 0) return;   // 占位行没有真实词条，不允许锁定
        _locked[row] = !_locked[row];
        if (_binder != null)
        {
            _binder.SetLock(row, _locked[row]);
            // 2026-12-27：锁定词条单独另加消耗（锁 1 条 +1 / 锁 2 条 +5 / 锁 3 条 +10），锁定/解锁后立即刷新消耗显示
            UpdateCost(_binder);
        }
    }

    /// <summary>当前锁定的有效词条条数（占位行不算）。</summary>
    static int LockedCount()
    {
        int n = 0;
        for (int i = 0; i < _locked.Count && i < _rowToAttrIndex.Count; i++)
            if (_locked[i] && _rowToAttrIndex[i] >= 0) n++;
        return n;
    }

    /// <summary>
    /// 超出 MAX_ROWS 未显示的随机词条条数：<see cref="OnRefine"/> 里这些词条默认锁定（避免被静默重随），
    /// 它们同样计入锁定另加（锁 1 条 +1 / 锁 2 条 +5 / 锁 3 条 +10）—— 消耗显示必须与实扣一致，不能漏算。
    /// </summary>
    static int HiddenLockedCount()
    {
        if (_target == null || _target.attrBonus == null) return 0;
        int start = Mathf.Clamp(_target.baseAttrCount, 0, _target.attrBonus.Count);
        int n = 0;
        for (int i = start; i < _target.attrBonus.Count; i++)
        {
            if (_target.attrBonus[i] == null) continue;
            if (!_rowToAttrIndex.Contains(i)) n++;
        }
        return n;
    }

    /// <summary>
    /// 刷新消耗数字：按目标装备品质/该装备已洗练次数/本次锁定条数（可见锁定 + 未显示自动锁定）算洗练石。
    /// 锁定只在本次洗练有效：洗练成功后 <see cref="OnRefine"/> 会清空全部锁定，下次默认回到未锁基数。
    /// </summary>
    static void UpdateCost(EquipRefineUIBinder binder)
    {
        if (binder == null || _target == null) return;
        binder.SetCost(EquipReforgeSystem.NextStoneCostFor(_target, LockedCount() + HiddenLockedCount()),
            EquipReforgeSystem.NextGoldCostFor(_target));
    }

    static void OnRefine()
    {
        if (_target == null || _binder == null) return;
        // 2026-12-27 主人拍板「如果（洗炼功能）没打开的话，点击洗炼也不能洗」：入口已拦，这里同口径兜底。
        if (!FeatureUnlock.RefineOpen(SaveSystem.Instance != null ? SaveSystem.Instance.Data : null))
        {
            GlobalToastUI.Show(FeatureUnlock.RefineLockHint());
            return;
        }
        // 2026-12-27 每件装备最多洗 5 次：已达上限直接提示（按钮此时已置灰，这里兜底防程序调用/状态不同步）
        if (EquipReforgeSystem.IsReforgeMaxed(_target))
        {
            GlobalToastUI.Show("该装备已达洗练上限（" + EquipReforgeDefs.MAX_REFORGE_COUNT + " 次）");
            return;
        }
        var lockedSet = new HashSet<int>();
        for (int i = 0; i < _locked.Count; i++)
            if (_locked[i] && i < _rowToAttrIndex.Count && _rowToAttrIndex[i] >= 0)
                lockedSet.Add(_rowToAttrIndex[i]);
        // 超出 3 行未显示的随机词条默认锁定，避免被静默重随（玩家看不见结果）。
        int start = Mathf.Clamp(_target.baseAttrCount, 0, _target.attrBonus.Count);
        for (int i = start; i < _target.attrBonus.Count; i++)
            if (!_rowToAttrIndex.Contains(i)) lockedSet.Add(i);

        // 洗练即整条重洗（洗练后行值由 Refresh 从 _target 重新读，无需前后快照）
        // 【2026-12-27 词条池统一】传装备归属职业（存档 rec.job）：主手武器据此走对应职业词条池 + 主武器槽位
        var result = EquipReforgeSystem.Reforge(_target, lockedSet, TargetJobHint());
        if (!result.success)
        {
            GlobalToastUI.Show(result.message);
            return;
        }
        WriteBackToPool();
        GlobalToastUI.Show(result.message);
        // 【2026-12-27 主人拍板「锁是按每次洗炼单独的，这次锁了洗练完了下次得重新锁」】
        // 洗练成功即清空全部锁定（BuildRows(null) → _locked 全 false，Refresh 里 SetRows 同步把金锁熄灭），
        // 下次消耗回到未锁基数（LockedCount()==0）；本次扣费仍按本次 lockedSet 计算，显示与实扣一致。
        // 洗练可能新增词条（占位行 → 真实行）或重排：按当前词条段重建行，再刷新显示。
        BuildRows(null);
        Refresh(_binder);
        // 装备词条变了 → 战力重新换算并刷新已显示的界面（角色页属性/装备栏/冒险页战力等）
        TownEquipWearSystem.NotifyEquipChanged();
    }

    /// <summary>
    /// 【2026-12-27 修遗漏】把洗练后的词条段写回 legacyEquipPool 对应记录并落盘：
    /// 原实现只改运行时实例（靠 FromPersistent 共享 attrBonus 引用侥幸持久），一旦列表被重建或新增词条就丢结果。
    /// </summary>
    static void WriteBackToPool()
    {
        var saveSys = SaveSystem.Instance;
        var data = saveSys != null ? saveSys.Data : null;
        if (data == null || _target == null) return;
        var pool = data.legacyEquipPool;
        if (pool == null || _poolIndex < 0 || _poolIndex >= pool.Count) return;
        var rec = pool[_poolIndex];
        if (rec == null) return;
        rec.attrBonus = _target.attrBonus;
        rec.baseAttrCount = _target.baseAttrCount;
        rec.reforgeCount = _target.reforgeCount;
        rec.sourceChapter = _target.sourceChapter;   // 【2026-12-27 词条池统一】掉落章节随装备持久化（洗炼按它取池）
        saveSys.Save();
    }

    /// <summary>当前目标装备的归属职业（存档 EquipmentData.job；-1 = 通用/未知 → 由 Reforge 按模板/当前职业推导）。</summary>
    static int TargetJobHint()
    {
        var saveSys = SaveSystem.Instance;
        var data = saveSys != null ? saveSys.Data : null;
        var pool = data != null ? data.legacyEquipPool : null;
        if (pool == null || _poolIndex < 0 || _poolIndex >= pool.Count) return -1;
        var rec = pool[_poolIndex];
        return rec != null ? rec.job : -1;
    }

    static void Refresh(EquipRefineUIBinder binder)
    {
        if (binder == null || _target == null) return;
        var rows = new List<EquipRefineUIBinder.RowData>();
        for (int i = 0; i < _rowToAttrIndex.Count; i++)
        {
            int idx = _rowToAttrIndex[i];
            if (idx < 0)
            {
                // 占位行：该装备还没有随机词条，洗练后新增 1 条
                rows.Add(new EquipRefineUIBinder.RowData("随机词条", "洗练后新增", false, false, null));
                continue;
            }
            var b = idx < _target.attrBonus.Count ? _target.attrBonus[idx] : null;
            string name = b != null ? EquipUiText.Attr(b.attrType) : "属性";
            string value = b != null ? Format(b) : "";
            rows.Add(new EquipRefineUIBinder.RowData(name, value, _locked[i], b != null && b.isCore,
                b != null ? AttrIconOf(b.attrType) : null, b != null ? b.affixQuality : 0));
        }
        binder.SetEquipIcon(EquipIcons.Resolve(_target));
        binder.SetEquipQuality(_target.rarity, EquipUiText.EquipTitle(_target));
        binder.SetRows(rows, _target.rarity);
        UpdateCost(binder);
        // 2026-12-27 主人拍板：取消每日 3 次上限（改按单件装备累加），每件装备最多洗 5 次 →
        // 【12-27 晚】达上限隐藏「洗炼」按钮、「取消」按钮居中（SetRefineMaxed 一并处理）；
        // 洗炼功能未解锁（通关第 10 关前）同口径不可点，Reforge 内也有同口径拒绝兜底，不会白扣。
        bool maxed = EquipReforgeSystem.IsReforgeMaxed(_target);
        binder.SetRefineMaxed(maxed);
        binder.SetRefineEnabled(!maxed && FeatureUnlock.RefineOpen(SaveSystem.Instance != null ? SaveSystem.Instance.Data : null));
    }

    static string Format(AttrBonusData b)
    {
        if (b == null) return "";
        string v = b.isPercent ? (b.value * 100f).ToString("0.#") + "%" : b.value.ToString("0.#");
        return "+" + v + (b.isCore ? " ★" : "");
    }

    /// <summary>属性 → 行首属性图标（Resources/UI/Art/Icons/属性图标 只有 7 张；其余属性返回 null，Binder 隐藏该行图标）。</summary>
    static Sprite AttrIconOf(AttrType t)
    {
        switch (t)
        {
            case AttrType.Attack: return TalentIcons.GetAttrSprite("角色_0001s_0000_攻击");
            case AttrType.MagicAttack: return TalentIcons.GetAttrSprite("角色_0001s_0000_魔攻");
            case AttrType.MagicDefense: return TalentIcons.GetAttrSprite("角色_0001s_0000_魔防");
            case AttrType.MaxHp: return TalentIcons.GetAttrSprite("角色_0001s_0001_生命");
            case AttrType.Defense: return TalentIcons.GetAttrSprite("角色_0001s_0002_防御");
            case AttrType.CritRate: return TalentIcons.GetAttrSprite("角色_0001s_0003_暴击");
            case AttrType.AttackSpeed: return TalentIcons.GetAttrSprite("角色_0001s_0004_攻速");
            default: return null;
        }
    }

    static void Close()
    {
        _target = null;
        _poolIndex = -1;
        _binder = null;
        // 2026-12-27 修复：原实现只清静态状态，弹窗实例留在屏幕上关不掉；这里销毁实例。
        if (_instance != null)
        {
            UnityEngine.Object.Destroy(_instance);
            _instance = null;
        }
    }
}
