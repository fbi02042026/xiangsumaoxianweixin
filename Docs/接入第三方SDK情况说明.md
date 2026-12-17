# 接入第三方 SDK 情况说明

> 用途：随《隐私政策》一并提交渠道审核 / 上架备案。
> **当前主平台 = 微信小游戏**（2026-12-17 口径）：游戏内《用户协议与隐私政策》由登录页按钮打开的游戏内弹窗展示
> （内嵌全文见 `Assets/Scripts/UI/AgreementPopupUI.cs`）；微信 MP 后台走「确认承诺未处理用户任何信息」，
> 游戏不调用微信隐私标准接口。在线副本：腾讯文档 https://docs.qq.com/aio/DQWxJRWRoYkJ5SWZN 。
> 运营者：苹果核工坊，联系 QQ 635016409。政策正文以游戏内弹窗为准。
> 凡后续新增 SDK（如友盟、广告 SDK 等），**必须**：① 在「用户同意隐私政策之后」才初始化；② 在本表追加对应条目。

---

## 一、Unity3d（团结）引擎 SDK（安卓端）

| 项目 | 说明 |
|---|---|
| SDK 名称 | Unity3d（团结引擎 / Tuanjie Engine）运行时 |
| 开发者 | Unity Technologies / 团结引擎 |
| 收集个人信息类型 | 设备标识（**Android ID**）、设备型号、操作系统版本、屏幕分辨率、CPU/GPU 信息、语言、运行区域（由 IP 推导）等 |
| 使用目的 / 场景 | 游戏渲染与运行、设备兼容性适配、统计与反作弊、设备唯一识别（`SystemInfo.deviceUniqueIdentifier`） |
| 涉及的权限 | 无额外敏感权限（网络权限由游戏功能按需申请） |
| 收集方式 | **引擎在启动（UnityPlayer 初始化 / 渲染循环）时自动读取**，非业务代码主动调用 |
| 信息处理方式 | 本地使用 / 依引擎服务配置上报（本项目已关闭 Unity Cloud Services：`cloudEnabled=0`、`enableCrashReportAPI=0`） |
| 读取时机 | 引擎启动阶段（已通过「两段式启动」将用户同意前置，确保**同意前不启动引擎**） |
| 隐私政策链接（含用户协议） | 游戏内登录页「用户协议」「隐私政策」按钮打开游戏内协议弹窗（`Assets/Scripts/UI/AgreementPopupUI.cs`）；不再跳 TapTap 页面 |

### 合规处置
- 已采用「原生隐私弹窗前置」方案：用户同意前不创建 UnityPlayer，从根本上消除「未经同意读取 AndroidID」的违规（对应隐私检测条目 164014）。
- 原生首启弹窗展示的是**同文摘要**（渠道机器检测只认弹窗内文字，不认链接），完整正文以游戏内协议弹窗（`AgreementPopupUI.cs` 内嵌全文）为准。
- 相关代码：`Assets/Plugins/Android/PrivacySplashActivity.java`（弹窗文本见 `PRIVACY_TEXT`）、`Assets/Plugins/Android/AndroidManifest.xml`。

---

## 二、说明
- **微信小游戏端**（当前主平台，2026-12-17 口径）：仅使用微信小游戏平台官方能力——激励视频广告（`wx.createRewardedVideoAd`）、We 分析事件上报（`wx.reportEvent`）、分享（`wx.shareAppMessage`）、游戏圈（`wx.createGameClubButton`）；不调用微信隐私标准接口，不接入其它第三方 SDK；MP 后台《用户隐私保护指引》按「确认承诺未处理用户任何信息」处理。
- 除上述条目外，本项目Android 包当前**未接入**任何第三方分析、广告、崩溃、支付 SDK。
- 任何新增 SDK 的自启动 / 自读取行为，都必须在「用户同意」这道闸门之后，否则将新增同类违规条目。
