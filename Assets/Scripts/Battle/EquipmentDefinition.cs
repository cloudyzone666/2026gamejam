using System;
using System.Text;
using UnityEngine;

namespace CardCards.Battle
{
    public enum EquipmentRarity { Common, Uncommon, Rare, Epic, Legendary }

    // Authored data is shared. Each equipped or stored copy has its own EquipmentInstance.
    [CreateAssetMenu(fileName = "Equipment", menuName = "Card Cards/Equipment Definition")]
    public sealed class EquipmentDefinition : ScriptableObject
    {
        public string contentId;
        public string displayName = "新装备";
        public Sprite icon;
        public EquipmentRarity rarity;
        public EquipmentSlotKind kind;
        // Retained for older assets; every runtime item occupies exactly one cell.
        [HideInInspector] public int width = 1;
        [HideInInspector] public int height = 1;
        [HideInInspector] public bool canRotate;
        public int attack;
        public int health;
        public int armor;
        public int support;

        public string RarityName => EquipmentRarityStyle.Name(rarity);
        public Color RarityColor => EquipmentRarityStyle.Color(rarity);
        public string StatBonusDescription
        {
            get
            {
                var text = new StringBuilder();
                AppendStat(text, "攻击力", attack);
                AppendStat(text, "生命", health);
                AppendStat(text, "护盾力", armor);
                AppendStat(text, "回血力", support);
                return text.ToString();
            }
        }
        public string BonusDescription
        {
            get
            {
                string stats = StatBonusDescription;
                return "稀有度：" + RarityName + (stats.Length == 0 ? string.Empty : "\n" + stats);
            }
        }

        public bool TryValidate(out string error)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                error = "装备名称不能为空。";
                return false;
            }
            if (!Enum.IsDefined(typeof(EquipmentSlotKind), kind) || !Enum.IsDefined(typeof(EquipmentRarity), rarity))
            {
                error = $"{displayName} 的装备部位或稀有度无效。";
                return false;
            }
            error = string.Empty;
            return true;
        }

        private static void AppendStat(StringBuilder text, string name, int value)
        {
            if (value == 0) return;
            if (text.Length > 0) text.AppendLine();
            text.Append(name).Append(' ');
            if (value > 0) text.Append('+');
            text.Append(value);
        }
    }

    public static class EquipmentRarityStyle
    {
        public static string Name(EquipmentRarity rarity)
        {
            switch (rarity)
            {
                case EquipmentRarity.Uncommon: return "精良";
                case EquipmentRarity.Rare: return "稀有";
                case EquipmentRarity.Epic: return "史诗";
                case EquipmentRarity.Legendary: return "传说";
                default: return "普通";
            }
        }

        public static Color Color(EquipmentRarity rarity)
        {
            switch (rarity)
            {
                case EquipmentRarity.Uncommon: return new Color32(98, 201, 107, 255);
                case EquipmentRarity.Rare: return new Color32(80, 158, 232, 255);
                case EquipmentRarity.Epic: return new Color32(185, 120, 232, 255);
                case EquipmentRarity.Legendary: return new Color32(245, 172, 72, 255);
                default: return new Color32(216, 216, 216, 255);
            }
        }
    }

    // Inventory items always use one cell. Character form and legacy saved item rotation
    // never change their footprint or fixed stat bonuses.
    public sealed class EquipmentInstance
    {
        public string Id { get; }
        public EquipmentDefinition Definition { get; }
        public bool Rotated => false;
        public int Width => 1;
        public int Height => 1;
        public InventoryGridState Grid { get; private set; }
        public int X { get; private set; } = -1;
        public int Y { get; private set; } = -1;

        public EquipmentInstance(EquipmentDefinition definition, string restoredId = null)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            Definition = definition;
            Id = string.IsNullOrWhiteSpace(restoredId) ? Guid.NewGuid().ToString("N") : restoredId;
        }

        internal void CommitPlacement(InventoryGridState grid, int x, int y, bool rotated)
        {
            Grid = grid;
            X = x;
            Y = y;
        }
    }
}
