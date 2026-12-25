using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 登录页《用户协议与隐私政策》弹窗（2026-12-17）。
/// 内容 = 小游戏自有协议全文（原腾讯文档《像素冒险：裂隙之刃 用户协议与隐私政策》内嵌文本，不走任何外链）。
/// 入口：登录页「用户协议」「隐私政策」两个按钮；【2026-12-25】设置弹窗底部「用户协议和隐私政策」链接。
/// 背景：微信小游戏端 Application.OpenURL 不可用，外链（TapTap 渠道页 / 腾讯文档）在游戏内点不动；
///       改为游戏内自绘可滚动文本，全平台通用。
/// </summary>
public class AgreementPopupUI : MonoBehaviour
{
    // 小游戏自有协议全文（来源：腾讯文档《像素冒险：裂隙之刃 用户协议与隐私政策》）。
    // 改协议时同步改这里。
    const string AgreementBody =
@"本文档由《用户协议（服务条款）》与《隐私政策》两部分组成。您在登录界面勾选同意，即表示对两部分均已阅读、理解并同意。

第一部分 用户协议（服务条款）

苹果核工坊（以下简称“我们”）作为《像素冒险：裂隙之刃》（以下简称“本游戏”）的运营者，依据下列条款为您提供游戏服务。请您在使用前仔细阅读并理解：

1. 协议范围：本协议是您与我们之间关于使用本游戏及相关服务所订立的协议，构成双方权利义务的依据。

2. 账号与责任：您应妥善保管您的微信账号及设备，因保管不善或借予他人使用导致的损失由您自行承担。

3. 使用规范：您不得利用本游戏从事任何违反法律法规、损害公共利益或侵犯他人合法权益的行为；严禁使用外挂、作弊程序、反向工程等破坏游戏公平性与安全的行为。

4. 知识产权：本游戏及其中全部内容（包括但不限于美术、音乐、代码、文字、角色形象、视听素材）的知识产权归我们或相关权利人所有，未经书面许可，不得复制、传播、改编或用于任何商业用途。

5. 虚拟物品：本游戏内虚拟货币、道具、角色等均为虚拟物品，仅限本游戏内使用，不构成任何法定货币或实物，我们不对虚拟物品的现实价值作出承诺。

6. 服务变更与终止：因业务需要，我们有权变更、暂停或终止部分或全部服务，并尽合理方式提前通知；因不可抗力、法律法规变化导致的服务中断，我们不承担责任。

7. 免责声明：本游戏按“现状”提供，我们不对因网络、设备、第三方服务或不可抗力导致的服务中断、数据丢失或任何间接损失承担责任。

8. 争议解决：本协议适用中华人民共和国法律。如发生争议，双方应友好协商解决；协商不成的，提交我们所在地有管辖权的人民法院诉讼解决。

第二部分 隐私政策

生效日期：2026年12月17日　更新日期：2026年12月17日

我们深知个人信息对您的重要性，将依照《个人信息保护法》等相关法律法规保护您的个人信息安全。

一、我们如何收集和使用您的个人信息
本游戏为微信小游戏，不提供账号注册与登录，不设自有服务器，不会上传或向第三方提供您的个人信息。
为保障游戏正常运行与屏幕适配，游戏运行时会读取以下运行环境信息：
· 设备型号、操作系统版本、屏幕分辨率；
· 系统语言、微信版本等。
上述信息仅用于界面适配、设备兼容与运行统计，不用于识别您的个人身份。本游戏不收集您的姓名、手机号、通讯录、位置信息、相册、剪贴板等个人信息。

二、我们使用的第三方服务
本游戏仅使用微信小游戏平台提供的官方能力（包括激励视频广告、数据上报、分享、游戏圈等），不接入其他第三方 SDK。上述能力的数据处理遵循微信平台规则及《微信隐私保护指引》，我们不会向其提供您的个人信息。玩法统计上报的内容仅为不含个人身份的玩法数据（如关卡进度、胜负、金币等）。

三、信息的存储与保护
游戏进度、角色、装备、佣兵、设置等数据仅保存在您设备的本地存储中，用于下次打开游戏时继续进度。我们无法读取或恢复这些数据，清除游戏数据或卸载游戏将导致本地存档被删除且无法找回。
我们采取合理的技术与管理措施保护您的信息安全。除法律法规另有规定或您另行同意外，我们不会向第三方提供您的个人信息。

四、您的权利
您可通过清除游戏本地数据等方式管理本地存档信息。如您对本政策有任何疑问或需要行使相关权利，可通过本政策第六条联系我们。

五、未成年人保护
我们高度重视未成年人保护。若您为未成年人，请在监护人陪同下阅读本政策，并在其同意下使用本游戏。

六、联系我们
如您对本隐私政策有任何疑问，可通过以下方式联系我们：
联系QQ：635016409";

    static AgreementPopupUI _instance;

