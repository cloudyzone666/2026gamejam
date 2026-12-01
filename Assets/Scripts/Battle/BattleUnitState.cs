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
        public SkillDefinition EquippedSkill { get; private set; }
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
        public EnemyIntentKind NextIntentKind => UsesPressureBehavior ? nextIntentKind : EnemyIntentKind.Attack;
        public int NextIntentAmount => !IsEnemy ? 0 : usesPressureBehavior ? pressureIntentAmount : intentDamage[intentIndex];
        public int NextIntentDamage => NextIntentKind == EnemyIntentKind.Attack ? NextIntentAmount : 0;
        public string NextIntentDescription => NextIntentKind == EnemyIntentKind.Attack
            ? $"攻击 {NextIntentAmount}" : $"防御 · 自身护盾 +{NextIntentAmount}";
        public IReadOnlyList<EquipmentSlotDefinition> EquipmentSlots { get; }
        public IReadOnlyList<BuffDefinition> Buffs { get; }
        public IReadOnlyList<InventoryGridState> EquipmentGrids => equipmentGrids;

        public BattleUnitState(AllyDefinition source, bool includeStartingEquipment = true, string instanceId = null)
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
            CurrentArmor = MaxArmor;
        }

        public BattleUnitState(EnemyDefinition source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (!source.TryValidate(out string error)) throw new ArgumentException(error, nameof(source));
            Name = source.name;
            InstanceId = Guid.NewGuid().ToString("N");
            Portrait = source.portrait;
            IsEnemy = true;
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

        internal void ApplyDamage(int damage)
        {
            if (!IsAlive || damage <= 0) return;
            int absorbed = Mathf.Min(CurrentArmor, damage);
            CurrentArmor -= absorbed;
            CurrentHealth = Mathf.Max(0, CurrentHealth - (damage - absorbed));
        }

        internal void UseStandby() => HasUsedStandby = true;
        internal void ResetStandby() => ResetTurn();

        internal void ResetTurn()
        {
            HasUsedStandby = false;
            HasChangedFormThisTurn = false;
        }

        internal void Rotate()
        {
            IsRotated = !IsRotated;
            HasChangedFormThisTurn = true;
            RecalculateStats();
        }

        internal void Flip()
        {
            IsBack = !IsBack;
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
            CurrentArmor = UsesPressureBehavior
                ? (int)Math.Min(int.MaxValue, (long)CurrentArmor + amount)
                : Mathf.Min(MaxArmor, CurrentArmor + amount);
        }

        public void ClearTemporaryEnemyArmor()
        {
            if (UsesPressureBehavior) CurrentArmor = 0;
        }

        public void ReviveAfterBattle()
        {
            if (!IsEnemy && !IsAlive) CurrentHealth = 1;
        }

        public EquipmentEndDefinition GetEquipmentEnd(EquipmentInstance item)
        {
            if (item == null) return null;
            return IsRotated ? item.Definition.bottom : item.Definition.top;
        }

        public void RecalculateStats()
        {
            if (IsEnemy) return;
            int healthBonus = 0;
            int armorBonus = 0;
            foreach (EquipmentInstance item in GetEquippedItems())
            {
                EquipmentEndDefinition end = GetEquipmentEnd(item);
                if (end == null) continue;
                healthBonus += end.health;
                armorBonus += end.armor;
            }
            Attack = GetAttack(CurrentForm);
            Defense = Mathf.Max(0, Mathf.FloorToInt(CurrentForm.initialDefense * CurrentForm.defenseMultiplier));
            Support = Mathf.Max(0, Mathf.FloorToInt(CurrentForm.initialSupport * CurrentForm.supportMultiplier));
            MaxHealth = Mathf.Max(1, Mathf.FloorToInt((baseHealth + healthBonus) * CurrentForm.healthMultiplier));
            MaxArmor = Mathf.Max(0, Mathf.FloorToInt((baseArmor + armorBonus) * CurrentForm.armorMultiplier));
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
            CurrentArmor = Mathf.Min(CurrentArmor, MaxArmor);
        }

        internal int GetAttack(FormDefinition form)
        {
            return GetAttack(form, IsRotated);
        }

        internal int GetAttack(FormDefinition form, bool rotated)
        {
            int bonus = 0;
            foreach (EquipmentInstance item in GetEquippedItems())
            {
                EquipmentEndDefinition end = rotated ? item.Definition.bottom : item.Definition.top;
                if (end != null) bonus += end.attack;
            }
            return Mathf.Max(1, Mathf.FloorToInt((form.initialAttack + bonus) * form.attackMultiplier));
        }

        public bool CanEquipSkill(SkillDefinition skill, out string error)
        {
            if (IsEnemy || !IsAlive) { error = "只能给存活的我方角色装配技能。"; return false; }
            if (skill == null) { error = "技能不存在。"; return false; }
            if (!skill.TryValidate(out error)) return false;
            if (!string.IsNullOrEmpty(skill.requiredProfession) &&
                skill.requiredProfession != FrontTop.professionId && skill.requiredProfession != FrontBottom.professionId)
            {
                error = $"{Name} 的正面职业不符合 {skill.displayName} 的装配要求。";
                return false;
            }
            error = string.Empty;
            return true;
        }

        public bool TryEquipSkill(SkillDefinition skill, out string error)
        {
            if (!CanEquipSkill(skill, out error)) return false;
            EquippedSkill = skill;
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
                if (!string.IsNullOrEmpty(skill.requiredProfession) &&
                    skill.requiredProfession != FrontTop.professionId && skill.requiredProfession != FrontBottom.professionId)
                    throw new ArgumentException("存档技能不符合正面职业要求。");
            }
            IsBack = isBack;
            IsRotated = isRotated;
            EquippedSkill = skill;
            RecalculateStats();
            CurrentHealth = Mathf.Clamp(health, 0, MaxHealth);
            CurrentArmor = Mathf.Clamp(armor, 0, MaxArmor);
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
            if (usesPressureBehavior)
            {
                RollEnemyIntent();
                return;
            }
            intentIndex = (intentIndex + 1) % intentDamage.Length;
            Attack = NextIntentDamage;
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
            if (IsBack) return 0;
            int total = SumDamage(CurrentForm.standby, Attack);
            foreach (EquipmentInstance item in GetEquippedItems())
            {
                EquipmentEndDefinition end = GetEquipmentEnd(item);
                if (end != null) total += SumDamage(end.standby, Attack);
            }
            if (EquippedSkill != null)
                foreach (SkillTriggerDefinition trigger in EquippedSkill.triggers)
                {
                    if (trigger.action != BattleActionKind.Standby) continue;
                    foreach (int index in trigger.effectIndices)
                    {
                        SkillEffectDefinition effect = EquippedSkill.effects[index];
                        if (effect.kind == EffectKind.Damage)
                            total += Mathf.Max(0, Mathf.FloorToInt(Attack * effect.scaling)) * (1 + effect.additionalRepeats);
                    }
                }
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
