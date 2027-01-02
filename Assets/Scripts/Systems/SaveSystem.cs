using UnityEngine;
using System;
using System.IO;

/// <summary>
/// 存档系统：开发期明文 JSON；可读旧加密档。上线前再开 ContentProtection。
/// </summary>
public class SaveSystem : Singleton<SaveSystem>
{
    private string savePath;
    private string backupPath;
    private SaveData _data;
    public SaveData Data => _data;

    /// <summary>
    /// 版本清档标记键（2026-10-20 主人要求「下载新版本删除本地数据」）：
    /// 记录上次启动时的 Application.version，与当前不一致即清除本地数据。
    /// </summary>
    const string VersionWipePrefKey = "save_wipe_app_version";

    /// <summary>
    /// 「下载新版本删除本地数据」总开关。
    /// 【2026-10-20 14:50 主人拍板：打开】配合登录页公告（「老玩家的存档已自动清空」）。
    /// 【2026-10-21 00:45 主人拍板：关掉】本次打包不清数据，玩家覆盖安装新版保留存档。
    /// 【2026-10-24 主人拍板：打开】本次打包清数据，玩家装上即从新档开始。
    /// 【2026-11-03 主人拍板：关掉】安装包不再默认清玩家数据，覆盖安装保留存档；要恢复置回 true。
    /// 【2026-11-07 主人拍板：打开】1.0.6 正式包让装到这一版的玩家自动清档，与登录页公告
    /// 「老存档已经清空」对齐。线上当前是 1.0.5，升到 1.0.6 时 Application.version 变化即触发。
    /// 只清一次的保证：PlayerPrefs 记 Application.version，每次启动比对，一致即 return；
    /// 版本标记在删存档文件【之前】写入并 Save，即使删档失败也不会下次重复清。
    /// ⚠ 只对 bundleVersion（Application.version）变化生效——正式出包必须递增版本号才触发；
    ///   已装过 1.0.6 测试包、且标记已写成 1.0.6 的设备不会重清（stored == current 直接 return）。
    /// 【2026-11-30 21:2x 主人拍板：关掉】以后打包上传一律不清档，覆盖安装/升版本都保留玩家存档。
    ///   要恢复清档置回 true（改完需重新编译）。
    /// </summary>
    public const bool WipeLocalDataOnNewVersion = false;

    protected override void Awake()
    {
        base.Awake();
        savePath = Path.Combine(Application.persistentDataPath, "player.dat");
        backupPath = Path.Combine(Application.persistentDataPath, "player.bak");
        if (WipeLocalDataOnNewVersion)
            WipeLocalDataIfNewVersion();
        Load();
    }

    /// <summary>
    /// 下载新版本后自动清除本地数据：比对 Application.version 与本地记录的版本号，
    /// 不一致（覆盖安装新版；首次安装无记录也走一遍，等效空操作）即删除存档文件 +
    /// 清空全部 PlayerPrefs（战斗中断档、引导进度、音频开关等一并清），再记录当前版本。
    /// TapTap 游客标识（与 TapTapBootstrap.GuestIdPrefKey 同键）属账号身份不属游戏数据，保留。
    /// </summary>
    void WipeLocalDataIfNewVersion()
    {
        string current = Application.version;
        string stored = PlayerPrefs.GetString(VersionWipePrefKey, "");
        if (stored == current) return;

        string guestId = PlayerPrefs.GetString("TapTapGuestId", "");
        PlayerPrefs.DeleteAll();
        if (!string.IsNullOrEmpty(guestId))
            PlayerPrefs.SetString("TapTapGuestId", guestId);
        PlayerPrefs.SetString(VersionWipePrefKey, current);
        PlayerPrefs.Save();

        try
        {
            // 【2027-01-01 P0】wx 通道存档键一并清除（wx 下 File.Delete 摸不到它们）
            if (WxSaveStore.Available)
                WxSaveStore.DeleteAll();
            if (File.Exists(savePath)) File.Delete(savePath);
            if (File.Exists(backupPath)) File.Delete(backupPath);
            string legacy = Path.Combine(Application.persistentDataPath, "save.json");
            string legacyBak = Path.Combine(Application.persistentDataPath, "save_backup.json");
            if (File.Exists(legacy)) File.Delete(legacy);
            if (File.Exists(legacyBak)) File.Delete(legacyBak);
        }
        catch (Exception e)
        {
            Debug.LogError("[SaveSystem] 版本更新清档：删除存档文件失败：" + e.Message);
        }

        StoryProgress.ResetRuntimeFlags();
        NewGameReset.ApplyAll();   // 【2026-11-02】清档统一复位：把进程级状态（引导游标/登录弹窗/进镇闸…）一起归零

        Debug.Log($"[SaveSystem] 检测到版本变化（{stored} → {current}），本地数据已清除，从新档开始");
    }

