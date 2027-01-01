/// <summary>
/// <see cref="EquipGroundDropFx"/> 的图标缩放分片（2027-01-02 主人「但是道具不用那么大可以缩小点」）。
///
/// <para>装备掉落维持原大小（<c>_itemScale = 1</c>）；金币 / 材料 / 钻石 / 卷轴这类<b>道具</b>掉落
/// 走 <see cref="LOOT_ITEM_SCALE"/> 缩小图标、外发光、贴地阴影与名字间距（光柱 / 地面光环仍按
/// 稀有度分档 <see cref="LightTierOf"/> 不跟着缩，名字字号也不缩，保证可读）。</para>
/// </summary>
public partial class EquipGroundDropFx
{
    /// <summary>道具掉落的图标缩放（相对装备掉落的 0.72 世界宽 → 约 0.52）。只用于 <c>SpawnForLootItem</c>。</summary>
    const float LOOT_ITEM_SCALE = 0.72f;

    /// <summary>本场缩放：装备 = 1、道具 = <see cref="LOOT_ITEM_SCALE"/>（Apply 前由 SpawnCore 设，Recycle 复位）。</summary>
    float _itemScale = 1f;

    /// <summary>本场图标世界宽度（框宽 × 图标占比 × 缩放）。</summary>
    float IconWorldWidth =>
        FRAME_WORLD_WIDTH * (SHOW_EQUIP_FRAME ? ICON_WIDTH_RATIO : ICON_WIDTH_RATIO_NOFRAME) * _itemScale;

    /// <summary>名字中心在物品中心之上多少（跟缩放走，小图标不配一颗高悬的字）。</summary>
    float NameGap => NAME_GAP * _itemScale;
}
