using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 角色界面（CharacterUI）**专属**背包网格。只服务角色页，不要被别的界面复用。
/// 【2026-12-24 主人拍板·3 页逐格解锁】预制体一屏 7 列 × 3 行 = 21 格，共 3 页 = 63 个全局槽：
/// 全局序号 g = page*21 + 页内行优先序号（0..20）
/// = page*SlotsPerPage + cell.gridY*Columns + cell.gridX，
/// 其中 cell.gridY = 页内行（0..2）、cell.gridX = 页内列（0..6）保持页内坐标，
/// 使 FindCellRect 每页都能命中格子（详见 LogicalRowsPerPage 覆盖说明）。
/// 解锁 = 连续前缀 [0, N)（N = GameConfig.GetHeroVaultUnlockedSlots），严格逐格、上一页开完才开下一页；
/// 翻页查看自由，不受 N 限制。价格/货币按页：第 1 页 300 金币 / 第 2 页 500 金币 / 第 3 页 10 钻。
/// <para>与战斗 / 弹窗背包的 4 列网格（GameConfig.BACKPACK_*）<b>完全解耦</b>，两边互不影响。</para>
/// </summary>
public class HeroVaultGrid : TownBackpackGrid
{
    /// <summary>显示列数；&lt;= 0 时回退基类默认（逻辑列数）。</summary>
    public int columns = 7;
    /// <summary>显示的解锁行数；保留序列化兼容，新机制下锁判定改走全局前缀（见 IsCellLockedForDisplay）。</summary>
    public int unlockedDisplayRows = 2;
    /// <summary>显示的页索引（0 基，0..2）；只做逻辑行显示偏移，不移动/不删除任何存档道具。</summary>
    public int page = 0;

    protected override int DisplayColumns()
    {
        return columns > 0 ? columns : base.DisplayColumns();
    }

    protected override int DisplayUnlockedRows()
    {
        // 整行锁图案关闭：新机制是逐格前缀锁，不允许基类画出「整行锁」遮罩
        return HeroVaultSystem.RowsPerPage;
    }

    protected override int DisplayPageIndex()
    {
        return page > 0 ? page : base.DisplayPageIndex();
    }

    /// <summary>角色页逻辑网格列数 = 预制体列数（7）。</summary>
    protected override int LogicalColumns() => HeroVaultSystem.Columns;
    /// <summary>角色页全局逻辑行数上限 = 每页行数 × 3 页 = 9（63 格）。</summary>
    protected override int LogicalRowsMax() => HeroVaultSystem.RowsMax;
    /// <summary>
    /// 角色页覆盖为 0：让 MapDisplayIndexToLogical 的页偏移为 0，格子 gridY 保持页内坐标（0..2），
    /// 保证 BackpackGridVisual.FindCellRect(gx,gy) 在任意页都能按本页格子命中，不走回退坐标。
    /// 全局槽序号改由 GlobalSlotOf 合成（page*21 + 页内行优先序号）。
    /// </summary>
    public override int LogicalRowsPerPage() => 0;

    /// <summary>角色页开放「锁格点击 → 逐格解锁」入口（仅本网格开，四列弹窗 / 战斗背包不开）。</summary>
    protected override bool SupportsCellDiamondUnlock() => true;

    /// <summary>格子的全局槽序号 = page*21 + 页内行优先序号（gridY*Columns + gridX）。</summary>
    int GlobalSlotOf(GridCellUI cell)
    {
        int slotsPerPage = HeroVaultSystem.Columns * HeroVaultSystem.RowsPerPage;
        return DisplayPageIndex() * slotsPerPage + cell.gridY * HeroVaultSystem.Columns + cell.gridX;
    }

    /// <summary>角色页锁判定唯一出口：全局序号 &lt; 已解锁前缀 N 才算解锁。</summary>
    protected override bool IsCellLockedForDisplay(GridCellUI cell, int displayIndex, int cols,
        int unlockedRowsDisplay, SaveData saveData)
    {
        return !GameConfig.IsHeroVaultSlotUnlocked(saveData, GlobalSlotOf(cell));
    }

    /// <summary>角色页锁格点击 → 严格逐格解锁下一个格（按页金币 / 钻石）。</summary>
    protected override void OnLockedCellClicked(GridCellUI cell)
    {
        BackpackCellUnlockPopup.ShowHeroVaultSlot(GlobalSlotOf(cell), () =>
        {
            Refresh();
            CharacterUI.Instance?.RefreshAll();
        });
    }

    /// <summary>
    /// 角色页走自己的 <see cref="HeroVaultSystem"/>（数据源 = 存档全量装备池 + 展示位，7 列全局排布），
    /// 不再走基类那条 BattleBagSystem（4 列）的默认分支。只取当前页的铺设清单。
    /// </summary>
    protected override List<BackpackGridVisual.ItemPlacement> CollectPlacements(int unlockedRowsDisplay)
    {
        return HeroVaultSystem.Collect(DisplayPageIndex());
    }

    /// <summary>已解锁格数 = 全局连续前缀 N（14..63）。</summary>
    public override int UnlockedSlotCount()
    {
        return HeroVaultSystem.UnlockedSlots();
    }
}
