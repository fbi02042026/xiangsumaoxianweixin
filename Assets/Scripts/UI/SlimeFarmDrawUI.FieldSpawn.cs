using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-31 主人拍板】农场史莱姆定时刷新：每 10 分钟判定一次，有概率出现 1 只，最多 20 只；
/// 诱饵加速期间判定间隔缩短一半（10 分钟 → 5 分钟）。数量落 SaveData.farmSlimeCount，
/// 关窗期间到点判定在下次开窗时补算（ProcessOfflineFieldSpawn）。
/// </summary>
public partial class SlimeFarmDrawUI
{
    long NowUnix() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>首次开农场给初始 4 只；并把数量钳在合法范围。</summary>
    void InitFieldPopulation()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        if (!data.farmFieldInited)
        {
            data.farmFieldInited = true;
            data.farmSlimeCount = TownDrawDefs.FieldInitSlimeCount;
            data.farmSlimeSpawnUnix = NowUnix();
            SaveSystem.Instance.Save();
        }
        if (data.farmSlimeCount < 0) data.farmSlimeCount = 0;
        if (data.farmSlimeCount > TownDrawDefs.FieldSlimeMax) data.farmSlimeCount = TownDrawDefs.FieldSlimeMax;
    }

    /// <summary>在指定时刻的刷新判定间隔：诱饵加速中减半。</summary>
    int CurrentFieldSpawnInterval(long atUnix, SaveData data)
    {
        bool buff = data != null && atUnix < data.farmBaitBuffUntilUnix;
        if (!buff) return TownDrawDefs.FieldSpawnIntervalSec;
        return Mathf.Max(1, Mathf.RoundToInt(TownDrawDefs.FieldSpawnIntervalSec * TownDrawDefs.BaitBuffIntervalScale));
    }

    /// <summary>开窗补算离线期间到点的刷新判定（最多补算 500 次防异常时钟）。</summary>
    void ProcessOfflineFieldSpawn()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || !data.farmFieldInited) return;
        long now = NowUnix();
        if (data.farmSlimeSpawnUnix <= 0 || data.farmSlimeSpawnUnix > now)
        {
            data.farmSlimeSpawnUnix = now;
            SaveSystem.Instance.Save();
            return;
        }
        int guard = 0;
        int added = 0;
        while (guard < 500)
        {
            int iv = CurrentFieldSpawnInterval(data.farmSlimeSpawnUnix, data);
            if (now - data.farmSlimeSpawnUnix < iv) break;
            data.farmSlimeSpawnUnix += iv;
            guard++;
            if (data.farmSlimeCount < TownDrawDefs.FieldSlimeMax && UnityEngine.Random.value < TownDrawDefs.FieldSpawnChance)
            {
                data.farmSlimeCount++;
                added++;
            }
        }
        if (guard > 0) SaveSystem.Instance.Save();
        if (added > 0)
            Debug.Log("[SlimeFarm] 离线期间刷新史莱姆 +" + added + "（当前 " + data.farmSlimeCount + "/" + TownDrawDefs.FieldSlimeMax + "）");
    }

    /// <summary>开窗期间每帧调用：到点判定是否刷新 1 只（上限 20），成功即生成并保存。</summary>
    void TickFieldSpawn()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || !data.farmFieldInited) return;
        long now = NowUnix();
        if (data.farmSlimeSpawnUnix <= 0 || data.farmSlimeSpawnUnix > now)
        {
            data.farmSlimeSpawnUnix = now;
            return;
        }
        int guard = 0;
        int added = 0;
        while (guard < 20)
        {
            int iv = CurrentFieldSpawnInterval(data.farmSlimeSpawnUnix, data);
            if (now - data.farmSlimeSpawnUnix < iv) break;
            data.farmSlimeSpawnUnix += iv;
            guard++;
            if (data.farmSlimeCount < TownDrawDefs.FieldSlimeMax && UnityEngine.Random.value < TownDrawDefs.FieldSpawnChance)
            {
                data.farmSlimeCount++;
                added++;
            }
        }
        if (guard == 0) return;
        int firstNewSlot = data.farmSlimeCount - added;
        SaveSystem.Instance.Save();
        for (int i = 0; i < added; i++)
        {
            int slot = firstNewSlot + i;
            EnsureShinyRolled(data, slot + 1);
            SpawnFieldSlime(slot, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(60f), IsShinySlot(data, slot));
        }
        if (added > 0)
            Debug.Log("[SlimeFarm] 定时刷新史莱姆 +" + added + "（当前 " + data.farmSlimeCount + "/" + TownDrawDefs.FieldSlimeMax + "）");
    }

    // ============================================================
    // 闪光史莱姆槽位（持久化，防关窗重开反复重掷）
    // ============================================================

    /// <summary>【2026-12-31 主人拍板方案1】闪光史莱姆：保留原蓝色身体，背后叠一层金色光环（复用「礼物底光」图）。
    /// 之前给身体 Image.color 乘金色会把蓝图乘成绿色，已改走独立光环层。</summary>
    static Material _shinyRimMat;

    /// <summary>金边材质（纯色轮廓：只取贴图 alpha 当遮罩，颜色走 Image.color），全场共用一个实例。</summary>
    static Material ShinyRimMaterial()
    {
        if (_shinyRimMat != null) return _shinyRimMat;
        var sh = Resources.Load<Shader>("Shaders/UIAlphaTint");
        if (sh == null)
        {
            Debug.LogError("[SlimeFarmDrawUI] 金边 Shader 缺失：Resources/Shaders/UIAlphaTint");
            return null;
        }
        _shinyRimMat = new Material(sh);
        return _shinyRimMat;
    }

    void AddShinyHalo(RectTransform slimeRt)
    {
        if (slimeRt == null) return;

        // 金边（2026-12-31 主人「不像描边 像是重影」后改法）：身体同帧贴图的纯金轮廓副本，垫在身体后面、等比放大一圈。
        // 不用 Image+Outline：那只是把整张图（含贴图本来的深色描边）平移错色，蓝×金变绿、黑×金还是黑，看着是重影。
        // 这里走 UIAlphaTint 只取贴图 alpha 当轮廓，逐帧由 SlimeShinySparkles 跟 Body 的当前帧同步。
        var bodyTr = slimeRt.Find("Body");
        var bodyImg = bodyTr != null ? bodyTr.GetComponent<Image>() : null;
        Image rimImg = null;
        var rimMat = ShinyRimMaterial();
        if (bodyImg != null && rimMat != null)
        {
            var rimGo = new GameObject("ShinyRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(slimeRt, false);
            Stretch(rimGo.GetComponent<RectTransform>());
            rimGo.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
            rimImg = rimGo.GetComponent<Image>();
            rimImg.material = rimMat;
            rimImg.color = new Color(1f, 0.86f, 0.24f, 1f);
            rimImg.preserveAspect = true;
            rimImg.raycastTarget = false;
            rimImg.sprite = bodyImg.sprite;
            rimGo.transform.SetSiblingIndex(bodyTr.GetSiblingIndex());   // 压在身体后面、光环前面
        }

        var haloGo = new GameObject("ShinyHalo", typeof(RectTransform), typeof(Image));
        haloGo.transform.SetParent(slimeRt, false);
        haloGo.transform.SetSiblingIndex(0);   // 压在身体层后面
        var rt = haloGo.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        // 【2026-12-31 主人反馈「有点暗」】原 1.7 倍 + 等比缩放后横向只剩 1.3 倍，亮芯全被身体盖住；放大到 2.2 倍并铺满容器
        rt.sizeDelta = slimeRt.sizeDelta * 2.2f;
        var img = haloGo.GetComponent<Image>();
        var sp = Resources.Load<Sprite>("UI/广告送佣兵/礼物底光");
        if (sp == null) Debug.LogError("[SlimeFarmDrawUI] 闪光光环图缺失：Resources/UI/广告送佣兵/礼物底光");
        else img.sprite = sp;
        img.color = new Color(1f, 0.88f, 0.45f, 1f);
        img.preserveAspect = false;
        img.raycastTarget = false;
        // 【2026-12-31】光环呼吸 + 金色光点向外散发（动态闪烁）；金边逐帧跟身体当前帧
        slimeRt.gameObject.AddComponent<SlimeShinySparkles>().Init(rt, bodyImg, rimImg);
    }

    bool IsShinySlot(SaveData data, int slot)
    {
        if (data == null || slot < 0 || data.farmShinySlots == null) return false;
        return data.farmShinySlots.Contains(slot);
    }

    /// <summary>为尚未判定过闪光的槽位 [rolled..n) 掷点；已判定过的槽位不重掷。</summary>
    void EnsureShinyRolled(SaveData data, int n)
    {
        if (data == null) return;
        if (data.farmShinySlots == null) data.farmShinySlots = new System.Collections.Generic.List<int>();
        int rolled = Mathf.Clamp(data.farmShinyRolledCount, 0, n);
        bool changed = data.farmShinyRolledCount != n;
        for (int i = rolled; i < n; i++)
        {
            if (UnityEngine.Random.value < TownDrawDefs.ShinySlimeChance)
            {
                if (!data.farmShinySlots.Contains(i)) data.farmShinySlots.Add(i);
                changed = true;
            }
        }
        data.farmShinyRolledCount = n;
        if (changed) SaveSystem.Instance?.Save();
    }

    /// <summary>普通史莱姆被压扁 / 抽走时扣存档数量 + 同步闪光槽位与其余史莱姆下标。</summary>
    void ConsumeFieldSlot(SlimeView v)
    {
        if (v == null || v.IsKing || !v.FieldCounted) return;
        int index = v.Index;
        v.FieldCounted = false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.farmSlimeCount = Mathf.Max(0, data.farmSlimeCount - 1);
        if (data.farmShinySlots != null)
        {
            data.farmShinySlots.Remove(index);
            for (int k = 0; k < data.farmShinySlots.Count; k++)
                if (data.farmShinySlots[k] > index) data.farmShinySlots[k]--;
        }
        if (data.farmShinyRolledCount > 0) data.farmShinyRolledCount--;
        for (int i = 0; i < _slimes.Count; i++)
        {
            var s = _slimes[i];
            if (s != null && !s.IsKing && s.FieldCounted && s.Index > index) s.Index--;
        }
        SaveSystem.Instance?.Save();
    }
}
