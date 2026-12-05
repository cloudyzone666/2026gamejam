using CardCards.Battle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CardCards.Run
{
    /// <summary>Presentation for the single adventure slot. RunController owns all persistence decisions.</summary>
    [DefaultExecutionOrder(-90)]
    public sealed class SaveMenuView : MonoBehaviour
    {
        [SerializeField] private GameObject titlePanel;
        [SerializeField] private Text titleSummary;
        [SerializeField] private Text titleMessage;
        [SerializeField] private Button continueRun;
        [SerializeField] private Button newRun;
        [SerializeField] private Button quitGame;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private Text pauseSummary;
        [SerializeField] private Text pauseMessage;
        [SerializeField] private Button resumeGame;
        [SerializeField] private Button saveAndReturn;
        [SerializeField] private Button saveAndQuit;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Text saveStatus;
        [SerializeField] private Button retrySave;
        [SerializeField] private GameObject confirmationPanel;
        [SerializeField] private Text confirmationText;
        [SerializeField] private Button confirmNewRun;
        [SerializeField] private Button cancelNewRun;

        private RunController controller;
        private bool bound;
        private bool confirmationOpen;
        private static int escapeHandledFrame = -1;

        public static bool EscapeHandledThisFrame => escapeHandledFrame == Time.frameCount;
        public bool IsConfirmationOpen => confirmationOpen;
        public bool IsMenuOpen => controller != null && (controller.IsAtTitle || controller.IsPaused || confirmationOpen);

        public void ApplyNavigationLayout()
        {
            // Keep the serialized reference for existing scenes; Esc still opens/closes the same menu.
            if (pauseButton != null) pauseButton.gameObject.SetActive(false);
        }

        public void Initialize(RunController owner)
        {
            controller = owner;
            ApplyNavigationLayout();
            foreach (Text label in GetComponentsInChildren<Text>(true))
            {
                label.font = BattleView.GetInterfaceFont();
                label.text = label.text.Replace("技能", "祝福");
            }
            if (!bound)
            {
                continueRun.onClick.AddListener(HandleContinue);
                newRun.onClick.AddListener(ConfirmNewRun);
                quitGame.onClick.AddListener(HandleQuit);
                resumeGame.onClick.AddListener(HandleResume);
                saveAndReturn.onClick.AddListener(HandleReturn);
                saveAndQuit.onClick.AddListener(HandleQuit);
                pauseButton.onClick.AddListener(HandlePause);
                retrySave.onClick.AddListener(HandleRetry);
                confirmNewRun.onClick.AddListener(HandleConfirmNewRun);
                cancelNewRun.onClick.AddListener(HandleCancelNewRun);
                bound = true;
            }
            confirmationOpen = false;
            Refresh();
        }

        public void Refresh()
        {
            if (controller == null) return;
            titlePanel.SetActive(controller.IsAtTitle);
            pausePanel.SetActive(controller.IsPaused && !controller.IsAtTitle);
            confirmationPanel.SetActive(confirmationOpen);
            continueRun.interactable = controller.CanContinue;
            newRun.interactable = !controller.HasPendingSave;
            quitGame.interactable = !controller.HasPendingSave;
            resumeGame.interactable = !controller.HasPendingSave;
            saveAndReturn.interactable = !controller.HasPendingSave;
            saveAndQuit.interactable = !controller.HasPendingSave;
            confirmNewRun.interactable = !controller.HasPendingSave;
            ApplyNavigationLayout();
            retrySave.gameObject.SetActive(controller.HasPendingSave && !confirmationOpen);
            titleSummary.text = controller.SaveSummary;
            pauseSummary.text = controller.SaveSummary;
            titleMessage.text = controller.MenuMessage;
            pauseMessage.text = controller.MenuMessage;
            saveStatus.text = controller.SaveStatusText;
            if (IsMenuOpen) transform.SetAsLastSibling();
            if (confirmationOpen) confirmationPanel.transform.SetAsLastSibling();
        }

        // Also used by the run ending's existing "new adventure" button.
        public void ConfirmNewRun()
        {
            if (controller == null || controller.HasPendingSave) return;
            confirmationOpen = true;
            confirmationText.text = "开始新冒险？\n\n当前祝福规则的冒险将重新开始，不能继续原进度。\n装备、角色与路线进度都会重新开始。\n旧规则存档保留在独立目录，不会被覆盖。";
            Refresh();
        }

        private void Update()
        {
            if (controller == null || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (!IsMenuOpen) return;
            escapeHandledFrame = Time.frameCount;
            if (confirmationOpen) HandleCancelNewRun();
            else if (controller.IsPaused) HandleResume();
        }

        private void LateUpdate()
        {
            // Inspection tooltips can reorder siblings; an open menu always stays above the game.
            if (IsMenuOpen) transform.SetAsLastSibling();
        }

        private void HandleContinue() { controller.ContinueRun(); Refresh(); }
        private void HandlePause() { controller.OpenPauseMenu(); Refresh(); }
        private void HandleResume() { controller.ClosePauseMenu(); Refresh(); }
        private void HandleReturn() { controller.SaveAndReturnToTitle(); Refresh(); }
        private void HandleQuit() { controller.SaveAndQuit(); Refresh(); }
        private void HandleRetry() { controller.RetrySave(); Refresh(); }
        private void HandleCancelNewRun() { confirmationOpen = false; Refresh(); }
        private void HandleConfirmNewRun()
        {
            confirmationOpen = false;
            controller.StartNewRun();
            Refresh();
        }
    }
}
