using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 详情弹窗右侧三页签（属性 / 技能 / 羁绊）+ 羁绊页内容（2026-12-06 主人改预制体：
/// Panel/you 下新增「标签」三页签与「羁绊」页：两个队友头像、羁绊队名、主动/被动）。
/// <para>· 页签节点 prefab 只有 Image，Button 由代码补挂（同「进阶」钮先例，几何不动）。</para>
/// <para>· 羁绊真源 = <see cref="MercSquadDefs"/>（小队/队名/队友）+ <see cref="SquadBondDefs"/>
/// （羁绊名 / 主动 ActiveText / 被动 PassiveText），本文件不抄名单。</para>
/// <para>· 头像口径（迁移自原 Squad.cs 右下角运行时头像行）：已拥有=亮，未拥有=纯黑剪影（2026-12-28 主人要求，
/// 与佣兵池未获得卡同口径）；取图失败只 LogError 不兜底。</para>
/// <para>· 无成型羁绊（野队 / 不在小队）→ 羁绊页写「无羁绊队伍」，头像与技能行收起。</para>
/// </summary>
public partial class MercObtainPopupUI
{
    /// <summary>页签/内容页数量：0 属性 / 1 技能 / 2 羁绊。</summary>
    const int PageCount = 3;
    const string TabRoot = "标签";   // 调用方 you 已定位到 Panel/you，不能再套一层
    static readonly string[] TabNodes = { "1", "2", "3" };
    static readonly string[] PageNodes = { "属性", "技能", "羁绊" };

    GameObject[] _tabs;
    GameObject[] _tabSelects;
    GameObject[] _pages;
    int _curPage = -1;

    // 羁绊页节点（Panel/you/羁绊 下）
    GameObject _bondRow0;
    GameObject _bondRow1;
    Text _bondNameText;
    GameObject _bondSkill1;
    GameObject _bondSkill2;
    Text _bondSkill1Name;
    Text _bondSkill2Name;
    Text _bondSkill1Info;
    Text _bondSkill2Info;
    /// <summary>羁绊页主动/被动图标位（按 SquadBondDefs 的 ActiveIcon/PassiveIcon 路径加载）。</summary>
    Image _bondSkill1Icon;
    Image _bondSkill2Icon;
    /// <summary>羁绊页两个队友头像（Row_0/Row_1 的 mask/Icon）。</summary>
    Image[] _bondIcons;
    /// <summary>羁绊页两个队友名字（Row_0/Row_1 的 name）。</summary>
    Text[] _bondNames;
    /// <summary>未拥有队友头像上的「未获得」标记（2026-12-19 主人要求；运行时补建，不碰预制体）。</summary>
    Text[] _bondNotOwnedLabels;

    /// <summary>Bind 时调一次：绑页签与羁绊页节点，页签补 Button 并接切换。</summary>
    void BindTabs()
    {
        var you = _root != null ? _root.transform.Find("Panel/you") : null;
        if (you == null)
        {
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you（三页签不可用）");
            return;
        }

        _tabs = new GameObject[PageCount];
        _tabSelects = new GameObject[PageCount];
        _pages = new GameObject[PageCount];
        for (int i = 0; i < PageCount; i++)
        {
            var tab = you.Find(TabRoot + "/" + TabNodes[i]);
            if (tab == null)
            {
                Debug.LogError("[MercObtainPopup] 缺少节点 " + TabRoot + "/" + TabNodes[i] + "（页签不可用）");
                continue;
            }
            _tabs[i] = tab.gameObject;
            var sel = tab.Find("选中");
            _tabSelects[i] = sel != null ? sel.gameObject : null;

            // prefab 页签只有 Image：补 Button 接点击（同「进阶」钮先例，几何/外观不动）
            var btn = tab.GetComponent<Button>();
            if (btn == null) btn = tab.gameObject.AddComponent<Button>();
            int page = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => SelectPage(page));

            _pages[i] = you.Find(PageNodes[i])?.gameObject;
            if (_pages[i] == null)
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/" + PageNodes[i] + "（内容页不可用）");
        }

