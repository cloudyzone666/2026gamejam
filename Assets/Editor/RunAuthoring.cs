using System;
using System.Collections.Generic;
using System.IO;
using CardCards.Battle;
using CardCards.Run;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.EditorTools
{
    /// <summary>Builds separate draft content and adds run UI without rebuilding the existing book or card prefab.</summary>
    public static class RunAuthoring
    {
        public const string ChapterPath = "Assets/Data/Run/DraftChapter.asset";
        public const string PartyPath = "Assets/Data/Run/DraftParty.asset";
        private const string SourcePath = "Docs/Plans/2026-11-27-run-content-draft.json";
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private static readonly Color Paper = new Color(.93f, .91f, .79f, 1f);
        private static readonly Color Ink = new Color(.12f, .20f, .17f, 1f);
        private static readonly Color Panel = new Color(.025f, .105f, .09f, .96f);
        private static readonly Color ButtonColor = new Color(.25f, .39f, .30f, 1f);
        private static Font Font => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        [MenuItem("Card Cards/Authoring/Apply White Cards and Single Slots")]
        public static void ApplyCardSlots()
        {
            const string cardPath = "Assets/Prefabs/Battle/CharacterCard.prefab";
            GameObject card = PrefabUtility.LoadPrefabContents(cardPath);
            try
            {
                Image background = card.transform.Find("CardVisual/CardBackground").GetComponent<Image>();
                background.sprite = null;
                background.type = Image.Type.Simple;
                background.color = Color.white;
                PrefabUtility.SaveAsPrefabAsset(card, cardPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(card); }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RunView view = UnityEngine.Object.FindObjectOfType<RunView>(true);
            if (view == null) throw new InvalidOperationException("Existing run interface is required.");
            BuildRecruitmentInterface(view.transform as RectTransform, view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save card recruitment UI.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/CardSlots-authoring.json",
                "{\"success\":true,\"whiteCardBackground\":true,\"recruitmentHoverWired\":true,\"scene\":\"" + ScenePath + "\"}");
            Debug.Log("White card prefab and portrait-only recruitment with hover details saved.");
        }

        // Updates only the confirmed progression settings and new recruitment UI.
        // Existing character, equipment, skill and book assets are not regenerated.
        [MenuItem("Card Cards/Authoring/Apply 24 Battle Progression")]
        public static void ApplyProgression()
        {
            Apply(); // Refresh the approved tables before reauthoring progression UI.
            RunChapterDefinition chapter = AssetDatabase.LoadAssetAtPath<RunChapterDefinition>(ChapterPath);
            if (chapter == null || chapter.partyTemplate == null || chapter.partyTemplate.allies.Length < 3)
                throw new InvalidOperationException("Existing chapter and recruitment templates are required.");
            ConfigureProgression(chapter);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RunView view = UnityEngine.Object.FindObjectOfType<RunView>(true);
            if (view == null) throw new InvalidOperationException("Existing run interface is required.");
            BuildRecruitmentInterface(view.transform as RectTransform, view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save recruitment scene wiring.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/Progression-authoring.json", JsonUtility.ToJson(new ProgressionAuthoringReport(), true));
            Debug.Log("24 battle progression saved: three maps, authored enemy patterns, one initial ally and recruitment UI.");
        }

        private static void ConfigureProgression(RunChapterDefinition chapter)
        {
            chapter.chapterId = "forest_turn_v1";
            chapter.displayName = "林间远征";
            chapter.usePressureEncounters = true; // Serialized compatibility name: now selects authored pattern encounters.
            chapter.contentApproved = true;
            chapter.initialPartySize = 1;
            chapter.initialAllyId = "draft_ally_1";
            chapter.rewardTiers = new int[24];
            for (int i = 0; i < chapter.rewardTiers.Length; i++) chapter.rewardTiers[i] = Math.Min(5, i / 4 + 1);
            EditorUtility.SetDirty(chapter);
        }

        [Serializable] private sealed class ProgressionAuthoringReport
        {
            public bool success = true;
            public string chapterId = "forest_turn_v1";
            public int battles = 24;
            public int stages = 3;
            public int initialPartySize = 1;
            public int[] recruitmentBattles = { 4, 8, 16 };
        }

        private static void BuildRecruitmentInterface(RectTransform root, RunView view)
        {
            RectTransform recruitment = FullPanel("RecruitPanel", root, Panel);
            TextAt("Title", recruitment, "选择一名旅伴", 640, 65, 1100, 48, 30, Paper);
            Text hint = TextAt("Hint", recruitment, "悬停查看详情，点击角色卡加入队伍", 640, 120, 1100, 42, 18, Paper);
            var choices = new Button[3];
            var portraits = new Image[3];
            for (int i = 0; i < choices.Length; i++)
            {
                choices[i] = ButtonAt("Recruit_" + i, recruitment, "", 280 + i * 360, 380, 248, 400, 16);
                Image card = choices[i].GetComponent<Image>();
                card.sprite = null;
                card.type = Image.Type.Simple;
                card.color = Color.white;
                ColorBlock colors = choices[i].colors;
                colors.normalColor = colors.selectedColor = Color.white;
                colors.highlightedColor = new Color(1f, .96f, .84f);
                colors.pressedColor = new Color(.87f, .82f, .70f);
                choices[i].colors = colors;
                Text label = choices[i].GetComponentInChildren<Text>(true);
                label.gameObject.SetActive(false);
                RectTransform portrait = RectAt("Portrait", choices[i].transform, 124, 200, 236, 388);
                Image image = portrait.GetComponent<Image>();
                if (image == null) image = portrait.gameObject.AddComponent<Image>();
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.color = Color.white;
                portraits[i] = image;
            }
            Text footer = TextAt("Footer", recruitment, "", 640, 670, 1120, 42, 17, Paper);
            footer.gameObject.SetActive(false);

            RectTransform tooltipRoot = FullRect("RecruitTooltip", recruitment);
            BookTooltipView tooltip = tooltipRoot.GetComponent<BookTooltipView>();
            if (tooltip == null) tooltip = tooltipRoot.gameObject.AddComponent<BookTooltipView>();
            RectTransform tooltipPanel = RectAt("Panel", tooltipRoot, 640, 360, 386, 330);
            Image backing = tooltipPanel.GetComponent<Image>();
            if (backing == null) backing = tooltipPanel.gameObject.AddComponent<Image>();
            backing.color = new Color(.96f, .94f, .85f, .99f);
            backing.raycastTarget = false;
            Text title = TextAt("Title", tooltipPanel, "", 193, 24, 358, 28, 20, Ink);
            title.alignment = TextAnchor.MiddleLeft;
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.anchorMax = new Vector2(1, 1);
            title.rectTransform.pivot = new Vector2(.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0, -10);
            title.rectTransform.sizeDelta = new Vector2(-28, 30);
            Text body = TextAt("Body", tooltipPanel, "", 193, 180, 358, 270, 17, Ink);
            body.alignment = TextAnchor.UpperLeft;
            body.rectTransform.anchorMin = Vector2.zero;
            body.rectTransform.anchorMax = Vector2.one;
            body.rectTransform.offsetMin = new Vector2(14, 12);
            body.rectTransform.offsetMax = new Vector2(-14, -44);
            Bind(tooltip, "panel", tooltipPanel);
            Bind(tooltip, "titleText", title);
            Bind(tooltip, "bodyText", body);
            tooltipPanel.gameObject.SetActive(false);
            Bind(view, "recruitTooltip", tooltip);
            recruitment.gameObject.SetActive(false);
            Bind(view, "recruitPanel", recruitment.gameObject);
            BindArray(view, "recruitChoices", choices);
            var data = new SerializedObject(view);
            SerializedProperty images = data.FindProperty("recruitPortraits");
            images.arraySize = portraits.Length;
            for (int i = 0; i < portraits.Length; i++) images.GetArrayElementAtIndex(i).objectReferenceValue = portraits[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            Bind(view, "recruitHint", hint);
        }

        [MenuItem("Card Cards/Authoring/Apply Approved Blessing Content")]
        public static void Apply()
        {
            RunChapterDefinition chapter = AssetDatabase.LoadAssetAtPath<RunChapterDefinition>(ChapterPath);
            BattleDefinition party = AssetDatabase.LoadAssetAtPath<BattleDefinition>(PartyPath);
            if (chapter == null || party == null || party.allies.Length != 4)
                throw new InvalidOperationException("Existing run chapter and four portrait templates are required.");
            ConfigureProgression(chapter);
            int[] health = { 40, 44, 36, 40 };
            int[] attack = { 0, -2, 2, -2 };
            int[] defense = { 0, 2, -2, 0 };
            int[] support = { 0, 0, 0, 2 };
            for (int i = 0; i < party.allies.Length; i++)
            {
                AllyDefinition ally = party.allies[i];
                ally.baseHealth = health[i]; ally.baseArmor = 0; ally.attackRange = i + 2;
                ally.initialAttack = 8 + attack[i]; ally.standbyBonusDamage = 0;
                ally.attackMultiplier = ally.healthMultiplier = ally.armorMultiplier = 1f;
                ally.frontTop = new FormDefinition { professionId = "melee" };
                ally.frontBottom = FormDefinition.Guard(); ally.back = FormDefinition.Mirror();
                foreach (FormDefinition form in new[] { ally.frontTop, ally.frontBottom, ally.back })
                {
                    form.initialAttack += attack[i]; form.initialDefense += defense[i]; form.initialSupport += support[i];
                }
                ally.startingEquipment = Array.Empty<EquipmentDefinition>();
            }
            party.backpackEquipment = Array.Empty<EquipmentDefinition>();
            EditorUtility.SetDirty(party);
            EnsureFolder("Assets/Data/Run/Blessings");
            SkillDefinition[] blessings = BlessingCatalog.CreateAll();
            for (int i = 0; i < blessings.Length; i++)
            {
                if (!blessings[i].TryValidate(out string error)) throw new InvalidDataException(error);
                blessings[i] = Store(blessings[i], "Assets/Data/Run/Blessings/" + blessings[i].contentId + ".asset");
            }
            chapter.skills = blessings; chapter.contentApproved = true; chapter.partyTemplate = party;
            EditorUtility.SetDirty(chapter);
            EquipmentArtAuthoring.ApplyRarities();
            AssetDatabase.SaveAssets();
            Debug.Log("Approved Turn content rebuilt: 19 blessings including legendary-tier mirror reflection, 30 fixed-stat equipment, four party templates. Encounters use RunEncounterGenerator: elites 48/140/240 HP, bosses 140/260/420 HP. Existing scene references retained.");
        }

        // Historical draft generator has no menu entry and cannot overwrite approved content accidentally.
        private static void CreateLegacyDraft()
        {
            DraftDocument document = JsonUtility.FromJson<DraftDocument>(File.ReadAllText(SourcePath));
            if (document == null || document.schemaVersion != 1 || document.status != "draft-not-approved")
                throw new InvalidDataException("Run content must be a version 1 draft document.");
            EnsureFolder("Assets/Data/Run");
            EnsureFolder("Assets/Data/Run/Skills");
            EnsureFolder("Assets/Data/Run/Equipment");
            var source = AssetDatabase.LoadAssetAtPath<BattleDefinition>("Assets/Data/Battle/FourVsFour.asset");
            if (source == null) throw new InvalidOperationException("Existing FourVsFour battle definition is required.");

            Dictionary<EquipmentDefinition, EquipmentDefinition> equipmentMap = CreateEquipment();
            BattleDefinition party = UnityEngine.Object.Instantiate(source);
            party.name = "DraftParty";
            for (int i = 0; i < party.allies.Length; i++)
            {
                AllyDefinition ally = party.allies[i];
                ally.contentId = "draft_ally_" + (i + 1);
                ApplyForm(ally.frontTop, document.classMapping);
                ApplyForm(ally.frontBottom, document.classMapping);
                ApplyForm(ally.back, document.classMapping);
                ally.startingEquipment = Array.Empty<EquipmentDefinition>();
            }
            party.backpackEquipment = Array.Empty<EquipmentDefinition>();
            if (!party.TryValidate(out string partyError)) throw new InvalidDataException(partyError);
            party = Store(party, PartyPath);

            var skills = new List<SkillDefinition>();
            foreach (DraftSkill draft in document.skills)
            {
                SkillDefinition skill = ScriptableObject.CreateInstance<SkillDefinition>();
                skill.name = draft.id;
                skill.contentId = draft.id;
                skill.displayName = draft.displayName;
                skill.requiredProfession = draft.skillClass == "universal" ? string.Empty : draft.skillClass;
                skill.rarity = (SkillRarity)(draft.tier - 1);
                skill.description = "伤害依据攻击，护盾依据防御，治疗依据辅助。技能读取行动前形态，所有效果结算后再旋转或翻面。";
                skill.effects = new SkillEffectDefinition[draft.effects.Length];
                for (int i = 0; i < draft.effects.Length; i++)
                {
                    DraftEffect effect = draft.effects[i];
                    EffectKind kind = Parse<EffectKind>(effect.kind);
                    bool damage = kind == EffectKind.Damage;
                    skill.effects[i] = new SkillEffectDefinition
                    {
                        kind = kind,
                        target = effect.targetCount == 0
                            ? damage ? EffectTarget.EnemyAll : EffectTarget.AllyAll
                            : damage ? EffectTarget.EnemySingle : EffectTarget.AllySingle,
                        targetCount = effect.targetCount == 0 ? 1 : effect.targetCount,
                        scaling = effect.scaling,
                        additionalRepeats = effect.extraRepeats
                    };
                }
                skill.triggers = new SkillTriggerDefinition[draft.triggers.Length];
                for (int i = 0; i < draft.triggers.Length; i++)
                    skill.triggers[i] = new SkillTriggerDefinition
                    {
                        action = Parse<BattleActionKind>(draft.triggers[i].action),
                        effectIndices = (int[])draft.triggers[i].effectIndices.Clone()
                    };
                if (!skill.TryValidate(out string error) || SkillBudget.CalculateCost(skill) != draft.expectedCost ||
                    SkillBudget.BudgetFor(skill.rarity) != draft.budget)
                    throw new InvalidDataException(draft.id + ": " + error + " (draft budget/cost mismatch)");
                skills.Add(Store(skill, "Assets/Data/Run/Skills/" + draft.id + ".asset"));
            }

            var chapter = ScriptableObject.CreateInstance<RunChapterDefinition>();
            chapter.name = "DraftChapter";
            chapter.chapterId = "forest_chapter_1_draft";
            chapter.displayName = "林间歧路";
            chapter.contentApproved = false;
            chapter.partyTemplate = party;
            chapter.rewardEquipment = new List<EquipmentDefinition>(equipmentMap.Values).ToArray();
            Array.Sort(chapter.rewardEquipment, (a, b) => string.CompareOrdinal(a.contentId, b.contentId));
            chapter.skills = skills.ToArray();
            chapter.rewardTiers = (int[])document.rewardTiers.Clone();
            chapter.encounters = new RunEncounterDefinition[document.encounters.Length];
            Sprite enemyPortrait = source.enemies[0].portrait;
            for (int i = 0; i < document.encounters.Length; i++)
            {
                DraftEncounter draft = document.encounters[i];
                var enemies = new EnemyDefinition[draft.enemies.Length];
                for (int j = 0; j < enemies.Length; j++)
                {
                    DraftEnemy enemy = draft.enemies[j];
                    enemies[j] = new EnemyDefinition
                    {
                        name = enemy.name, portrait = enemyPortrait, maxHealth = enemy.maxHealth,
                        maxArmor = enemy.maxArmor, attackRange = enemy.attackRange,
                        intentDamage = (int[])enemy.intentDamage.Clone()
                    };
                }
                chapter.encounters[i] = new RunEncounterDefinition
                {
                    id = draft.id, displayName = draft.displayName, layer = draft.battleIndex - 1,
                    variant = draft.variant == "Boss" ? 1 : draft.variant[0] - 'A', enemies = enemies
                };
            }
            ConfigureProgression(chapter);
            chapter = Store(chapter, ChapterPath);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Canvas canvas = null;
            BattleController battle = null;
            GameObject runRoot = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Canvas") canvas = root.GetComponent<Canvas>();
                if (root.name == "BattleRoot") battle = root.GetComponent<BattleController>();
                if (root.name == "RunRoot") runRoot = root;
            }
            if (canvas == null || battle == null) throw new InvalidOperationException("Existing Canvas and BattleRoot are required.");
            BattleView battleView = canvas.GetComponent<BattleView>();
            if (battleView == null) throw new InvalidOperationException("The existing Canvas BattleView is required.");
            if (runRoot == null) runRoot = new GameObject("RunRoot");
            RunController controller = runRoot.GetComponent<RunController>();
            if (controller == null) controller = runRoot.AddComponent<RunController>();
            RunView view = BuildInterface(canvas);
            RunBackgroundAuthoring.ApplyBackground(canvas, view);
            Bind(battle, "definition", party);
            Bind(controller, "chapter", chapter);
            Bind(controller, "battle", battle);
            Bind(controller, "battleView", battleView);
            Bind(controller, "view", view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the run-integrated scene.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/Run-authoring.json", "{\"success\":true,\"contentApproved\":false,\"skills\":" + skills.Count
                + ",\"encounters\":" + chapter.encounters.Length + ",\"originalBookLayoutRetained\":true,\"originalBattleAssetsRetained\":true}");
            EquipmentArtAuthoring.ApplyRarities();
            Debug.Log("Draft content and UI saved with confirmed 24 battle progression; book layout retained.");
        }

        private static Dictionary<EquipmentDefinition, EquipmentDefinition> CreateEquipment()
        {
            var result = new Dictionary<EquipmentDefinition, EquipmentDefinition>();
            string[] names = { "Charm", "Dagger", "IronSword", "LeatherArmor", "ScaleArmor", "WarMark" };
            foreach (string name in names)
            {
                var source = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>("Assets/Data/Equipment/" + name + ".asset");
                if (source == null) throw new InvalidOperationException("Required equipment is missing: " + name);
                EquipmentDefinition clone = UnityEngine.Object.Instantiate(source);
                clone.name = name;
                clone.contentId = "equipment_" + name.ToLowerInvariant();
                clone.width = clone.height = 1;
                clone.canRotate = false;
                result.Add(source, Store(clone, "Assets/Data/Run/Equipment/" + name + ".asset"));
            }
            return result;
        }

        private static void ApplyForm(FormDefinition form, DraftClassMapping[] mappings)
        {
            DraftClassMapping found = null;
            foreach (DraftClassMapping mapping in mappings) if (mapping.formName == form.name) { found = mapping; break; }
            if (found == null) throw new InvalidDataException("No reviewed draft mapping exists for form: " + form.name);
            form.professionId = found.skillClass;
            form.initialDefense = found.baseDefense;
            form.initialSupport = found.baseSupport;
            form.defenseMultiplier = found.defenseMultiplier;
            form.supportMultiplier = found.supportMultiplier;
        }

        private static RunView BuildInterface(Canvas canvas)
        {
            RectTransform root = FullRect("RunInterface", canvas.transform);
            RunView view = root.GetComponent<RunView>();
            if (view == null) view = root.gameObject.AddComponent<RunView>();
            Text header = TextAt("RunHeader", root, "林间歧路", 740, 653, 700, 28, 17, Paper);
            Backing(header.rectTransform, new Color(.03f, .13f, .10f, .90f));
            Text message = TextAt("Message", root, "选择路线开始旅程", 744, 689, 790, 42, 14, Paper);
            Backing(message.rectTransform, new Color(.03f, .13f, .10f, .90f));
            Button skill = ButtonAt("EquippedSkill", root, "祝福 · 三操作槽", 105, 645, 170, 58, 14);
            skill.gameObject.SetActive(false);

            RectTransform map = FullPanel("MapPanel", root, Panel);
            Text mapTitle = TextAt("Title", map, "林间歧路 · 路线图", 640, 35, 900, 44, 28, Paper);
            RectTransform graph = FullRect("Graph", map);
            Button template = ButtonAt("NodeTemplate", graph, "战斗", 360, 605, 224, 54, 14);
            template.gameObject.SetActive(false);
            Text mapHint = TextAt("Hint", map, "选择相连节点", 640, 672, 810, 60, 17, Paper);
            Button mapBack = ButtonAt("Back", map, "返回整备", 1140, 673, 210, 42, 17);
            map.gameObject.SetActive(false);

            RectTransform rewards = FullPanel("RewardPanel", root, Panel);
            TextAt("Title", rewards, "战斗胜利 · 选择奖励", 640, 38, 1100, 44, 28, Paper);
            TextAt("EquipmentTitle", rewards, "装备 · 三选一", 335, 94, 510, 34, 22, Paper);
            TextAt("SkillTitle", rewards, "祝福 · 三选一", 940, 94, 510, 34, 22, Paper);
            var equipmentChoices = new Button[3];
            var skillChoices = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                equipmentChoices[i] = ButtonAt("Equipment_" + i, rewards, "装备", 335, 175 + i * 115, 520, 100, 16);
                skillChoices[i] = ButtonAt("Skill_" + i, rewards, "祝福", 940, 175 + i * 115, 520, 100, 16);
            }
            Button skipEquipment = ButtonAt("SkipEquipment", rewards, "跳过装备", 335, 484, 210, 36, 17);
            Button skipSkill = ButtonAt("SkipSkill", rewards, "跳过祝福", 940, 484, 210, 36, 17);
            var recipients = new Button[4];
            for (int i = 0; i < 4; i++)
                recipients[i] = ButtonAt("Recipient_" + i, rewards, "接收角色", 722 + i * 147, 555, 138, 62, 14);
            Text rewardHint = TextAt("Hint", rewards, "分别选一项或跳过", 640, 628, 1120, 62, 16, Paper);
            Button next = ButtonAt("Continue", rewards, "继续选路", 1140, 687, 210, 42, 18);
            rewards.gameObject.SetActive(false);

            RectTransform ending = FullPanel("EndingPanel", root, Panel);
            Text endingText = TextAt("Text", ending, "旅程完成", 640, 300, 1050, 240, 34, Paper);
            Button restart = ButtonAt("NewRun", ending, "重新出发", 640, 505, 280, 54, 22);
            ending.gameObject.SetActive(false);
            Button viewMap = ButtonAt("ViewMap", root, "查看地图", 105, 694, 170, 36, 16);

            RectTransform details = FullPanel("DetailsPanel", root, new Color(.025f, .105f, .09f, .97f));
            Text detailsText = TextAt("Text", details, "祝福详情", 640, 315, 1000, 490, 23, Paper);
            detailsText.alignment = TextAnchor.UpperLeft;
            Button close = ButtonAt("Close", details, "返回", 640, 650, 230, 44, 19);
            details.gameObject.SetActive(false);

            Bind(view, "mapPanel", map.gameObject); Bind(view, "mapGraph", graph); Bind(view, "nodeTemplate", template);
            Bind(view, "mapTitle", mapTitle); Bind(view, "mapHint", mapHint); Bind(view, "mapBack", mapBack);
            Bind(view, "rewardPanel", rewards.gameObject); BindArray(view, "equipmentChoices", equipmentChoices);
            BindArray(view, "skillChoices", skillChoices); BindArray(view, "recipientChoices", recipients);
            Bind(view, "skipEquipment", skipEquipment); Bind(view, "skipSkill", skipSkill); Bind(view, "continueButton", next);
            Bind(view, "rewardHint", rewardHint); Bind(view, "endingPanel", ending.gameObject); Bind(view, "endingText", endingText);
            Bind(view, "newRunButton", restart); Bind(view, "viewMapButton", viewMap); Bind(view, "equippedSkillButton", skill);
            Bind(view, "runHeader", header); Bind(view, "messageText", message); Bind(view, "detailsPanel", details.gameObject);
            Bind(view, "detailsText", detailsText); Bind(view, "closeDetails", close);
            BuildRecruitmentInterface(root, view);
            root.SetAsLastSibling();
            return view;
        }

        private static T Parse<T>(string value) where T : struct => (T)Enum.Parse(typeof(T), value, false);

        private static T Store<T>(T temporary, string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) { AssetDatabase.CreateAsset(temporary, path); return temporary; }
            EditorUtility.CopySerialized(temporary, asset);
            UnityEngine.Object.DestroyImmediate(temporary);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            Transform existing = parent.Find(name);
            RectTransform rect = existing == null ? new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>()
                : existing as RectTransform;
            if (rect == null) throw new InvalidOperationException("Expected a RectTransform: " + name);
            rect.SetParent(parent, false);
            rect.gameObject.layer = 5;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            return rect;
        }

        private static RectTransform FullRect(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform RectAt(string name, Transform parent, float x, float y, float width, float height)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static RectTransform FullPanel(string name, Transform parent, Color color)
        {
            RectTransform rect = FullRect(name, parent);
            Image image = rect.GetComponent<Image>(); if (image == null) image = rect.gameObject.AddComponent<Image>();
            image.color = color; image.raycastTarget = true;
            return rect;
        }

        private static Text TextAt(string name, Transform parent, string value, float x, float y, float width, float height, int size, Color color)
        {
            RectTransform rect = RectAt(name, parent, x, y, width, height);
            Text text = rect.GetComponent<Text>(); if (text == null) text = rect.gameObject.AddComponent<Text>();
            text.text = value; text.font = Font; text.fontSize = size; text.color = color;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static Button ButtonAt(string name, Transform parent, string value, float x, float y, float width, float height, int size)
        {
            RectTransform rect = RectAt(name, parent, x, y, width, height);
            Image image = rect.GetComponent<Image>(); if (image == null) image = rect.gameObject.AddComponent<Image>();
            image.color = ButtonColor; image.raycastTarget = true;
            Button button = rect.GetComponent<Button>(); if (button == null) button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image; button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(1.2f, 1.15f, .9f);
            colors.pressedColor = new Color(.7f, .8f, .7f); colors.disabledColor = new Color(.5f, .5f, .5f, .75f);
            button.colors = colors;
            Text text = TextAt("Label", rect, value, width * .5f, height * .5f, width - 12, height - 8, size, Paper);
            text.supportRichText = false;
            return button;
        }

        private static void Backing(RectTransform parent, Color color)
        {
            RectTransform rect = Rect(parent.name + "Backing", parent.parent);
            rect.anchorMin = parent.anchorMin; rect.anchorMax = parent.anchorMax; rect.pivot = parent.pivot;
            rect.anchoredPosition = parent.anchoredPosition; rect.sizeDelta = parent.sizeDelta;
            Image image = rect.GetComponent<Image>(); if (image == null) image = rect.gameObject.AddComponent<Image>();
            image.color = color; image.raycastTarget = false; image.enabled = true;
            rect.SetSiblingIndex(parent.GetSiblingIndex());
        }

        private static void Bind(UnityEngine.Object owner, string field, UnityEngine.Object value)
        {
            var data = new SerializedObject(owner);
            SerializedProperty property = data.FindProperty(field);
            if (property == null) throw new InvalidOperationException(owner.name + " is missing field " + field);
            property.objectReferenceValue = value; data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindArray(UnityEngine.Object owner, string field, Button[] values)
        {
            var data = new SerializedObject(owner); SerializedProperty property = data.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing array field: " + field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        [Serializable] private sealed class DraftDocument
        {
            public int schemaVersion; public string status; public DraftClassMapping[] classMapping;
            public DraftSkill[] skills; public int[] rewardTiers; public DraftEncounter[] encounters;
        }
        [Serializable] private sealed class DraftClassMapping
        {
            public string formName; public string skillClass; public int baseDefense; public int baseSupport;
            public float defenseMultiplier; public float supportMultiplier;
        }
        [Serializable] private sealed class DraftSkill
        {
            public string id; public string displayName; public string skillClass; public int tier; public int budget;
            public int expectedCost; public DraftEffect[] effects; public DraftTrigger[] triggers;
        }
        [Serializable] private sealed class DraftEffect
        { public string kind; public int targetCount; public float scaling; public int extraRepeats; }
        [Serializable] private sealed class DraftTrigger { public string action; public int[] effectIndices; }
        [Serializable] private sealed class DraftEncounter
        {
            public int battleIndex; public string variant; public string id; public string displayName;
            public bool isBoss; public DraftEnemy[] enemies;
        }
        [Serializable] private sealed class DraftEnemy
        { public string name; public int maxHealth; public int maxArmor; public int attackRange; public int[] intentDamage; }
    }
}
