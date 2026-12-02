using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DressmakerAutoSew
{
    // Shows a text in the game's hover label, like the game's own buttons. Used by AutoSew's buttons.
    public class AutoSewTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Text;
        bool _hovered;

        // Changes the text; if the mouse is on the button right now, shows the new text at once.
        public void SetText(string text)
        {
            Text = text;
            if (!_hovered)
                return;
            // The game's label ignores a second ShowLabel for the same button (and a click starts hiding it),
            // so make it forget which button it's on; then ShowLabel treats this as a fresh hover.
            object label = GameAccess.Member(GameAccess.Instance("GameManager"), "hoverLabel");
            if (label != null)
                GameAccess.SetMember(label, "_target", null);
            Show();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            Show();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            object label = GameAccess.Member(GameAccess.Instance("GameManager"), "hoverLabel");
            if (label != null)
                AccessTools.Method(label.GetType(), "HideLabel", new[] { typeof(GameObject) })
                    ?.Invoke(label, new object[] { gameObject });
        }

        void Show()
        {
            object label = GameAccess.Member(GameAccess.Instance("GameManager"), "hoverLabel");
            if (label != null)
                AccessTools.Method(label.GetType(), "ShowLabel")
                    ?.Invoke(label, new object[] { gameObject, Text });
        }
    }
}