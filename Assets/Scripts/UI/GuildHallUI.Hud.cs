using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GuildHallUI 顶部 HUD 刷新与体力飘字（2026-12-29 从 GuildHallUI.cs 纯位移拆出，内容原样未改）。
/// 体力循环、资源数字刷新、名牌/执照徽章、飘字。
/// </summary>
public partial class GuildHallUI
{
    IEnumerator StaminaHudLoop()
    {
        var wait = new WaitForSecondsRealtime(0.5f);
        float sinceSave = 0f;
        while (true)
        {
            StaminaSystem.Tick(save: false);
            RefreshStamina();
            sinceSave += 0.5f;
            // 约每 30 秒落盘一次体力回复，避免杀进程丢进度
            if (sinceSave >= 30f)
            {
                sinceSave = 0f;
                SaveSystem.Instance?.Save();
            }
            yield return wait;
        }
    }

    public static void RefreshAllHudStatic()
    {
        if (Instance != null) Instance.RefreshAllHud();
    }

    // ── 体力加号购买成功飘字（2026-10-20 主人要求：点体力加号购买体力要弹字提示「体力+XX」）──

    /// <summary>
    /// 体力加号领取/购买成功后，在加号上方飘「体力图标 + 体力+XX」（上浮渐隐约 0.9 秒）。
    /// 纯运行时白模、用完即毁，不动预制体；样式与 PlayerJobSelectUI 的体力消耗飘字同口径。
    /// </summary>
    public static void FloatStaminaGain(int amount)
    {
        if (Instance == null || !Instance.isActiveAndEnabled) return;
        if (Instance.staminaPlusButton == null || amount <= 0) return;
        Instance.StartCoroutine(Instance.CoStaminaGainFloat(amount));
    }