        BindBondNodes(you);
        SelectPage(0);   // 默认属性页（详情主视图）
    }

    /// <summary>绑羁绊页节点（Panel/you/羁绊 下：Row_0/Row_1 头像行、羁绊Name、Skill1/Skill2）。</summary>
    void BindBondNodes(Transform you)
    {
        var bond = you.Find("羁绊");
        if (bond == null)
        {
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊（羁绊页不可用）");
            return;
        }

        _bondRow0 = bond.Find("Row_0")?.gameObject;
        _bondRow1 = bond.Find("Row_1")?.gameObject;
        _bondNameText = bond.Find("羁绊Name")?.GetComponent<Text>();
        _bondSkill1 = bond.Find("Skill1")?.gameObject;
        _bondSkill2 = bond.Find("Skill2")?.gameObject;
        _bondSkill1Name = bond.Find("Skill1/SkillName")?.GetComponent<Text>();
        _bondSkill2Name = bond.Find("Skill2/SkillName")?.GetComponent<Text>();
        _bondSkill1Info = bond.Find("Skill1/Skillxinxi")?.GetComponent<Text>();
        _bondSkill2Info = bond.Find("Skill2/Skillxinxi")?.GetComponent<Text>();
        _bondSkill1Icon = bond.Find("Skill1/SkillIcon")?.GetComponent<Image>();
        _bondSkill2Icon = bond.Find("Skill2/SkillIcon")?.GetComponent<Image>();

        // 头像：Row_x/mask/Icon + Row_x/name
        _bondIcons = new Image[2];
        _bondNames = new Text[2];
        _bondNotOwnedLabels = new Text[2];
        for (int i = 0; i < 2; i++)
        {
            string row = i == 0 ? "Row_0" : "Row_1";
            _bondIcons[i] = bond.Find(row + "/mask/Icon")?.GetComponent<Image>();
            _bondNames[i] = bond.Find(row + "/name")?.GetComponent<Text>();
            if (_bondIcons[i] == null)
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/" + row + "/mask/Icon（羁绊头像不显示）");
            if (_bondNames[i] == null)
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/" + row + "/name（队友名字不显示）");
            _bondNotOwnedLabels[i] = EnsureNotOwnedLabel(_bondIcons[i], row);
        }

        if (_bondNameText == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/羁绊Name（羁绊队名不显示）");
        if (_bondSkill1 == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill1（主动技不显示）");
        if (_bondSkill2 == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill2（被动技不显示）");
        if (_bondSkill1Name == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill1/SkillName（主动技名字不显示）");
        if (_bondSkill2Name == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill2/SkillName（被动技名字不显示）");
        if (_bondSkill1Info == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill1/Skillxinxi（主动技说明不显示）");
        if (_bondSkill2Info == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/羁绊/Skill2/Skillxinxi（被动技说明不显示）");
    }

    /// <summary>切换内容页：互斥显隐三页 + 页签选中态（幂等，重复点同一页无副作用）。</summary>
    void SelectPage(int page)
    {
        if (page < 0 || page >= PageCount) return;
        _curPage = page;
        for (int i = 0; i < PageCount; i++)
        {
            if (_pages[i] != null) _pages[i].SetActive(i == page);
            if (_tabSelects[i] != null) _tabSelects[i].SetActive(i == page);
        }
    }

    /// <summary>
    /// Fill 末尾调：填羁绊页。成型羁绊队 → 两个队友头像（拥有=亮/没有=黑剪影）+ 队名 + 主动/被动；
    /// 野队 / 不在小队 → 写「无羁绊队伍」，头像与技能行收起。
    /// </summary>
    void ApplyBondPage(string hireId)
    {
        if (_bondIcons == null) return;   // BindBondNodes 没绑成（节点缺失已在 Bind 报错），不碰空数组
        var squad = MercSquadDefs.Of(hireId);
        var bond = squad != null && squad.HasBond ? SquadBondDefs.Get(squad.Bond) : null;
        bool has = bond != null;

        SetActive(_bondRow0, "Panel/you/羁绊/Row_0", has);
        SetActive(_bondRow1, "Panel/you/羁绊/Row_1", has);
        SetActive(_bondSkill1, "Panel/you/羁绊/Skill1", has);
        SetActive(_bondSkill2, "Panel/you/羁绊/Skill2", has);
        // 队名只取小队表 MercSquadDefs（霜蔷薇队等新名），不再拼羁绊名（2026-12-28 主人：后面「· 双法队」去掉）
        SetText(_bondNameText, "Panel/you/羁绊/羁绊Name", has ? squad.Name : "无羁绊队伍");
        if (!has) return;

        // 复用弹窗：先把两个「未获得」标记都收起，再按本次队友的 owned 点亮，
        // 避免上次残留的显示状态串到本次（如队友数变化 / 换看另一个佣兵）。
        if (_bondNotOwnedLabels != null)
            for (int k = 0; k < _bondNotOwnedLabels.Length; k++)
                if (_bondNotOwnedLabels[k] != null) _bondNotOwnedLabels[k].gameObject.SetActive(false);

        // 两个队友头像 + 名字（顺序照 squad.Members，跳过主角本人）
        var data = SaveSystem.Instance?.Data;
        int idx = 0;
        if (squad.Members != null)
        {
            for (int i = 0; i < squad.Members.Length && idx < 2; i++)
            {
                string mateId = squad.Members[i];
                if (string.IsNullOrEmpty(mateId) || mateId == hireId) continue;

                var icon = _bondIcons[idx];
                if (icon != null)
                {
                    var sp = MercPortraitSprites.GetHead(mateId);
                    icon.sprite = sp;   // null 时清掉，不留上一次的图
                    icon.enabled = sp != null;
                    if (sp == null)
                        Debug.LogError("[MercObtainPopup] 羁绊队友头像取图失败：hireId=" + mateId + "（不兜底）");
                    // 主人口径：已拥有=亮，未拥有=纯黑剪影（2026-12-28 主人要求，与佣兵池未获得卡同口径）
                    bool owned = data != null && data.IsMercUnlocked(mateId);
                    icon.color = owned ? Color.white : Color.black;
                    // 2026-12-19 主人要求：未拥有队友头像上标「未获得」；与黑剪影同一 owned 真源
                    if (_bondNotOwnedLabels != null && idx < _bondNotOwnedLabels.Length && _bondNotOwnedLabels[idx] != null)
                        _bondNotOwnedLabels[idx].gameObject.SetActive(!owned);
                }

                if (_bondNames[idx] != null && MercRosterDefs.TryGetByHireId(mateId, out var mateDef))
                {
                    string mateName = string.IsNullOrEmpty(mateDef.Name) ? mateDef.Nickname : mateDef.Name;
                    SetText(_bondNames[idx], "Panel/you/羁绊/" + (idx == 0 ? "Row_0" : "Row_1") + "/name", mateName);
                }
                idx++;
            }
        }

        // 主动 / 被动：SkillName 标明主动被动，Skillxinxi 照 SquadBondDefs 文案（不拆串不造第二套数值）
        SetText(_bondSkill1Name, "Panel/you/羁绊/Skill1/SkillName", "主动技");
        SetText(_bondSkill1Info, "Panel/you/羁绊/Skill1/Skillxinxi", bond.ActiveText);
        SetText(_bondSkill2Name, "Panel/you/羁绊/Skill2/SkillName", "被动技");
        SetText(_bondSkill2Info, "Panel/you/羁绊/Skill2/Skillxinxi", bond.PassiveText);

        // 图标：按 SquadBondDefs 的 ActiveIcon/PassiveIcon 路径加载（复用佣兵技能图标库，取不到报错不兜底）
        ApplyBondIcon(_bondSkill1Icon, "Panel/you/羁绊/Skill1/SkillIcon", bond.ActiveIcon);
        ApplyBondIcon(_bondSkill2Icon, "Panel/you/羁绊/Skill2/SkillIcon", bond.PassiveIcon);
    }

    /// <summary>
    /// 在队友头像上补一个「未获得」文字层（挂头像 mask 下、铺满，运行时建不碰预制体）。
    /// 幂等：已有同名节点直接复用。头像节点缺失时返回 null，显隐处跳过即可，不影响羁绊页其它内容。
    /// </summary>
    static Text EnsureNotOwnedLabel(Image icon, string row)
    {
        if (icon == null) return null;
        Transform parent = icon.transform.parent != null ? icon.transform.parent : icon.transform;
        string nodeName = "NotOwnedLabel_" + row;
        var existing = parent.Find(nodeName);
        if (existing != null)
        {
            var t = existing.GetComponent<Text>();
            if (t != null) return t;
        }

        var go = new GameObject(nodeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var txt = go.GetComponent<Text>();
        txt.text = "未获得";
        txt.fontSize = 22;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(1f, 0.36f, 0.36f, 1f);
        txt.raycastTarget = false;
        txt.fontStyle = FontStyle.Bold;
        var font = GameFonts.GetChinese();
        if (font != null) txt.font = font;
        txt.gameObject.SetActive(false);   // 默认隐藏，由 ApplyBondPage 按 owned 显隐
        return txt;
    }

    /// <summary>羁绊技图标：按 Resources 路径加载；取不到清图 + LogError（项目口径：不兜底，出错要看得见）。</summary>
    static void ApplyBondIcon(Image img, string nodePath, string iconPath)
    {
        if (img == null)
        {
            Debug.LogError("[MercObtainPopup] 缺少节点 " + nodePath + "（羁绊技图标不显示）");
            return;
        }
        var sp = string.IsNullOrEmpty(iconPath) ? null : Resources.Load<Sprite>(iconPath);
        img.sprite = sp;   // null 时清掉，不留上一次的图
        img.enabled = sp != null;
        if (sp == null)
            Debug.LogError("[MercObtainPopup] 羁绊技图标缺失：" + iconPath + "（节点 " + nodePath + "，不兜底）");
    }
}