    Canvas _canvas;

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        _canvas = GetComponent<Canvas>();
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    /// <summary>
    /// 打开协议弹窗。已有实例就复用，不重复 Instantiate。
    /// 层级用 TownConfirm(910)：【2026-12-25】新增设置弹窗入口后，必须严格高于设置弹窗(TownPopup=900)，
    /// 否则同层排序不定会被设置弹窗的 Dim 盖住/吃射线（同 StaminaConfirmPopup 口径）。
    /// </summary>
    public static AgreementPopupUI Open()
    {
        if (_instance == null)
            Build();
        if (_instance == null)
            return null;
        _instance.gameObject.SetActive(true);
        UICanvasSetup.RefreshPopup(_instance._canvas, GameConfig.UiSort.TownConfirm);
        return _instance;
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    static void Build()
    {
        var root = new GameObject("AgreementPopupUI", typeof(RectTransform));
        var canvas = root.AddComponent<Canvas>();
        // 项目红线：所有界面 Canvas 一律走摄像机模式，禁止裸 Overlay。
        // 层级 TownConfirm(910)：须高于设置弹窗(TownPopup=900)，见 Open() 注释。
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownConfirm, UICanvasSetup.ResolveUiCamera());

        var ui = root.AddComponent<AgreementPopupUI>();

        // 全屏遮罩：半透明黑，吃掉外部点击；节点名 Dim 命中 UiLayoutStretch.FillScreen。
        var dim = NewImage("Dim", root.transform);
        dim.color = new Color(0f, 0f, 0f, 0.5f);
        UiLayoutStretch.ApplyFillScreen(dim.rectTransform);

        // 居中面板：600×900，中心锚点（命中 UiLayoutStretch「居中元素保护」，不会被上下重锚定搬走）。
        var panel = NewImage("Panel", root.transform);
        panel.color = new Color(0.96f, 0.94f, 0.89f, 1f);
        panel.raycastTarget = true;
        var panelRt = panel.rectTransform;
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(600f, 900f);
        panelRt.anchoredPosition = Vector2.zero;

        // 标题
        var title = NewText("Title", panel.transform, "用户协议与隐私政策");
        title.fontSize = 34;
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.MiddleCenter;
        title.color = new Color(0.29f, 0.22f, 0.16f, 1f);
        title.raycastTarget = false;
        var titleRt = title.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.sizeDelta = new Vector2(-140f, 64f);
        titleRt.anchoredPosition = new Vector2(0f, -24f);

        // 关闭按钮（右上角 ×）
        var closeGo = new GameObject("Close", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Button));
        closeGo.transform.SetParent(panel.transform, false);
        var closeText = closeGo.GetComponent<Text>();
        closeText.font = GameFonts.GetChinese();
        closeText.fontSize = 40;
        closeText.alignment = TextAnchor.MiddleCenter;
        closeText.color = new Color(0.29f, 0.22f, 0.16f, 1f);
        closeText.text = "X";
        closeText.raycastTarget = true;
        var closeRt = closeGo.GetComponent<RectTransform>();
        closeRt.anchorMin = closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(1f, 1f);
        closeRt.sizeDelta = new Vector2(72f, 72f);
        closeRt.anchoredPosition = new Vector2(-12f, -12f);
        var closeBtn = closeGo.GetComponent<Button>();
        closeBtn.targetGraphic = closeText;
        closeBtn.transition = Selectable.Transition.None;
        closeBtn.onClick.AddListener(ui.Close);

        // 滚动区：标题下（上留 100）到面板底（下留 40），左右各 28。
        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(panel.transform, false);
        var scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(28f, 40f);
        scrollRt.offsetMax = new Vector2(-28f, -100f);

        // Viewport：裁剪 + 透明底接滑动事件
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewport.transform.SetParent(scrollGo.transform, false);
        var viewportRt = viewport.GetComponent<RectTransform>();
        viewportRt.anchorMin = Vector2.zero;
        viewportRt.anchorMax = Vector2.one;
        viewportRt.offsetMin = Vector2.zero;
        viewportRt.offsetMax = Vector2.zero;
        var viewportImg = viewport.GetComponent<Image>();
        viewportImg.color = new Color(1f, 1f, 1f, 0f);
        viewportImg.raycastTarget = true;

        // Content：Text + ContentSizeFitter（高度随文本撑开，竖向滚动）
        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(viewport.transform, false);
        var contentText = contentGo.GetComponent<Text>();
        contentText.font = GameFonts.GetChinese();
        contentText.fontSize = 22;
        contentText.lineSpacing = 1.3f;
        contentText.alignment = TextAnchor.UpperLeft;
        contentText.color = new Color(0.24f, 0.18f, 0.13f, 1f);
        contentText.horizontalOverflow = HorizontalWrapMode.Wrap;
        contentText.verticalOverflow = VerticalWrapMode.Overflow;
        contentText.supportRichText = false;
        contentText.raycastTarget = false;
        contentText.text = AgreementBody;
        var contentRt = contentGo.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 100f);
        var fitter = contentGo.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = viewportRt;
        scroll.content = contentRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.inertia = true;
        scroll.scrollSensitivity = 30f;

        GameFonts.ApplyToHierarchy(root.transform);
        // 关闭按钮建在 ApplyPopup 之后，这里补挂一次按压反馈（AttachUnder 幂等）。
        UiButtonPressFeedback.AttachUnder(root.transform);
        // 五坑⑤：运行时建树的弹窗 Build 末尾必须 SetActive(false)，由 Open() 再显示。
        root.SetActive(false);
    }

    static Image NewImage(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        return go.GetComponent<Image>();
    }

    static Text NewText(string name, Transform parent, string content)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.text = content;
        t.font = GameFonts.GetChinese();
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        return t;
    }
}
