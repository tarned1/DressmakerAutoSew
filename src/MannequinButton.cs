using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressmakerAutoSew
{
    // Shared by the mod's buttons on the mannequin screen (Place all, Remove all, Recycle all).
    public static class MannequinButton
    {
        // Clones the game's mannequin-color button and puts the copy `slot` steps to its left.
        // Returns null if the game's button isn't there yet.
        public static GameObject Make(MonoBehaviour scene, string name, string tooltip, int slot, UnityAction onClick)
        {
            var picker = GameAccess.Member(scene, "mannequinColorPickerButton") as GameObject;
            if (picker == null)
                return null;

            GameObject copy = Object.Instantiate(picker, picker.transform.parent, false);
            copy.name = name;
            copy.SetActive(true);

            var button = copy.GetComponent<Button>();
            if (button != null)
            {
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(onClick);
            }
            var oldTooltip = copy.GetComponent("UiTooltip");
            if (oldTooltip != null)
                Object.Destroy(oldTooltip);
            copy.AddComponent<AutoSewTooltip>().Text = tooltip;

            var mine = copy.transform as RectTransform;
            var theirs = picker.transform as RectTransform;
            var seamRip = picker.transform.parent.Find("SeamRip") as RectTransform;
            Vector2 step = seamRip != null ? seamRip.anchoredPosition - theirs.anchoredPosition : new Vector2(125f, 0f);
            mine.anchoredPosition = theirs.anchoredPosition - step * slot;
            return copy;
        }

        // Puts a sprite on the button's "icon" picture and scales it.
        public static void SetIcon(GameObject button, Sprite sprite, float scale)
        {
            Transform icon = FindDeep(button.transform, "icon");
            Image image = icon != null ? icon.GetComponent<Image>() : null;
            if (image == null || sprite == null)
                return;
            image.sprite = sprite;
            image.preserveAspect = true;
            image.transform.localScale *= scale;
        }

        // Two copies of the icon crossed into an X: the original, plus a mirrored copy drawn behind it.
        // Made for diagonal pictures (like the seam ripper), where a mirror alone makes the X.
        public static void CrossIcon(GameObject button, float scale)
        {
            var rect = FindDeep(button.transform, "icon") as RectTransform;
            if (rect == null)
                return;
            var copy = Object.Instantiate(rect.gameObject, rect.parent, false).transform as RectTransform;
            Vector3 size = rect.localScale * scale;
            rect.localScale = size;
            copy.localScale = new Vector3(-size.x, size.y, size.z);
            copy.SetSiblingIndex(rect.GetSiblingIndex());
        }

        // One of the game's loaded sprites, by name, or null.
        public static Sprite FindSprite(string name)
        {
            foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sprite.name == name)
                    return sprite;
            return null;
        }

        // A child anywhere under root (including hidden ones) with this name, or null.
        public static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name)
                    return child;
            return null;
        }

        // Plays one of the game's sounds, named by its field on SoundController (e.g. "recyclePanel").
        public static void PlaySound(string field)
        {
            object sound = GameAccess.Member(GameAccess.Instance("SoundController"), field);
            var play = AccessTools.FirstMethod(AccessTools.TypeByName("EffectSoundBankExtenstions"),
                method => method.Name == "Play" && method.GetParameters().Length == 1);
            if (sound != null && play != null)
                play.Invoke(null, new[] { sound });
        }
        
        // Shows or hides one of the mod's controls; touches it only when that actually changes.
        public static void SetShown(GameObject control, bool shown)
        {
            if (control != null && control.activeSelf != shown)
                control.SetActive(shown);
        }
    }
}