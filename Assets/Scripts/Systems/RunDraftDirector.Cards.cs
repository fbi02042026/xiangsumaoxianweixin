using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 局内构筑导演 partial —— 关卡进度与抽卡应用（技能/佣兵/装备）（纯位移拆出，无逻辑改动）
public partial class RunDraftDirector
{
    // ============================================================
    // 通关：只记录进度（不再自动升级佣兵、不再额外出三选一）
    // ============================================================

    /// <summary>阶段推进时的落档：章节/关卡进度写进本局构筑，供「继续上一局」。</summary>
    public void NoteStageProgress()
    {
        if (!RunLoadout.IsActive || RunLoadout.Data == null) return;

        var ch = ChapterManager.Instance;
        if (ch != null) RunLoadout.Data.chapter = Mathf.Max(1, ch.currentChapter);

        var bm = BattleManager.Instance;
        if (bm != null && bm.currentStage != null)
            RunLoadout.Data.stageIndex = bm.currentStage.stageIndex;

        RunLoadout.Save();
        RestoreRunMercs();
        // 【2026-11-26】原「SyncRunMercLevels」已删：等级只能在局内抽到同一个佣兵时 +1，
        // 那一刻就由 MercLevelUp 分支即时刷新，不存在「练了要等下一关才生效」的延迟。
        RefreshSkillPower();
    }

    // ============================================================
    // 选卡结算
    // ============================================================

    /// <summary>
    /// 一张卡落地的<b>统一出口</b>：生效 + 存档 + 刷 HUD + toast。
    /// 【2026-11-24】由 private 改 public —— 供外部选卡链复用同一套「选完卡之后刷什么」。
    /// 2026-12-13 波间三选一已删，当前无调用方；保留为统一出口备用。
    /// </summary>
    public void OnCardPicked(DraftCard card)
    {
        string msg = ApplyCard(card);
        RunLoadout.Save();
        RunSkillBarUI.Refresh();
        // 2026-10-10 主人反馈：抽中佣兵的 toast 弹出时，底部头像槽 / 佣兵技能槽还是空的。
        // 根因是「先弹 toast、后刷 UI」—— 这里改成先刷底部 HUD，再弹 toast，玩家一眼能同时看到两处。
        if (BattleUI.Instance != null)
        {
            BattleUI.Instance.UpdateCharacterSlots();
            BattleUI.Instance.UpdateMercSkillSlots();
            BattleUI.Instance.UpdateSkillAvatars();
        }
        if (!string.IsNullOrEmpty(msg))
            GlobalToastUI.Show(msg, true);   // 2026-10-06 主人拍板：物品/技能/佣兵获得，force 弹出
    }

    /// <summary>
    /// 按技能 id 造一张「获得新技能」卡（教程固定卡组用，不随机）。
    /// id 无效时返回 IsValid=false 的卡，调用方自己过滤。
    /// </summary>
    public static DraftCard BuildSkillCardById(string id)
    {
        var def = PlayerSkillDefs.GetById(id);
        if (def == null || string.IsNullOrEmpty(def.id)) return default;

        var rar = SkillDraftMeta.Rarity(id);
        var tag = SkillDraftMeta.Tag(id);
        string tagName = SynergyTagUtil.DisplayName(tag);
        string prefix = string.IsNullOrEmpty(tagName) ? "" : "[" + tagName + "] ";
        string body = string.IsNullOrEmpty(def.numbers) ? def.desc : def.numbers;

        return new DraftCard
        {
            Kind = DraftCardKind.SkillNew,
            Id = id,
            Title = def.displayName,
            Desc = prefix + body,
            Rarity = rar,
            Tag = tag,
            Star = 1,
            IsAffinity = SkillDraftMeta.IsAffinity(id, PlayerJobDefs.GetSelected()),
            PowerDelta = PowerCalc.SkillPowerDelta(rar, 1)
        };
    }

    /// <summary>把一张卡的效果真正落进本局构筑（教程三选一也走这里，确保和正式局同一条链路）。</summary>
    public string ApplyCard(DraftCard card)
    {
        TryApplyCard(card, out string msg);
        return msg;
    }

