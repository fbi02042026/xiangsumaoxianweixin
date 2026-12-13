using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 装备洗练弹窗唯一出口（2026-12-11）：加载 EquipRefinePopup.prefab → 挂 Binder → 注入数据 → 接洗练回调。
/// <para>职责：把 EquipReforgeSystem（数值/扣费/存档）和 EquipRefineUIBinder（纯显示）接起来。
/// 本类不造数值、不碰节点，只做数据快照翻译和回调转发。</para>
/// <para>装备来源：局外仓库 legacyEquipPool 里第一件"有随机词条"的装备（界面只显示一件，无选装流程）；
/// 老档没有或有更合适来源时，主人接一句改 PickTarget 即可。</para>
/// </summary>
public static class EquipRefinePopup
{
    public const string PrefabPath = "Prefabs/UI/EquipRefinePopup";

    // 当前正在洗的装备 + 词条的原始下标映射（行 i → attrBonus 真实下标）
    static EquipInstance _target;
    static readonly List<int> _rowToAttrIndex = new List<int>();
    static readonly List<bool> _locked = new List<bool>();
    static EquipRefineUIBinder _binder;

    /// <summary>创建并显示洗练弹窗；无可洗装备时返回 null 并提示（不静默）。</summary>
    public static EquipRefineUIBinder Create(Transform parent)
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[EquipRefinePopup] 找不到预制体：" + PrefabPath + "（不兜底）");
            return null;
        }

        var go = UnityEngine.Object.Instantiate(prefab, parent);
        var canvas = go.GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);

        // prefab 根节点没挂 Binder（56 字符 guid 脚本不进编译链路），运行时 AddComponent 挂上去，不改 prefab。
        var binder = go.GetComponent<EquipRefineUIBinder>();
        if (binder == null) binder = go.AddComponent<EquipRefineUIBinder>();
        binder.Bind();
        _binder = binder;

        _target = PickTarget();
        if (_target == null)
        {
            GlobalToastUI.Show("暂无可洗练的装备");
            UnityEngine.Object.Destroy(go);
            _binder = null;
            return null;
        }

        BuildRows();
        Refresh(binder);

        binder.OnLockToggled = OnLockToggled;
        binder.OnRefine = OnRefine;
        binder.OnClose = Close;
        binder.OnCancel = Close;
        return binder;
    }

    /// <summary>选当前职业仓库里第一件有随机词条（baseAttrCount 之后）的装备。</summary>
    static EquipInstance PickTarget()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var pool = data != null ? data.legacyEquipPool : null;
        if (pool == null) return null;

        PlayerJobId job = PlayerJobDefs.GetSelected();
        for (int i = 0; i < pool.Count; i++)
        {
            var rec = pool[i];
            if (rec == null || (rec.job >= 0 && (PlayerJobId)rec.job != job)) continue;
            if (rec.attrBonus == null || rec.baseAttrCount >= rec.attrBonus.Count) continue;
            var inst = PersistentEquipConverter.FromPersistent(rec);
            if (inst != null && inst.attrBonus.Count > inst.baseAttrCount) return inst;
        }
        return null;
    }

    /// <summary>把装备的随机词条段翻译成 UI 行（最多 Binder.MAX_ROWS 行）。行只显示当前值——洗练即整条重洗。</summary>
    static void BuildRows()
    {
        _rowToAttrIndex.Clear(); _locked.Clear();
        int start = Mathf.Max(0, _target.baseAttrCount);
        for (int i = start; i < _target.attrBonus.Count && _rowToAttrIndex.Count < EquipRefineUIBinder.MAX_ROWS; i++)
        {
            var b = _target.attrBonus[i];
            if (b == null) continue;
            _rowToAttrIndex.Add(i);
            _locked.Add(false);
        }
    }

    static void OnLockToggled(int row)
    {
        if (row < 0 || row >= _locked.Count) return;
        _locked[row] = !_locked[row];
        if (_binder != null) _binder.SetLock(row, _locked[row]);
    }

    static void OnRefine()
    {
        if (_target == null || _binder == null) return;
        var lockedSet = new HashSet<int>();
        for (int i = 0; i < _locked.Count; i++)
            if (_locked[i] && i < _rowToAttrIndex.Count) lockedSet.Add(_rowToAttrIndex[i]);

        // 洗练即整条重洗（洗练后行值由 Refresh 从 _target 重新读，无需前后快照）
        var result = EquipReforgeSystem.Reforge(_target, lockedSet);
        if (!result.success)
        {
            GlobalToastUI.Show(result.message);
            return;
        }
        GlobalToastUI.Show(result.message);
        Refresh(_binder);
    }

    static void Refresh(EquipRefineUIBinder binder)
    {
        if (binder == null || _target == null) return;
        var rows = new List<EquipRefineUIBinder.RowData>();
        for (int i = 0; i < _rowToAttrIndex.Count; i++)
        {
            int idx = _rowToAttrIndex[i];
            var b = idx < _target.attrBonus.Count ? _target.attrBonus[idx] : null;
            string name = b != null ? EquipUiText.Attr(b.attrType) : "属性";
            string value = b != null ? Format(b) : "";
            rows.Add(new EquipRefineUIBinder.RowData(name, value, _locked[i], b != null && b.isCore));
        }
        binder.SetEquipQuality(_target.rarity, EquipUiText.EquipTitle(_target));
        binder.SetRows(rows, _target.rarity);
        binder.SetCost(EquipReforgeSystem.NextStoneCost, EquipReforgeDefs.COST_GOLD);
        binder.SetRefineEnabled(EquipReforgeSystem.RemainingToday > 0);
    }

    static string Format(AttrBonusData b)
    {
        if (b == null) return "";
        string v = b.isPercent ? (b.value * 100f).ToString("0.#") + "%" : b.value.ToString("0.#");
        return "+" + v + (b.isCore ? " ★" : "");
    }

    static void Close()
    {
        _target = null;
        _binder = null;
    }
}
