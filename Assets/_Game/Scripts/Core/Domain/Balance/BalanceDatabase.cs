using System;
using System.Collections.Generic;
using System.Linq;

namespace S.Core.Balance
{
    public sealed class BalanceDatabase : IGameDataCatalog
    {
        // Frames and retired save IDs leave gaps. The active item count is not an array bound.
        static readonly int MaxPartId = Array.ConvertAll((Part[])Enum.GetValues(typeof(Part)), p => (int)p)
            .Max() + 1;
        readonly List<Part> enabledFrames = new List<Part>();
        public IReadOnlyList<Part> EnabledFrames => enabledFrames;
        const int MaxTier = 4;

        readonly PlayerRow player;
        readonly EconomyWorldRow economy;
        readonly PartRow[] partsByEnum = new PartRow[MaxPartId];
        readonly bool[] hasPartByEnum = new bool[MaxPartId];
        readonly string[] namesByEnum = new string[MaxPartId];
        readonly PartTextRow[] textsByEnum = new PartTextRow[MaxPartId];
        readonly WeaponRow[] weaponsByEnum = new WeaponRow[MaxPartId];
        readonly bool[] hasWeaponByEnum = new bool[MaxPartId];
        readonly AmmoRow[,] ammoByEnum = new AmmoRow[MaxPartId, MaxTier];
        readonly bool[,] hasAmmoByEnum = new bool[MaxPartId, MaxTier];
        readonly SpecialAmmoRow[,] specialByEnum = new SpecialAmmoRow[MaxPartId, MaxTier];
        readonly bool[,] hasSpecialByEnum = new bool[MaxPartId, MaxTier];
        readonly PartEffectRow[,] effectsByEnum = new PartEffectRow[MaxPartId, MaxTier];
        readonly bool[,] hasEffectByEnum = new bool[MaxPartId, MaxTier];

        internal readonly Dictionary<string, PartRow> PartsById = new Dictionary<string, PartRow>(StringComparer.Ordinal);
        internal readonly Dictionary<string, PartTextRow> TextsById = new Dictionary<string, PartTextRow>(StringComparer.Ordinal);
        internal readonly Dictionary<string, WeaponRow> WeaponsById = new Dictionary<string, WeaponRow>(StringComparer.Ordinal);
        internal readonly Dictionary<string, SpecialAmmoRow> SpecialById = new Dictionary<string, SpecialAmmoRow>(StringComparer.Ordinal);
        internal readonly Dictionary<string, StatusRow> StatusesById = new Dictionary<string, StatusRow>(StringComparer.Ordinal);
        internal readonly Dictionary<string, SpawnRuleRow[]> SpawnsByMapId = new Dictionary<string, SpawnRuleRow[]>(StringComparer.Ordinal);
        internal readonly Dictionary<string, EnemyRow> EnemiesById = new Dictionary<string, EnemyRow>(StringComparer.Ordinal);

        readonly Dictionary<string, EnemyRow[]> enemyByModelRegular = new Dictionary<string, EnemyRow[]>(StringComparer.Ordinal);
        readonly Dictionary<string, EnemyRow[]> enemyByModelBoss = new Dictionary<string, EnemyRow[]>(StringComparer.Ordinal);
        readonly EnemyRow[] normalRoleArchetypes = new EnemyRow[3];
        readonly EnemyRow[] eliteRoleArchetypes = new EnemyRow[3];
        readonly EnemyRow bossArchetype;
        readonly StatusRow burnStatus, plagueStatus, freezeStatus, bellSlowStatus;

        public IReadOnlyList<Part> AvailableParts { get; }
        public AdventureRules Adventure { get; }
        public IReadOnlyList<string> MapPool { get; }
        public IReadOnlyList<TrialRow> Trials { get; }

        public ref readonly PlayerRow Player => ref player;
        public ref readonly EconomyWorldRow Economy => ref economy;
        public ref readonly StatusRow BurnStatus => ref burnStatus;
        public ref readonly StatusRow PlagueStatus => ref plagueStatus;
        public ref readonly StatusRow FreezeStatus => ref freezeStatus;
        public ref readonly StatusRow BellSlowStatus => ref bellSlowStatus;