    IEnumerator CoStaminaGainFloat(int amount)
    {
        GameObject floatGo = BuildStaminaGainFloat(amount);
        var group = floatGo != null ? floatGo.GetComponent<CanvasGroup>() : null;
        var rt = floatGo != null ? (RectTransform)floatGo.transform : null;
        const float Life = 0.9f;   // 飘字时长（秒）
        const float Rise = 34f;    // 上浮距离（像素）
        float baseY = rt != null ? rt.anchoredPosition.y : 0f;
        for (float t = 0f; t < Life; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.Clamp01(t / Life);
            if (rt != null) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, baseY + Rise * k);
            if (group != null) group.alpha = 1f - k;
            yield return null;
        }
        if (floatGo != null) Destroy(floatGo);
    }

    /// <summary>在体力加号顶边上方挂临时飘字（体力图标 + "体力+N"），纯运行时白模、用完即毁。</summary>
    GameObject BuildStaminaGainFloat(int amount)
    {
        var btnRt = staminaPlusButton.transform as RectTransform;
        if (btnRt == null) return null;

        // 上次协程被打断可能留了残影，先清掉再建新的
        var old = btnRt.Find("StaminaGainFloat");
        if (old != null) Destroy(old.gameObject);

        var go = new GameObject("StaminaGainFloat", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(btnRt, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 10f);
        rt.sizeDelta = new Vector2(200f, 58f);

        // 深色半透明底板（同 PlayerJobSelectUI 体力飘字口径）
        var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        var brt = (RectTransform)bg.transform;
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        var bimg = bg.GetComponent<Image>();
        bimg.color = new Color(0.08f, 0.07f, 0.1f, 0.62f);
        bimg.raycastTarget = false;

        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(go.transform, false);
        var irt = (RectTransform)icon.transform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.pivot = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(44f, 44f);
        irt.anchoredPosition = new Vector2(-56f, 0f);
        var img = icon.GetComponent<Image>();
        // 与资源条同一体力图标（邮件/每日登录体力格用的是药水图，不混用）
        img.sprite = Resources.Load<Sprite>("UI/Art/Icons/Common/icon_stamina");
        img.raycastTarget = false;
        bool hasIcon = img.sprite != null;
        icon.SetActive(hasIcon);

        var labelGo = new GameObject("Num", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        var lrt = (RectTransform)labelGo.transform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.sizeDelta = new Vector2(140f, 58f);
        lrt.anchoredPosition = new Vector2(hasIcon ? 20f : 0f, 0f);
        var t = labelGo.AddComponent<Text>();
        t.font = GameFonts.GetChinese();
        t.fontSize = 38;
        t.fontStyle = FontStyle.Bold;
        t.color = new Color(1f, 0.78f, 0.30f, 1f);   // 同 PlayerPowerHud 获得类飘字的暖金色
        t.alignment = TextAnchor.MiddleCenter;
        t.text = $"体力+{amount}";
        t.raycastTarget = false;
        return go;
    }

    public void RefreshAllHud()
    {
        RefreshGold();
        RefreshStamina();
        RefreshDiamond();   // 2026-10-22 主人拍板（T14）：钻石余额并入现有 HUD 刷新链（ResourceWallet.Add/TrySpend 会自动调 RefreshAllHudStatic）
        RefreshNameplate(); // 2026-10-25 主人加的 topleft 玩家名牌：名字/等级并入同一刷新链
    }

    /// <summary>
    /// 玩家名牌刷新：名字 = StoryProgress.GetPlayerName()（唯一出口，未起名回落默认名），
    /// 等级 = LevelSystem.CurrentLevel（存档永久账，2026-10-25 矫正后跨关/跨章累计）。
    /// 只写文本，不动尺寸/位置。
    /// </summary>
    void RefreshNameplate()
    {
        if (playerNameText != null)
            playerNameText.text = StoryProgress.GetPlayerName();
        // 【2026-12-19 主人要求改回】此前被改成冒险执照短名（LicenceSystem.Name），主人不满
        // 「没让你改不要随便给我动」，恢复等级数字口径（与格子地图名牌同源 LevelSystem.CurrentLevel）。
        if (playerLevelText != null)
            playerLevelText.text = LevelSystem.CurrentLevel.ToString();
        // 【2026-11-03 主人拍板「换成头像1节点 + 重新绑下脚本」】绑定手摆 mask/icon/kuang 只设图，尺寸位置零操作（硬规矩：以主人预制体效果为准）
        // 图源 AvatarDefs = 1 玩家(player) / 2~25 佣兵 H001~H024；弹窗确认后走 RefreshAllHud 到这里换脸
        // 【2026-11-03 踩坑修】「头像1」根节点【没有 Image 组件】（纯布局节点，mask/icon/kuang 挂在它下面）——
        // 旧代码只认 playerAvatarIcon（=GetComponent<Image>()，恒为 null）→ 整段被跳过 → 头像永远停在
        // 预制体里手摆的那张图（主人「根本就没有那个佣兵」）。现在按 Transform 绑三件套，尺寸位置仍零操作。
        if (_avatarRoot != null)
            AvatarNodeUI.BindPrefabNode(_avatarRoot, AvatarDefs.HireIdOf(AvatarDefs.CurrentSlot()));
        else if (playerAvatarIcon != null)
            playerAvatarIcon.sprite = AvatarDefs.LoadSprite(AvatarDefs.CurrentSlot());   // 旧叶子 Icon 口径
        else
            Debug.LogError("[GuildHall] 名牌头像节点取不到（玩家名牌下无 头像1/Icon），头像刷新不了（不兜底）");
        RefreshLicenceBadge();   // 2026-12-11 主人加的「执照」徽章：按当前档换图，没有就不显示
    }

    /// <summary>
    /// 2026-12-11 主人需求：主界面玩家名牌头像下挂「执照」徽章图（玩家名牌/执照 节点，预制体手摆），
    /// 玩家当前是哪个档就换哪张图（普通F~普通S，图源 Resources/UI/执照/，与 LicenceUI 共用 SpriteOf 唯一出口）；
    /// 图取不到就隐藏节点（「没有就不显示」，不兜底、不复制资源）。尺寸/位置全在预制体，代码只换 Sprite。
    /// </summary>
    void RefreshLicenceBadge()
    {
        Transform plate = FindDeepChild(transform, "玩家名牌");
        if (plate == null) return;
        var badge = plate.Find("执照");
        if (badge == null)
        {
            Debug.LogError("[GuildHall] 玩家名牌下缺「执照」节点，执照徽章不显示（不兜底）");
            return;
        }
        var img = badge.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[GuildHall] 「执照」节点缺 Image 组件，执照徽章不显示（不兜底）");
            return;
        }
        // 【2027-01-01】F 档改为 15 级考，新档一档都没有 → 无执照时徽章不显示
        if (!LicenceSystem.HasAny)
        {
            badge.gameObject.SetActive(false);
            return;
        }
        Sprite sp = LicenceUI.SpriteOf("普通" + LicenceDefs.Of(LicenceSystem.Current).Id);
        if (sp == null)
        {
            badge.gameObject.SetActive(false);   // 没有就不显示
            return;
        }
        badge.gameObject.SetActive(true);
        img.sprite = sp;
        img.color = Color.white;
    }

    /// <summary>执照升档回调：主界面徽章即时换图（战力等其余 HUD 一并刷新）。</summary>
    void OnLicencePassed(int oldIdx, int newIdx) => RefreshAllHudStatic();

    /// <summary>名牌头像点击入口：打开头像选择弹窗（2026-10-25 主人需求；2026-10-28 随主界面头像一并恢复）。</summary>
    void OpenAvatarSelect()
    {
        // 【2026-11-03 链路诊断】主人报弹窗异常但日志零条，先亮灯这一步
        Debug.Log("[GuildHall] 名牌头像被点击 → 打开头像选择弹窗");
        AvatarSelectPopup.Open();
    }

    /// <summary>顶条钻石余额显示（T14）：只读 ResourceWallet 的 Diamond，不做任何扣费/加号点击逻辑。</summary>
    void RefreshDiamond()
    {
        if (diamondText == null) return;
        var data = SaveSystem.Instance?.Data;
        long diamond = data != null ? ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond) : 0;
        diamondText.text = FormatResource(diamond);
    }
}
