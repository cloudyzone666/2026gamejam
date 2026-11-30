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

        public bool MapVisible => mapPanel != null && mapPanel.activeSelf;
        public bool RewardsVisible => rewardPanel != null && rewardPanel.activeSelf;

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
            skipEquipment.onClick.AddListener(controller.SkipEquipment);
            skipSkill.onClick.AddListener(controller.SkipSkill);
            continueButton.onClick.AddListener(controller.ContinueAfterRewards);
            newRunButton.onClick.AddListener(() => controller.StartNewRun());
            viewMapButton.onClick.AddListener(() =>
            {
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
            BattleUnitState inspected = controller.BattleView.InfoPanel.InspectedAlly;
            if (!ReferenceEquals(lastInspected, inspected) || inspected != null &&
                (lastDefense != inspected.Defense || lastSupport != inspected.Support || lastSkill != inspected.EquippedSkill))
                RefreshSkillSlot();
        }

        public void Refresh()
        {
            if (controller == null || controller.Progress == null) return;
            RunProgress progress = controller.Progress;
            bool map = progress.stage == RunStage.Map || inspectingMap;
            mapPanel.SetActive(map);
            rewardPanel.SetActive(progress.stage == RunStage.Rewards && !map && !arrangingRewards);
            endingPanel.SetActive(progress.stage == RunStage.Won || progress.stage == RunStage.Lost);
            viewMapButton.interactable = progress.stage == RunStage.Preparation || progress.stage == RunStage.Rewards;
            Label(viewMapButton).text = progress.stage == RunStage.Rewards
                ? (arrangingRewards ? "返回奖励" : "整理背包") : "查看地图";
            viewMapButton.transform.SetAsLastSibling();
            runHeader.text = $"{controller.Chapter.displayName} · 已完成 {progress.completedNodeIds.Count}/8 战";
            messageText.text = controller.LastMessage;
            if (map) DrawMap();
            if (progress.stage == RunStage.Rewards) RefreshRewards();
            if (endingPanel.activeSelf)
                endingText.text = progress.stage == RunStage.Won
                    ? $"通关\n{controller.Chapter.displayName}\n八场战斗已完成"
                    : $"本局结束\n已完成 {progress.completedNodeIds.Count}/8 战\n{controller.LastMessage}";
            RefreshSkillSlot();
        }

        private void DrawMap()
        {
            foreach (GameObject old in generatedMap) { old.SetActive(false); Destroy(old); }
            generatedMap.Clear();
            RunProgress progress = controller.Progress;
            List<RunMapNode> available = progress.map.GetAvailableNodes(progress.currentNodeId);
            mapTitle.text = $"{controller.Chapter.displayName} · 路线图";
            mapHint.text = $"种子 {progress.seed}　每条路线 7 场普通战 + 1 场 Boss\n"
                + controller.LastMessage;
            mapBack.gameObject.SetActive(progress.stage == RunStage.Preparation);
            foreach (RunMapNode node in progress.map.nodes)
                foreach (string nextId in node.nextIds)
                {
                    RunMapNode next = progress.map.GetNode(nextId);
                    if (next == null) continue;
                    bool traveled = progress.completedNodeIds.Contains(node.id) &&
                        (progress.completedNodeIds.Contains(next.id) || next.id == progress.currentNodeId);
                    DrawLine(NodePoint(node), NodePoint(next), traveled
                        ? new Color(.9f, .77f, .43f, .95f) : new Color(.55f, .71f, .62f, .34f));
                }
            foreach (RunMapNode node in progress.map.nodes)
            {
                Button button = Instantiate(nodeTemplate, mapGraph);
                button.name = "Node_" + node.id;
                button.gameObject.SetActive(true);
                generatedMap.Add(button.gameObject);
                RectTransform rect = (RectTransform)button.transform;
                Vector2 point = NodePoint(node);
                rect.anchoredPosition = new Vector2(point.x, -point.y);
                bool completed = progress.completedNodeIds.Contains(node.id);
                bool accessible = available.Contains(node) && progress.stage == RunStage.Map;
                button.interactable = accessible;
                button.image.color = completed ? new Color(.35f, .52f, .41f)
                    : accessible ? new Color(.64f, .47f, .20f) : new Color(.14f, .25f, .23f);
                RunEncounterDefinition encounter = controller.Chapter.EncounterFor(node);
                string name = encounter == null ? "战斗" : encounter.displayName;
                int health = 0, armor = 0;
                if (encounter != null)
                    foreach (EnemyDefinition enemy in encounter.enemies) { health += enemy.maxHealth; armor += enemy.maxArmor; }
                Label(button).text = (completed ? "已过 " : "") + (node.isBoss ? "Boss " : (node.layer + 1) + " · ") + name
                    + $"\n生命{health} / 盾{armor} · {controller.Chapter.rewardTiers[node.layer]}档技能";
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

        private static Vector2 NodePoint(RunMapNode node) => new Vector2(360f + node.column * 280f, 605f - node.layer * 65f);

        private void SelectSkill(int index)
        {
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
                if (item != null)
                    Label(equipmentChoices[i]).text = $"{item.displayName} · {item.width}×{item.height}\n{item.description}\n领取到共享背包";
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
            continueButton.interactable = rewards.equipmentResolved && rewards.skillResolved;
            Label(continueButton).text = controller.CurrentNode != null && controller.CurrentNode.isBoss ? "完成旅程" : "继续选路";
            rewardHint.text = controller.LastMessage + "\n" + (selected == null ? "技能先选一项，再选择接收角色；两组奖励可分别跳过。"
                : "选择可装配角色，旧技能将被替换；没有可用角色时可以跳过。" );
        }

        public void ResetSelection() { selectedSkillId = null; inspectingMap = false; arrangingRewards = false; if (detailsPanel != null) detailsPanel.SetActive(false); }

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
            if (lastInspected == null) return;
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