        public static BalanceDatabase FromBundle(in TsvBundle bundle, bool validate = true) =>
            new BalanceDatabase(in bundle, validate);

        BalanceDatabase(in TsvBundle bundle, bool validate)
        {
            for (int i = 0; i < namesByEnum.Length; i++) namesByEnum[i] = "已移除";

            player = ReadPlayer(in bundle);
            economy = ReadEconomy(in bundle);
            AvailableParts = ReadParts(in bundle);
            ReadLoadouts(in bundle);
            ReadStatuses(in bundle);
            StatusesById.TryGetValue("Burn", out burnStatus);
            StatusesById.TryGetValue("Plague", out plagueStatus);
            StatusesById.TryGetValue("Freeze", out freezeStatus);
            StatusesById.TryGetValue("BellSlow", out bellSlowStatus);
            bossArchetype = ReadEnemies(in bundle);
            ReadMaps(in bundle);
            Adventure = new AdventureRules(bundle);
            var pool = new List<string>();
            foreach (var pair in SpawnsByMapId)
                if (pair.Value[0].InMapPool) pool.Add(pair.Key);
            pool.Sort(StringComparer.Ordinal);
            MapPool = pool.AsReadOnly();
            Trials = ReadTrials(in bundle);

            if (validate) BalanceValidator.Validate(this);
        }

        PlayerRow ReadPlayer(in TsvBundle bundle)
        {
            var playerTable = TsvTable.Parse("Player.tsv", bundle.Player);
            var pr = playerTable.Single();
            return new PlayerRow(pr.GetString("id"), pr.GetFloat("maxHp"), pr.GetFloat("walkSpeed"),
                pr.GetFloat("sprintSpeed"), pr.GetFloat("sprintTime"), pr.GetFloat("sprintCooldown"),
                pr.GetFloat("jumpHeight"), pr.GetFloat("hitGrace"), pr.GetFloat("gravity"), pr.GetFloat("pickupRadius"));
        }

        EconomyWorldRow ReadEconomy(in TsvBundle bundle)
        {
            var econTable = TsvTable.Parse("EconomyAndWorld.tsv", bundle.EconomyAndWorld);
            var er = econTable.Single();
            foreach (string column in new[] { "shopRefreshCost", "priceCommon", "priceFine", "priceAmmo", "priceRare", "priceEpic",
                         "normalXp", "eliteXp", "bossXp", "chestOpenXp", "normalWaterLow", "eliteWater", "bossWater", "chestOpenWater" })
                er.Require(er.GetInt(column) >= 0, column, "不得为负");
            er.Require(er.GetInt("normalWaterHigh") >= er.GetInt("normalWaterLow"), "normalWaterHigh", "不得小于下限");
            er.Require(er.GetFloat("shopSpawnInterval") >= 1f, "shopSpawnInterval", "最小间隔 1 秒");
            er.Require(er.GetInt("chestPartOffers") == 4, "chestPartOffers", "当前界面需要四个配件选项");
            er.Require(er.GetInt("chestMaxQuota") is 1 or 2, "chestMaxQuota", "支持 1 或 2");
            er.Require(er.GetInt("gunLimit") is 1 or 2, "gunLimit", "当前切换界面支持 1 或 2");
            er.Require(er.GetInt("shopSlots") is >= 1 and <= 5, "shopSlots", "商店支持 1 至 5 格");
            foreach (string column in new[] { "shopMergeFirstPct", "shopMergeSecondPct", "shopMergeDecayPct", "shopMergeRefundPct" })
                er.Require(er.GetInt(column) is >= 0 and <= 100, column, "百分比必须在 0 到 100 之间");
            return new EconomyWorldRow(er.GetString("id"), er.GetInt("maxLevel"), er.GetInt("xpQuadA"),
                er.GetInt("xpLinearB"), er.GetInt("xpConstC"), er.GetInt("bagCapacity"), er.GetInt("gunLimit"),
                er.GetInt("maxPartLevel"), er.GetInt("normalXp"), er.GetInt("eliteXp"), er.GetInt("bossXp"),
                er.GetInt("chestOpenXp"), er.GetFloat("magnetDropChance"), er.GetFloat("normalHeartChance"), er.GetBool("eliteGuaranteedHeart"),
                er.GetFloat("heartHealRatio"), er.GetInt("normalWaterLow"), er.GetInt("normalWaterHigh"),
                er.GetFloat("normalWaterLowProb"), er.GetInt("eliteWater"), er.GetInt("bossWater"),
                er.GetInt("chestOpenWater"), er.GetInt("chestPartOffers"), er.GetInt("chestRarityStep"),
                er.GetInt("chestMaxQuota"), er.GetFloat("shopSpawnInterval"), er.GetInt("shopSlots"),
                er.GetInt("shopRefreshCost"), er.GetInt("priceCommon"), er.GetInt("priceFine"),
                er.GetInt("priceAmmo"), er.GetInt("priceRare"), er.GetInt("priceEpic"),
                er.GetInt("shopMergeFirstPct"), er.GetInt("shopMergeSecondPct"),
                er.GetInt("shopMergeDecayPct"), er.GetInt("shopMergeRefundPct"),
                er.GetFloat("firstStationMin"), er.GetFloat("firstStationMax"), er.GetFloat("stationCheckMin"),
                er.GetFloat("stationCheckMax"), er.GetFloat("stationWeibullScale"), er.GetFloat("stationWeibullPower"),
                er.GetFloat("stationGuaranteeAt"), er.GetInt("weightCommon"), er.GetInt("weightFine"),
                er.GetInt("weightRare"), er.GetInt("weightEpic"), er.GetInt("weightAmmo"));
        }

