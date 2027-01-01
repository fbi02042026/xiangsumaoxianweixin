using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 主角外观 · 战马骑乘分件（2027-01-01 按「骑马的时候要按 SPUM 的规则和效果」重写）：
/// 不再用整马贴图 + 抬 Root 的近似做法，直接用 SPUM 导出的马单位 ——
/// <para>① 骨架/动画＝SPUM 预制体里的 <c>HorseRoot</c>（Pivot_Main → Pivot_Root → Pivot_Body/Neck/Head/Tail/四腿骨 +
/// <c>SPUMHorseController</c>，IDLE 默认态、MOVE 由 1_Move 布尔切、ATTACK/DAMAGED 用触发器、isDeath 死亡）。</para>
/// <para>② 分件贴图＝SPUM 马图 <c>Addons/Legacy/1_Horse/0_Sprite/0_Body/Horse1</c>（Head/Neck/BodyFront/BodyBack/Tail/
/// FootFront*/FootBack*/Acc 十片；ppu 32 与单位一致 → 挂原生缩放 1.0，不另调比例）。</para>
/// <para>③ 骑手挂点＝SPUM 的 <c>Pivot_Body/Acc/Root</c>（SPUM 放在马路骨架里的骑手骨架副本，与主角 Root 同为 0.8 缩放）：
/// 主角 Root 每个 LateUpdate 贴到该挂点，骑手随马背起伏，翅膀/光环/飘落粒子跟着 Root 位移。</para>
/// <para>④ 排序＝保留 SPUM 写死在分件上的 sortingOrder（马身 -7/-6、鞍 -4、颈 15、头 16，与骑手部件 -12..25 交错），
/// 拆掉 HorseRoot 自带 SortingGroup 并入主角根 SortingGroup（GameConfig.ApplyUnitSorting 管 Y 排序）。</para>
/// <para>⑤ 马根原点＝蹄底（SPUM 约定，与主角脚下同高）：默认 <c>mountLocalOffset=0</c> 即贴地，不再量包围盒。</para>
/// </summary>
public partial class HeroAppearanceFx
{
    [Header("战马骑乘（S 级执照；SPUM 马单位：HorseRoot 骨架 + SPUMHorseController + Horse1 分件）")]
    [Tooltip("SPUM 导出的马单位预制体（Resources 相对路径，马根原有激活的那份）")]
    public string mountPrefabPath = "Addons/Legacy/2_Prefab/SPUM_20250915184739548";
    [Tooltip("SPUM 马图（Multiple 切成十片，按节点名自动贴）")]
    public string mountHorseSheet = "Addons/Legacy/1_Horse/0_Sprite/0_Body/Horse1";
    [Tooltip("马根微调：SPUM 马根原点＝蹄底，默认 (0,0) 与主角脚下对齐")]
    public Vector2 mountLocalOffset = Vector2.zero;
    [Tooltip("整体缩放：SPUM 马与单位同 ppu=32，默认 1.0 即对齐")]
    public float mountScale = 1f;

    const string HorseRootName = "HorseRoot";
    const string SaddleBonePath = "Pivot_Main/Pivot_Root/Pivot_Body/Acc/Root";

    Transform _mountRig;            // 已挂上的 SPUM HorseRoot
    Animator _mountAnim;            // 马自身 Animator（SPUMHorseController）
    Transform _saddleBone;          // 骑手挂点 Acc/Root
    bool _mountActive, _mountWarned;
    float _mountRetry;
    Transform _heroRootChild;       // 主角视觉根 "Root"（wanjia 预制体的子节点）
    Vector3 _heroRootOrigPos;
    Quaternion _heroRootOrigRot;
    Behaviour _heroRootSpritePos;   // Root 上的 SPUM SpritePos（编辑器把位置吸附到 1/64 格）→ 骑乘时关掉，避免骑手位置被量化抖动
    bool _heroRootSpritePosWasEnabled;