    /// <summary>
    /// 同 <see cref="ApplyCard"/>，但<b>明确告诉调用方「到底生效了没有」</b>。
    ///
    /// <para>2026-10-05 补：抽奖是<b>先扣钱、后发奖</b>的，原来只有一句文案，
    /// 调用方分不清「技能槽已满 / 背包已满 / 佣兵位已满」是失败还是成功 ——
    /// 于是出现「钱扣了、东西没拿到」的漏洞。现在判据只有这一个出口，
    /// 抽奖侧拿到 false 就<b>不扣钱、不推进保底定序</b>。</para>
    ///
    /// <para><paramref name="msg"/>：成功 = 获得文案，失败 = 失败原因（可直接弹给玩家）。</para>
    /// </summary>
    public bool TryApplyCard(DraftCard card, out string msg)
    {
        msg = null;
        switch (card.Kind)
        {
            case DraftCardKind.SkillNew:
                if (!RunLoadout.TryAddSkill(card.Id)) { msg = "技能槽已满"; return false; }
                RebuildPlayerSkills();
                // 【2026-10-06 主人拍板】新获得的技能打「新」标记，点「继续」才消失。
                NewLootMarks.Mark(NewLootMarks.KindSkill, card.Id);
                msg = $"获得技能：{card.Title}";
                return true;

            case DraftCardKind.SkillUp:
                if (!RunLoadout.TryUpgradeSkill(card.Id)) { msg = $"{card.Title} 已满星"; return false; }
                RebuildPlayerSkills();
                msg = $"{card.Title} 升至 ★{card.Star}";
                return true;

            case DraftCardKind.MercRecruit:
                return RecruitMerc(card, out msg);

            case DraftCardKind.MercLevelUp:
            {
                // 【2026-11-28 主人拍板】抽到同一个佣兵 = 给一份经验（当前级所需的一半），
                // 不再是抽一次直接 +1 级；经验满才升级。真源唯一 = MercLevelSystem（存档）。
                if (RunLoadout.FindMerc(card.Id) == null) { msg = "佣兵已离队"; return false; }
                if (MercLevelSystem.IsMaxLevel(card.Id))
                {
                    msg = $"{card.Title} 已满级 Lv{MercLevelSystem.MaxLevel}";
                    return false;
                }
                string expKey = !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id;
                int need = MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(expKey));
                int gain = Mathf.Max(1, need / 2);
                int lv = MercLevelSystem.AddExp(expKey, gain, out int levelsGained);
                SaveSystem.Instance?.Save();   // 战斗内等级/经验：抽到即落盘
                RefreshMercUnit(card.Id);   // 内部已强制 BattleUI.UpdateCharacterSlots() 刷 LV 数字
                // 【2026-11-26 主人追加】抽到队内重复佣兵 = 升级，但入场仪式照旧：
                // 先播「佣兵上阵」横幅，再在对应头像叠升级特效。参数与 RecruitMerc 同一套真源，
                // 不另写稀有度映射；card.HireId 为空时退 card.Id（CollectMercLevelCards 已按 hireId 优先取 key）。
                string levelBannerHireId = !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id;
                bool hasLevelBannerRoster = MercRosterDefs.TryGetByHireId(levelBannerHireId, out var levelBannerRd);
                MercJoinBannerUI.Show(levelBannerHireId,
                    !string.IsNullOrEmpty(card.Title) ? card.Title : levelBannerHireId,
                    hasLevelBannerRoster ? levelBannerRd.Rarity : MercRosterDefs.MercRarity.Common);
                // 【2026-11-26 主人拍板】升级不再弹详情窗，改为在对应头像上把美术摆的 effect 播一次。
                // 【2026-11-28】只有真升级才播特效；没攒满经验时只给经验提示。
                // 放在 RefreshMercUnit 之后：等级数字先落定，特效再盖上去。
                if (levelsGained > 0) BattleUI.Instance?.PlayMercLevelUpEffect(card.Id);
                msg = levelsGained > 0 ? $"{card.Title} 升至 Lv{lv}" : $"{card.Title} 获得 {gain} 经验";
                return true;
            }

            // 【2026-10-20 主人拍板】战斗佣兵升星暂时注释：不会抽取一样的佣兵，升星卡已不进池（DraftPool.BuildWeightedPool），
            // 此分支自然不可达。恢复时连同 DraftPool 两处注释放开即可。
            //case DraftCardKind.MercStarUp:
            //    if (!RunLoadout.TryUpgradeMercStar(card.Id)) { msg = $"{card.Title} 已满星"; return false; }
            //    RefreshMercUnit(card.Id);
            //    msg = $"{card.Title} 升至 ★{card.Star}（Lv 同时 +1）";
            //    return true;

            case DraftCardKind.Equip:
                // 2026-10-05 主人拍板：装备替换必须弹窗问玩家，不能直接塞进去。
                // 弹窗是异步的，所以装备一律走 CoApplyEquipCard（协程）；
                // 这里 fail closed —— 谁在协程外偷偷调用都会立刻暴露，绝不会静默走无确认的旧路径。
                msg = "装备奖励必须走替换确认流程（CoApplyEquipCard）";
                return false;

            case DraftCardKind.Gold:
            {
                // 主人拍板「抽中的金币是当局抽奖用的」→ 进局内金币钱包（本局能继续抽），带不出裂隙。
                // 【2026-10-10 主人拍板】抽奖与启动金统一成局内金币，不再有第二套抽奖币。
                // 【2026-10-19 主人拍板】生效才计数（本局抽中次数上限的唯一记账点，
                // 见 SlotMachineDefs.MAX_GOLD_PRIZE_PER_RUN / SlotMachineSystem.GoldAllowed）。
                if (card.Amount <= 0) { msg = "抽奖币奖励数值异常"; return false; }
                var bm = BattleManager.Instance;
                if (bm == null) { msg = "抽奖币奖励发放失败：不在战斗中"; return false; }
                bm.AddRunGold(card.Amount, false);
                SlotMachineSystem.NoteGoldPrize();
                msg = $"获得抽奖币 ×{card.Amount}";
                return true;
            }

            // ⚠【2026-10-05 已删除】case DraftCardKind.Material —— 主人拍板「强化石不能抽奖得到」，
            // 强化石只剩铁匠铺 / 分解两条路。走到 default 会 LogError 报错，不会静默当成功。

            case DraftCardKind.PowerUp:
            {
                // 强化卡要写 BattleManager.tempBuffs，不在战斗中就什么都没加上 —— 算失败，别当成功吞掉
                string m = ApplyPowerUp(card.Id, card.Title);
                if (string.IsNullOrEmpty(m)) { msg = "强化未能生效（不在战斗中）"; return false; }
                msg = m;
                return true;
            }

            default:
                msg = "无法识别的奖励";
                return false;
        }
    }

    /// <summary>
    /// 装备卡的生效流程 —— **异步**，因为要先问玩家换不换。
    ///
    /// <para>2026-10-05 主人拍板：「只会抽中高级的直接替换低级的，然后低级的变成材料，
    /// 不过需要弹出个弹窗告诉玩家是否替换」。</para>
    ///
    /// 两条路都算「生效了」（玩家拿到了东西，就该扣钱）：
    /// <list type="bullet">
    /// <item>换上新的 → 新件入包，旧件由 <see cref="BattleBagSystem.TryEquipFromReward"/> 折成强化石；</item>
    /// <item>留着旧的 → 新件同样折成强化石（不占背包，也不白抽）。</item>
    /// </list>
    /// 【2026-10-14 主人拍板】同部位没有旧件时**也弹窗**（右侧栏显示「无」），不再直接入包。
    /// 🔴【2026-10-29 主人拍板·实时抽改版，覆盖 10-14 口径】同部位**没有旧件 → 不再弹窗**，
    /// 自动穿上 + Toast（Toast 由 CoInstantPick 统一弹，文案见下方 done 调用处）；
    /// 有旧件 → 照旧弹替换确认。实时抽不冻结战斗，空槽再弹「无→换上」两步确认纯属打断。
    /// </summary>
    /// <param name="done">(是否生效, 给玩家看的文案)。</param>
    public IEnumerator CoApplyEquipCard(DraftCard card, System.Action<bool, string> done)
    {
        var eq = card.Equip;
        if (eq == null)
        {
            done?.Invoke(false, "装备数据缺失");
            yield break;
        }

        // 【2026-10-20 主人拍板】抽奖给出的装备记一笔：本局后续抽奖避开同模板，
        // 不再出现「两次抽出同一个武器、数值还一模一样」（见 DraftPool.NoteDrawnEquip）。
        DraftPool.NoteDrawnEquip(eq);

        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            done?.Invoke(false, "背包系统未就绪");
            yield break;
        }

        // 谁会被顶掉 —— 判据只有 BattleBagSystem.FindSameSlotEquip 一处
        var old = bag.FindSameSlotEquip(eq);
        // 【2026-11-08 主人拍板】无限裂隙抽中同部位装备：不折抽奖币、不弹折币提示，
        // 只弹「替换成功」，战斗内装备增减照常（裂隙每层免费抽、币无消费出口）。
        // 空槽（old == null）不受影响 —— 那是「自动穿上」，本来就没有折币这一步。
        var bm = BattleManager.Instance;
        bool riftSameSlotReplace = old != null && bm != null && bm.IsEndlessRift;
        bool replace = true;
        // 【2026-10-29 主人拍板·实时抽改版】空槽（old == null）→ 跳过弹窗直接穿（replace 保持 true）；
        // 有旧件才弹确认（old != eq 防同实例重入的语义保留）。
        if (old != null && old != eq)
        {
            // 【2026-11-23 主人报「点下一关的时候能带到下一关替换上装备」】三态收场：
            // Discarded = 局已收尾（换关/回城/死亡/撤离），本次抽奖整笔作废 ——
            // 不落装备、不折币、不回调 done（调用方已按 _runClosed 静默退场）。
            var outcome = EquipReplaceConfirmUI.Outcome.KeepOld;
            yield return EquipReplaceConfirmUI.CoShow(eq, old, r => outcome = r);
            if (outcome == EquipReplaceConfirmUI.Outcome.Discarded) yield break;
            replace = outcome == EquipReplaceConfirmUI.Outcome.Replace;
        }

        if (replace)
        {
            // 【2026-10-06 主人报「抽到的钉锤没换到装备栏、也没换到玩家形象上」——根因修复】
            //
            // 旧写法 <c>TryEquipFromReward</c> → <c>TryAddUniqueBySlot</c> → <c>TryAcquireLoadoutItem</c>，
            // 那条链的注释白纸黑字写着「**只入包不穿槽**」：武器只落进背包格子，
            // 不写 <c>_equippedBySlot</c>（=装备栏），<c>NotifyCostumeChanged</c> 这条刷新 SPUM 的
            // 链路自然也就读不到它 —— 装备栏与玩家形象两处都纹丝不动，符合主人看到的现象。
            //
            // 真正「穿上」的出口是 <c>TryEquipDirect</c>：走 <c>EquipItem</c> → 写穿戴槽 +
            // <c>NotifyCostumeChanged()</c>（内含 <c>HeroCostumeManager.RefreshCostume</c> 刷 SPUM 时装），
            // 顺带把顶下来的旧件 <c>ScrapEquip</c> 折成抽奖币（2026-10-18 拆分改币，不再发材料）——
            // 正好就是主人定的「低级的变成钱」。裂隙里 GrantScrapGold 返回 0，只移除旧件不发币。
            // 【2027-01-01 诊断问题②】冻结锚点链③：替换卡穿装前后各一个界碑
            Debug.Log($"[RunDraft] 替换卡：TryEquipDirect 前（新={eq?.equipName} 旧={(old != null ? old.equipName : "无")}）");
            if (!bag.TryEquipDirect(eq))
            {
                done?.Invoke(false, $"{NameOf(card, eq)} 穿戴失败");
                yield break;
            }
            Debug.Log("[RunDraft] 替换卡：TryEquipDirect 完成，开始 RecalcAttr");
            var hero = Hero.Instance;
            if (hero != null) hero.RecalcAttr();
            Debug.Log("[RunDraft] 替换卡：RecalcAttr 完成");
            // 【2026-10-06 主人拍板】换上的新装备打「新」标记，点「继续」才消失。
            NewLootMarks.Mark(NewLootMarks.KindEquip, eq.templateId);
            // 2026-10-10 主人拍板：装备到账文案统一「恭喜获得 XXX」（原「获得装备：XXX」）
            // 2026-10-12 主人拍板：装备名按稀有度上色（色值统一走 RarityPalette，别再抄）。
            // 这条 msg 同时喂三处出口：战斗内抽奖 Toast + 「等玩家点继续」硬引导文案 + 通关结算 Toast。
            // 【2026-10-29 主人拍板·实时抽改版】空槽自动穿上时文案明说「已自动穿上」，
            // 让玩家知道这件为什么没弹窗就直接装身了（有旧件走弹窗，文案不带这句）。
            // 【2026-11-08】裂隙同部位替换统一文案「替换成功」，不再提折币（根本没折）。
            done?.Invoke(true, riftSameSlotReplace
                ? "替换成功"
                : old == null
                    // 【2026-11-30 主人「抽中的装备要一行写装备名，第二行写已自动装备」】改成两行，
                    // 名字单独一行（稀有度色照旧），第二行说明为什么没弹窗就直接穿上了。
                    ? $"{ColoredName(card, eq)}\n已自动装备"
                    : $"恭喜获得 {ColoredName(card, eq)}");
            yield break;
        }

        // 玩家选择留着旧的：新件折成抽奖币（【2026-10-18 主人拍板】拆分改币，ScrapEquip → GrantScrapGold
        // 自带发币与提示；不再发 DecomposeMat）。
        // 【2026-11-08 主人拍板】裂隙里 GrantScrapGold 返回 0 → 不发币、不弹折币提示，
        // 装备照常丢弃，统一只弹「替换成功」。
        bag.ScrapEquip(eq);
        // 【2026-12-16】抽奖币下线：折币提示改口径为折强化石（与 WeaponLoadoutRules.GrantScrapGold 同步）
        string scrapLabel = SlotMachineDefs.RUN_DRAFT_ENABLED ? "抽奖币" : "强化石";
        done?.Invoke(true, riftSameSlotReplace
            ? "替换成功"
            : $"{NameOf(card, eq)} 已折成{scrapLabel}");
    }

    static string NameOf(DraftCard card, EquipInstance eq)
    {
        if (!string.IsNullOrEmpty(card.Title)) return card.Title;
        if (eq != null && !string.IsNullOrEmpty(eq.equipName)) return eq.equipName;
        return "装备";
    }

    /// <summary>
    /// 装备名按稀有度包富文本颜色（2026-10-12 主人：获得装备时名字颜色按稀有度来）。
    /// 色值唯一来源 = <see cref="RarityPalette.Get(Rarity)"/>；eq 缺失时退回纯名字（不猜颜色）。
    /// 出口（GlobalToastUI / TutorialHintUI）都是 UnityEngine.UI.Text，默认吃 <c>&lt;color&gt;</c> 富文本。
    /// </summary>
    static string ColoredName(DraftCard card, EquipInstance eq)
    {
        string name = NameOf(card, eq);
        if (eq == null) return name;
        Color c = RarityPalette.Get(eq.rarity);
        return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + name + "</color>";
    }

    string ApplyPowerUp(string id, string title)
    {
        var bm = BattleManager.Instance;
        if (bm == null) return null;

        switch (id)
        {
            case "pow_hp":
                bm.tempBuffs.Add(new AttrBonusData { attrType = AttrType.MaxHp, value = 0.12f, isPercent = true });
                break;
            case "pow_spd":
                bm.tempBuffs.Add(new AttrBonusData { attrType = AttrType.AttackSpeed, value = 0.10f, isPercent = true });
                break;
            default:
                // 2026-09-29：攻击% 按职业分流（法师/牧师 → MagicAttack）
                bm.tempBuffs.Add(new AttrBonusData { attrType = PlayerJobBaseStats.CurrentAttackAttr(), value = 0.14f, isPercent = true });
                break;
        }

        var hero = Hero.Instance;
        if (hero != null) hero.RecalcAttr();
        return $"{title} 已生效";
    }

    bool RecruitMerc(DraftCard card, out string msg)
    {
        msg = null;
        // 【2026-11-26 主人拍板】等级真源 = 存档永久等级（局内升级卡已下线）：入队直接取存档数，
        // 不再用 card.MercLevel（卡面值，恒 1 的那套随升级卡一起作废）。
        int savedLevel = Mathf.Max(1, MercLevelSystem.LevelOf(
            !string.IsNullOrEmpty(card.HireId) ? card.HireId : card.Id));
        var data = BuildMercData(card.Id, card.HireId, savedLevel, card.Star);
        if (data == null) { msg = "佣兵数据缺失"; return false; }

        var entry = new RunMercEntry
        {
            hireId = data.hireId,
            mercId = data.mercId,
            displayName = data.displayName,
            nickname = data.nickname,
            level = data.level,
            star = data.star,
            skillId = data.skillId,
            passiveSkillId = data.passiveSkillId
        };
        // 【2026-11-26 主人拍板】「本局级数记忆」整段下线：等级真源唯一 = 存档 MercLevelSystem
        //（抽到同一个佣兵才 +1），不存在「本局练到几级」这回事。11-25 的继承代码已删，别再恢复。
        //
        // 【2026-11-24 主人拍板】满员抽到**不同**佣兵：不直接拒绝，弹「换下谁」（新佣兵 + 现有几位）。
        // 满员时两类卡分工（2026-11-26 定稿，主人原话「抽奖池还是战斗队列中任意的佣兵」）：
        //   · 换人卡 = 队列里还没入队的人 → 抽到就弹「换下谁」；
        //   · 升级卡 = 队里那几位 → 抽到就加一份经验。
        // 两类同池，权重 3:2（队内略高），老虎机付费抽 / 波间三选一 / 免费三选一 / 通关奖励全部一致，
        // 不再有「满员只能抽到相同卡」这回事。
        // ⚠ 2026-11-30：队上限 2 → 3（RunLoadout.MaxRunMercs），换人窗也随队伍人数长到「新 + 3」四栏。
        if (RunLoadout.IsMercFull)
        {
            MercReplaceConfirmUI.Show(entry, idx =>
            {
                if (idx < 0)
                {
                    Debug.Log("[RunDraft] 满员替换：玩家选择「不要了」，本次佣兵作废");
                    return;
                }
                ReplaceRunMercAt(idx, entry);
            });
            return true;
        }
        if (!RunLoadout.TryAddMerc(entry)) { msg = "佣兵位已满"; return false; }
        // 【2026-10-29 主人需求】战斗抽到佣兵：从左边屏外走到玩家身后的编队位，不再原地闪现。
        SpawnRunMerc(entry, walkInFromLeft: true);
        // 【2026-10-24 主人拍板「钩子肯定需要」】N-1 佣兵参战计数：常规肉鸽局的佣兵都从这里入队，
        // 每次入队算一次参战（S006/S007/S008「参战 10 次」喂食口）。唯一出口见 OnMercBattled。
        AdventureLogAchievements.OnMercBattled(entry.hireId);
        // 【2026-10-07 主人拍板】抽中佣兵要**报喜**，不要干巴巴一句「佣兵加入：XXX」。
        // 主人原话：「显示恭喜抽中史诗佣兵 实力大增什么的」—— 引导第 2 抽开出来的就是这位。
        // 稀有度名字只有 SkillRarityUtil 一个真源（与 SlotMachineSystem.BuildGuaranteedMercCard 同款写法），
        // 不许在这里另写一套「Rare→稀有」的枚举映射。
        // 花名册查一次，喜报名与横幅稀有度共用同一结果（不多入口）
        bool hasRoster = MercRosterDefs.TryGetByHireId(entry.hireId, out var rd);
        string rarityName = hasRoster
            ? SkillRarityUtil.DisplayName(SkillRarityUtil.FromMerc(rd.Rarity))
            : "";
        // 【2026-10-10 主人拍板】喜报只写真名（塔克），不带花名（重盾）。
        string fullName = !string.IsNullOrEmpty(entry.displayName)
            ? entry.displayName : entry.nickname;
        // 【2026-10-12 主人拍板】入队横幅：抽中瞬间从左侧划入 → 慢滑 → 快速右消失（同「再来一次」横幅）。
        // 节点是主人在 BattleUI 预制体摆的「佣兵入队」（立绘 + 名字 + 「— 加入小队 —」），代码只驱动。
        // 名字颜色按稀有度走 RarityPalette（主人：名字要和稀有度对齐）；不在战斗中时控制器自行 LogError。
        // 【2026-10-20 主人拍板】拥有状态口径（主人明确别搞错）：
        // ① 引导战斗**临时入队 ≠ 已拥有**——只进本局队伍，不写永久解锁；回城后每日登录 D1 点领取才是真正拥有；
        // ② 普通三选一**购买完成 = 已拥有**——首次抽到该佣兵：写永久解锁 + 自动补池 + 弹「获得佣兵」演出（取代横幅）；
        //    已拥有的佣兵再抽到只算本局入队，照旧横幅，不弹"第二次获得"。
        bool inTutorial = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        bool newlyOwned = false;
        if (!inTutorial)
        {
            var d = SaveSystem.Instance?.Data;
            if (d != null && d.UnlockMerc(entry.hireId))
            {
                d.EnsurePoolFilled();        // 照 MailSystem 先例：解锁后自动补全抽奖池
                SaveSystem.Instance.Save();
                newlyOwned = true;
            }
        }
        if (newlyOwned)
            MercGainCinematicUI.Show(entry.hireId, null);
        else
            MercJoinBannerUI.Show(entry.hireId, fullName,
                hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common);
        // 【2026-06 主人拍板】佣兵技能一样要标「新」（主人点名：不管是佣兵技能还是装备）。
        NewLootMarks.Mark(NewLootMarks.KindSkill, entry.skillId);
        // 【2026-10-14 主人拍板】喜报里佣兵名字按稀有度上色（富文本包住名字，其它字不变色）。
        // 颜色走 RarityPalette 真源，与横幅名字、入队弹窗名字同一张色表，不另写一套映射。
        string coloredName = "<color=#" + ColorUtility.ToHtmlStringRGB(
            RarityPalette.Get(hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common))
            + ">" + fullName + "</color>";
        msg = string.IsNullOrEmpty(rarityName)
            ? $"恭喜抽中佣兵·{coloredName}，实力大增！"
            : $"恭喜抽中{rarityName}佣兵·{coloredName}，实力大增！";
        return true;
    }

    static MercenaryData BuildMercData(string assetId, string hireId, int level, int star)
    {
        if (string.IsNullOrEmpty(assetId)) return null;
        if (!MercRosterDefs.TryGetByAssetId(assetId, out var def))
            return null;

        var data = new MercenaryData
        {
            mercId = string.IsNullOrEmpty(def.AssetId) ? assetId : def.AssetId,
            hireId = string.IsNullOrEmpty(hireId) ? def.HireId : hireId,
            displayName = def.Name,
            nickname = def.Nickname,
            level = Mathf.Max(1, level),
            star = Mathf.Clamp(star < 1 ? 1 : star, 1, 5),
            favorLevel = 1,
            skillId = def.ActiveSkillId,
            passiveSkillId = def.PassiveSkillId
        };
        if (!string.IsNullOrEmpty(data.hireId) && string.IsNullOrEmpty(data.displayName))
            data.displayName = data.hireId;
        MercSkillMigrate.AlignMercenary(data);
        return data;
    }
}