        IReadOnlyList<Part> ReadParts(in TsvBundle bundle)
        {
            foreach (var row in TsvTable.Parse("PartsText.tsv", bundle.PartsText).Rows)
            {
                string id = row.GetString("id");
                if (TextsById.ContainsKey(id)) throw new FormatException($"[PartsText.tsv:{row.LineNumber}] 重复主键 '{id}'。");
                TextsById.Add(id, new PartTextRow(id, row.GetString("verifyName"), row.GetString("tag"), row.GetString("template"), row.GetString("simpleTemplate")));
            }

            var available = new List<Part>();
            foreach (var row in TsvTable.Parse("Parts.tsv", bundle.Parts).Rows)
            {
                string id = row.GetString("id");
                if (PartsById.ContainsKey(id)) throw new FormatException($"[Parts.tsv:{row.LineNumber}] 重复主键 '{id}'。");
                Part part = row.GetEnum<Part>("id");
                int legacyId = row.GetInt("legacyEnumId");
                var partRow = new PartRow(id, part, legacyId, row.GetString("displayName"),
                    row.GetEnum<PartRarity>("rarity"), row.GetBool("isBullet"), row.GetBool("isNativeCore"),
                    row.GetBool("inRewardPool"), row.GetEnum<PartLogicScope>("logicScope"),
                    row.GetEnum<PartUiScope>("uiScopeDots"), row.GetFlags<AmmoTags>("ammoTags"),
                    row.GetString("iconKey"), row.GetString("textKey"), row.GetString("designId"));
                PartsById.Add(id, partRow);
                int idx = (int)part;
                row.Require((uint)idx < MaxPartId && !hasPartByEnum[idx], "id", "枚举越界或重复");
                row.Require(legacyId == idx, "legacyEnumId", "必须保持序列化编号");
                row.Require(TextsById.ContainsKey(partRow.TextKey), "textKey", "文案不存在");
                partsByEnum[idx] = partRow;
                hasPartByEnum[idx] = true;
                namesByEnum[idx] = partRow.DisplayName;
                if (TextsById.TryGetValue(partRow.TextKey, out var textRow)) textsByEnum[idx] = textRow;
                if (partRow.InRewardPool) available.Add(part);
            }
            available.Sort((a, b) => ((int)a).CompareTo((int)b));
            return Array.AsReadOnly(available.ToArray());
        }

