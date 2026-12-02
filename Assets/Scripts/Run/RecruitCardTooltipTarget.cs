using CardCards.Battle;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CardCards.Run
{
    // Pointer inspection leaves the existing Button.onClick recruitment intact.
    public sealed class RecruitCardTooltipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IBookTooltipAnchor
    {
        private RunView view;
        private int choiceIndex;

        public RectTransform TooltipAnchor => transform as RectTransform;

        public void Bind(RunView owner, int index)
        {
            if (view != null) view.HideRecruitPreview(this);
            view = owner;
            choiceIndex = index;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (view != null) view.PreviewRecruit(choiceIndex, this, eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (view != null) view.HideRecruitPreview(this);
        }

        private void OnDisable()
        {
            if (view != null) view.HideRecruitPreview(this);
        }
    }
}
