using System.Collections;
using UnityEngine;

/// <summary>
/// 里程商店装备进化特效（2026-11-29 主人「特效可以用佣兵升级那个特效，看看怎么复制一下」）。
/// 真源 = Resources/Prefabs/Battle/BattleUI.prefab 里美术摆在 MercSlot1/effect 的 MagicDust 粒子
///（同一套特效由 BattleUI.CharacterBar.PlayMercLevelUpEffect 在战斗里播）。
/// 不改任何 prefab / meta / asset：Resources.Load 取 prefab 资产当模板，只 Instantiate 该 effect 子节点；
/// 播完自毁。节点缺失只 LogError，不造特效兜底。
/// </summary>
public static class MileageUpgradeFx
{
    const string BattleUiPath = "Prefabs/Battle/BattleUI";
    const string SlotName = "MercSlot1";
    const string FxName = "effect";
    const string InstanceName = "MileageUpgradeFx";
    // 弹窗图标 72×72，比战斗头像槽(170×100)小一档；粒子按 100px/单位做的，缩到 0.6 才不会飞出图标框。
    const float IconFitScale = 0.6f;

    static GameObject _template;
    static bool _searched;

    static GameObject Template()
    {
        if (_searched) return _template;
        _searched = true;

        var prefab = Resources.Load<GameObject>(BattleUiPath);
        if (prefab == null)
        {
            Debug.LogError("[MileageFx] 找不到升级特效真源 Resources/" + BattleUiPath);
            return null;
        }
        var slot = FindDeep(prefab.transform, SlotName);
        if (slot == null)
        {
            Debug.LogError("[MileageFx] " + BattleUiPath + " 里找不到 " + SlotName + "，升级特效跳过");
            return null;
        }
        var fx = FindDeep(slot, FxName);
        if (fx == null)
        {
            Debug.LogError("[MileageFx] " + SlotName + " 下找不到美术摆的 " + FxName + " 节点，升级特效跳过");
            return null;
        }
        _template = fx.gameObject;
        return _template;
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (string.Equals(root.name, name, System.StringComparison.OrdinalIgnoreCase)) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var hit = FindDeep(root.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>
    /// 在 parent 下播一次升级粒子（挂弹窗图标节点才有弹窗层级）。由调用方 StartCoroutine。
    /// 连点进化会先把上一次实例收掉，不叠加。
    /// </summary>
    public static IEnumerator PlayOnce(Transform parent)
    {
        if (parent == null)
        {
            Debug.LogError("[MileageFx] 进化特效父节点为空（弹窗图标未就绪）");
            yield break;
        }
        var tpl = Template();
        if (tpl == null) yield break;

        var old = parent.Find(InstanceName);
        if (old != null) Object.Destroy(old.gameObject);

        var fx = Object.Instantiate(tpl, parent, false);
        fx.name = InstanceName;
        fx.transform.localPosition = Vector3.zero;
        fx.transform.localScale = Vector3.one * IconFitScale;

        var pss = fx.GetComponentsInChildren<ParticleSystem>(true);
        Tune(pss);
        fx.SetActive(false);
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null) pss[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        fx.SetActive(true);
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null) pss[i].Play(true);

        float duration = 0.5f;
        for (int i = 0; i < pss.Length; i++)
            if (pss[i] != null)
                duration = Mathf.Max(duration, pss[i].main.duration + pss[i].main.startDelay.constantMax);
        yield return new WaitForSecondsRealtime(duration + 0.2f);
        if (fx != null) Object.Destroy(fx.gameObject);
    }

    /// <summary>
    /// 与 BattleUI.CharacterBar.TuneLevelUpFx 同口径：速度压到 UI 尺度（>3 的压到 0.3~1.2），
    /// 排序抬到弹窗层之上；寿命 / 颜色 / 形状 / 尺寸 / 发射量一律不动（美术口径只改这两项）。
    /// </summary>
    static void Tune(ParticleSystem[] pss)
    {
        if (pss == null) return;
        for (int i = 0; i < pss.Length; i++)
        {
            var ps = pss[i];
            if (ps == null) continue;
            var main = ps.main;
            if (main.startSpeed.constantMax > 3f)
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                int order = GameConfig.UiSort.TownConfirm + 1;
                if (r.sortingOrder < order) r.sortingOrder = order;
            }
        }
    }
}