        static AttackMode[] ReadAttackModes(TsvTable.Row row)
        {
            const string column = "attackModes";
            var names = row.GetString(column).Split('|');
            var modes = new AttackMode[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var name = names[i].Trim();
                row.Require(Enum.TryParse(name, false, out AttackMode mode) &&
                    Enum.IsDefined(typeof(AttackMode), mode) && mode.ToString() == name,
                    column, $"无效攻击模式 '{name}'，可选 Single、Burst3、SemiAuto、FullAuto、Charge");
                row.Require(Array.IndexOf(modes, mode, 0, i) < 0, column, $"重复攻击模式 '{name}'");
                modes[i] = mode;
            }
            return modes;
        }

        void ReadLoadouts(in TsvBundle bundle)
        {
            foreach (var row in TsvTable.Parse("SpecialAmmo.tsv", bundle.SpecialAmmo).Rows)
            {
                string id = row.GetString("id");
                if (SpecialById.ContainsKey(id)) throw new FormatException($"[SpecialAmmo.tsv:{row.LineNumber}] 重复主键 '{id}'。");
                SpecialById.Add(id, new SpecialAmmoRow(id, row.GetString("mechanism"), row.GetFloat("duration"),
                    row.GetFloat("tickInterval"), row.GetFloat("effectRadius"), row.GetFloat("primaryRatio"),
                    row.GetFloat("secondaryRatio"), row.GetInt("maxCount"), row.GetFloat("extraParam")));
            }

            foreach (var row in TsvTable.Parse("Weapons.tsv", bundle.Weapons).Rows)
            {
                string id = row.GetString("id");
                if (WeaponsById.ContainsKey(id)) throw new FormatException($"[Weapons.tsv:{row.LineNumber}] 重复主键 '{id}'。");
                var w = new WeaponRow(id, row.GetString("displayName"), row.GetBool("enabled"), row.GetInt("slots"),
                    row.GetFloat("baseDamage"), row.GetInt("magazine"), row.GetFloat("reloadSeconds"),
                    row.GetFloat("fireRate"), row.GetString("defaultAmmoId"),
                    row.GetString("weaponAssetKey"), row.GetString("roundAssetKey"), ReadAttackModes(row),
                    row.GetFloat("passiveValue"), row.GetFloat("passiveInterval"),
                    row.GetInt("passiveCount"), row.GetFloat("passiveRadius"),
                    row.GetString("simpleTemplate"), row.GetString("template"));
                WeaponsById.Add(id, w);
                bool known = Enum.TryParse<Part>(id, false, out var corePart) && corePart.ToString() == id &&
                    (Parts.IsFrameOnly(corePart) || (HasPart(corePart) && GetPart(corePart).IsNativeCore));
                row.Require(!w.Enabled || known, "id", "启用项必须绑定有效枚举");
                if (known)
                {
                    if (w.Enabled) enabledFrames.Add(corePart);
                    weaponsByEnum[(int)corePart] = w;
                    hasWeaponByEnum[(int)corePart] = true;
                }
            }

            foreach (var row in TsvTable.Parse("Ammo.tsv", bundle.Ammo).Rows)
            {
                Part part = row.GetEnum<Part>("id");
                row.Require(HasPart(part), "id", "配件未登记");
                int level = row.GetInt("level");
                if (level < 1 || level > 3 || hasAmmoByEnum[(int)part, level])
                    throw new FormatException($"[Ammo.tsv:{row.LineNumber}] 非法或重复等级 ({part}, L{level})。");
                row.Require(GetPart(part).IsBullet, "id", "插件不得进入核心表");
                string specialId = row.GetString("specialParamId");
                row.Require(specialId == "-" || SpecialById.ContainsKey(specialId), "specialParamId", "关联项不存在");
                var a = new AmmoRow(row.GetString("id"), part, level, row.GetFloat("damageMultiplier"),
                    row.GetFloat("speed"), row.GetFloat("lifetime"), row.GetFloat("defaultRange"),
                    row.GetFloat("ammoCost"), row.GetFloat("baseRadius"), row.GetString("behaviorId"), specialId);
                ammoByEnum[(int)part, level] = a;
                hasAmmoByEnum[(int)part, level] = true;
                if (specialId != "-" && SpecialById.TryGetValue(specialId, out var sp))
                {
                    specialByEnum[(int)part, level] = sp;
                    hasSpecialByEnum[(int)part, level] = true;
                }
            }

            foreach (var row in TsvTable.Parse("PartEffects.tsv", bundle.PartEffects).Rows)
            {
                Part part = row.GetEnum<Part>("id");
                row.Require(HasPart(part), "id", "配件未登记");
                int level = row.GetInt("level");
                if (level < 1 || level > 3 || hasEffectByEnum[(int)part, level])
                    throw new FormatException($"[PartEffects.tsv:{row.LineNumber}] 非法或重复等级 ({part}, L{level})。");
                row.Require(!GetPart(part).IsBullet, "id", "核心不得进入插件表");
                effectsByEnum[(int)part, level] = new PartEffectRow(part, level, row);
                hasEffectByEnum[(int)part, level] = true;
            }
        }

