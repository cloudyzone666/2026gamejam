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
        [SerializeField] private Image stageBackground;
        [SerializeField] private Sprite[] stageBackgrounds = Array.Empty<Sprite>();
        [SerializeField] private string[] stageNames = Array.Empty<string>();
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
        private int lastHealingCharges;
        private SkillDefinition lastSkill;
        private bool lastResultPresentation;
        private Text rewardTitle;
        private Text equipmentRewardTitle;
        private Text blessingRewardTitle;
        private Color rewardPanelColor;

        public bool MapVisible => mapPanel != null && mapPanel.activeSelf;
        public bool RewardsVisible => rewardPanel != null && rewardPanel.activeSelf;
        public bool RecruitmentVisible => recruitPanel != null && recruitPanel.activeSelf;

        public void ApplyNavigationLayout()
        {
            if (viewMapButton == null) return;
            RectTransform rect = (RectTransform)viewMapButton.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(200f, -20f);
            rect.sizeDelta = new Vector2(130f, 34f);
        }

        public void Initialize(RunController owner)
        {
            controller = owner;
            ApplyNavigationLayout();
            foreach (string name in new[] { "RunHeaderBacking", "MessageBacking" })
            {
                Transform backing = transform.Find(name);
                if (backing != null) backing.gameObject.SetActive(false);
            }
            Font font = BattleView.GetInterfaceFont();
            foreach (Text label in GetComponentsInChildren<Text>(true))
            {
                label.font = font;
                label.text = label.text.Replace("技能", "祝福");
            }
            rewardTitle = rewardPanel.transform.Find("Title")?.GetComponent<Text>();
            equipmentRewardTitle = rewardPanel.transform.Find("EquipmentTitle")?.GetComponent<Text>();
            blessingRewardTitle = rewardPanel.transform.Find("SkillTitle")?.GetComponent<Text>();
            Image rewardBackground = rewardPanel.GetComponent<Image>();
            if (rewardBackground != null) rewardPanelColor = rewardBackground.color;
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
            // Retain the serialized object for scene compatibility; blessing details live on operation hover.
            equippedSkillButton.gameObject.SetActive(false);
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
                (lastDefense != inspected.Defense || lastSupport != inspected.Support || lastHealingCharges != inspected.HealingChargesRemaining || lastSkill != inspected.EquippedSkill))
                RefreshSkillSlot();
        }

        public void Refresh()
        {
            if (controller == null) return;
            RefreshBackground();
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
            bool startingBlessing = progress.ChoosingStartingBlessing;
            bool map = !presentingResult && !startingBlessing && (progress.stage == RunStage.Map || inspectingMap);
            bool choosingRecruitBlessing = progress.rewards != null && progress.rewards.ChoosingRecruitBlessing;
            bool mandatoryBlessing = startingBlessing || choosingRecruitBlessing;
            bool recruiting = !presentingResult && progress.stage == RunStage.Rewards && progress.rewards != null && !progress.rewards.IsRecruitmentComplete;
            if (!recruiting) CloseRecruitPreview();
            mapPanel.SetActive(map);
            recruitPanel.SetActive(recruiting);
            rewardPanel.SetActive(!presentingResult && (startingBlessing || progress.stage == RunStage.Rewards && !recruiting && !map && !arrangingRewards));
            endingPanel.SetActive(!presentingResult && (progress.stage == RunStage.Won || progress.stage == RunStage.Lost));
            if (presentingResult) detailsPanel.SetActive(false);
            viewMapButton.gameObject.SetActive(!mandatoryBlessing && !recruiting);
            equippedSkillButton.gameObject.SetActive(false);
            // Progress remains on the map/reward pages; the book no longer has a status footer.
            runHeader.gameObject.SetActive(false);
            messageText.gameObject.SetActive(false);
            viewMapButton.interactable = !controller.Battle.IsPresenting && !recruiting && !startingBlessing && (progress.stage == RunStage.Preparation || progress.stage == RunStage.Rewards);
            Label(viewMapButton).text = progress.stage == RunStage.Rewards
                ? (arrangingRewards ? "返回奖励" : "整理背包") : "查看地图";
            viewMapButton.transform.SetAsLastSibling();
            runHeader.text = $"{MapStageName(CurrentMapStage())} · 已完成 {progress.completedNodeIds.Count}/{progress.map.battleCount} 战 · 队伍 {controller.Battle.Allies.Count}/4";
            messageText.text = controller.LastMessage;
            if (map) DrawMap();
            if (recruiting) RefreshRecruitment();
            else if (!presentingResult && (startingBlessing || progress.stage == RunStage.Rewards)) RefreshRewards();
            if (endingPanel.activeSelf)
                endingText.text = progress.stage == RunStage.Won
                    ? $"通关\n{controller.Chapter.displayName}\n{progress.map.battleCount} 场战斗已完成"
                    : $"本局结束\n已完成 {progress.completedNodeIds.Count}/{progress.map.battleCount} 战\n{controller.LastMessage}";
            RefreshSkillSlot();
        }

        // Map state points at the next stage after a Boss; rewards and battles still use the current node.
        private int CurrentMapStage()
        {
            RunProgress progress = controller.Progress;
            if (progress == null || progress.map == null) return 0;
            int length = progress.map.BattlesPerStage;
            if (length <= 0) return 0;
            int stages = Mathf.Max(1, progress.map.StageCount);
            int stage = progress.stage == RunStage.Map ? progress.completedNodeIds.Count / length
                : controller.CurrentNode == null ? 0 : controller.CurrentNode.layer / length;
            return Mathf.Clamp(stage, 0, stages - 1);
        }

        private string MapStageName(int stage) => stageNames != null && stage < stageNames.Length && !string.IsNullOrEmpty(stageNames[stage])
            ? stageNames[stage] : controller.Chapter.displayName;

        private void RefreshBackground()
        {
            if (stageBackground == null || stageBackgrounds == null || stageBackgrounds.Length == 0) return;
            int stage = Mathf.Clamp(CurrentMapStage(), 0, stageBackgrounds.Length - 1);
            Sprite sprite = stageBackgrounds[stage];
            if (sprite != null && stageBackground.sprite != sprite) stageBackground.sprite = sprite;
        }

        private void DrawMap()
        {
            foreach (GameObject old in generatedMap) { old.SetActive(false); Destroy(old); }
            generatedMap.Clear();
            RunProgress progress = controller.Progress;
            List<RunMapNode> available = progress.map.GetAvailableNodes(progress.currentNodeId);
            int length = progress.map.stageLength > 0 ? progress.map.stageLength : progress.map.battleCount;
            int stages = progress.map.battleCount / length;
            int stage = CurrentMapStage();
            int firstLayer = stage * length;
            int lastLayer = firstLayer + length;
            mapTitle.text = $"{MapStageName(stage)} · 第 {stage + 1}/{stages} 张地图";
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
                    name = encounter.displayName;
                int health = 0, armor = 0;
                if (encounter != null)
                    foreach (EnemyDefinition enemy in encounter.enemies) { health += enemy.maxHealth; armor += enemy.maxArmor; }
                Label(button).text = (completed ? "已过 " : "") + (node.layer + 1) + (node.isBoss ? " · Boss " : " · ") + name
                    + (controller.Chapter.usePressureEncounters ? $"\n生命 {health} · 祝福奖励"
                        : $"\n生命{health} / 盾{armor} · 祝福奖励");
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
                + $"攻击 {preview.Attack}　护盾力 {preview.Defense}　回血力 {preview.Support}\n射程 {preview.AttackRange}\n\n"
                + "初始装备：无\n祝福：加入后选择一个普通祝福\n\n点击角色卡加入队伍";
        }

        private void SelectSkill(int index)
        {
            if (controller == null || controller.Progress == null || controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting) return;
            RunRewardState rewards = DisplayedRewards();
            if (rewards == null) return;
            List<string> options = rewards.ChoosingRecruitBlessing ? rewards.recruitBlessingOptions : rewards.skillOptions;
            if ((!rewards.ChoosingRecruitBlessing && rewards.skillResolved) || index < 0 || index >= options.Count) return;
            selectedSkillId = options[index];
            RefreshRewards();
        }

        private RunRewardState DisplayedRewards()
        {
            if (controller.Progress.ChoosingStartingBlessing)
                return new RunRewardState { skillOptions = controller.Progress.startingBlessingOptions, equipmentResolved = true };
            return controller.Progress.rewards;
        }

        private void RefreshRewards()
        {
            RunRewardState rewards = DisplayedRewards();
            if (rewards == null) return;
            bool startingBlessing = controller.Progress.ChoosingStartingBlessing;
            bool recruitBlessing = rewards.ChoosingRecruitBlessing;
            bool mandatoryBlessing = startingBlessing || recruitBlessing;
            UpdateRewardLayout(startingBlessing, recruitBlessing);
            List<string> blessingOptions = recruitBlessing ? rewards.recruitBlessingOptions : rewards.skillOptions;
            bool blessingResolved = !recruitBlessing && rewards.skillResolved;
            for (int i = 0; i < equipmentChoices.Length; i++)
            {
                bool exists = !recruitBlessing && i < rewards.equipmentOptions.Count;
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
                bool exists = i < blessingOptions.Count;
                skillChoices[i].gameObject.SetActive(exists);
                skillChoices[i].interactable = exists && !blessingResolved;
                SkillDefinition skill = exists ? controller.Chapter.FindSkill(blessingOptions[i]) : null;
                if (skill != null)
                {
                    Text label = Label(skillChoices[i]);
                    label.text = (selectedSkillId == skill.contentId ? "▶ " : "") + DescribeSkill(skill, false);
                    label.resizeTextForBestFit = true;
                    label.resizeTextMinSize = 10;
                    label.resizeTextMaxSize = 17;
                    label.horizontalOverflow = HorizontalWrapMode.Wrap;
                }
            }
            SkillDefinition selected = blessingResolved ? null : controller.Chapter.FindSkill(selectedSkillId);
            for (int i = 0; i < recipientChoices.Length; i++)
            {
                bool exists = selected != null && i < controller.Battle.Allies.Count && (!recruitBlessing || i == controller.Battle.Allies.Count - 1);
                recipientChoices[i].gameObject.SetActive(exists);
                if (!exists) continue;
                BattleUnitState ally = controller.Battle.Allies[i];
                bool can = ally.CanEquipSkill(selected, out string reason);
                recipientChoices[i].interactable = can;
                SkillDefinition previous = selected.triggers.Length == 0 ? null : ally.GetBlessing(selected.triggers[0].action);
                Label(recipientChoices[i]).text = $"{ally.Name}\n" + (can
                    ? previous == null ? "装入对应空槽" : "替换 " + previous.displayName + "\n" + DescribeSkill(previous, false)
                    : reason);
                Text recipientLabel = Label(recipientChoices[i]);
                recipientLabel.resizeTextForBestFit = true;
                recipientLabel.resizeTextMinSize = 10;
                recipientLabel.resizeTextMaxSize = 16;
                recipientLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            skipEquipment.gameObject.SetActive(!mandatoryBlessing);
            skipSkill.gameObject.SetActive(!mandatoryBlessing);
            continueButton.gameObject.SetActive(!mandatoryBlessing);
            skipEquipment.interactable = !startingBlessing && !recruitBlessing && !rewards.equipmentResolved;
            skipSkill.interactable = !startingBlessing && !recruitBlessing && !rewards.skillResolved;
            continueButton.interactable = rewards.IsComplete;
            Label(continueButton).text = controller.CurrentNode != null && controller.CurrentNode.layer == controller.Progress.map.battleCount - 1
                ? "完成旅程" : controller.CurrentNode != null && controller.CurrentNode.isBoss ? "进入下一张地图" : "继续选路";
            rewardHint.text = mandatoryBlessing
                ? (startingBlessing ? "选择一项祝福，再点击下方初始角色确认。\n祝福在对应操作后触发；此选择不能跳过。"
                    : "选择一项普通祝福，再点击下方新队员确认。\n完成后领取本战装备与祝福奖励；此选择不能跳过。")
                : controller.LastMessage + "\n" + (selected == null ? "祝福先选一项，再选择接收角色；两组奖励可分别跳过。"
                    : "选择可装配角色，对应操作的旧祝福将被替换；也可跳过。");
        }

        private void UpdateRewardLayout(bool starting, bool recruitingBlessing)
        {
            bool mandatory = starting || recruitingBlessing;
            if (rewardTitle != null) rewardTitle.text = starting ? "选择开局祝福" : recruitingBlessing ? "为新队员选择祝福" : "战斗胜利 · 选择奖励";
            if (equipmentRewardTitle != null) equipmentRewardTitle.gameObject.SetActive(!mandatory);
            if (blessingRewardTitle != null)
            {
                blessingRewardTitle.text = mandatory ? "普通祝福 · 三选一" : "祝福 · 三选一";
                SetRewardRect(blessingRewardTitle.rectTransform, mandatory ? 640 : 940, 94, mandatory ? 800 : 510, 34);
            }
            for (int i = 0; i < skillChoices.Length; i++)
                SetRewardRect((RectTransform)skillChoices[i].transform, mandatory ? 640 : 940, 175 + i * 115, mandatory ? 800 : 520, 100);
            for (int i = 0; i < recipientChoices.Length; i++)
                SetRewardRect((RectTransform)recipientChoices[i].transform, mandatory ? 640 : 722 + i * 147,
                    555, mandatory ? 400 : 138, 62);
            Image background = rewardPanel.GetComponent<Image>();
            if (background != null)
                background.color = mandatory ? new Color(rewardPanelColor.r, rewardPanelColor.g, rewardPanelColor.b, .98f) : rewardPanelColor;
        }

        private static void SetRewardRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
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
            equippedSkillButton.gameObject.SetActive(false);
            if (controller == null || controller.BattleView == null) return;
            lastInspected = controller.BattleView.InfoPanel.InspectedAlly;
            lastDefense = lastInspected == null ? 0 : lastInspected.Defense;
            lastSupport = lastInspected == null ? 0 : lastInspected.Support;
            lastHealingCharges = lastInspected == null ? 0 : lastInspected.HealingChargesRemaining;
            lastSkill = lastInspected == null ? null : lastInspected.EquippedSkill;
        }

        private static string BlessingSummary(BattleUnitState ally, bool full)
        {
            var text = new StringBuilder();
            var actions = new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip };
            string[] names = { "静置", "旋转", "翻面" };
            for (int i = 0; i < actions.Length; i++)
            {
                SkillDefinition blessing = ally.GetBlessing(actions[i]);
                if (i > 0) text.AppendLine();
                text.Append(names[i]).Append("：").Append(blessing == null ? "空槽" : full ? DescribeSkill(blessing, true) : blessing.displayName);
            }
            text.Append($"\n治疗次数 {ally.HealingChargesRemaining}/2");
            return text.ToString();
        }

        private void ShowEquippedSkill()
        {
            if (lastInspected == null || controller == null || controller.IsAtTitle || controller.IsPaused || controller.HasPendingSave || controller.Battle.IsPresenting) return;
            detailsText.text = $"{lastInspected.Name}\n攻击力 {lastInspected.Attack}　护盾力 {lastInspected.Defense}　回血力 {lastInspected.Support}\n\n"
                + BlessingSummary(lastInspected, true);
            detailsPanel.SetActive(true);
        }

        public static string DescribeSkill(SkillDefinition skill, bool full)
        {
            if (skill == null) return "无祝福";
            string operation = skill.triggers.Length == 0 ? "" : skill.triggers[0].action == BattleActionKind.Standby ? "静置"
                : skill.triggers[0].action == BattleActionKind.Rotate ? "旋转" : "翻面";
            return $"{skill.displayName} · {EquipmentRarityStyle.Name((EquipmentRarity)(int)skill.rarity)} · {operation}祝福\n{skill.description}";
        }

        public static string ProfessionName(string id)
        {
            switch (id) { case "melee": return "近战"; case "ranged": return "远程"; case "shield": return "盾卫"; case "support": return "辅助"; default: return "通用"; }
        }

        private static Text Label(Button button) => button.GetComponentInChildren<Text>(true);
    }
}
