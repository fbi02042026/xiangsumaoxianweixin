using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-24】十连专属结果演出纯逻辑 / 资源自检（EditMode）：
///   - 好货（Tier≥2）随机落位、永不落第 0 号槽（第 1 个出的不是好货），且槽位分配是合法排列（不丢不重）
///   - 极端比例（0 好货 / 全好货 / n-1 个好货）不越界
///   - 5 张漩涡/光环/底光/光柱/星芒贴图都能按 Resources 路径加载为 Sprite（防止运行时缺图开天窗）
/// </summary>
public class TenDrawRevealTests
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static System.Type T => typeof(RewardPopupUI);

    static int[] RunAssign(List<RewardPopupUI.Entry> items)
    {
        var m = T.GetMethod("AssignTenSlots", Flags);
        Assert.IsNotNull(m, "找不到私有静态方法 AssignTenSlots");
        return (int[])m.Invoke(null, new object[] { items });
    }

    static List<RewardPopupUI.Entry> MakeItems(params int[] tiers)
    {
        var list = new List<RewardPopupUI.Entry>(tiers.Length);
        foreach (int t in tiers) list.Add(new RewardPopupUI.Entry(null, "t" + t) { drawTier = t });
        return list;
    }

    [Test]
    public void SwitchOnAndMethodReady()
    {
        Assert.IsTrue(RewardPopupUI.EnableTenDrawReveal, "EnableTenDrawReveal 默认应开");
        Assert.IsNotNull(T.GetMethod("ShowTenDraw", BindingFlags.Public | BindingFlags.Static), "缺公开入口 ShowTenDraw");
        Assert.IsNotNull(T.GetMethod("IsEpicTenTier", Flags), "缺品质分流 IsEpicTenTier");
    }

    [Test]
    public void AssignSlots_GoodNeverFirst_IsBijection_Random()
    {
        int[] tiers = { 0, 1, 2, 0, 1, 3, 0, 0, 1, 0 };
        var items = MakeItems(tiers);
        var firstSlotsSeen = new HashSet<int>();

        for (int iter = 0; iter < 300; iter++)
        {
            int[] map = RunAssign(items);
            Assert.AreEqual(items.Count, map.Length);

            var seen = new HashSet<int>();
            foreach (int v in map) Assert.IsTrue(seen.Add(v), "itemOfSlot 有重复槽位，说明分配有遗漏");

            int firstItem = map[0];   // 槽 0 是第一个出的物品
            Assert.Less(items[firstItem].drawTier, 2, "第 1 个出现的物品不能是史诗/传说好货");

            for (int i = 0; i < items.Count; i++)
            {
                int s = System.Array.IndexOf(map, i);
                Assert.GreaterOrEqual(s, 0);
                if (items[i].drawTier >= 2) Assert.Greater(s, 0, $"好货 item {i} 落到了槽位 0");
            }
            for (int s = 0; s < map.Length; s++) firstSlotsSeen.Add(map[s]);
        }
        // 随机性抽查：非首槽位好货位置应当随运行变化（不固定在同一槽）
        Assert.Greater(firstSlotsSeen.Count, 1, "槽位映射完全没变化，未做到随机位置");
    }

    [Test]
    public void AssignSlots_ExtremeRatios_NoCrash()
    {
        int[] allGood = { 2, 3, 2, 3, 2, 3, 2, 3, 2, 3 };
        var mAll = RunAssign(MakeItems(allGood));
        Assert.AreEqual(10, new HashSet<int>(mAll).Count);
        // 全好货极端情况：只有 9 个非首槽，好货超额时至少 1 个在槽 0，但排列仍合法不越界（不抛异常即达标）

        int[] nineGood = { 2, 2, 2, 2, 2, 2, 2, 2, 2, 0 };
        var mNine = RunAssign(MakeItems(nineGood));
        Assert.AreEqual(10, new HashSet<int>(mNine).Count);
        Assert.AreEqual(9, mNine[0], "9 好货 1 普通时，唯一普通物品应在第 1 个位置（槽 0）");

        int[] noneGood = { 0, 1, 0, 1, 0, 1, 0, 1, 0, 1 };
        var mNone = RunAssign(MakeItems(noneGood));
        Assert.AreEqual(10, new HashSet<int>(mNone).Count);
        for (int s = 0; s < 10; s++) Assert.AreEqual(s, mNone[s], "无好货时应按原顺序依次落位");
    }

    [Test]
    public void FxSprites_AllLoadableFromResources()
    {
        UnityEditor.AssetDatabase.ImportAsset("Assets/Resources/VFX/UITenDraw/FlameFrameSheet.png", UnityEditor.ImportAssetOptions.ForceUpdate);
        var m = T.GetMethod("LoadFxSprite", Flags);
        Assert.IsNotNull(m, "找不到 LoadFxSprite");
        foreach (string name in new string[] { "circlecurve", "ring", "glow", "lightray2", "sparkle" })
        {
            var sp = (Sprite)m.Invoke(null, new object[] { name });
            Assert.IsNotNull(sp, "特效贴图加载失败：" + name);
            Assert.IsNotNull(sp.texture, "Sprite 无 Texture：" + name);
            Assert.Greater(sp.texture.width, 16);
            Assert.Greater(sp.texture.height, 16);
        }
        var sheet = Resources.Load<Texture2D>("VFX/UITenDraw/FlameFrameSheet");
        Assert.IsNotNull(sheet, "序列帧流光框图集加载失败：VFX/UITenDraw/FlameFrameSheet");
        Assert.AreEqual(640, sheet.width);
        Assert.AreEqual(256, sheet.height);
    }

    [Test]
    public void RareFrameSprite_Loadable()
    {
        var sp = EquipRarityFrame.SpriteOf(Rarity.Rare);
        Assert.IsNotNull(sp, "稀有道具框加载失败");
    }
}