        void ReadStatuses(in TsvBundle bundle)
        {
            foreach (var row in TsvTable.Parse("Statuses.tsv", bundle.Statuses).Rows)
            {
                string id = row.GetString("id");
                StatusesById.Add(id, new StatusRow(id, row.GetFloat("baseDuration"), row.GetFloat("tickInterval"),
                    row.GetInt("maxStacks"), row.GetFloat("controlDuration"), row.GetFloat("moveSpeedScale")));
            }
        }

        EnemyRow ReadEnemies(in TsvBundle bundle)
        {
            EnemyRow bossArchetype = default;
            foreach (var row in TsvTable.Parse("Enemies.tsv", bundle.Enemies).Rows)
            {
                string id = row.GetString("id");
                var e = new EnemyRow(id, row.GetString("modelKey"), row.GetEnum<EnemyArchetypeRole>("role"),
                    row.GetBool("elite"), row.GetBool("boss"), row.GetInt("drawWeight"), row.GetFloat("baseHp"),
                    row.GetFloat("baseDamage"), row.GetFloat("moveSpeed"), row.GetFloat("locomotionPace"),
                    row.GetFloat("reachOffset"), row.GetFloat("bomberBlastRadius"), row.GetFloat("attackCooldown"),
                    row.GetFloat("strafeMin"), row.GetFloat("strafeMax"), row.GetFloat("knockbackDist"),
                    row.GetFloat("enemyShotSpeed"), row.GetFloat("enemyShotRadius"), row.GetFloat("enemyShotRange"),
                    row.GetFloat("shotRecoil"), row.GetFloat("cycleMeters"),
                    row.GetEnum<PackRole>("packRole"), row.GetInt("spawnCost"), row.GetFloat("killWeight"));
                row.Require(e.Elite == (e.PackRole == PackRole.Leader) && (e.Elite || (e.SpawnCost > 0 && e.KillWeight > 0)), "packRole", "怪群分工或预算非法");
                row.Require(e.CycleMeters > 0f && float.IsFinite(e.CycleMeters), "cycleMeters", "步态周期距离必须为正有限值");
                row.Require(e.DrawWeight >= 0, "drawWeight", "权重不得为负，0 表示不参与抽取");
                row.Require(e.ShotRecoil >= 0 && float.IsFinite(e.ShotRecoil), "shotRecoil", "后坐距离须为非负有限值");
                row.Require(e.BaseHp > 0, "baseHp", "必须为正");
                row.Require(e.StrafeMin <= e.StrafeMax, "strafeMax", "不得小于下限");
                EnemiesById.Add(id, e);
                if (e.ModelKey == "-")
                {
                    var previous = e.Boss ? bossArchetype : e.Elite ? eliteRoleArchetypes[(int)e.Role] : normalRoleArchetypes[(int)e.Role];
                    row.Require(previous.Id == null, "role", "原型重复");
                    if (e.Boss) bossArchetype = e;
                    else if (e.Elite) eliteRoleArchetypes[(int)e.Role] = e;
                    else normalRoleArchetypes[(int)e.Role] = e;
                }
                else
                {
                    var models = e.Boss ? enemyByModelBoss : enemyByModelRegular;
                    row.Require(!models.ContainsKey(e.ModelKey), "modelKey", "同一 Boss 分组内模型重复");
                    models.Add(e.ModelKey, new[] { e });
                }
            }
            if (eliteRoleArchetypes[(int)EnemyArchetypeRole.Bomber].Id == null)
                eliteRoleArchetypes[(int)EnemyArchetypeRole.Bomber] = eliteRoleArchetypes[(int)EnemyArchetypeRole.Melee];
            return bossArchetype;
        }

