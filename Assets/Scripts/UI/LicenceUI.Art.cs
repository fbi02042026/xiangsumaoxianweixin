using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗 — 美术装载（LicenceUI 的 partial，单一职责：按路径加载图并塞进 prefab 槽位）。
/// <para>为什么不用 prefab 里的 sprite 引用：执照文件夹 30 张图的 .meta 全是 56 字符标识，
/// 按 AGENTS.md §2.3 不得写进 guid 字段，也不换发；统一 Resources.Load 路径加载。</para>
/// <para>缺图一律 LogError（不兜底、不复制资源、不写「图丢了才补」的运行时补丁）。</para>
/// </summary>
public partial class LicenceUI
{
    const string ArtDir = "UI/执照/";

    /// <summary>按 执照 文件夹资源名取 Sprite（LicencePromotionUI 共用）；缺图 LogError 不兜底。</summary>
    internal static Sprite SpriteOf(string name)
    {
        string path = ArtDir + name;
        var sp = Resources.Load<Sprite>(path);
        if (sp == null)
            Debug.LogError("[Licence] 图片取不到：" + path + "（Resources/UI/执照/ 下，Texture Type 需为 Sprite）");
        return sp;
    }

    /// <summary>给 prefab 所有 Image 槽位装图。只换 Sprite，不改 rect / anchor / scale。</summary>
    void ApplyArt()
    {
        SetSprite("Panel/Frame", "_0014_奇幻金色宝石游戏边框");
        SetSprite("Panel/TitleDivider", "_0009_图层-11");
        SetSprite("Panel/Title", "_0000_biaoti");
        SetSprite("Panel/CloseX", "_0010_图层-10");
        SetSprite("Panel/Card/BigBadge", "普通D");   // Refresh 会按当前档覆盖（五档首档 D）
        SetSprite("Panel/Card/CardBg", "_0012_图层-7");
        SetSprite("Panel/Card/RewardFrame", "_0011_图层-8");
        SetSprite("Panel/Card/RewardFrame/RewardIcon", "UI/Icons/Common/icon_diamond_blue");
        SetSprite("Panel/Card/Req1/Icon", "UI/EquipIcons/Sword_1");
        SetSprite("Panel/Card/Req2/Icon", "UI/Art/Common/满星");
        SetSprite("Panel/Card/Req3/Icon", "UI/Icons/Common/icon_gold");
        SetSprite("Panel/Card/ReqDiamond", "_0017_图层-12");
        SetSprite("Panel/Card/RewardDiamond", "_0017_图层-12");
        SetSprite("Panel/ExamButton", "_0013_图层-6");          // 12:17 新版 prefab：按钮从 Card 移到 Panel
        SetSprite("Panel/GradeRow/Viewport/Content/Pointer", "_0016_jiantou");

        // 五档徽章（D C B A S）：列表用普通版，大徽章在 Refresh 按当前档换图（E/F 节点已收起，不再装图）
        for (int i = 0; i < DisplayOrder.Length; i++)
            SetSprite("Panel/GradeRow/Viewport/Content/Grade" + DisplayOrder[i], "普通" + DisplayOrder[i]);
    }

    void SetSprite(string nodePath, string pathOrName)
    {
        var t = transform.Find(nodePath);
        if (t == null)
        {
            Debug.LogError("[Licence] ApplyArt 缺节点：" + nodePath);
            return;
        }
        var img = t.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[Licence] ApplyArt 节点无 Image：" + nodePath);
            return;
        }
        // ArtDir 下的用短名，跨目录的传 Resources 全路径
        Sprite sp = pathOrName.StartsWith("UI/") ? Resources.Load<Sprite>(pathOrName) : SpriteOf(pathOrName);
        if (sp == null)
            Debug.LogError("[Licence] ApplyArt 图片取不到：" + pathOrName);
        else
            img.sprite = sp;
    }
}
