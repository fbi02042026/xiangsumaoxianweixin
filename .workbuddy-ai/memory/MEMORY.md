# 项目长期记忆（精简索引）

> 完整历史条目已归档：`.workbuddy-ai/memory/MEMORY_archive_2026-12-28.md`（需要细节时读它）；施工细则以 `AGENTS.md` 为准。

## 施工红线
- 复用优先，不另起炉灶；不动美术排版、不删掉重建、最小增量；出错只报位置不私自改；改前重读（并行会话）。
- UI 一律 Screen Space - Camera；`UICanvasSetup.ApplyPopup(canvas, sortOrder)`，DDOL 弹窗 Show/Open 先 `RefreshPopup`；禁 Overlay/写死 Match；手摆面板改完自检四边可见（宽 ≤720−20，底 ≥父底+160）。
- GUID：56 字符 Base64 是团结原生合法标识，不扫/不修/不换发/不互转；运行时走 `Resources.Load` 路径；仅防 hex32 蜕变（`Tools/Guid56Guard.py`）。禁 ASTC 8x8；外部新图须 `ImportAsset`。提交前跑 `EnsureMeta.py` + `Guardrails.py` + `GuardLocalSettings.py`，**不跑 CheckDanglingRefs**。
- 🔴 改完代码/`.meta` 自动编译验证：`execute_menu_item("Assets/Refresh")` + console error=0 + Editor.log `Tundra build success`（`recompile_scripts` 常超时）。
- 干到一半收工写 `Docs/《主题》_待办任务清单.md`；`git stash pop` 前必 `git stash show --name-status`。

## 仓库与打包
- 主仓库＝微信端 `xiangsumaoxianweixin.git`（origin）；不主动提交推送，「提交」＝提交+推送；**绝不主动打包/重出包**。
- 入库：`activeSubplatform=1`；🔴 UOS 设置入库（2027-01-01 主人拍板「不要换机后又被重置」，覆盖 12-29 方案 A）：`autoStreaming=1`、`autoStreamingId`（桶地址）、`instantGameAppId`、`AutoStreamingSettings.asset` 凭据 5 字段（uosSecret/uosAppid/bucketUuid/bucketName/badgeName）随仓库提交，`GuardLocalSettings.py` 已放行；不入库：`weixinMiniGameTemplate`（本机模板路径）、`expectedBundleIdentifier` 坏值（钩子自动修回 RiftBlade）、`m_BuildProfiles`、Gvh/McpUnity 本机配置、MiniGameConfig DST/本地凭据、`Docs/Monstersmoban_运行尺寸.txt`、`minigame/`、`TextToolDatas/`。
- 打新包提醒清单见 `Docs/UOS_CDN上传操作_待办任务清单_2026-12-23.md`（CDN/CUS/subVersion、keep_first_pack、首包 data + .abas/UOS、4 段抽奖 mp4、域名白名单、清 5 凭据）。
- 道具告知窗统一模板：`StaminaConfirmPopup.ShowItemNotice` + `ItemNoticeText.Build` + `UI/Art/Common/道具信息框` + `RarityPalette.Parchment*`（AGENTS §4.7）。

## 关键业务口径
- 全新开局不续局：`BattleManager.StartNewRun()` 统一清中断存档；例外仅无限裂隙 10 层检查点。
- 主界面左右列以预制体为准（`Docs/主界面左右列入口数值_2026-12-28.md`）：已停用运行时覆盖，功能开放只切图标显隐，不重排。
- map/walk 变换归预制体，代码禁写；摇杆＝下面板任意位置滑动，单击＝原控件；技能调序取消，职业技能纯手动；自动总开关通关第 5 关解锁。
- 广告口径（12-28 主人「暂不接广告以后再开」）：四道闸门关闭（`ADS_ENABLED=false`、`RewardedAdUnitId=""`、`AdGateway.Enabled=false`、`AdKillSwitch.ConfigUrl=""`），全环境纯钻石；宠物「嗷呜」已隐藏（`PetDefs.HiddenBodyId="wolf"` + `PetUI.List.RefreshList` 幂等切显隐）；编辑器模拟广告已关、竞技场/协议广告文案已清。仍留（入口隐藏不可达）：执照绑广告、SLG 行军加速直连广告桥，见归档「广告口径」节。
- 微信点开即玩：Boot 早走 `HideBootVeil()+EnterTown()`，不播厂标/登录；Loading 补健康忠告+适龄图+备案号。
- 怪物图 102 张走路径兜底不重绘；小队战术 AI 只对正式战斗普通怪生效，红线见归档。

## 近期专项（2026-12-28）
- 强盗常驻每章关3/关7，首参必须 assetId 非 hireId；佣兵助阵只按剧情。
- 引导第一步与每关开战摇杆提醒统一走 `BattleJoystick.BeginDemoVisual/EndDemoVisual`。

## 软著证书（2026-12-29 核发）
- 原件 `Docs/软著证书/软著登记证书_像素冒险裂隙之刃_V1.0_20261229.jpg`，字段速查 `Docs/软著证书/软著登记证书信息_2026SR1407072.md`。
- 证书号：软著登字第18621353号；登记号：2026SR1407072；软件全称：像素冒险：裂隙之刃手机游戏软件 [简称：裂隙之刃] V1.0；著作权人：谷成亮；原始取得／全部权利；登记日 2026-12-29。对外填报以证书为准，不用早期 V0.3.5 申请表字段。
