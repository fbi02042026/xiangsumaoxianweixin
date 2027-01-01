using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 角色页 — 考核执照入口（2026-12-11 新建，独立 partial，职责只有这一件事）。
/// <para>入口走现成 BuildSideBtn 在右列运行时建按钮，不碰角色页 prefab / meta（美术排版不动）。</para>
/// <para>纵向位置 −450：右列现有 天赋 0 / 技能 −90 / 背包 −180 / 看板 −270 / 切换职业 −360，
/// 同列 90 间距顺延一格，不与已有按钮重叠。</para>
/// </summary>
public partial class CharacterUI
{
    Button licenceButton;

    /// <summary>由 CharacterUI.Clicks.cs 的 WireClicks() 调一行；幂等，重复调用不建第二个。</summary>
    internal void EnsureLicenceEntry()
    {
        // 【2026-12-20 主人拍板】广告位未配置前执照功能隐藏（等流量主开通填 adUnitId 后自动恢复，见 LicenceSystem.FeatureOpen）。
        if (!LicenceSystem.FeatureOpen) return;
        if (licenceButton != null) return;
        var talent = talentButton;
        if (talent == null)
        {
            Debug.LogError("[CharacterUI] 天赋按钮缺失，执照入口无法定位右列（不兜底）");
            return;
        }
        Transform parent = talent.transform.parent;   // Content/Stage/RightButtons
        if (parent == null || parent.Find("LicenceButton") != null)
        {
            licenceButton = parent != null ? parent.Find("LicenceButton")?.GetComponent<Button>() : null;
            if (licenceButton != null) RedDot.Bind(licenceButton.transform, RedDot.Licence);   // 已建过也要补红点（幂等）
            return;
        }

        BuildSideBtn(parent, "LicenceButton", "执照", -450f, new Color(0.55f, 0.42f, 0.2f, 1f));
        licenceButton = parent.Find("LicenceButton")?.GetComponent<Button>();
        if (licenceButton == null)
        {
            Debug.LogError("[CharacterUI] 执照入口按钮建完却找不到组件（不兜底）");
            return;
        }
        licenceButton.onClick.RemoveAllListeners();
        licenceButton.onClick.AddListener(OpenLicence);
        RedDot.Bind(licenceButton.transform, RedDot.Licence);   // 【2027-01-01】通过未领红点（与主界面入口同键）
    }

    void OpenLicence()
    {
        LicenceUI.Show();
    }
}
