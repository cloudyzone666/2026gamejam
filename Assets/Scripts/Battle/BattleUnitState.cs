using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    // One battle's mutable values. This class never changes the ScriptableObject.
    public sealed class BattleUnitState
    {
        private readonly int[] intentDamage;
        private readonly int baseHealth;
        private readonly int baseArmor;
        private readonly InventoryGridState[] equipmentGrids;
        private readonly bool usesPressureBehavior;
        private readonly int pressureIntentAmount;
        private readonly EnemyBehaviorPreference behaviorPreference;
        private int intentIndex;
        private uint enemyIntentState;
        private EnemyIntentKind nextIntentKind;
        private readonly SkillDefinition[] blessings = new SkillDefinition[3];
        private EnemyDefinition enemyDefinition;
        private bool phaseTwo;
        private bool phaseTwoPending;
        private int vulnerabilityTurns;
        private int chargeDamage;
        private bool chargeInterrupted;
        private int empowerment;
        private int empowermentTurns;
        private bool hasIntentOverride;
        private EnemyIntentKind overriddenIntent;
        private bool chargeWindowOpen;

        public string Name { get; }
        public string InstanceId { get; }
        public AllyDefinition SourceDefinition { get; }
        public Sprite Portrait { get; }
        public bool IsEnemy { get; }
        public int CurrentHealth { get; private set; }
        public int MaxHealth { get; private set; }
        public int CurrentArmor { get; private set; }
        public int MaxArmor { get; private set; }
        public int AttackRange { get; }
        public int Attack { get; private set; }
        public int Defense { get; private set; }
        public int Support { get; private set; }
        public SkillDefinition EquippedSkill => blessings[0] ?? blessings[1] ?? blessings[2];
        public IReadOnlyList<SkillDefinition> Blessings => blessings;
        public int HealingChargesRemaining { get; private set; } = 2;
        public bool HasUsedRotation { get; private set; }
        public bool HasUsedFlip { get; private set; }
        public bool HasVulnerability => vulnerabilityTurns > 0;
        public bool UsesPattern => IsEnemy && enemyDefinition != null && enemyDefinition.archetype != EnemyArchetype.Legacy;
        public bool IsCharging { get; private set; }
        public int ChargeDamage => chargeDamage;
        public int BreakThreshold => enemyDefinition == null ? 0 : enemyDefinition.breakThreshold;
        public int SupportBonus => enemyDefinition == null ? 0 : enemyDefinition.supportBonus;
        public int MirrorReflectionLimit { get; private set; }
        public bool HasMirrorReflection => MirrorReflectionLimit > 0;
        public EnemyArchetype Archetype => enemyDefinition == null ? EnemyArchetype.Legacy : enemyDefinition.archetype;
        public int StandbyDamage => IsEnemy ? 0 : GetStandbyDamage();
        public bool HasUsedStandby { get; private set; }
        public bool HasChangedFormThisTurn { get; private set; }
        public bool IsBack { get; private set; }
        public bool IsRotated { get; private set; }
        public FormDefinition FrontTop { get; }
        public FormDefinition FrontBottom { get; }
        public FormDefinition BackForm { get; }
        public FormDefinition CurrentForm => IsEnemy ? null : IsBack ? BackForm : IsRotated ? FrontBottom : FrontTop;
        public bool IsAlive => CurrentHealth > 0;
        public bool UsesPressureBehavior => IsEnemy && usesPressureBehavior;
        public EnemyIntentKind NextIntentKind => hasIntentOverride ? overriddenIntent : UsesPattern ? PatternKind : UsesPressureBehavior ? nextIntentKind : EnemyIntentKind.Attack;
        public int NextIntentAmount => hasIntentOverride ? OverrideAmount : UsesPattern ? PatternAmount : !IsEnemy ? 0 : usesPressureBehavior ? pressureIntentAmount : intentDamage[intentIndex];
        public int NextIntentDamage => NextIntentKind == EnemyIntentKind.Attack ? NextIntentAmount : 0;
        public string NextIntentDescription => IntentDescription();
        public IReadOnlyList<EquipmentSlotDefinition> EquipmentSlots { get; }
        public IReadOnlyList<BuffDefinition> Buffs { get; }
        public IReadOnlyList<InventoryGridState> EquipmentGrids => equipmentGrids;

        public BattleUnitState(AllyDefinition source, bool includeStartingEquipment = false, string instanceId = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            SourceDefinition = source;
            Name = source.name;
            InstanceId = string.IsNullOrWhiteSpace(instanceId) ? Guid.NewGuid().ToString("N") : instanceId;
            Portrait = source.portrait;
            IsEnemy = false;
            baseHealth = source.baseHealth;
            baseArmor = source.baseArmor;
            FrontTop = CopyForm(source.frontTop);
            FrontBottom = CopyForm(source.frontBottom);
            BackForm = CopyForm(source.back);
            AttackRange = source.attackRange;
            intentDamage = Array.Empty<int>();
            EquipmentSlots = CopyEquipmentSlots(source.equipmentSlots);
            Buffs = CopyBuffs(source.buffs);
            equipmentGrids = new[]
            {
                new InventoryGridState(1, 1, "手持", EquipmentSlotKind.Handheld, this),
                new InventoryGridState(1, 1, "身着", EquipmentSlotKind.Worn, this),
                new InventoryGridState(1, 1, "佩戴", EquipmentSlotKind.Accessory, this)
            };
            if (includeStartingEquipment && source.startingEquipment != null)
                foreach (EquipmentDefinition equipment in source.startingEquipment)
                    AddStartingEquipment(equipment);
            RecalculateStats();
            // Equipment changes the opening maxima. Fill only after every item is installed.
            CurrentHealth = MaxHealth;
            CurrentArmor = 0;
        }

        public BattleUnitState(EnemyDefinition source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (!source.TryValidate(out string error)) throw new ArgumentException(error, nameof(source));
            Name = source.name;
            InstanceId = Guid.NewGuid().ToString("N");
            Portrait = source.portrait;
            IsEnemy = true;
            enemyDefinition = source;
            usesPressureBehavior = source.usePressureBehavior;
            pressureIntentAmount = usesPressureBehavior ? source.pressure * 3 : 0;
            behaviorPreference = source.behaviorPreference;
            MaxHealth = source.maxHealth;
            MaxArmor = usesPressureBehavior ? 0 : source.maxArmor;
            CurrentHealth = MaxHealth;
            CurrentArmor = MaxArmor;
            intentDamage = usesPressureBehavior ? Array.Empty<int>() : (int[])source.intentDamage.Clone();
            AttackRange = source.attackRange;
            if (usesPressureBehavior)
            {
                enemyIntentState = unchecked((uint)source.intentSeed) ^ 0xA341316Cu;
                if (enemyIntentState == 0) enemyIntentState = 0x6D2B79F5u;
                RollEnemyIntent();
                Attack = pressureIntentAmount;
                Defense = pressureIntentAmount;
            }
            else Attack = NextIntentDamage;
            equipmentGrids = Array.Empty<InventoryGridState>();
            EquipmentSlots = Array.Empty<EquipmentSlotDefinition>();
            Buffs = Array.Empty<BuffDefinition>();
        }

        // Return what the shield really absorbed, including when the remaining damage is lethal.
        internal int ApplyDamage(int damage)
        {
            if (!IsAlive || damage <= 0) return 0;
            int absorbed = Mathf.Min(CurrentArmor, damage);
            int healthDamage = Mathf.Min(CurrentHealth, damage - absorbed);
            CurrentArmor -= absorbed;
            CurrentHealth = Mathf.Max(0, CurrentHealth - (damage - absorbed));
            if (IsCharging && chargeWindowOpen)
            {
                chargeDamage += healthDamage;
                if (chargeDamage >= BreakThreshold && !chargeInterrupted)
                {
                    chargeInterrupted = true;
                    ApplyVulnerability();
                }
            }
            if (UsesPattern && enemyDefinition.phasedBoss && !phaseTwo && CurrentHealth * 2 <= MaxHealth)
                phaseTwoPending = true;
            return absorbed;
        }

        internal void UseStandby() => HasUsedStandby = true;
        internal void ResetStandby() => ResetTurn();

        internal void ResetTurn()
        {
            HasUsedStandby = false;
            HasChangedFormThisTurn = false;
            HasUsedRotation = false;
            HasUsedFlip = false;
            ClearMirrorReflection();
        }

        internal void Rotate()
        {
            IsRotated = !IsRotated;
            HasUsedRotation = true;
            HasChangedFormThisTurn = true;
            RecalculateStats();
        }

        internal void Flip()
        {
            IsBack = !IsBack;
            HasUsedFlip = true;
            HasChangedFormThisTurn = true;
            RecalculateStats();
        }

        internal void Heal(int amount)
        {
            if (IsAlive && amount > 0) CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        }

        internal void GainArmor(int amount)
        {
            if (!IsAlive || amount <= 0) return;
            CurrentArmor = (int)Math.Min(int.MaxValue, (long)CurrentArmor + amount);
            MaxArmor = Mathf.Max(MaxArmor, CurrentArmor);
        }

        public void ClearTemporaryEnemyArmor()
        {
            CurrentArmor = 0;
        }

        public void ClearArmor() { CurrentArmor = 0; MaxArmor = 0; }
        public void ResetBattleResources()
        {
            HealingChargesRemaining = 2;
            ClearArmor();
            vulnerabilityTurns = 0;
            ResetTurn();
        }
        internal void ConsumeHealingCharge() { if (HealingChargesRemaining > 0) HealingChargesRemaining--; }
        public void ApplyVulnerability() => vulnerabilityTurns = 2;
        public void ConsumeVulnerability() => vulnerabilityTurns = 0;
        internal void AdvanceVulnerability() { if (vulnerabilityTurns > 0) vulnerabilityTurns--; }
        internal void Empower(int amount, int durationTurns = 2)
        { empowerment = Mathf.Max(empowerment, amount); empowermentTurns = durationTurns; }
        internal void BeginCharge() { IsCharging = true; chargeWindowOpen = true; chargeDamage = 0; chargeInterrupted = false; }

        internal void GrantMirrorReflection(int limit)
        {
            if (!IsEnemy && IsAlive && limit > 0) MirrorReflectionLimit = limit;
        }

        internal int ConsumeMirrorReflection(int absorbed)
        {
            if (absorbed <= 0 || !HasMirrorReflection) return 0;
            int reflected = Mathf.Min(absorbed, MirrorReflectionLimit);
            ClearMirrorReflection();
            return reflected;
        }

        internal void ClearMirrorReflection() => MirrorReflectionLimit = 0;

        // Lock the announced attack first. Reflected damage must not interrupt a hit already sent.
        internal void CommitEnemyIntent()
        {
            if (NextIntentKind != EnemyIntentKind.Charge) chargeWindowOpen = false;
        }

        internal bool OverrideIntent(ref uint randomState)
        {
            if (!IsEnemy || !IsAlive) return false;
            EnemyIntentKind previous = NextIntentKind;
            bool interruptedRecovery = IsCharging && chargeInterrupted && previous == EnemyIntentKind.Recover;
            var candidates = new List<EnemyIntentKind>();
            EnemyIntentKind[] legal = UsesPattern ? PatternSequence : usesPressureBehavior
                ? new[] { EnemyIntentKind.Attack, EnemyIntentKind.Defend } : new[] { EnemyIntentKind.Attack };
            foreach (EnemyIntentKind candidate in legal)
                if (candidate != previous && (!interruptedRecovery || candidate != EnemyIntentKind.Attack) && !candidates.Contains(candidate))
                    candidates.Add(candidate);
            // Legacy single-intent enemies still change visibly without repeatedly drawing.
            EnemyIntentKind replacement = candidates.Count == 0 ? EnemyIntentKind.Defend :
                candidates[BattleWheelRules.NextIndex(ref randomState, candidates.Count)];
            hasIntentOverride = true;
            overriddenIntent = replacement;
            // A replacement cannot inherit a charged heavy attack or its old damage progress.
            IsCharging = false;
            chargeWindowOpen = false;
            chargeDamage = 0;
            chargeInterrupted = interruptedRecovery;
            Attack = NextIntentDamage;
            return replacement != previous;
        }

        public void ReviveAfterBattle()
        {
            if (!IsEnemy && !IsAlive) CurrentHealth = 1;
        }

        public void RecalculateStats()
        {
            if (IsEnemy) return;
            int healthBonus = 0;
            int armorBonus = 0;
            foreach (EquipmentInstance item in GetEquippedItems())
            {
                healthBonus += item.Definition.health;
                armorBonus += item.Definition.armor;
            }
            Attack = GetAttack(CurrentForm);
            Defense = GetDefense(CurrentForm);
            Support = GetSupport(CurrentForm);
            // Equipment is added after form scaling so every form receives the same fixed bonus.
            int formHealth = baseHealth;
            MaxHealth = Mathf.Max(1, formHealth + healthBonus);
            MaxArmor = Mathf.Max(0, CurrentArmor);
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
        }

        internal void RecalculateAfterEquipmentChange(bool wasFullHealth)
        {
            RecalculateStats();
            if (wasFullHealth && IsAlive) CurrentHealth = MaxHealth;
        }

        internal int GetAttack(FormDefinition form)
        {
            int bonus = 0;
            foreach (EquipmentInstance item in GetEquippedItems())
                bonus += item.Definition.attack;
            // Attack belongs to the character. Changing the card's pose must not change damage.
            int characterAttack = Mathf.Max(1, Mathf.FloorToInt(FrontTop.initialAttack * FrontTop.attackMultiplier));
            return Mathf.Max(1, characterAttack + bonus);
        }

        internal int GetDefense(FormDefinition form)
        {
            int value = Mathf.FloorToInt(form.initialDefense * form.defenseMultiplier);
            foreach (EquipmentInstance item in GetEquippedItems()) value += item.Definition.armor;
            return Mathf.Max(0, value);
        }
        internal int GetSupport(FormDefinition form)
        {
            int value = Mathf.FloorToInt(form.initialSupport * form.supportMultiplier);
            foreach (EquipmentInstance item in GetEquippedItems()) value += item.Definition.support;
            return Mathf.Max(0, value);
        }
        public SkillDefinition GetBlessing(BattleActionKind action) => (int)action < 3 && (int)action >= 0 ? blessings[(int)action] : null;
        public void RestoreBlessings(SkillDefinition[] restored)
        {
            Array.Clear(blessings, 0, blessings.Length);
            if (restored == null) return;
            foreach (SkillDefinition blessing in restored)
                if (blessing != null)
                {
                    if (!blessing.TryValidate(out string error)) throw new ArgumentException(error);
                    int slot = (int)blessing.triggers[0].action;
                    if (blessings[slot] != null) throw new ArgumentException("存档中同一操作存在多个祝福。");
                    blessings[slot] = blessing;
                }
        }

        public bool CanEquipSkill(SkillDefinition skill, out string error)
        {
            if (IsEnemy || !IsAlive) { error = "只能给存活的我方角色装配祝福。"; return false; }
            if (skill == null) { error = "祝福不存在。"; return false; }
            if (!skill.TryValidate(out error)) return false;
            error = string.Empty;
            return true;
        }

        public bool TryEquipSkill(SkillDefinition skill, out string error)
        {
            if (!CanEquipSkill(skill, out error)) return false;
            blessings[(int)skill.triggers[0].action] = skill;
            return true;
        }

        // Loading restores resources after equipment and form-dependent maxima are rebuilt.
        // Loading never heals or revives; battle settlement calls ReviveAfterBattle explicitly.
        public void RestorePersistentState(int health, int armor, bool isBack, bool isRotated, SkillDefinition skill)
        {
            if (IsEnemy) throw new InvalidOperationException("只能恢复我方局内状态。");
            if (skill != null)
            {
                if (!skill.TryValidate(out string error)) throw new ArgumentException(error);
            }
            IsBack = isBack;
            IsRotated = isRotated;
            Array.Clear(blessings, 0, blessings.Length);
            if (skill != null) blessings[(int)skill.triggers[0].action] = skill;
            RecalculateStats();
            CurrentHealth = Mathf.Clamp(health, 0, MaxHealth);
            CurrentArmor = Mathf.Max(0, armor);
            MaxArmor = CurrentArmor;
            ResetTurn();
        }

        internal IEnumerable<EquipmentInstance> GetEquippedItems()
        {
            foreach (InventoryGridState grid in equipmentGrids)
                foreach (InventoryPlacement placement in grid.Placements)
                    yield return placement.Item;
        }

        internal void AdvanceIntent()
        {
            if (!IsEnemy) return;
            // Read the action actually performed, before removing its one-action override.
            EnemyIntentKind performed = NextIntentKind;
            bool carryCharge = IsCharging && performed == EnemyIntentKind.Charge;
            if (!carryCharge)
            {
                IsCharging = false;
                chargeWindowOpen = false;
                chargeInterrupted = false;
            }
            hasIntentOverride = false;
            if (UsesPattern)
            {
                if (phaseTwoPending)
                {
                    // An announced charge has already completed. Carry its interruption
                    // window into phase two's heavy attack instead of charging twice.
                    phaseTwo = true;
                    phaseTwoPending = false;
                    intentIndex = carryCharge ? 1 : 0;
                }
                else intentIndex++;
                if (empowermentTurns > 0 && --empowermentTurns == 0) empowerment = 0;
                Attack = NextIntentDamage;
                return;
            }
            if (usesPressureBehavior)
            {
                RollEnemyIntent();
                Attack = NextIntentDamage;
                return;
            }
            intentIndex = (intentIndex + 1) % intentDamage.Length;
            Attack = NextIntentDamage;
        }

        private EnemyIntentKind[] PatternSequence
        {
            get
            {
                switch (Archetype)
                {
                    case EnemyArchetype.Striker:
                        return new[] { EnemyIntentKind.Attack, EnemyIntentKind.Attack, EnemyIntentKind.Recover };
                    case EnemyArchetype.Guardian:
                        return new[] { EnemyIntentKind.Protect, EnemyIntentKind.Attack, EnemyIntentKind.Recover };
                    case EnemyArchetype.Support:
                        return new[] { EnemyIntentKind.Attack, EnemyIntentKind.Empower, EnemyIntentKind.Recover };
                    case EnemyArchetype.BossCommander:
                        return phaseTwo
                            ? new[] { EnemyIntentKind.Empower, EnemyIntentKind.Attack, EnemyIntentKind.Protect, EnemyIntentKind.Recover }
                            : new[] { EnemyIntentKind.Protect, EnemyIntentKind.Empower, EnemyIntentKind.Attack, EnemyIntentKind.Recover };
                    default:
                        return phaseTwo
                            ? new[] { EnemyIntentKind.Charge, EnemyIntentKind.Attack, EnemyIntentKind.Protect, EnemyIntentKind.Attack, EnemyIntentKind.Recover }
                            : new[] { EnemyIntentKind.Attack, EnemyIntentKind.Charge, EnemyIntentKind.Attack, EnemyIntentKind.Recover };
                }
            }
        }

        private EnemyIntentKind PatternKind
        {
            get
            {
                EnemyIntentKind[] sequence = PatternSequence;
                EnemyIntentKind kind = sequence[intentIndex % sequence.Length];
                if (kind == EnemyIntentKind.Attack && IsCharging && chargeInterrupted) return EnemyIntentKind.Recover;
                return kind;
            }
        }

        private int OverrideAmount
        {
            get
            {
                switch (overriddenIntent)
                {
                    // A wheel replacement attack is always ordinary, including a striker's heavy slot.
                    case EnemyIntentKind.Attack:
                        return UsesPattern ? enemyDefinition.attackDamage + empowerment :
                            usesPressureBehavior ? pressureIntentAmount : intentDamage[intentIndex];
                    case EnemyIntentKind.Defend:
                    case EnemyIntentKind.Protect:
                        return usesPressureBehavior ? pressureIntentAmount : enemyDefinition.shieldValue;
                    case EnemyIntentKind.Empower: return enemyDefinition.supportBonus;
                    case EnemyIntentKind.Charge: return enemyDefinition.heavyDamage + empowerment;
                    default: return 0;
                }
            }
        }

        private int PatternAmount
        {
            get
            {
                switch (PatternKind)
                {
                    case EnemyIntentKind.Attack:
                        bool heavy = IsCharging || Archetype == EnemyArchetype.Striker && intentIndex % 3 == 1;
                        return (heavy ? enemyDefinition.heavyDamage : enemyDefinition.attackDamage) + empowerment;
                    case EnemyIntentKind.Protect:
                    case EnemyIntentKind.Defend: return enemyDefinition.shieldValue;
                    case EnemyIntentKind.Empower: return enemyDefinition.supportBonus;
                    case EnemyIntentKind.Charge: return enemyDefinition.heavyDamage + empowerment;
                    default: return 0;
                }
            }
        }

        public string DescribeIntent(int attackMultiplier = 1) => IntentDescription(Mathf.Max(1, attackMultiplier));

        public string PatternDescription
        {
            get
            {
                if (!IsEnemy) return string.Empty;
                if (UsesPressureBehavior) return "每次行动后重新决定普攻或自盾；当前数值见下一步。";
                var actions = new List<string>();
                if (!UsesPattern)
                {
                    foreach (int damage in intentDamage) actions.Add("普攻 " + damage);
                }
                else
                {
                    EnemyIntentKind[] sequence = PatternSequence;
                    for (int index = 0; index < sequence.Length; index++)
                    {
                        switch (sequence[index])
                        {
                            case EnemyIntentKind.Attack:
                                bool heavy = index > 0 && sequence[index - 1] == EnemyIntentKind.Charge ||
                                    Archetype == EnemyArchetype.Striker && index == 1;
                                actions.Add((heavy ? "重击 " : "普攻 ") +
                                    (heavy ? enemyDefinition.heavyDamage : enemyDefinition.attackDamage));
                                break;
                            case EnemyIntentKind.Charge: actions.Add("蓄力"); break;
                            case EnemyIntentKind.Defend: actions.Add("自身护盾 +" + enemyDefinition.shieldValue); break;
                            case EnemyIntentKind.Protect: actions.Add("保护 +" + enemyDefinition.shieldValue); break;
                            case EnemyIntentKind.Empower: actions.Add("鼓舞 +" + enemyDefinition.supportBonus); break;
                            default: actions.Add("恢复"); break;
                        }
                    }
                }
                return "基础循环：" + string.Join(" → ", actions) + "。\n鼓舞加值和暗语倍伤已计入下一步；恢复不攻击。";
            }
        }

        private string IntentDescription(int attackMultiplier = 1)
        {
            string phase = phaseTwo ? "阶段二 · " : phaseTwoPending ? "当前意图结算后进入阶段二 · " :
                enemyDefinition != null && enemyDefinition.phasedBoss ? "生命≤50%后转阶段（当前意图先结算） · " : string.Empty;
            switch (NextIntentKind)
            {
                case EnemyIntentKind.Attack:
                    int effectiveDamage = (int)Math.Min(int.MaxValue, (long)NextIntentAmount * attackMultiplier);
                    bool heavy = UsesPattern && !hasIntentOverride &&
                        (IsCharging || Archetype == EnemyArchetype.Striker && intentIndex % 3 == 1);
                    var modifiers = new List<string>();
                    if (empowerment > 0) modifiers.Add("鼓舞 +" + empowerment);
                    if (attackMultiplier > 1) modifiers.Add("暗语 ×" + attackMultiplier);
                    return phase + (heavy ? "重击前排 " : "普攻前排 ") + effectiveDamage +
                        (modifiers.Count > 0 ? "（" + string.Join("，", modifiers) + "）" : "") +
                        (IsCharging ? $" · 打断 {chargeDamage}/{BreakThreshold}" : "");
                case EnemyIntentKind.Defend: return phase + $"自身护盾 +{NextIntentAmount}";
                case EnemyIntentKind.Protect: return phase + $"保护最低血量同伴 · 护盾 +{NextIntentAmount}";
                case EnemyIntentKind.Empower: return phase + $"鼓舞最高攻击同伴（无同伴则自身）· 攻击 +{NextIntentAmount}（2次行动）";
                case EnemyIntentKind.Charge: return phase + $"蓄力 · 下次重击 {NextIntentAmount} · 生命伤害 {BreakThreshold} 可打断";
                default: return phase + (chargeInterrupted ? "已被打断 · 恢复" : "恢复 · 反击窗口");
            }
        }

        private void RollEnemyIntent()
        {
            uint total = behaviorPreference == EnemyBehaviorPreference.Balanced ? 2u : 3u;
            uint threshold = unchecked(0u - total) % total;
            uint sample;
            do
            {
                uint value = enemyIntentState;
                value ^= value << 13;
                value ^= value >> 17;
                value ^= value << 5;
                enemyIntentState = value;
                sample = value;
            }
            while (sample < threshold);
            uint attackWeight = behaviorPreference == EnemyBehaviorPreference.Attack ? 2u : 1u;
            nextIntentKind = sample % total < attackWeight ? EnemyIntentKind.Attack : EnemyIntentKind.Defend;
        }

        private void AddStartingEquipment(EquipmentDefinition equipment)
        {
            if (equipment == null) throw new ArgumentException($"{Name} 的初始装备包含空引用。");
            var item = new EquipmentInstance(equipment);
            foreach (InventoryGridState grid in equipmentGrids)
            {
                if (grid.AllowedKind != equipment.kind) continue;
                if (grid.TryFindSpace(item, false, out int x, out int y) &&
                    grid.TryAdd(item, x, y, false, out _)) return;
            }
            throw new ArgumentException($"{Name} 的初始装备“{equipment.displayName}”无法放入对应装备区。");
        }

        private int GetStandbyDamage()
        {
            int total = 0;
            foreach (BattleEffectStep step in BattleActionResolver.BuildPlan(this, BattleActionKind.Standby).Steps)
                if (step.Kind == EffectKind.Damage) total += step.Value;
            return total;
        }

        private static int SumDamage(EffectDefinition[] effects, int attack)
        {
            int result = 0;
            if (effects != null)
                foreach (EffectDefinition effect in effects)
                    if (effect != null && effect.kind == EffectKind.Damage)
                        result += Mathf.Max(0, Mathf.FloorToInt(attack * effect.scaling) + effect.amount);
            return result;
        }

        private static FormDefinition CopyForm(FormDefinition source)
        {
            if (source == null) throw new ArgumentException("角色的三种形态必须全部配置。");
            return new FormDefinition
            {
                name = source.name, professionId = source.professionId, initialAttack = source.initialAttack,
                initialDefense = source.initialDefense, initialSupport = source.initialSupport,
                defenseMultiplier = source.defenseMultiplier, supportMultiplier = source.supportMultiplier,
                attackMultiplier = source.attackMultiplier, healthMultiplier = source.healthMultiplier,
                armorMultiplier = source.armorMultiplier, standby = CopyEffects(source.standby),
                rotation = CopyEffects(source.rotation), flip = CopyEffects(source.flip)
            };
        }

        private static EffectDefinition[] CopyEffects(EffectDefinition[] source)
        {
            if (source == null) return Array.Empty<EffectDefinition>();
            var result = new EffectDefinition[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                EffectDefinition effect = source[i];
                result[i] = new EffectDefinition
                {
                    kind = effect.kind, target = effect.target, amount = effect.amount, scaling = effect.scaling
                };
            }
            return result;
        }

        private static EquipmentSlotDefinition[] CopyEquipmentSlots(EquipmentSlotDefinition[] source)
        {
            if (source == null) return Array.Empty<EquipmentSlotDefinition>();
            var result = new EquipmentSlotDefinition[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                EquipmentSlotDefinition slot = source[i];
                if (slot == null) continue;
                result[i] = new EquipmentSlotDefinition
                {
                    kind = slot.kind, width = slot.width, height = slot.height, count = slot.count
                };
            }
            return result;
        }

        private static BuffDefinition[] CopyBuffs(BuffDefinition[] source)
        {
            if (source == null) return Array.Empty<BuffDefinition>();
            var result = new BuffDefinition[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                BuffDefinition buff = source[i];
                if (buff == null) continue;
                result[i] = new BuffDefinition
                {
                    id = buff.id, stat = buff.stat, baseValueDelta = buff.baseValueDelta,
                    multiplierDelta = buff.multiplierDelta, additionalValue = buff.additionalValue,
                    independentMultiplier = buff.independentMultiplier
                };
            }
            return result;
        }
    }
}
