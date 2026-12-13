using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一支三人小队的编队定义（只读数据）。
/// </summary>
public sealed class MercSquadDef
{
    /// <summary>稳定标识（日志 / 以后存档引用的锚点；改队名不要动它）。</summary>
    public string Id;
    /// <summary>队名（≤5 汉字，图鉴段头直接用）。</summary>
    public string Name;
    /// <summary>三人的 hireId，数组顺序 = 图鉴格子里从左到右的顺序。</summary>
    public string[] Members;
    /// <summary>这三人凑出来的羁绊（<see cref="SquadBondId.None"/> = 野队，凑不成配方）。</summary>
    public SquadBondId Bond;

    /// <summary>是否是成型羁绊队（野队返回 false）。</summary>
    public bool HasBond => Bond != SquadBondId.None;
}

/// <summary>
/// 佣兵三人小队编队表（2026-12-02 主人需求：冒险日志的佣兵按羁绊排列、每队起名字）。
/// <para>🔴 口径：每队固定 3 名佣兵；**玩家不算佣兵、不占小队位**，所以队里只有佣兵。</para>
/// <para>🔴 顺序即强度：<see cref="All"/> 按「越厉害越往后」排（队内三人稀有度之和升序：0→1→2→2→3→4→4→6）。
/// 图鉴照数组顺序从上往下摊段，**调强弱只改数组顺序，不动 UI 代码**。</para>
/// <para>🔴 队名 / 编队只在本文件改：改完图鉴段头与详情弹窗队友头像自动跟着变，
/// 别去 UI 里再抄一份名单。</para>
/// <para>本文件只有数据与查表，不结算、不碰 UI。羁绊判定真源仍是 <see cref="SquadBondDefs.Resolve"/>，
/// 这里的 <see cref="MercSquadDef.Bond"/> 只是「这队照设计能凑出哪条羁绊」的标注，两者口径要一致。</para>
/// </summary>
public static class MercSquadDefs
{
    /// <summary>一队几人（与 <see cref="SquadBondDefs.RecipeSize"/> 同值，多出来的人不参与配方判定）。</summary>
    public const int SquadSize = 3;

    /// <summary>全部小队，**按强度从弱到强**排列（图鉴从上到下就是这个顺序）。</summary>
    static readonly MercSquadDef[] Squads =
    {
        // 【2026-12-06 主人「不要有重复的羁绊领域」】8 队职位组合互不相同、各占一条专属羁绊：
        // 24 人各编一队不重不漏；队内三人稀有度之和仍 0→1→2→2→3→4→4→6，强度顺序未变。
        // —— 野路缠斗：Melee + Berserker + Magic（普+普+普 = 0）——
        new MercSquadDef
        {
            Id = "squad_zapai", Name = "荒行队", Bond = SquadBondId.WildBrawl,
            Members = new[] { "H001", "H007", "H011" }        // 马库斯(盾) / 布罗克(狂战) / 路加(牧)
        },
        // —— 远袭：Bow + Magic x2（普+稀+普 = 1）——
        new MercSquadDef
        {
            Id = "squad_dajiangyou", Name = "鹰袭队", Bond = SquadBondId.LongRange,
            Members = new[] { "H005", "H017", "H019" }        // 米娅(弓) / 莉娜(牧) / 艾琳(法)
        },

        // —— 万金油：Melee + Bow + Magic（普+稀+稀 = 2）——
        new MercSquadDef
        {
            Id = "squad_baida", Name = "破晓队", Bond = SquadBondId.AllRounder,
            Members = new[] { "H018", "H015", "H020" }        // 布朗(盾) / 艾拉(弓) / 凯尔(法)
        },
        // —— 菜刀：Berserker x2 + Polearm（稀+稀+普 = 2）——
        new MercSquadDef
        {
            Id = "squad_mangfu", Name = "血刃队", Bond = SquadBondId.Blades,
            Members = new[] { "H008", "H009", "H021" }        // 古恩 / 莫丁 / 格拉克斯
        },
        // —— 防反：Melee x2 + Magic（稀+稀+稀 = 3）——
        new MercSquadDef
        {
            Id = "squad_tietong", Name = "镇岳队", Bond = SquadBondId.Bulwark,
            Members = new[] { "H002", "H003", "H012" }        // 洛恩 / 塔克 / 塞拉（原 H023 加百列移出，见断头台）
        },
        // —— 破阵：Berserker + Bow + Polearm（传+稀+稀 = 4）——
        new MercSquadDef
        {
            Id = "squad_sancha", Name = "破阵队", Bond = SquadBondId.Breach,
            Members = new[] { "H010", "H006", "H022" }        // 凯恩(狂) / 希尔(弓) / 索尔(重武)
        },
        // —— 重锋：Melee x2 + Berserker（稀+稀+传 = 4）——
        new MercSquadDef
        {
            Id = "squad_duantou", Name = "重锋队", Bond = SquadBondId.HeavyCharge,
            Members = new[] { "H016", "H023", "H024" }        // 杜娅(狂) / 加百列(盾) / 奥蕾莉亚(盾)
        },
        // —— 双法：Melee + Magic x2（三个传奇，传+传+传 = 6，最强）——
        new MercSquadDef
        {
            Id = "squad_tieqiang", Name = "霜蔷薇队", Bond = SquadBondId.TwinArts,
            Members = new[] { "H004", "H013", "H014" }        // 维克(盾) / 莫娜(法) / 伊芙(法)
        },
    };

    /// <summary>全部小队（已按强度升序，图鉴 / 任何展示都直接用它）。</summary>
    public static IReadOnlyList<MercSquadDef> All => Squads;

    static Dictionary<string, MercSquadDef> _byMember;

    static Dictionary<string, MercSquadDef> ByMember
    {
        get
        {
            if (_byMember != null) return _byMember;
            _byMember = new Dictionary<string, MercSquadDef>();
            for (int i = 0; i < Squads.Length; i++)
            {
                var s = Squads[i];
                if (s?.Members == null) continue;
                for (int m = 0; m < s.Members.Length; m++)
                {
                    string id = s.Members[m];
                    if (string.IsNullOrEmpty(id)) continue;
                    if (_byMember.ContainsKey(id))
                    {
                        // 编队表写错要看得见：同一人被编进两支队，后者不生效
                        Debug.LogError("[MercSquadDefs] 佣兵 " + id + " 被编进了多支小队（"
                            + _byMember[id].Name + " / " + s.Name + "），后一支不生效 —— 去 MercSquadDefs.cs 改名单");
                        continue;
                    }
                    _byMember[id] = s;
                }
            }
            return _byMember;
        }
    }

    /// <summary>某佣兵所在小队；不在任何小队（剧情 NPC / 玩家）返回 null。</summary>
    public static MercSquadDef Of(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return ByMember.TryGetValue(hireId, out var squad) ? squad : null;
    }

    /// <summary>塞入该佣兵的另外两名队友（清空 dest 后填，最多 <see cref="SquadSize"/>-1 个）。
    /// 不在小队里 → dest 为空。</summary>
    public static void TeammatesOf(string hireId, List<string> dest)
    {
        if (dest == null) return;
        dest.Clear();
        var squad = Of(hireId);
        if (squad?.Members == null) return;
        for (int i = 0; i < squad.Members.Length && dest.Count < SquadSize - 1; i++)
        {
            string id = squad.Members[i];
            if (string.IsNullOrEmpty(id) || id == hireId) continue;
            dest.Add(id);
        }
    }
}