        void ReadMaps(in TsvBundle bundle)
        {
            foreach (var row in TsvTable.Parse("SpawnRules.tsv", bundle.SpawnRules).Rows)
            {
                string mapId = row.GetString("mapId");
                foreach (string column in new[] { "startCount", "endCount", "startCap", "endCap" })
                    row.Require(row.GetInt(column) > 0, column, "必须为正");
                foreach (string column in new[] { "startInterval", "endInterval", "rampSeconds", "eliteInterval",
                             "bossAt", "trialHpMul", "trialEliteIntervalMul" })
                    row.Require(row.GetFloat(column) > 0f, column, "必须为正");
                row.Require(row.GetFloat("firstElite") >= 0, "firstElite", "不得为负");
                row.Require(row.GetFloat("nearRadius") >= SpawnRules.MinimumSpawnRadius, "nearRadius", "小于地图下限");
                row.Require(row.GetFloat("farRadius") >= row.GetFloat("nearRadius"), "farRadius", "不得小于内圈");
                row.Require(row.GetFloat("normalHpThreatBonus") >= 0, "normalHpThreatBonus", "生命成长不能为负");
                float bossStageHpMul = row.GetFloat("bossStageHpMul");
                row.Require(bossStageHpMul >= 1f, "bossStageHpMul", "跨关首领生命倍率不得低于 1");
                int count = row.GetInt("bossMaxCount");
                float repeat = row.GetFloat("bossRepeatSeconds");
                row.Require(count >= 1 && (count == 1 ? repeat == 0 : repeat > 0), "bossMaxCount", "单次间隔须为零，多轮须有正间隔");
                row.Require(row.GetInt("bossEliteKills") >= 0, "bossEliteKills", "不得为负");
                SpawnsByMapId.Add(mapId, new[] { new SpawnRuleRow(mapId, row.GetInt("startCount"), row.GetInt("endCount"),
                    row.GetInt("startCap"), row.GetInt("endCap"), row.GetFloat("startInterval"),
                    row.GetFloat("endInterval"), row.GetFloat("rampSeconds"), row.GetFloat("hpThreatBonus"),
                    row.GetFloat("dmgThreatBonus"), row.GetFloat("firstElite"), row.GetFloat("eliteInterval"),
                    row.GetFloat("bossAt"), row.GetFloat("nearRadius"), row.GetFloat("farRadius"),
                    row.GetFloat("trialHpMul"), row.GetFloat("trialEliteIntervalMul"),
                    row.GetBool("inMapPool"), row.GetInt("bossEliteKills"), repeat, count, bossStageHpMul, row.GetFloat("normalHpThreatBonus")) });
            }
        }

        IReadOnlyList<TrialRow> ReadTrials(in TsvBundle bundle)
        {
            var trials = new List<TrialRow>();
            foreach (var row in TsvTable.Parse("Trials.tsv", bundle.Trials).Rows)
            {
                string id = row.GetString("id");
                string weaponId = row.GetString("weaponId");
                Part frame = row.GetEnum<Part>("weaponId");
                string[] tokens = row.GetString("slotParts").Split('|');
                var slotParts = new Part[tokens.Length];
                for (int i = 0; i < tokens.Length; i++)
                    row.Require(Enum.TryParse(tokens[i].Trim(), false, out slotParts[i]) && HasPart(slotParts[i]), "slotParts", "未知配件");
                trials.Add(new TrialRow(id, row.GetString("name"), row.GetString("weaponName"),
                    weaponId, frame, row.GetInt("partLevel"), row.GetString("description"), slotParts));
            }
            return Array.AsReadOnly(trials.ToArray());
        }