    Animator _mountHeroAnim;        // 主角自身 Animator（镜像 1_Move / isDeath）
    UnitAnimation _mountUnitAnim;   // 主角动画状态（攻击锁 / 受击白闪）
    bool _mountRefsResolved;
    bool _heroAnimHasMove, _heroAnimHasDeath;
    bool _mountAnimHasMove, _mountAnimHasDeath, _mountAnimHasAttack, _mountAnimHasDamaged;
    bool _prevAttackLock, _prevHitFlash;

    static readonly Dictionary<string, Sprite> HorseSheetCache = new Dictionary<string, Sprite>();

    /// <summary>按执照档位刷新骑乘（过 S 上马，否则下马）。</summary>
    void RefreshMount()
    {
        if (LicenceAppearanceSystem.HorseUnlocked) ShowMount();
        else HideMount();
    }

    /// <summary>上马：首次建马（加载 SPUM 马单位、贴 Horse1 分件、挂到主角根下），之后只切显隐。</summary>
    void ShowMount()
    {
        if (_mountRig == null && !BuildMountRig()) return;
        if (!_mountRig.gameObject.activeSelf) _mountRig.gameObject.SetActive(true);
        _mountRig.localPosition = new Vector3(mountLocalOffset.x, mountLocalOffset.y, 0f);
        _mountRig.localScale = Vector3.one * Mathf.Max(0.01f, mountScale);
        if (!_mountActive)
        {
            _mountActive = true;
            if (_heroRootChild != null)
            {
                var pos = _heroRootChild.GetComponent<SpritePos>();
                if (pos != null)
                {
                    _heroRootSpritePos = pos;
                    _heroRootSpritePosWasEnabled = pos.enabled;
                    pos.enabled = false;
                }
            }
        }
    }

    /// <summary>下马：藏起马、主角 Root 回原位、翅膀/光环/粒子回到未骑乘的基准落点。</summary>
    void HideMount()
    {
        _mountActive = false;
        if (_mountRig != null && _mountRig.gameObject.activeSelf) _mountRig.gameObject.SetActive(false);
        if (_heroRootChild != null)
        {
            _heroRootChild.localPosition = _heroRootOrigPos;
            _heroRootChild.localRotation = _heroRootOrigRot;
        }
        if (_heroRootSpritePos != null)
        {
            _heroRootSpritePos.enabled = _heroRootSpritePosWasEnabled;
            _heroRootSpritePos = null;
        }
        _riderOffset = Vector2.zero;
    }

    /// <summary>低频重试上马（首次 Refresh 时马/主角资源可能还没就绪，0.5s 一次，不刷屏）。</summary>
    void UpdateMountRetry(float dt)
    {
        if (_mountActive || !LicenceAppearanceSystem.HorseUnlocked) return;
        _mountRetry -= dt;
        if (_mountRetry > 0f) return;
        _mountRetry = 0.5f;
        ShowMount();
    }

    /// <summary>LateUpdate：马动画对齐主角状态 + 把主角视觉根 Root 贴到 SPUM 马背挂点（骑手随马背起伏）。</summary>
    void UpdateMountFollow()
    {
        if (!_mountActive || _mountRig == null || _heroRootChild == null) return;
        SyncMountAnim();
        if (_saddleBone == null) return;
        Vector3 world = _saddleBone.position;
        _heroRootChild.position = world;
        Vector3 lp = transform.InverseTransformPoint(world);
        _riderOffset = new Vector2(lp.x - _heroRootOrigPos.x, lp.y - _heroRootOrigPos.y);
        ApplyRiderOffsets();   // 本帧就对齐（不然翅膀/光环会慢骑手一帧）
    }

