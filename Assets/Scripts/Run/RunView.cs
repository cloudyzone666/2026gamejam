using System;
using System.Collections.Generic;
using System.Text;
using CardCards.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.Run
{
    /// <summary>The map and reward panels consume run state; they never settle battle effects.</summary>
    public sealed class RunView : MonoBehaviour
    {
        [SerializeField] private GameObject mapPanel;
        [SerializeField] private RectTransform mapGraph;
        [SerializeField] private Button nodeTemplate;
        [SerializeField] private Text mapTitle;
        [SerializeField] private Text mapHint;
        [SerializeField] private Button mapBack;
        [SerializeField] private GameObject rewardPanel;
        [SerializeField] private Button[] equipmentChoices;
        [SerializeField] private Button[] skillChoices;
        [SerializeField] private Button[] recipientChoices;
        [SerializeField] private Button skipEquipment;
        [SerializeField] private Button skipSkill;
        [SerializeField] private Button continueButton;
        [SerializeField] private Text rewardHint;
        [SerializeField] private GameObject recruitPanel;
        [SerializeField] private Button[] recruitChoices;
        [SerializeField] private Image[] recruitPortraits;
        [SerializeField] private Text recruitHint;
        [SerializeField] private BookTooltipView recruitTooltip;
        [SerializeField] private GameObject endingPanel;
        [SerializeField] private Text endingText;
        [SerializeField] private Button newRunButton;
        [SerializeField] private Button viewMapButton;
        [SerializeField] private Button equippedSkillButton;
        [SerializeField] private Text runHeader;
        [SerializeField] private Text messageText;
        [SerializeField] private GameObject detailsPanel;
        [SerializeField] private Text detailsText;
        [SerializeField] private Button closeDetails;
        private readonly List<GameObject> generatedMap = new List<GameObject>();
        private RunController controller;
        private bool inspectingMap;
        private bool arrangingRewards;
        private string selectedSkillId;
        private BattleUnitState lastInspected;
        private int lastDefense;
        private int lastSupport;
        private SkillDefinition lastSkill;
        private bool lastResultPresentation;

        public bool MapVisible => mapPanel != null && mapPanel.activeSelf;
        public bool RewardsVisible => rewardPanel != null && rewardPanel.activeSelf;
        public bool RecruitmentVisible => recruitPanel != null && recruitPanel.activeSelf;

        public void Initialize(RunController owner)
        {
            controller = owner;
            Font font = BattleView.GetInterfaceFont();
            foreach (Text label in GetComponentsInChildren<Text>(true)) label.font = font;
            for (int i = 0; i < equipmentChoices.Length; i++)
            {
                int index = i;
                equipmentChoices[i].onClick.AddListener(() => controller.ClaimEquipment(index));
            }
            for (int i = 0; i < skillChoices.Length; i++)
            {
                int index = i;
                skillChoices[i].onClick.AddListener(() => SelectSkill(index));
            }
            for (int i = 0; i < recipientChoices.Length; i++)
            {
                int index = i;
                recipientChoices[i].onClick.AddListener(() => controller.ClaimSkill(selectedSkillId, index));
            }
            for (int i = 0; i < recruitChoices.Length; i++)
            {
                int index = i;
                recruitChoices[i].onClick.AddListener(() => controller.ClaimRecruit(index));
                RecruitCardTooltipTarget target = recruitChoices[i].GetComponent<RecruitCardTooltipTarget>();
                if (target == null) target = recruitChoices[i].gameObject.AddComponent<RecruitCardTooltipTarget>();
                target.Bind(this, index);
            }
            if (recruitTooltip != null) recruitTooltip.Initialize();
            skipEquipment.onClick.AddListener(controller.SkipEquipment);
            skipSkill.onClick.AddListener(controller.SkipSkill);
            continueButton.onClick.AddListener(controller.ContinueAfterRewards);
            newRunButton.onClick.AddListener(() => controller.SaveMenu.ConfirmNewRun());
            viewMapButton.onClick.AddListener(() =>
            {
                if (controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting || controller.Progress == null) return;
                if (controller.Progress.stage == RunStage.Rewards) arrangingRewards = !arrangingRewards;
                else inspectingMap = true;
                Refresh();
            });
            mapBack.onClick.AddListener(() => { inspectingMap = false; Refresh(); });
            equippedSkillButton.onClick.AddListener(ShowEquippedSkill);
            closeDetails.onClick.AddListener(() => detailsPanel.SetActive(false));
            nodeTemplate.gameObject.SetActive(false);
            detailsPanel.SetActive(false);
            Refresh();
        }

        private void Update()
        {
            if (controller == null || controller.BattleView == null) return;
            // Cancellation (for example disabling the Canvas) intentionally emits no completion event.
            if (lastResultPresentation != controller.BattleView.IsResultPresentationPlaying) Refresh();
            BattleUnitState inspected = controller.BattleView.InfoPanel.InspectedAlly;
            if (!ReferenceEquals(lastInspected, inspected) || inspected != null &&
                (lastDefense != inspected.Defense || lastSupport != inspected.Support || lastSkill != inspected.EquippedSkill))
                RefreshSkillSlot();
        }

        public void Refresh()
        {
            if (controller == null) return;
            lastResultPresentation = controller.BattleView != null && controller.BattleView.IsResultPresentationPlaying;
            if (controller.Progress == null)
            {
                mapPanel.SetActive(false);
                rewardPanel.SetActive(false);
                recruitPanel.SetActive(false);
                endingPanel.SetActive(false);
                detailsPanel.SetActive(false);
                return;
            }
            RunProgress progress = controller.Progress;
            bool presentingResult = lastResultPresentation;
            bool map = !presentingResult && (progress.stage == RunStage.Map || inspectingMap);
            bool recruiting = !presentingResult && progress.stage == RunStage.Rewards && progress.rewards != null && !progress.rewards.IsRecruitmentComplete;
            if (!recruiting) CloseRecruitPreview();
            mapPanel.SetActive(map);
            recruitPanel.SetActive(recruiting);
            rewardPanel.SetActive(!presentingResult && progress.stage == RunStage.Rewards && !recruiting && !map && !arrangingRewards);
            endingPanel.SetActive(!presentingResult && (progress.stage == RunStage.Won || progress.stage == RunStage.Lost));
            if (presentingResult) detailsPanel.SetActive(false);
            viewMapButton.interactable = !controller.Battle.IsPresenting && !recruiting && (progress.stage == RunStage.Preparation || progress.stage == RunStage.Rewards);
            Label(viewMapButton).text = progress.stage == RunStage.Rewards
                ? (arrangingRewards ? "返回奖励" : "整理背包") : "查看地图";
            viewMapButton.transform.SetAsLastSibling();
            runHeader.text = $"{controller.Chapter.displayName} · 已完成 {progress.completedNodeIds.Count}/{progress.map.battleCount} 战 · 队伍 {controller.Battle.Allies.Count}/4";
            messageText.text = controller.LastMessage;
            if (map) DrawMap();
            if (recruiting) RefreshRecruitment();
            else if (!presentingResult && progress.stage == RunStage.Rewards) RefreshRewards();
            if (endingPanel.activeSelf)
                endingText.text = progress.stage == RunStage.Won
                    ? $"通关\n{controller.Chapter.displayName}\n{progress.map.battleCount} 场战斗已完成"
                    : $"本局结束\n已完成 {progress.completedNodeIds.Count}/{progress.map.battleCount} 战\n{controller.LastMessage}";
            RefreshSkillSlot();
        }

        private void DrawMap()
        {
            foreach (GameObject old in generatedMap) { old.SetActive(false); Destroy(old); }
            generatedMap.Clear();
            RunProgress progress = controller.Progress;
            List<RunMapNode> available = progress.map.GetAvailableNodes(progress.currentNodeId);
            int length = progress.map.stageLength > 0 ? progress.map.stageLength : progress.map.battleCount;
            int stages = progress.map.battleCount / length;
            int stage = progress.stage == RunStage.Map ? Mathf.Min(stages - 1, progress.completedNodeIds.Count / length)
                : controller.CurrentNode == null ? 0 : controller.CurrentNode.layer / length;
            int firstLayer = stage * length;
            int lastLayer = firstLayer + length;
            mapTitle.text = $"{controller.Chapter.displayName} · 第 {stage + 1}/{stages} 张地图";
            mapHint.text = $"种子 {progress.seed}　当前地图第 {firstLayer + 1}～{lastLayer} 战，末战为 Boss\n"
                + controller.LastMessage;
            mapBack.gameObject.SetActive(progress.stage == RunStage.Preparation);
            foreach (RunMapNode node in progress.map.nodes)
            {
                if (node.layer < firstLayer || node.layer >= lastLayer) continue;
                foreach (string nextId in node.nextIds)
                {
                    RunMapNode next = progress.map.GetNode(nextId);
                    if (next == null || next.layer >= lastLayer) continue;
                    bool traveled = progress.completedNodeIds.Contains(node.id) &&
                        (progress.completedNodeIds.Contains(next.id) || next.id == progress.currentNodeId);
                    DrawLine(NodePoint(node), NodePoint(next), traveled
                        ? new Color(.9f, .77f, .43f, .95f) : new Color(.55f, .71f, .62f, .34f));
                }
            }
            foreach (RunMapNode node in progress.map.nodes)
            {
                if (node.layer < firstLayer || node.layer >= lastLayer) continue;
                Button button = Instantiate(nodeTemplate, mapGraph);
                button.name = "Node_" + node.id;
                button.gameObject.SetActive(true);
                generatedMap.Add(button.gameObject);
                RectTransform rect = (RectTransform)button.transform;
                Vector2 point = NodePoint(node, length);
                rect.anchoredPosition = new Vector2(point.x, -point.y);
                bool completed = progress.completedNodeIds.Contains(node.id);
                bool accessible = available.Contains(node) && progress.stage == RunStage.Map;
                button.interactable = accessible;
                button.image.color = completed ? new Color(.35f, .52f, .41f)
                    : accessible ? new Color(.64f, .47f, .20f) : new Color(.14f, .25f, .23f);
                RunEncounterDefinition encounter = controller.Chapter.EncounterFor(node);
                string name = encounter == null ? "战斗" : encounter.displayName;
                if (controller.Chapter.usePressureEncounters && encounter != null)
                    name = $"{encounter.enemies.Length} 敌 · 压力 {RunEncounterGenerator.PressureForBattle(node.layer + 1)}";
                int health = 0, armor = 0;
                if (encounter != null)
                    foreach (EnemyDefinition enemy in encounter.enemies) { health += enemy.maxHealth; armor += enemy.maxArmor; }
                Label(button).text = (completed ? "已过 " : "") + (node.layer + 1) + (node.isBoss ? " · Boss " : " · ") + name
                    + (controller.Chapter.usePressureEncounters ? $"\n生命 {health} · {controller.Chapter.rewardTiers[node.layer]}档技能"
                        : $"\n生命{health} / 盾{armor} · {controller.Chapter.rewardTiers[node.layer]}档技能");
                string id = node.id;
                button.onClick.AddListener(() => { inspectingMap = false; controller.EnterNode(id); });
            }
        }

        private void DrawLine(Vector2 from, Vector2 to, Color color)
        {
            var root = new GameObject("Route", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            generatedMap.Add(root);
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.SetParent(mapGraph, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            Vector2 delta = to - from;
            rect.anchoredPosition = new Vector2((from.x + to.x) * .5f, -(from.y + to.y) * .5f);
            rect.sizeDelta = new Vector2(delta.magnitude, 3f);
            rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-delta.y, delta.x) * Mathf.Rad2Deg);
            Image image = root.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
        }

        private Vector2 NodePoint(RunMapNode node) => NodePoint(node, controller.Progress.map.stageLength > 0
            ? controller.Progress.map.stageLength : controller.Progress.map.battleCount);

        private static Vector2 NodePoint(RunMapNode node, int length) => new Vector2(360f + node.column * 280f, 605f - node.layer % length * 65f);

        private void RefreshRecruitment()
        {
            RunRewardState rewards = controller.Progress.rewards;
            recruitHint.text = "悬停查看详情，点击角色卡加入队伍";
            for (int i = 0; i < recruitChoices.Length; i++)
            {
                bool exists = i < rewards.recruitOptions.Count;
                recruitChoices[i].gameObject.SetActive(exists);
                if (!exists) continue;
                AllyDefinition definition = controller.Chapter.FindAlly(rewards.recruitOptions[i]);
                recruitChoices[i].interactable = definition != null;
                Text label = Label(recruitChoices[i]);
                if (label != null) { label.text = string.Empty; label.gameObject.SetActive(false); }
                recruitPortraits[i].sprite = definition == null ? null : definition.portrait;
                recruitPortraits[i].enabled = definition != null && definition.portrait != null;
            }
        }

        public void PreviewRecruit(int index, UnityEngine.Object source, Vector2 position)
        {
            if (!RecruitmentVisible || controller == null || controller.Progress == null || recruitTooltip == null ||
                controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting) return;
            RunRewardState rewards = controller.Progress.rewards;
            if (controller.Progress.stage != RunStage.Rewards || rewards == null || rewards.IsRecruitmentComplete ||
                index < 0 || index >= rewards.recruitOptions.Count) return;
            AllyDefinition definition = controller.Chapter.FindAlly(rewards.recruitOptions[index]);
            if (definition == null) return;
            recruitTooltip.Show(definition.name, DescribeRecruit(definition), source, position, false);
        }

        public void HideRecruitPreview(UnityEngine.Object source)
        {
            if (recruitTooltip != null) recruitTooltip.HidePreview(source);
        }

        private void CloseRecruitPreview()
        {
            if (recruitTooltip != null) recruitTooltip.Close();
        }

        public static string DescribeRecruit(AllyDefinition definition)
        {
            if (definition == null) return string.Empty;
            // A detached preview follows the same unequipped opening stats as a new recruit.
            var preview = new BattleUnitState(definition, false);
            return $"正面职业：{definition.frontTop.name} / {definition.frontBottom.name}\n背面形态：{definition.back.name}\n\n"
                + $"初始生命 {preview.MaxHealth}　初始护盾 {preview.MaxArmor}\n"
                + $"攻击 {preview.Attack}　防御 {preview.Defense}　辅助 {preview.Support}\n射程 {preview.AttackRange}\n\n"
                + "初始装备：无\n技能：空槽\n\n点击角色卡加入队伍";
        }

        private void SelectSkill(int index)
        {
            if (controller == null || controller.Progress == null || controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting) return;
            RunRewardState rewards = controller.Progress.rewards;
            if (rewards == null || rewards.skillResolved || index < 0 || index >= rewards.skillOptions.Count) return;
            selectedSkillId = rewards.skillOptions[index];
            RefreshRewards();
        }

        private void RefreshRewards()
        {
            RunRewardState rewards = controller.Progress.rewards;
            if (rewards == null) return;
            for (int i = 0; i < equipmentChoices.Length; i++)
            {
                bool exists = i < rewards.equipmentOptions.Count;
                equipmentChoices[i].gameObject.SetActive(exists);
                equipmentChoices[i].interactable = exists && !rewards.equipmentResolved;
                EquipmentDefinition item = exists ? controller.Chapter.FindEquipment(rewards.equipmentOptions[i]) : null;
                RefreshEquipmentRewardIcon(equipmentChoices[i], item);
                if (item != null)
                    Label(equipmentChoices[i]).text = $"{item.displayName} · {item.RarityName}"
                        + (item.StatBonusDescription.Length == 0 ? string.Empty : "\n" + item.StatBonusDescription);
            }
            for (int i = 0; i < skillChoices.Length; i++)
            {
                bool exists = i < rewards.skillOptions.Count;
                skillChoices[i].gameObject.SetActive(exists);
                skillChoices[i].interactable = exists && !rewards.skillResolved;
                SkillDefinition skill = exists ? controller.Chapter.FindSkill(rewards.skillOptions[i]) : null;
                if (skill != null)
                    Label(skillChoices[i]).text = (selectedSkillId == skill.contentId ? "▶ " : "") + DescribeSkill(skill, false);
            }
            SkillDefinition selected = rewards.skillResolved ? null : controller.Chapter.FindSkill(selectedSkillId);
            for (int i = 0; i < recipientChoices.Length; i++)
            {
                bool exists = selected != null && i < controller.Battle.Allies.Count;
                recipientChoices[i].gameObject.SetActive(exists);
                if (!exists) continue;
                BattleUnitState ally = controller.Battle.Allies[i];
                bool can = ally.CanEquipSkill(selected, out string reason);
                recipientChoices[i].interactable = can;
                Label(recipientChoices[i]).text = $"{ally.Name}\n" + (can
                    ? ally.EquippedSkill == null ? "装入空槽" : "替换 " + ally.EquippedSkill.displayName
                    : ally.IsAlive ? "正面职业不符" : "已阵亡");
            }
            skipEquipment.interactable = !rewards.equipmentResolved;
            skipSkill.interactable = !rewards.skillResolved;
            continueButton.interactable = rewards.IsComplete;
            Label(continueButton).text = controller.CurrentNode != null && controller.CurrentNode.layer == controller.Progress.map.battleCount - 1
                ? "完成旅程" : controller.CurrentNode != null && controller.CurrentNode.isBoss ? "进入下一张地图" : "继续选路";
            rewardHint.text = controller.LastMessage + "\n" + (selected == null ? "技能先选一项，再选择接收角色；两组奖励可分别跳过。"
                : "选择可装配角色，旧技能将被替换；没有可用角色时可以跳过。" );
        }

        private static void RefreshEquipmentRewardIcon(Button button, EquipmentDefinition item)
        {
            bool hasIcon = item != null && item.icon != null;
            Transform child = button.transform.Find("EquipmentIcon");
            if (child == null && hasIcon)
            {
                var iconObject = new GameObject("EquipmentIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                iconObject.transform.SetParent(button.transform, false);
                child = iconObject.transform;
            }
            if (child != null)
            {
                Image icon = child.GetComponent<Image>();
                icon.sprite = item == null ? null : item.icon;
                icon.type = Image.Type.Simple;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.color = Color.white;
                child.gameObject.SetActive(hasIcon);
                RectTransform rect = icon.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = new Vector2(.17f, 1f);
                rect.offsetMin = new Vector2(9f, 9f);
                rect.offsetMax = new Vector2(-3f, -9f);
            }
            Text label = Label(button);
            label.raycastTarget = false;
            label.rectTransform.anchorMin = new Vector2(hasIcon ? .19f : 0f, 0f);
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(6f, 4f);
            label.rectTransform.offsetMax = new Vector2(-6f, -4f);
        }

        public void ResetSelection() { CloseRecruitPreview(); selectedSkillId = null; inspectingMap = false; arrangingRewards = false; if (detailsPanel != null) detailsPanel.SetActive(false); }

        public void CloseTransientDetails()
        {
            if (detailsPanel != null) detailsPanel.SetActive(false);
            CloseRecruitPreview();
        }

        public bool TryCloseTransientDetails()
        {
            bool visible = detailsPanel != null && detailsPanel.activeSelf || recruitTooltip != null && recruitTooltip.IsVisible;
            CloseTransientDetails();
            return visible;
        }

        private void OnDisable() { CloseRecruitPreview(); }

        public void RefreshSkillSlot()
        {
            if (controller == null || controller.BattleView == null) return;
            lastInspected = controller.BattleView.InfoPanel.InspectedAlly;
            lastDefense = lastInspected == null ? 0 : lastInspected.Defense;
            lastSupport = lastInspected == null ? 0 : lastInspected.Support;
            lastSkill = lastInspected == null ? null : lastInspected.EquippedSkill;
            Label(equippedSkillButton).text = lastInspected == null ? "技能槽 · 请选择角色"
                : $"技能 · {(lastInspected.EquippedSkill == null ? "空" : lastInspected.EquippedSkill.displayName)}\n防御 {lastInspected.Defense}　辅助 {lastInspected.Support}";
        }

        private void ShowEquippedSkill()
        {
            if (lastInspected == null || controller == null || controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting) return;
            detailsText.text = $"{lastInspected.Name}\n攻击 {lastInspected.Attack}　防御 {lastInspected.Defense}　辅助 {lastInspected.Support}\n\n"
                + (lastInspected.EquippedSkill == null ? "技能槽为空。\n战后可从技能奖励中选择并装配一个技能。" : DescribeSkill(lastInspected.EquippedSkill, true));
            detailsPanel.SetActive(true);
        }

        public static string DescribeSkill(SkillDefinition skill, bool full)
        {
            if (skill == null) return "无技能";
            var text = new StringBuilder($"{skill.displayName} · {ProfessionName(skill.requiredProfession)} · {((int)skill.rarity + 1)}档\n");
            foreach (SkillTriggerDefinition trigger in skill.triggers)
            {
                text.Append(trigger.action == BattleActionKind.Standby ? "静置" : trigger.action == BattleActionKind.Rotate ? "旋转" : "翻面");
                text.Append("：");
                foreach (int index in trigger.effectIndices)
                {
                    if (index < 0 || index >= skill.effects.Length) continue;
                    SkillEffectDefinition effect = skill.effects[index];
                    string verb = effect.kind == EffectKind.Damage ? "伤害" : effect.kind == EffectKind.Heal ? "治疗" : "加盾";
                    string target = effect.target == EffectTarget.EnemyAll || effect.target == EffectTarget.AllyAll ? "全体" : effect.targetCount + "目标";
                    text.Append($"{target} {effect.scaling:0.0}×{verb}");
                    if (effect.additionalRepeats > 0) text.Append($"，共{effect.additionalRepeats + 1}次");
                    text.Append("；");
                }
                text.AppendLine();
            }
            if (full) text.Append("\n" + skill.description);
            return text.ToString().TrimEnd();
        }

        public static string ProfessionName(string id)
        {
            switch (id) { case "melee": return "近战"; case "ranged": return "远程"; case "shield": return "盾卫"; case "support": return "辅助"; default: return "通用"; }
        }

        private static Text Label(Button button) => button.GetComponentInChildren<Text>(true);
    }
}
