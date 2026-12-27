using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 敌方战力估算表自检 / 打印工具（2026-12-27，配合 <see cref="EnemyPowerCalc"/>）。
/// 用途：调了怪物数值表 / 战斗调参后，在编辑器里一键核对主线 8 章 × 10 关 + 资源副本 / 羁绊 /
/// 支线岛 / 终章 / 无限裂隙的敌方战力与推荐战力，判断红字阈值是否合理。只读、不写文件、不改任何数值。
/// </summary>
public static class EnemyPowerTableTool
{
    [MenuItem("Tools/敌人战力/打印关卡敌方战力表")]
    public static void PrintStagePowerTable()
    {
        var sb = new StringBuilder();
        sb.AppendLine("[EnemyPower] 主线关卡敌方战力表（普通难度；敌方临界 / 推荐战力 / Boss单发，全部整数，战力按 50/100/500 取整）");
        sb.AppendLine("章  关  关型   敌方临界   推荐战力   Boss单发");
        for (int ch = 1; ch <= 8; ch++)
        {
            for (int s = 0; s < 10; s++)
            {
                int enemy = EnemyPowerCalc.StageEnemyPower(ch, s, 0);
                int rec = EnemyPowerCalc.StageRecommendedPower(ch, s, 0);
                int hit = Mathf.RoundToInt(EnemyPowerCalc.StageBossMaxHit(ch, s, 0));
                string kind = s == 9 ? "大Boss" : (s == 4 ? "小Boss" : ((s == 2 || s == 7) ? "精英  " : "普通  "));
                sb.AppendLine($"{ch}  {s + 1:00}  {kind}  {enemy,8}  {rec,8}  {hit,8}");
            }
        }
        sb.AppendLine();
        sb.AppendLine("[EnemyPower] 资源副本 / 羁绊副本（按难度 0/1/2）");
        sb.AppendLine("玩法         难度  敌方临界   推荐战力   Boss单发");
        var kinds = new[] { ActivityDungeonKind.Gold, ActivityDungeonKind.Badge,
                            ActivityDungeonKind.Scroll, ActivityDungeonKind.Gift };
        for (int k = 0; k < kinds.Length; k++)
        {
            for (int d = 0; d <= 2; d++)
                AppendContext(sb, EnemyPowerCalc.EnemyPowerContext.ActivityDungeon(kinds[k], d));
        }
        AppendContext(sb, EnemyPowerCalc.EnemyPowerContext.BondDungeon());

        sb.AppendLine();
        sb.AppendLine("[EnemyPower] 支线岛 / 终章追查");
        for (int i = 1; i <= SideIslandDefs.Count; i++)
            AppendContext(sb, EnemyPowerCalc.EnemyPowerContext.Island(i));
        for (int i = 1; i <= FinaleDefs.Count; i++)
            AppendContext(sb, EnemyPowerCalc.EnemyPowerContext.FinaleStage(i));

        sb.AppendLine();
        sb.AppendLine("[EnemyPower] 无限裂隙（起点层 / 精英层 / Boss 层抽样）");
        int[] stages = { 1, 2, 5, 10, 11, 15, 20, 21, 30, 40, 50 };
        for (int i = 0; i < stages.Length; i++)
            AppendContext(sb, EnemyPowerCalc.EnemyPowerContext.EndlessRift(stages[i]));

        Debug.Log(sb.ToString());
    }

    static void AppendContext(StringBuilder sb, EnemyPowerCalc.EnemyPowerContext ctx)
    {
        int enemy = EnemyPowerCalc.EnemyPower(ctx);
        int rec = EnemyPowerCalc.RecommendedPower(ctx);
        int hit = Mathf.RoundToInt(EnemyPowerCalc.BossMaxHit(ctx));
        sb.AppendLine($"{ctx.DisplayName,-14} {ctx.Difficulty,2}  {enemy,8}  {rec,8}  {hit,8}");
    }
}
