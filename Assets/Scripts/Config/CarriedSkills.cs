using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家「上阵技能」（局外携带）的唯一真源 —— 2026-12-13 主人拍板：
/// 角色页技能弹窗点一下即可「上阵 / 取消」，最多上阵 3 个（12-24 由 2 放开到 3），并<b>同步到所有战斗</b>。
///
/// <para>存档：<c>SaveData.carriedSkillEntries</c>（List，保序，[0] = 第一槽）→ 运行时 <c>SaveData.carriedSkills</c>。</para>
/// <para>默认：从没配过的档（<c>carriedSkillsInited == false</c> 且列表为空）= <c>heal_spring</c> 治愈之泉，
/// 即「默认带上加血技能」（主人原话）。玩家一旦动手（上阵/取消过），空列表就是「真空」，不再回填默认。</para>
/// <para>局内：【2026-12-24 主人拍板「技能第一个显示职业的技能剩下三个是玩家手动选择上阵的3个」】
/// 底部技能栏槽 1~3 直接由 <see cref="RunLoadout.SkillBarIds"/> 读本类 <see cref="Ids"/>（上阵顺序）；
/// <see cref="SeedIntoRun"/> 仍把上阵技能灌进 <c>RunLoadout.skills</c> 供星级（<c>StarOf</c>）与升星读取。</para>
/// <para>🔴 唯一出口：别处禁止直读 <c>SaveData.carriedSkills</c>，一律走本类。</para>
/// </summary>
public static class CarriedSkills
{
    /// <summary>
    /// 最多上阵几个。【2026-12-24 主人拍板】2 → 3：底部 4 槽 = 槽 0 职业技能 + 槽 1~3 玩家携带技能，
    /// 所以携带位放开到 3 个（与 <see cref="RunLoadout.MaxCarriedSkillSlots"/> 同值）。
    /// </summary>
    public const int MaxCarried = 3;

    /// <summary>默认自带技能：加血（治愈之泉）。</summary>
    public const string DefaultSkillId = "heal_spring";

    static SaveData Data => SaveSystem.Instance?.Data;

    /// <summary>存档里有玩家动过的标记（false = 从没配过，走默认回填）。</summary>
    public static bool WasConfigured => Data != null && Data.carriedSkillsInited;

    /// <summary>
    /// 当前上阵列表（副本，保序）。
    /// 从没配过的档返回 <c>{ heal_spring }</c> —— 只读回填，不写盘（写盘交给第一次 toggle）。
    /// </summary>
    public static List<string> Ids()
    {
        var d = Data;
        var outList = new List<string>(MaxCarried);
        if (d == null)
        {
            outList.Add(DefaultSkillId);
            return outList;
        }

        if (!d.carriedSkillsInited && (d.carriedSkills == null || d.carriedSkills.Count == 0))
        {
            outList.Add(DefaultSkillId);
            return outList;
        }

        if (d.carriedSkills != null)
        {
            for (int i = 0; i < d.carriedSkills.Count && outList.Count < MaxCarried; i++)
            {
                string id = d.carriedSkills[i];
                if (string.IsNullOrEmpty(id) || outList.Contains(id)) continue;
                outList.Add(id);
            }
        }
        return outList;
    }

    public static bool IsCarried(string skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return false;
        return Ids().Contains(skillId);
    }

    public static bool IsFull => Ids().Count >= MaxCarried;

    /// <summary>
    /// 点一下：已上阵 → 取消；未上阵 → 上阵（满 2 个则不下，回提示）。
    /// 返回 true = 状态变了（调用方负责存盘 + 刷 UI）。
    /// </summary>
    /// <param name="nowCarried">切换后的状态（true = 现在在阵上）。</param>
    /// <param name="hint">给玩家看的提示；空串 = 无需提示。</param>
    public static bool TryToggle(string skillId, out bool nowCarried, out string hint)
    {
        nowCarried = false;
        hint = "";

        var d = Data;
        if (d == null || string.IsNullOrEmpty(skillId))
        {
            hint = "存档未就绪";
            return false;
        }

        var def = PlayerSkillDefs.GetById(skillId);
        if (def == null)
        {
            hint = "未知技能";
            return false;
        }
        // 【2026-12-24】职业技能固定占底部槽 0，不是「携带技能」，不允许上阵/取消。
        if (RunLoadout.IsCareerSkillId(def.id))
        {
            hint = "职业技能固定占第一格，无需上阵";
            return false;
        }
        if (!PlayerSkillDefs.IsUnlocked(def, d))
        {
            hint = PlayerSkillDefs.FormatUnlockHint(def);
            return false;
        }

        var cur = Ids();
        nowCarried = cur.Contains(skillId);

        // 首次动手：把「默认回填」固化进存档（否则取消默认技能会被 Ids() 又吐回来）
        d.carriedSkillsInited = true;

        if (nowCarried)
        {
            cur.Remove(skillId);
            WriteBack(d, cur);
            nowCarried = false;
            Debug.Log($"[CarriedSkills] 取消上阵 {skillId}（剩 {cur.Count} 个）");
            return true;
        }

        if (cur.Count >= MaxCarried)
        {
            hint = $"最多上阵 {MaxCarried} 个技能，先取消一个";
            nowCarried = false;
            return false;
        }

        cur.Add(skillId);
        WriteBack(d, cur);
        nowCarried = true;
        Debug.Log($"[CarriedSkills] 上阵 {skillId}（{cur.Count}/{MaxCarried}）");
        return true;
    }

    /// <summary>写回运行时列表 + 同步旧字段 selectedPlayerSkillId（SkillRegistry / 旧 UI 仍读它）。</summary>
    static void WriteBack(SaveData d, List<string> ids)
    {
        d.carriedSkills ??= new List<string>();
        d.carriedSkills.Clear();
        for (int i = 0; i < ids.Count; i++)
            if (!string.IsNullOrEmpty(ids[i])) d.carriedSkills.Add(ids[i]);

        // 兼容：局外「当前技能」旧字段始终指向第一槽；空列表时清空（交给 SkillRegistry 报错而非沿用旧值）。
        d.selectedPlayerSkillId = d.carriedSkills.Count > 0 ? d.carriedSkills[0] : "";
    }

    /// <summary>开新局用：把上阵技能灌进局内构筑（去重、跳过未解锁 / 无战斗数值的）。返回实际写入个数。</summary>
    public static int SeedIntoRun()
    {
        if (!RunLoadout.IsActive) return 0;
        var d = Data;
        var ids = Ids();
        int n = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            string id = PlayerSkillDefs.ResolveRealSkillId(ids[i]);
            if (string.IsNullOrEmpty(id)) continue;
            if (RunLoadout.IsCareerSkillId(id)) continue;   // 职业技能固定占槽 0，不进携带技能表
            var def = PlayerSkillDefs.GetById(id);
            if (def == null) continue;
            if (!def.hasCombat) continue;
            if (d != null && !PlayerSkillDefs.IsUnlocked(def, d)) continue;
            if (RunLoadout.HasSkill(id)) continue;
            if (RunLoadout.TryAddSkill(id)) n++;
        }
        return n;
    }
}
