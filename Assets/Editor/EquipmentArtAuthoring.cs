using System;
using System.Collections.Generic;
using System.IO;
using CardCards.Battle;
using CardCards.Run;
using UnityEditor;
using UnityEngine;

namespace CardCards.EditorTools
{
    /// <summary>Imports equipment art and derives the five rarity pools from unchanged common equipment.</summary>
    public static class EquipmentArtAuthoring
    {
        private const string ArtRoot = "Assets/Art/Equipment/";
        private const string EquipmentRoot = "Assets/Data/Run/Equipment/";
        private static readonly string[] BaseNames = { "Charm", "Dagger", "IronSword", "LeatherArmor", "ScaleArmor", "WarMark" };
        private static readonly float[] Multipliers = { 1f, 1.5f, 2f, 2.75f, 3.5f };

        [MenuItem("Card Cards/Authoring/Apply Equipment Art")]
        public static void Apply() => ApplyRarities();

        public static void ApplyRarities()
        {
            AssetDatabase.Refresh();
            RunChapterDefinition chapter = AssetDatabase.LoadAssetAtPath<RunChapterDefinition>(RunAuthoring.ChapterPath);
            if (chapter == null) throw new InvalidOperationException("The existing run chapter is required before equipment rarity authoring.");

            var originals = new EquipmentDefinition[BaseNames.Length];
            var commons = new EquipmentDefinition[BaseNames.Length];
            var commonIds = new HashSet<string>();
            var artNames = new List<string> { "Sword", "Breastplate", "Ring", "Helmet" };
            for (int i = 0; i < BaseNames.Length; i++)
            {
                string name = BaseNames[i];
                originals[i] = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>("Assets/Data/Equipment/" + name + ".asset");
                commons[i] = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(EquipmentRoot + name + ".asset");
                if (originals[i] == null || commons[i] == null)
                    throw new InvalidOperationException("Both original and run common equipment are required: " + name);
                if (!commons[i].TryValidate(out string error)) throw new InvalidOperationException(name + ": " + error);
                if (string.IsNullOrWhiteSpace(commons[i].contentId) || !commonIds.Add(commons[i].contentId))
                    throw new InvalidOperationException("Common equipment IDs must be nonempty and unique: " + name);
                for (int tier = 1; tier <= Multipliers.Length; tier++)
                    artNames.Add("Variants/" + name + "_R" + tier);
            }
            foreach (string artName in artNames)
                if (!File.Exists(ArtRoot + artName + ".png"))
                    throw new InvalidOperationException("Equipment artwork is missing: " + ArtRoot + artName + ".png");

            var sprites = new Dictionary<string, Sprite>();
            foreach (string artName in artNames) sprites.Add(artName, ImportSprite(artName));
            EnsureFolder(EquipmentRoot.TrimEnd('/') + "/Upgrades");

            var rewards = new List<EquipmentDefinition>();
            for (int i = 0; i < BaseNames.Length; i++)
            {
                string name = BaseNames[i];
                EquipmentDefinition common = commons[i];
                foreach (EquipmentDefinition definition in new[] { originals[i], common })
                {
                    definition.rarity = EquipmentRarity.Common;
                    definition.icon = sprites["Variants/" + name + "_R1"];
                    EditorUtility.SetDirty(definition);
                }
                rewards.Add(common);
                for (int tier = 2; tier <= Multipliers.Length; tier++)
                {
                    // Always derive from the common definition, so repeated authoring never compounds stats.
                    EquipmentDefinition upgrade = UnityEngine.Object.Instantiate(common);
                    upgrade.name = name + "_R" + tier;
                    upgrade.contentId = common.contentId + "_r" + tier;
                    upgrade.rarity = (EquipmentRarity)(tier - 1);
                    upgrade.icon = sprites["Variants/" + upgrade.name];
                    ScaleEnd(upgrade.top, Multipliers[tier - 1]);
                    ScaleEnd(upgrade.bottom, Multipliers[tier - 1]);
                    rewards.Add(Store(upgrade, EquipmentRoot + "Upgrades/" + upgrade.name + ".asset"));
                }
            }
            rewards.Sort((a, b) => a.rarity != b.rarity
                ? a.rarity.CompareTo(b.rarity) : string.CompareOrdinal(a.contentId, b.contentId));
            chapter.rewardEquipment = rewards.ToArray();
            EditorUtility.SetDirty(chapter);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/EquipmentRarity-Authoring.json", JsonUtility.ToJson(new ImportReport
            {
                completedUtc = DateTime.UtcNow.ToString("o"),
                importedSprites = artNames.ToArray(),
                equipmentBound = originals.Length + rewards.Count,
                rewardEquipmentCount = rewards.Count,
                upgradedEquipmentCount = rewards.Count - commons.Length,
                rarityMultipliers = (float[])Multipliers.Clone(),
                helmetIsSpare = true,
                coinImported = false
            }, true));
            Debug.Log("Equipment rarity authoring saved: 30 reward definitions across five tiers; common stats and IDs retained. Helmet is spare; coin omitted.");
        }

        private static void ScaleEnd(EquipmentEndDefinition end, float multiplier)
        {
            end.attack = Scale(end.attack, multiplier);
            end.health = Scale(end.health, multiplier);
            end.armor = Scale(end.armor, multiplier);
            ScaleEffects(end.standby, multiplier);
            ScaleEffects(end.rotation, multiplier);
        }

        private static int Scale(int value, float multiplier) => value == 0 ? 0 : Mathf.CeilToInt(value * multiplier);

        private static void ScaleEffects(EffectDefinition[] effects, float multiplier)
        {
            if (effects == null) return;
            foreach (EffectDefinition effect in effects)
                if (effect != null) effect.amount = Scale(effect.amount, multiplier);
        }

        private static EquipmentDefinition Store(EquipmentDefinition temporary, string path)
        {
            EquipmentDefinition asset = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(path);
            if (asset == null) { AssetDatabase.CreateAsset(temporary, path); return temporary; }
            EditorUtility.CopySerialized(temporary, asset);
            UnityEngine.Object.DestroyImmediate(temporary);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int separator = path.LastIndexOf('/');
            string parent = path.Substring(0, separator);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(separator + 1));
        }

        private static Sprite ImportSprite(string name)
        {
            string path = ArtRoot + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Equipment artwork is missing: " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.spritePixelsPerUnit = 100f;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException("Artwork did not import as Sprite: " + path);
            return sprite;
        }

        [Serializable]
        private sealed class ImportReport
        {
            public string completedUtc;
            public string[] importedSprites;
            public int equipmentBound;
            public int rewardEquipmentCount;
            public int upgradedEquipmentCount;
            public float[] rarityMultipliers;
            public bool helmetIsSpare;
            public bool coinImported;
        }
    }
}
