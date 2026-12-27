using UnityEngine;

/// <summary>
/// 【2026-11-11 主人拍板「以后装备必走稀有度框体 统一下」】装备稀有度框体图的全局唯一出口。
///
/// 五档装备框美术（Assets/Resources/UI/Battle/zhaungbeitihuan/，主人 2026-12-24 拍板统一升级为 AI 高清立体框，五档独立）：
///   传奇 → zhaungbeijin（橙金）；史诗 → zhuangbeizi（紫）；稀有 → zhuangbeilan（蓝）；
///   优秀 → zhuangbeilv（绿）；普通 → zhuangbeibai（白）。
///   2026-12-24 前史诗与稀有共用蓝框；本次五档各独立，色盲友好（稀有亮青蓝 / 史诗暗梅紫靠明暗+色相拉开）。
/// 300×300 方图（原 150×150 升级高清）、meta 无九宫格 spriteBorder → 使用方一律 Simple + preserveAspect（禁 Sliced 拉伸变形）；
/// 框中心是实心深底 → 必须<b>垫在装备图标之下</b>用（照替换弹窗 Iconbg 用法，压图标之上会盖图）。
///
/// 已落地（装备「展示格」类界面）：战斗装备快捷槽 EquipQuickSlotUI / 装备替换弹窗
/// EquipReplaceConfirmUI / 竞技商店装备类商品 ArenaPopupUI / 邮件详情装备附件格 MailDetailUI /
/// 获得奖励弹窗装备条目 RewardPopupUI。
/// 不适用：背包跨格占位容器（BackpackGridVisual，多格装备是长方形，方框图会留空）——仍走
/// EquipRarityRim 描边，两套边界见各自注释。
/// 取不到资源 LogError 不兜底（铁律：不让缺资源的界面开天窗）。
/// </summary>
public static class EquipRarityFrame
{
    const string Dir = "UI/Battle/zhaungbeitihuan/";
    /// <summary>【2026-12-27 主人拍板「所有道具图标框用这个，空白的都用这个框」】
    /// 无品质道具 / 空白道具格的默认图标框（100×100 卡其八角框，Simple + preserveAspect，
    /// 与品质框一样中心实心 → 必须垫在图标之下用；需要按品质区分的装备/徽记才改走 <see cref="SpriteOf"/>）。</summary>
    public const string DefaultIconFramePath = "UI/Art/Common/图标框";

    /// <summary>【2026-12-24 主人拍板「框缩小点、装备大小不动」】运行时铺满槽位的装备栏品质框
    /// 每边相对槽位内缩量（唯一真源；EquipQuickSlotUI / CharacterEquipBar 共用，保证战斗与角色装备栏框大小统一）。
    /// 只缩外框，iconImage 装备图标与槽位几何一律不动；设为 0 即恢复铺满。</summary>
    public const float SlotFrameInset = 10f;

    /// <summary>无品质道具 / 空白道具格的默认图标框唯一出口（取不到 LogError 不兜底）。</summary>
    public static Sprite DefaultIconFrame()
    {
        var sp = Resources.Load<Sprite>(DefaultIconFramePath);
        if (sp == null)
            Debug.LogError("[EquipRarityFrame] 找不到默认道具图标框 " + DefaultIconFramePath + "，请确认贴图已导入 Resources");
        return sp;
    }

    /// <summary>按装备稀有度取装备框图（五档映射唯一真源；别处禁止再私抄一份）。</summary>
    public static Sprite SpriteOf(Rarity r)
    {
        string name;
        switch (r)
        {
            case Rarity.Legendary:
                name = "zhaungbeijin";   // 传奇 → 橙金
                break;
            case Rarity.Epic:
                name = "zhuangbeizi";    // 【2026-12-24】史诗 → 独立紫框（原共用蓝框，现五档独立）
                break;
            case Rarity.Rare:
                name = "zhuangbeilan";   // 稀有 → 蓝
                break;
            case Rarity.Uncommon:
                name = "zhuangbeilv";    // 优秀 → 绿
                break;
            default:
                name = "zhuangbeibai";   // 普通 → 白
                break;
        }
        var sp = Resources.Load<Sprite>(Dir + name);
        if (sp == null)
            Debug.LogError($"[EquipRarityFrame] 找不到装备格子框 {Dir + name}，请确认素材已放进 Resources");
        return sp;
    }
}
