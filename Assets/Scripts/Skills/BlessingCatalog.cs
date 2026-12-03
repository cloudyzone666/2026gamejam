using System;
using UnityEngine;

namespace CardCards.Battle
{
    // Shared source for runtime-independent authoring. No resource lookup or hidden generated content.
    public static class BlessingCatalog
    {
        public static SkillDefinition[] CreateAll()
        {
            return new[]
            {
                Make("blessing_sharp", "锐意", "对单体造成50%攻击力伤害。", BattleActionKind.Standby, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 0.5f, amount = 0 }),
                Make("blessing_shelter", "安守", "为一名队友提供50%护盾力＋2护盾。", BattleActionKind.Standby, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllySingle, scaling = 0.5f, amount = 2 }),
                Make("blessing_soothe", "抚慰", "为一名队友恢复100%回血力生命；每场最多治疗两次。", BattleActionKind.Standby, (SkillRarity)1, new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle, scaling = 1f, amount = 0 }),
                Make("blessing_opening", "留隙", "对单体造成50%攻击力伤害，随后施加破绽。", BattleActionKind.Standby, (SkillRarity)2, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 0.5f, amount = 0, applyVulnerable = true }),
                Make("blessing_watch", "守望", "全体队友获得50%护盾力护盾。", BattleActionKind.Standby, (SkillRarity)3, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllyAll, scaling = 0.5f, amount = 0 }),
                Make("blessing_resolve", "决心", "对单体造成100%攻击力伤害；行动开始时目标有破绽则自身获得100%护盾力护盾。", BattleActionKind.Standby, (SkillRarity)4, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1f, amount = 0 }, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self, scaling = 1f, amount = 0, requiresVulnerable = true }),
                Make("blessing_pursuit", "追击", "对单体造成50%攻击力＋2伤害。", BattleActionKind.Rotate, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 0.5f, amount = 2 }),
                Make("blessing_cover", "接防", "为一名队友提供100%护盾力护盾。", BattleActionKind.Rotate, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllySingle, scaling = 1f, amount = 0 }),
                Make("blessing_renewal", "回春", "为一名队友恢复100%回血力生命，自身获得50%护盾力护盾；每场最多治疗两次。", BattleActionKind.Rotate, (SkillRarity)1, new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle, scaling = 1f, amount = 0 }, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self, scaling = 0.5f, amount = 0 }),
                Make("blessing_sweep", "扫荡", "对射程内全体敌人造成50%攻击力伤害。", BattleActionKind.Rotate, (SkillRarity)2, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemyAll, scaling = 0.5f, amount = 0 }),
                Make("blessing_clash", "交锋", "对单体造成100%攻击力伤害，随后施加破绽。", BattleActionKind.Rotate, (SkillRarity)3, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1f, amount = 0, applyVulnerable = true }),
                Make("blessing_bastion", "壁垒", "自身获得150%护盾力护盾，其他队友获得50%护盾力护盾。", BattleActionKind.Rotate, (SkillRarity)4, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self, scaling = 1.5f, amount = 0 }, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllyAll, scaling = 0.5f, amount = 0, excludeSelf = true }),
                Make("blessing_mirror_blade", "镜刃", "对单体造成150%攻击力伤害。", BattleActionKind.Flip, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1.5f, amount = 0 }),
                Make("blessing_mirror_shield", "镜盾", "为一名队友提供150%护盾力护盾。", BattleActionKind.Flip, (SkillRarity)0, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllySingle, scaling = 1.5f, amount = 0 }),
                Make("blessing_mirror_heal", "镜愈", "为一名队友恢复150%回血力生命；每场最多治疗两次。", BattleActionKind.Flip, (SkillRarity)1, new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle, scaling = 1.5f, amount = 0 }),
                Make("blessing_execution", "断决", "对单体造成100%攻击力伤害；目标生命不高于两倍攻击力时追加100%攻击力伤害。", BattleActionKind.Flip, (SkillRarity)2, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1f, amount = 0, executeBonus = true }),
                Make("blessing_echo", "回响", "对射程内全体敌人造成100%攻击力伤害。", BattleActionKind.Flip, (SkillRarity)3, new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemyAll, scaling = 1f, amount = 0 }),
                Make("blessing_dawn", "晨光", "全体队友恢复100%回血力生命并获得50%护盾力护盾；每场最多治疗两次。", BattleActionKind.Flip, (SkillRarity)4, new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllyAll, scaling = 1f, amount = 0 }, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllyAll, scaling = 0.5f, amount = 0 }),
                Make("blessing_mirror_reflection", "镜反", "自身获得150%护盾力护盾和一次镜反：下次敌人攻击被护盾吸收时，向攻击者返还吸收量的伤害，最多12；下次我方回合开始时到期。", BattleActionKind.Flip, (SkillRarity)4, new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self, scaling = 1.5f, amount = 0, grantMirrorReflection = true, reflectionLimit = 12 }),
            };
        }

        private static SkillDefinition Make(string id, string name, string description, BattleActionKind action, SkillRarity rarity, params SkillEffectDefinition[] effects)
        {
            var value = ScriptableObject.CreateInstance<SkillDefinition>();
            value.name = value.contentId = id; value.displayName = name; value.description = description;
            value.requiredProfession = string.Empty; value.rarity = rarity; value.effects = effects;
            var indices = new int[effects.Length];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            value.triggers = new[] { new SkillTriggerDefinition { action = action, effectIndices = indices } };
            return value;
        }
    }
    public static class EquipmentBalance
    {
        public static void Apply(EquipmentDefinition item, string baseName, int tier)
        {
            if (tier < 1 || tier > 5) throw new ArgumentOutOfRangeException(nameof(tier));
            item.attack = item.health = item.armor = item.support = 0;
            switch (baseName)
            {
                case "IronSword": item.attack = tier + 1; break;
                case "Dagger": item.attack = tier; item.health = 2; break;
                case "LeatherArmor": item.health = 2 + tier * 2; item.armor = 1; break;
                case "ScaleArmor": item.armor = tier + 1; item.health = 2; break;
                case "Charm": item.support = tier; item.health = 2; break;
                case "WarMark":
                    item.attack = new[] { 1, 1, 2, 2, 3 }[tier - 1];
                    item.armor = new[] { 1, 2, 2, 3, 3 }[tier - 1]; break;
                default: throw new ArgumentException("Unknown equipment template: " + baseName);
            }
        }
    }
}