        public bool HasPart(Part part) => (uint)part < MaxPartId && hasPartByEnum[(int)part];
        public ref readonly PartRow GetPart(Part part)
        {
            if (!HasPart(part)) throw new ArgumentOutOfRangeException(nameof(part), part, "未定义的配件 ID");
            return ref partsByEnum[(int)part];
        }
        public string GetPartName(Part part) => (uint)part < MaxPartId ? namesByEnum[(int)part] : "已移除";
        public PartTextRow GetPartText(Part part) => (uint)part < MaxPartId ? textsByEnum[(int)part] : null;

        public ref readonly WeaponRow GetWeapon(Part nativeCore)
        {
            if ((uint)nativeCore >= MaxPartId || !hasWeaponByEnum[(int)nativeCore])
                throw new ArgumentOutOfRangeException(nameof(nativeCore), nativeCore, "未定义的武器核心");
            return ref weaponsByEnum[(int)nativeCore];
        }
        public bool TryGetWeapon(string id, out WeaponRow row) => WeaponsById.TryGetValue(id, out row);

        public ref readonly AmmoRow GetAmmo(Part bullet, int level)
        {
            int t = Math.Clamp(level, 1, 3);
            if ((uint)bullet >= MaxPartId || !hasAmmoByEnum[(int)bullet, t])
                throw new ArgumentOutOfRangeException(nameof(bullet), bullet, "未定义的弹芯配置");
            return ref ammoByEnum[(int)bullet, t];
        }

        public bool TryGetSpecialAmmo(Part bullet, int level, out SpecialAmmoRow row)
        {
            int t = Math.Clamp(level, 1, 3);
            if ((uint)bullet < MaxPartId && hasSpecialByEnum[(int)bullet, t])
            {
                row = specialByEnum[(int)bullet, t];
                return true;
            }
            row = default;
            return false;
        }
        public bool TryGetSpecialAmmoById(string id, out SpecialAmmoRow row) => SpecialById.TryGetValue(id, out row);

        public ref readonly PartEffectRow GetPartEffect(Part modifier, int level)
        {
            int t = Math.Clamp(level, 1, 3);
            if ((uint)modifier >= MaxPartId || !hasEffectByEnum[(int)modifier, t])
                throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "未定义的配件效果配置");
            return ref effectsByEnum[(int)modifier, t];
        }

        internal bool HasAmmoTier(Part part, int level) => hasAmmoByEnum[(int)part, level];
        internal bool HasEffectTier(Part part, int level) => hasEffectByEnum[(int)part, level];

        public ref readonly StatusRow GetStatus(string id)
        {
            if (id == "Burn") return ref burnStatus;
            if (id == "Plague") return ref plagueStatus;
            if (id == "Freeze") return ref freezeStatus;
            if (id == "BellSlow") return ref bellSlowStatus;
            throw new KeyNotFoundException($"未注册的状态 ID: '{id}'");
        }

        public ref readonly SpawnRuleRow GetSpawnRule(string mapId)
        {
            if (SpawnsByMapId.TryGetValue(mapId, out var found)) return ref found[0];
            throw new KeyNotFoundException($"未找到地图刷怪规则: '{mapId}'");
        }

        public ref readonly EnemyRow GetEnemyStats(string modelName, EnemyArchetypeRole role, bool elite, bool asBoss)
        {
            if (!string.IsNullOrEmpty(modelName))
            {
                var dict = asBoss ? enemyByModelBoss : enemyByModelRegular;
                if (dict.TryGetValue(modelName, out var exact)) return ref exact[0];
            }
            if (asBoss) return ref bossArchetype;
            int r = Math.Clamp((int)role, 0, 2);
            return ref (elite ? ref eliteRoleArchetypes[r] : ref normalRoleArchetypes[r]);
        }

        public int GetShopPrice(PartRarity rarity) => rarity switch
        {
            PartRarity.Fine => economy.PriceFine,
            PartRarity.Rare => economy.PriceRare,
            PartRarity.Epic => economy.PriceEpic,
            PartRarity.Ammo => economy.PriceAmmo,
            _ => economy.PriceCommon
        };
    }
}