    /// <summary>加载 SPUM 马单位 → 取出 HorseRoot 骨架挂到主角根下（其余示例单位丢弃）→ 贴分件 → 拿挂点/动画。</summary>
    bool BuildMountRig()
    {
        var prefab = Resources.Load<GameObject>(mountPrefabPath);
        if (prefab == null)
        {
            if (!_mountWarned) { _mountWarned = true; Debug.LogError("[HeroAppearanceFx] 缺 SPUM 马单位 Resources/" + mountPrefabPath + "（不兜底，不骑乘）"); }
            return false;
        }

        var inst = Instantiate(prefab);
        Transform horse = null;
        var all = inst.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i].name == HorseRootName) { horse = all[i]; break; }
        if (horse == null)
        {
            if (!_mountWarned) { _mountWarned = true; Debug.LogError("[HeroAppearanceFx] SPUM 马单位里找不到 " + HorseRootName + "（不兜底，不骑乘）"); }
            Destroy(inst);
            return false;
        }

        horse.SetParent(transform, false);
        if (horse != inst.transform) Destroy(inst);   // 只留 HorseRoot 骨架，其余示例单位（UnitRoot 等）销毁

        // 主角层级：wanjia → UnitRoot（Animator 在这层）→ Root（0.8 缩放，身体/装备都挂在它下面；阴影留在 UnitRoot 不随上马抬起）
        if (_heroRootChild == null) _heroRootChild = transform.Find("UnitRoot/Root") ?? transform.Find("Root");
        if (_heroRootChild == null)
        {
            if (!_mountWarned) { _mountWarned = true; Debug.LogError("[HeroAppearanceFx] 主角层级里找不到 Root 子节点（不兜底，不骑乘）"); }
            Destroy(horse.gameObject);
            return false;
        }
        _heroRootOrigPos = _heroRootChild.localPosition;
        _heroRootOrigRot = _heroRootChild.localRotation;

        horse.gameObject.SetActive(true);
        // 拆掉 HorseRoot 自带 SortingGroup：让马分件并入主角组，按 SPUM 分件各自 order 与骑手部件交错
        var groups = horse.GetComponentsInChildren<SortingGroup>(true);
        for (int i = 0; i < groups.Length; i++) { groups[i].enabled = false; Destroy(groups[i]); }

        AssignHorseSprites(horse);

        _mountRig = horse;
        _mountAnim = horse.GetComponent<Animator>();
        if (_mountAnim != null) _mountAnim.applyRootMotion = false;   // 位移交给主角，马只在原地做轨迹
        _saddleBone = horse.Find(SaddleBonePath);
        if (_saddleBone == null)
            Debug.LogError("[HeroAppearanceFx] SPUM 马路骨架缺挂点 " + SaddleBonePath + "（骑手落不到马背上）");
        ResolveMountRefs();
        return true;
    }

    /// <summary>按 SPUM 分件名把 Horse1 图纸的子图贴回马路骨架（对应 prefab 里 SPUM_MatchingList 的 Horse 条目）。</summary>
    void AssignHorseSprites(Transform horse)
    {
        var sheet = LoadHorseSheet(mountHorseSheet);
        if (sheet.Count == 0)
        {
            Debug.LogError("[HeroAppearanceFx] 缺 SPUM 马图 Resources/" + mountHorseSheet + "（马分件贴不上）");
            return;
        }
        var srs = horse.GetComponentsInChildren<SpriteRenderer>(true);
        int assigned = 0;
        for (int i = 0; i < srs.Length; i++)
        {
            var sr = srs[i];
            sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;   // 排序值保留 SPUM 预制体写的 sortingOrder
            var sp = ResolveHorseSprite(sr.transform, horse, sheet);
            if (sp != null)
            {
                sr.sprite = sp;
                sr.enabled = true;
                assigned++;
            }
            else
            {
                // Acc/Root 下的骑手副本部件（主角自己有 Root）+ 马路 Shadow：不重复画
                sr.enabled = false;
            }
        }
        if (assigned < 9)
            Debug.LogWarning("[HeroAppearanceFx] 马分件只贴上 " + assigned + " 个（应 14 个），查 SPUM 马图/节点名是否变动");
    }

    static Sprite ResolveHorseSprite(Transform node, Transform horse, Dictionary<string, Sprite> sheet)
    {
        switch (node.name)
        {
            case "Head": return GetSprite(sheet, "Head");
            case "Neck": return GetSprite(sheet, "Neck");
            case "BodyFront": return GetSprite(sheet, "BodyFront");
            case "BodyBack": return GetSprite(sheet, "BodyBack");
            case "Tail": return GetSprite(sheet, "Tail");
            case "Acc": return GetSprite(sheet, "Acc");   // 马鞍
            case "FrontFootTop":
                return GetSprite(sheet, Under(node, horse, "Pivot_FootBackSet") ? "FootBackTop" : "FootFrontTop");
            case "FrontFootBottom":
                return GetSprite(sheet, Under(node, horse, "Pivot_FootBackSet") ? "FootBackBottom" : "FootFrontBottom");
            default: return null;
        }
    }

    /// <summary>node 的父链上（不含 ancestor）是否挂着名为 childName 的节点。</summary>
    static bool Under(Transform node, Transform ancestor, string childName)
    {
        var t = node.parent;
        while (t != null && t != ancestor)
        {
            if (t.name == childName) return true;
            t = t.parent;
        }
        return false;
    }

    static Dictionary<string, Sprite> LoadHorseSheet(string path)
    {
        if (HorseSheetCache.Count > 0) return HorseSheetCache;
        var arr = Resources.LoadAll<Sprite>(path);
        for (int i = 0; i < arr.Length; i++)
            if (arr[i] != null && !HorseSheetCache.ContainsKey(arr[i].name))
                HorseSheetCache[arr[i].name] = arr[i];
        return HorseSheetCache;
    }

    static Sprite GetSprite(Dictionary<string, Sprite> sheet, string name)
    { Sprite sp; return sheet.TryGetValue(name, out sp) ? sp : null; }

    /// <summary>缓存主角/马 Animator 的参数可用性（只查一次）。</summary>
    void ResolveMountRefs()
    {
        if (_mountRefsResolved) return;
        _mountRefsResolved = true;
        // 主角 Animator 在 UnitRoot 子节点上（不是 Hero 根），预制体里由 SPUM_Prefabs._anim 指过去
        var spum = GetComponent<SPUM_Prefabs>();
        _mountHeroAnim = spum != null ? spum._anim : null;
        if (_mountHeroAnim == null) { var ur = transform.Find("UnitRoot"); if (ur != null) _mountHeroAnim = ur.GetComponent<Animator>(); }
        _mountUnitAnim = GetComponent<UnitAnimation>();
        if (_mountAnim != null)
        {
            _mountAnimHasMove = HasAnimParam(_mountAnim, "1_Move");
            _mountAnimHasDeath = HasAnimParam(_mountAnim, "isDeath");
            _mountAnimHasAttack = HasAnimParam(_mountAnim, "2_Attack");
            _mountAnimHasDamaged = HasAnimParam(_mountAnim, "3_Damaged");
        }
        if (_mountHeroAnim != null)
        {
            _heroAnimHasMove = HasAnimParam(_mountHeroAnim, "1_Move");
            _heroAnimHasDeath = HasAnimParam(_mountHeroAnim, "isDeath");
        }
    }

    static bool HasAnimParam(Animator anim, string name)
    {
        var ps = anim.parameters;
        for (int i = 0; i < ps.Length; i++)
            if (ps[i].name == name) return true;
        return false;
    }

    /// <summary>马动画对齐骑手状态：移动/死亡镜像主角同名布尔；攻击锁 / 受击白闪上升沿触发马动作。</summary>
    void SyncMountAnim()
    {
        if (_mountAnim == null) return;
        ResolveMountRefs();
        if (_mountAnimHasMove && _heroAnimHasMove)
            _mountAnim.SetBool("1_Move", _mountHeroAnim.GetBool("1_Move"));
        if (_mountAnimHasDeath && _heroAnimHasDeath)
            _mountAnim.SetBool("isDeath", _mountHeroAnim.GetBool("isDeath"));
        if (_mountUnitAnim == null) return;

        bool attack = _mountUnitAnim.InAttackLock;
        if (attack && !_prevAttackLock && _mountAnimHasAttack) _mountAnim.SetTrigger("2_Attack");
        _prevAttackLock = attack;

        bool hit = _mountUnitAnim.HitFlashRunning;
        if (hit && !_prevHitFlash && _mountAnimHasDamaged) _mountAnim.SetTrigger("3_Damaged");
        _prevHitFlash = hit;
    }
}