    string ReadSaveJson(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        byte[] blob = File.ReadAllBytes(path);
        if (SecureCodec.TryReadPayload(blob, out string json))
            return json;
        return null;
    }

    /// <summary>
    /// 【2027-01-01 P0】wx 通道载荷解析：Base64 → SecureCodec.TryReadPayload（与文件通道同一解码口径）。
    /// </summary>
    static string ParseWxPayload(string payloadB64)
    {
        if (string.IsNullOrEmpty(payloadB64)) return null;
        try
        {
            byte[] blob = Convert.FromBase64String(payloadB64);
            return SecureCodec.TryReadPayload(blob, out string json) ? json : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SaveSystem][wx] 存档载荷解析失败：" + e.Message);
            return null;
        }
    }

    public void Load()
    {
        string json;
        bool primaryUnreadable;
        string mainB64 = null;   // 【2027-01-01】wx 主档原始载荷（坏档留证用；文件通道恒 null）

        if (WxSaveStore.Available)
        {
            // 【2027-01-01 P0 修问题③⑤】wx 小游戏：/idbfs 永不落盘（framework.js 的 _JS_FileSystem_Sync
            // 在 Module.IsWxGame 下直接 return），File 写的 player.dat 只活在页面内存、刷新即失。
            // 主档/备份改读 wx 持久存储双槽（WxSaveStore，先主后备）。
            mainB64 = WxSaveStore.ReadMain();
            json = ParseWxPayload(mainB64);
            primaryUnreadable = mainB64 != null && string.IsNullOrEmpty(json);
            if (string.IsNullOrEmpty(json))
                json = ParseWxPayload(WxSaveStore.ReadBackup());
        }
        else
        {
            json = ReadSaveJson(savePath);
            primaryUnreadable = string.IsNullOrEmpty(json) && File.Exists(savePath);
            if (string.IsNullOrEmpty(json))
                json = ReadSaveJson(backupPath);
            if (string.IsNullOrEmpty(json))
            {
                string legacy = Path.Combine(Application.persistentDataPath, "save.json");
                string legacyBak = Path.Combine(Application.persistentDataPath, "save_backup.json");
                json = ReadSaveJson(legacy);
                if (string.IsNullOrEmpty(json))
                    json = ReadSaveJson(legacyBak);
            }
        }

        if (string.IsNullOrEmpty(json))
        {
            // 【2026-10-31】文件在但读不出来（截断 / 非 JSON / 解密失败）≠ 首次安装：
            // 先把坏档留证，再建新档。首次安装（文件不存在）不会走到留证分支。
            if (WxSaveStore.Available)
            {
                // wx 无文件改名：有档但主/备都解析不了 → 载荷尽力留证到留证键，再清键重建
                if (WxSaveStore.HeadExists())
                    WxSaveStore.StashCorruptAndReset("主档与备份都无法解析", mainB64);
            }
            else if (File.Exists(savePath) || File.Exists(backupPath))
                PreserveCorruptSaves("主档与备份都无法解析");
            _data = CreateFreshSave();
            RunLoadout.Clear();   // 【2026-10-29 堵「清档后中断快照残留」】同 DeleteLocalSaveAndReset
            MercSkillMigrate.ApplyAutoCastPrefsToSave();
            Save();
            return;
        }

        // 【2026-10-31】主档读不出来、靠备份救回来的情况：必须把坏主档挪走。
        // 否则下一次 Save() 的 File.Copy(savePath → backupPath) 会把坏主档复制成"备份"，好备份当场没了。
        if (primaryUnreadable)
        {
            if (WxSaveStore.Available)
                // wx 双槽无需改名：下次 WriteMain 会翻转到另一槽并覆写坏槽，自愈
                Debug.LogWarning("[SaveSystem][wx] 主档不可读，已用备份恢复（下次保存自动覆写坏槽）");
            else
                PreserveCorruptSaves("主档不可读，已用备份恢复", onlyPrimary: true);
        }

        try
        {
            _data = JsonUtility.FromJson<SaveData>(json);
            if (_data == null)
                throw new Exception("反序列化返回null");
            FinalizeLoadedData(_data);
            // 【2027-01-01】佣兵好感：老档已拥有但还没有好感记录的佣兵补基础好感 10%（6 分），幂等。
            bool favorBasePatched = MercFavorSystem.EnsureRecruitBaseFavor(_data) > 0;
            // 【2026-12-27】功能解锁「一次体验」试用包：老档（改版前已解锁相关功能）载入时一次性补发，
            // 幂等（featureTrialMask 位）；新档未解锁任何功能 → 这里 0 条不触发写盘。
            if (FeatureTrialDefs.TryGrantAll() > 0 || favorBasePatched) Save();
            Debug.Log($"[SaveSystem] 存档加载成功，金币：{_data.totalGold}，天赋数：{_data.talents.Count}");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SaveSystem] 存档损坏：" + e.Message);
            // 【2026-10-31】留证后再建新档：原实现直接覆盖，坏档与备份当场消失，客服无法定位、玩家无法申诉。
            if (WxSaveStore.Available)
                WxSaveStore.StashCorruptAndReset("反序列化失败：" + e.Message, json);
            else
                PreserveCorruptSaves("反序列化失败：" + e.Message);
            _data = CreateFreshSave();
            RunLoadout.Clear();   // 【2026-10-29 堵「清档后中断快照残留」】存档损坏重建 = 新档，旧局快照一并作废
            MercSkillMigrate.ApplyAutoCastPrefsToSave();
            Save();
        }
    }

    /// <summary>
    /// 【2026-10-31】坏档留证：把读不出来的存档改名成 <c>player.dat.corrupt_yyyyMMdd_HHmmss</c>，
    /// 再让上层建新档。只改名、不删除，出问题能拿原始文件复现；改名失败也只报错不阻断启动。
    /// </summary>
    void PreserveCorruptSaves(string reason, bool onlyPrimary = false)
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            int moved = 0;
            if (File.Exists(savePath))
            {
                File.Move(savePath, savePath + ".corrupt_" + stamp);
                moved++;
            }
            if (!onlyPrimary && File.Exists(backupPath))
            {
                File.Move(backupPath, backupPath + ".corrupt_" + stamp);
                moved++;
            }
            if (moved > 0)
                Debug.LogError($"[SaveSystem] 存档损坏（{reason}），已保留 {moved} 个原始文件为 *.corrupt_{stamp}");
        }
        catch (Exception e)
        {
            Debug.LogError("[SaveSystem] 坏档留证失败（继续建新档，原始文件可能被覆盖）：" + e.Message);
        }
    }

    // 【2027-01-02 B5】wx 持久存储写入合批窗口：窗口内首次立即落盘，后续只置脏，到点补写最新一份。
    // 【2027-01-02 云测 R5 加固】wx 运行态下连落盘镜像同步（SyncListsFromRuntime，每次 new 几十个 List）
    // 也一并推迟到真正落盘前做一次；内存里的 Dictionary/HashSet 本就是运行时唯一真源，lastSaveTime 每次即更。
    const float WxSaveCoalesceSec = 0.5f;
    bool _savePending;
    float _lastDiskSaveRealtime = -999f;

    // 【2027-01-02 A2】1s 内 Save 调用超过 5 次时打一次带调用栈告警（每个 1s 窗口最多一条，不刷屏）。
    float _saveBurstWindowStart = -1f;
    int _saveBurstCount;

    public void Save()
    {
        TrackSaveBurst();
        // 非 wx 通道 / 非运行态保持原同步落盘；wx 下用「首写立即 + 窗口内合并补尾写」防抖。
        if (WxSaveStore.Available && Application.isPlaying && _data != null)
        {
            // lastSaveTime 只是标量立即刷新，保持读时间字段的逻辑零变化；重的镜像 List 同步延后到落盘前。
            _data.lastSaveTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_savePending || Time.realtimeSinceStartup - _lastDiskSaveRealtime < WxSaveCoalesceSec)
            {
                _savePending = true;
                return;   // 窗口内合并：镜像同步/ToJson/加密/写存储全部留到落盘那一刻只跑一次
            }
        }
        WriteSaveToStorage();
    }

    void PrepareSaveData()
    {
        if (_data == null)
            _data = CreateFreshSave();

        // 【2026-12-31 进度被清事故】Play 中重编译脚本触发域重载后，Unity 只恢复可序列化字段，
        // SaveData 的 [NonSerialized] 运行时集合变空、镜像清单还在；直接 SyncListsFromRuntime()
        // 会把镜像清单全部写空（天赋/通关/解锁被清盘）。检测到就用镜像清单重建运行时集合再写盘。
        if (_data.RuntimeCollectionsLost())
        {
            Debug.LogWarning("[SaveSystem] 检测到域重载导致运行时集合丢失，按落盘镜像重建运行时集合后再保存");
            _data.SyncRuntimeFromLists();
        }

        _data.lastSaveTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _data.SyncListsFromRuntime();
    }

    void TrackSaveBurst()
    {
        float now = Time.realtimeSinceStartup;
        if (_saveBurstWindowStart < 0f || now - _saveBurstWindowStart >= 1f)
        {
            _saveBurstWindowStart = now;
            _saveBurstCount = 0;
        }
        _saveBurstCount++;
        if (_saveBurstCount == 6)
            Debug.LogWarning("[SaveSystem] 1 秒内 Save 调用超过 5 次（窗口内已自动合并落盘与镜像同步）");
    }

    void Update()
    {
        if (_savePending && Time.realtimeSinceStartup - _lastDiskSaveRealtime >= WxSaveCoalesceSec)
            FlushPendingSave();
    }

    void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) FlushPendingSave();
    }

    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) FlushPendingSave();   // 小游戏切后台部分机型只发 Focus(false)
    }

    protected override void OnApplicationQuit()
    {
        FlushPendingSave();
        base.OnApplicationQuit();
    }

    protected override void OnDestroy()
    {
        // 组件销毁前若还有 0.5s 窗口内未落盘的脏数据，尽力补写一次（重复组件销毁时 _savePending 恒 false）
        if (_savePending && _data != null) FlushPendingSave();
        base.OnDestroy();
    }

    /// <summary>
    /// 把挂起的合并写立即落盘。严格只在「确有未落盘脏数据且 _data 已就绪」时写：
    /// 绝不因切后台/退出触发了空 flush 而把 CreateFreshSave() 的新空档覆盖到玩家真存档上。
    /// </summary>
    public void FlushPendingSave()
    {
        if (!_savePending || _data == null) return;
        WriteSaveToStorage();
    }

    void WriteSaveToStorage()
    {
        _savePending = false;
        _lastDiskSaveRealtime = Time.realtimeSinceStartup;
        // 真正落盘前才做一次全量镜像 List 同步（含 _data==null 保护，运行时集合均在内存最新）。
        PrepareSaveData();
        try
        {
            string json = JsonUtility.ToJson(_data, false);
            byte[] blob = ContentProtection.SaveEncryption
                ? SecureCodec.EncryptUtf8(json)
                : System.Text.Encoding.UTF8.GetBytes(json);
            if (WxSaveStore.Available)
            {
                // 【2027-01-01 P0 修问题③⑤】wx：文件通道不落盘，改写 wx 持久存储双槽
                //（备份 = 被替换下来的上一版，语义对齐下面的 File.Copy 口径）
                WxSaveStore.WriteMain(Convert.ToBase64String(blob));
            }
            else
            {
                if (File.Exists(savePath))
                    File.Copy(savePath, backupPath, true);
                File.WriteAllBytes(savePath, blob);
            }
            Debug.Log("[SaveSystem] 存档保存成功");
        }
        catch (Exception e)
        {
            Debug.LogError("[SaveSystem] 保存失败：" + e.Message);
        }
    }

    static SaveData CreateFreshSave()
    {
        var data = new SaveData();
        data.SyncRuntimeFromLists();
        if (string.IsNullOrEmpty(data.selectedPlayerSkillId))
            data.selectedPlayerSkillId = "heal_spring";
        // 2026-09-29：新档给启动抽奖币。抽奖与金币已分开，金币维持 0，不动城镇经济。
        // 【2026-10-10 主人拍板】抽奖币已退场：启动金改由 SlotMachineSystem.GrantRunStarterGold
        //   在开新局时直接发进局内钱包 BattleManager.currentGold（含「初始资金」天赋加成）。
        //   这一行现在只是给老存档字段 slotCoins 一个初值，不再有人消费它。
        // ⚠ 2026-10-05 主人拍板：「开始金币是每局的 不是每关的」—— 只在开新局那一关补一次，
        //   续关不再补；每关要能抽靠的是通关产出（已抬到 ≥ 下一关一抽的价格）。
        // 【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币这个单位」】新档 slotCoins 初值改 0
        //（字段保留兼容老档，不再发放 / 消费 / 显示）。
        data.slotCoins = SlotMachineDefs.RUN_DRAFT_ENABLED ? SlotMachineDefs.STARTER_COINS : 0;
        return data;
    }

    static void FinalizeLoadedData(SaveData data)
    {
        data.SyncRuntimeFromLists();
        if (string.IsNullOrEmpty(data.selectedPlayerSkillId))
            data.selectedPlayerSkillId = PlayerSkillDefs.All[0].id;
        if (data.maxUnlockedChapter > 1)
            data.tutorialDone = true;
        // 体力合法可为 0，勿在加载时灌满；仅钳制上限
        if (data.stamina < 0) data.stamina = 0;
        if (data.totalGold > ResourceWallet.DEFAULT_MAX) data.totalGold = ResourceWallet.DEFAULT_MAX;
        if (data.diamond > ResourceWallet.DEFAULT_MAX) data.diamond = (int)ResourceWallet.DEFAULT_MAX;
        // 【2026-11-23 满级 80→50】老档等级钳到新上限，溢出经验清掉（已点天赋/金币不动）。
        if (data.playerLevel > LevelSystem.MaxLevel)
        {
            data.playerLevel = LevelSystem.MaxLevel;
            data.playerExp = 0;
        }
        // 【2026-10-31】上限口径与 StaminaSystem.Max / ResourceWallet.GetMax 对齐（基础 + 成就加成），
        // 原来只按 STAMINA_MAX 截断，会把带加成的体力静默削掉。
        long staminaCap = GameConfig.STAMINA_MAX + Mathf.Max(0, data.staminaBonusMax);
        if (data.stamina > staminaCap) data.stamina = (int)staminaCap;
        if (data.lastStaminaUtc <= 0)
            data.lastStaminaUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ResourceAdRewards.EnsureDay(data);
        ReviveQuota.EnsureDay(data);        // 复活每日档位跨天清零（2026-10-25 主人拍板）
        EndlessRiftRules.EnsureDay(data);   // 无限裂隙每日次数跨天重置兜底
        // 【2026-11-02】老档迁移：新增 endlessRiftBestStage（生涯最高）时它还是 0，
        // 但 clearedStage 已经有值 —— 不抬上来，老玩家重打旧层会被判成"生涯首通"发全额奖励（等于白送一轮）。
        if (data.endlessRiftBestStage < data.endlessRiftClearedStage)
            data.endlessRiftBestStage = data.endlessRiftClearedStage;
        ArenaRules.EnsurePeriods(data);     // 竞技场：跨天清次数+机器人漂移，跨周赛季结算发奖（2026-11-03 测试用：赛季改一周一结）
        ArenaLadderDrift.SettleIfDue(data); // 竞技场离线漂移（2026-11-11）：离线期间的「被机器人挑战」扣分 + 机器人积分只涨不跌
        // 测试入口：玩家上榜一（2026-11-11 主人拍板：5 分钟赛季周期验证用）。PlayerPrefs 标记一次性消费，进游戏即生效。
        if (PlayerPrefs.GetInt("ArenaForceTopRank", 0) != 0)
        {
            PlayerPrefs.DeleteKey("ArenaForceTopRank");
            PlayerPrefs.Save();
            ForceArenaTopRank(data);
        }
        // 【2026-11-13 主人拍板「没有重生护符这个道具了」】旧存档残留数量载入即清零：
        // 道具表行已删、玩家侧获取/展示/复活入口全部下线；石像事件改走不消耗道具的独立复活，
        // 不再借 reviveCharms 额度。字段保留只为兼容旧档序列化，值恒为 0。
        data.reviveCharms = 0;
        StaminaSystem.Tick(save: false);
        MercSkillMigrate.SyncAutoCastPrefsFromSave();
        // 【2026-11-12 主人拍板】关卡升级额度只在「通关 → 回城」同一会话内有效，载入时清 0：
        // 留着旧值会让跨会话登录补发的日常经验被过期额度卡住（只入账不升级）；
        // 清 0 后 DailyTaskSystem.Settle 按「这笔最多升 1 级」重算（见该处注释）。
        data.stageLevelUpCapLevel = 0;
        // 【2026-12-24 显式穿戴体系】老档穿戴标记一次性迁移（ tags:worn / worninit，零新增存档字段）。
        TownEquipWearSystem.EnsureLegacyMigrated(data);
        // 【2026-12-28 主人拍板「一样的留一件就行」】老档里已堆出的同 (job, equipId) 重复装备
        // 载入即收敛成一件（优先保住 worn 穿戴件）；只改内存标记/列表，不主动 Save，后续任意一次 Save 自然落盘。
        TownEquipWearSystem.DeduplicatePool(data.legacyEquipPool);
        // 【2027-01-01 23:45 执照七档→五档】老档 playerLicence / licenceRewardClaimed 下标换算（旧 F/E/D 折算为已过新 D），
        // 一次性（licenceTier5Migrated），只改内存标记，随下一次 Save 落盘。
        LicenceSystem.MigrateTierLadder(data);
    }

    /// <summary>
    /// 测试入口：把玩家积分设成"榜首 + 10"（10 倍数）并落到榜一位置（arenaPlayerPos = 0）。
    /// 仅在 Editor 菜单触发 PlayerPrefs 标记后消费一次（游戏运行中执行）。
    /// 2026-11-11 主人拍板：5 分钟赛季周期测试用，验证明天 0 点（下一个 5 分钟窗口）结算奖励到账。
    /// </summary>
    static void ForceArenaTopRank(SaveData data)
    {
        if (data == null || data.arenaBots == null || data.arenaBots.Count == 0)
        {
            Debug.LogWarning("[ArenaTest] 无法上榜一：arenaBots 还没初始化（可能是首进竞技场）");
            return;
        }
        int topBotPoints = 0;
        foreach (var b in data.arenaBots)
            if (b != null && b.points > topBotPoints) topBotPoints = b.points;
        int newPoints = topBotPoints + ArenaLadderDrift.PointsQuantize;   // 榜首 + 10（纯 10 倍数）
        // 向下对齐到 10 倍数（topBotPoints 本身就是 10 倍数，+10 还是 10 倍数，这步其实冗余但防御性保留）
        newPoints = (newPoints / ArenaLadderDrift.PointsQuantize) * ArenaLadderDrift.PointsQuantize;
        data.arenaPoints = newPoints;
        // 让机器人也跟着涨（保持整体节奏），然后按积分重排
        ArenaRules.RepositionByPoints(data, 0);   // 对齐积分序
        // 直接确认玩家在榜一（RepositionByPoints(data, 正数) 可能会改，但我们要硬落到 index 0）
        data.arenaPlayerPos = 0;
        data.arenaLadderSettleAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();   // 推进漂移基线，防止刚上榜就被离线漂移打掉
        Debug.Log($"[ArenaTest] 强制上榜一：玩家积分 {ArenaRules.PlayerRank(data)} → 榜一，积分 {newPoints}（榜首机器人 {topBotPoints}）");
    }

    public long CalcOfflineGold()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long offlineSeconds = Math.Max(0, now - _data.lastSaveTime);
        return OfflineGoldCalc.FromSeconds(offlineSeconds, _data.townLevel?.farm ?? 0);
    }

    public long ClaimOfflineGold()
    {
        long gold = CalcOfflineGold();
        if (gold > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, gold, save: true, notify: true);
        else
            Save(); // 刷新 lastSaveTime，避免短离线反复 Calc
        return gold;
    }

    public void UploadToCloud()
    {
        if (SpotlightBuild.Enabled)
        {
            Debug.LogWarning("[SaveSystem] Spotlight：禁止云上传");
            UIManager.Instance?.ShowToast(SpotlightBuild.OfflineToast);
            return;
        }
        _data.SyncListsFromRuntime();
        string json = JsonUtility.ToJson(_data);
        string payload = ContentProtection.SaveEncryption
            ? Convert.ToBase64String(SecureCodec.EncryptUtf8(json))
            : Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        CloudSaveBridge.UploadPayload(payload, ok =>
        {
            if (ok) Debug.Log("[SaveSystem] 云存档上传成功（或本地镜像）");
            else Debug.LogWarning("[SaveSystem] 云存档上传未完成（等待微信 SDK）");
        });
    }

    public void DownloadFromCloud(Action<bool> onComplete)
    {
        if (SpotlightBuild.Enabled)
        {
            Debug.LogWarning("[SaveSystem] Spotlight：禁止云下载");
            UIManager.Instance?.ShowToast(SpotlightBuild.OfflineToast);
            onComplete?.Invoke(false);
            return;
        }
        CloudSaveBridge.DownloadPayload(payload =>
        {
            if (string.IsNullOrEmpty(payload))
            {
                onComplete?.Invoke(false);
                return;
            }
            try
            {
                string json = payload;
                byte[] raw = null;
                try { raw = Convert.FromBase64String(payload); }
                catch { raw = null; }
                if (raw != null && SecureCodec.TryReadPayload(raw, out string dec))
                    json = dec;
                var loaded = JsonUtility.FromJson<SaveData>(json);
                if (loaded == null)
                {
                    onComplete?.Invoke(false);
                    return;
                }
                loaded.SyncRuntimeFromLists();
                // 【2027-01-01】云存档恢复同正常读档口径：老档已拥有但无好感记录的佣兵补基础好感 10%，
                // 否则本会话内这些佣兵好感读 0，会被当低好感（上阵可逃跑）并漏掉招募基础好感。
                MercFavorSystem.EnsureRecruitBaseFavor(loaded);
                _data = loaded;
                MercSkillMigrate.AlignSave(_data);
                WriteSaveToStorage();
                onComplete?.Invoke(true);
            }
            catch (Exception e)
            {
                Debug.LogError("[SaveSystem] 云存档解析失败: " + e.Message);
                onComplete?.Invoke(false);
            }
        });
    }

    /// <summary>调试用：删除本地存档和备份，内存换成新档。测剧情请清档后再进城镇。</summary>
    public void DeleteLocalSaveAndReset()
    {
        _savePending = false;   // 取消挂起的合批写，防清档后旧数据被补写回去
        if (string.IsNullOrEmpty(savePath))
            savePath = Path.Combine(Application.persistentDataPath, "player.dat");
        if (string.IsNullOrEmpty(backupPath))
            backupPath = Path.Combine(Application.persistentDataPath, "player.bak");

        try
        {
            // 【2027-01-01 P0】wx 通道存档键一并清除（wx 下 File.Delete 摸不到它们）
            if (WxSaveStore.Available)
                WxSaveStore.DeleteAll();
            if (File.Exists(savePath)) File.Delete(savePath);
            if (File.Exists(backupPath)) File.Delete(backupPath);
            string legacy = Path.Combine(Application.persistentDataPath, "save.json");
            string legacyBak = Path.Combine(Application.persistentDataPath, "save_backup.json");
            if (File.Exists(legacy)) File.Delete(legacy);
            if (File.Exists(legacyBak)) File.Delete(legacyBak);
        }
        catch (Exception e)
        {
            Debug.LogError("[SaveSystem] 删除存档失败：" + e.Message);
        }

        BattleStateSaver.Instance?.ClearSavedState();
        RunLoadout.Clear();   // 【2026-10-29 堵「清档后中断快照残留」】快照存 PlayerPrefs 不随存档文件消失，
                              // 残留会弹「上一局意外退出」→ 点继续按旧快照跳关重打（1-1/1-2 领取后事故源头之一）
        StoryProgress.ResetRuntimeFlags();
        _data = CreateFreshSave();
        WriteSaveToStorage();
        NewGameReset.ApplyAll();   // 【2026-11-02】清档统一复位：把进程级状态（引导游标/登录弹窗/进镇闸…）一起归零

        Debug.Log("[SaveSystem] 已清除存档，新档 tutorialDone=" + _data.tutorialDone);
    }
}
