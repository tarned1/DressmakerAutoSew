using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DressmakerAutoSew
{
    // A button in the cutting room's toolbar: recycles every cut piece that isn't on the mannequin,
    // like dropping each one in the game's bin. Needs a second click to confirm.
    public static class RecycleAll
    {
        const float TotalTime = 2f;     // seconds for the whole dress
        const float MaxDelay = 0.2f;    // longest wait between two pieces
        const float SoundGap = 0.2f;    // shortest time between two sounds
        const float ConfirmTime = 3f;   // how long the first click waits for the second
        const float FlyTime = 0.35f;    // how long one piece takes to fly into the bin
        const float FlyZ = -0.05f;      // height above the table while flying (smaller z = closer to the camera)
        const string Tip = "Recycle all cut pieces";

        static bool _running;
        static float _armedUntil;       // 0 = not armed; otherwise the time the first click expires
        static float _resetTipAt;       // 0 = nothing to reset; otherwise when a message goes back to the normal tooltip
        static GameObject _button;
        static AutoSewTooltip _tooltip;
        static int _flying;             // pieces in the air right now
        static float _nextSound;        // earliest time the next landing sound may play

        public static void Run()
        {
            if (_running)
                return;
            if (!GameAccess.SceneIs("CuttingRoom"))
            {
                Plugin.Log.LogInfo("Recycle all: not in the cutting room.");
                return;
            }

            List<object> pieces = RecyclablePieces();
            if (pieces.Count == 0)
            {
                Plugin.Log.LogInfo("Recycle all: nothing to recycle.");
                SetTip("There are no pieces to recycle");
                _resetTipAt = Time.time + ConfirmTime;
                return;
            }

            // First click: arm and ask for a second one.
            if (Time.time > _armedUntil)
            {
                _resetTipAt = 0f;
                _armedUntil = Time.time + ConfirmTime;
                SetTip("Click again to recycle " + pieces.Count + (pieces.Count == 1 ? " piece" : " pieces"));
                return;
            }

            // Second click in time: go.
            Disarm();
            _running = true;
            AutoPlace.Runner().StartCoroutine(RecycleRoutine(pieces));
        }

        // Runs every frame in the cutting room (called from AutoPlace.Tick, right after Cut all's).
        // Adds the button once per visit, and disarms it when the 3 seconds run out.
        public static void EnsureButton(MonoBehaviour room)
        {
            if (_button == null)
                MakeButton(room);
            MannequinButton.SetShown(_button, Plugin.Shows(Plugin.ShowRecycleAll));
            if (_armedUntil > 0f && Time.time > _armedUntil)
                Disarm();
            if (_resetTipAt > 0f && Time.time > _resetTipAt)
            {
                _resetTipAt = 0f;
                SetTip(Tip);
            }
        }

        static void Disarm()
        {
            _armedUntil = 0f;
            SetTip(Tip);
        }

        static void SetTip(string text)
        {
            if (_tooltip != null)
                _tooltip.SetText(text);
        }

        // A clone of the game's Scissors button, one step right of the last button (Cut all), with the bin's picture.
        static void MakeButton(MonoBehaviour room)
        {
            object field = GameAccess.Member(room, "discardFabricButton");
            Transform discard = field is Component component ? component.transform : (field as GameObject)?.transform;
            Transform bar = discard?.parent;
            Transform scissors = bar?.Find("Scissors");
            if (scissors == null)
                return;

            _button = Object.Instantiate(scissors.gameObject, bar, false);
            _button.name = "AutoSewRecycleAll";

            var button = _button.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(Run);

            var oldTooltip = _button.GetComponent("UiTooltip");
            if (oldTooltip != null)
                Object.Destroy(oldTooltip);
            _tooltip = _button.AddComponent<AutoSewTooltip>();
            _tooltip.Text = Tip;
            _armedUntil = 0f;

            Transform icon = MannequinButton.FindDeep(_button.transform, "SeamsVisible");
            Image image = icon != null ? icon.GetComponent<Image>() : null;
            Sprite bin = Icons.Get(Icons.RecycleAll);
            if (bin == null)
                bin = BinSprite();
            if (image == null || bin == null)
                Plugin.Log.LogWarning("Recycle all: couldn't set the bin's picture.");
            else
            {
                image.sprite = bin;
                image.preserveAspect = true;
                image.transform.localScale *= 0.85f;
                image.rectTransform.anchoredPosition += new Vector2(0f, 2f);
            }
            CutAll.PlaceAfterLast(bar, _button.transform as RectTransform);
        }

        // The game's recycle basket (it's hidden until you drag a piece, so we search hidden objects too).
        static Component FindBin()
        {
            System.Type type = AccessTools.TypeByName("DiscardBinUI");
            if (type == null)
                return null;
            foreach (Object found in Resources.FindObjectsOfTypeAll(type))
            {
                var bin = found as Component;
                if (bin != null && bin.gameObject.scene.IsValid())
                    return bin;
            }
            return null;
        }

        // The picture on the basket.
        static Sprite BinSprite()
        {
            Component bin = FindBin();
            if (bin == null)
                return null;
            Sprite last = null;
            foreach (Image image in bin.GetComponentsInChildren<Image>(true))
            {
                Plugin.Log.LogInfo("Recycle all: bin image '" + image.name + "' has sprite '"
                    + (image.sprite != null ? image.sprite.name : "none") + "'.");
                if (image.sprite != null)
                    last = image.sprite;
            }
            return last;
        }
        // Every cut piece that isn't on the mannequin and isn't being cut right now.
        static List<object> RecyclablePieces()
        {
            var pieces = new List<object>();
            object dress = GameAccess.Member(GameAccess.Instance("GameManager"), "activeDress");
            if (!(GameAccess.Member(dress, "PanelPieces") is IEnumerable panels))
                return pieces;
            foreach (object panel in panels)
                if (GameAccess.Bool(panel, "HasBeenCut") && !GameAccess.Bool(panel, "PlacedOnMannequin")
                    && !GameAccess.Bool(panel, "beingCut"))
                    pieces.Add(panel);
            return pieces;
        }

        // Shows the basket, sends the pieces flying into it one after another, waits for the last one, hides the basket.
        static IEnumerator RecycleRoutine(List<object> pieces)
        {
            float delay = Mathf.Min(TotalTime / pieces.Count, MaxDelay);
            Component bin = FindBin();
            int done = 0;
            _flying = 0;
            _nextSound = 0f;
            try
            {
                if (bin != null)
                    bin.gameObject.SetActive(true);
                Vector2 binScreen = bin != null ? ScreenPoint(bin.transform as RectTransform) : Vector2.zero;
                Vector3 target = OnTable(binScreen, Vector3.zero);

                foreach (object piece in pieces)
                {
                    if (!GameAccess.SceneIs("CuttingRoom"))
                        break;
                    if (!GameAccess.Bool(piece, "HasBeenCut") || GameAccess.Bool(piece, "PlacedOnMannequin"))
                        continue;

                    Launch(piece);
                    _flying++;
                    AutoPlace.Runner().StartCoroutine(Fly(piece, target));
                    done++;
                    yield return new WaitForSeconds(delay);
                }

                while (_flying > 0)
                    yield return null;
            }
            finally
            {
                if (bin != null)
                    bin.gameObject.SetActive(false);
                _running = false;
            }
            Plugin.Log.LogInfo("Recycle all: recycled " + done + " of " + pieces.Count + " pieces.");
        }

        // Takes a piece out of the menu and puts it in the room, right under its menu button.
        // A piece already lying in the room starts from where it is.
        static void Launch(object piece)
        {
            if (GameAccess.Bool(piece, "IsWorld3D"))
                return;
            var button = GameAccess.Member(piece, "InventoryButton") as Component;
            Vector2 screen = button != null ? ScreenPoint(button.transform as RectTransform) : Vector2.zero;
            AutoMeasure.InvokeRequired(piece, "ShowRepresentation3D", false, false, true);
            var world = GameAccess.Member(piece, "WorldObj") as GameObject;
            if (world != null)
                world.transform.position = OnTable(screen, world.transform.position);
        }

        // Moves one piece into the bin, speeding up and shrinking as it falls in; then recycles it.
        static IEnumerator Fly(object piece, Vector3 target)
        {
            try
            {
                var world = GameAccess.Member(piece, "WorldObj") as GameObject;
                if (world != null)
                {
                    Vector3 start = world.transform.position;
                    Vector3 size = world.transform.localScale;
                    for (float time = 0f; time < FlyTime; time += Time.deltaTime)
                    {
                        float k = time / FlyTime;
                        k *= k;
                        world.transform.position = Vector3.Lerp(start, target, k);
                        world.transform.localScale = size * Mathf.Lerp(1f, 0.3f, k);
                        yield return null;
                    }
                }
                AutoMeasure.InvokeRequired(piece, "UndoCut");
                AutoMeasure.InvokeRequired(piece, "ShowRepresentation2D", -1);
                if (Time.time >= _nextSound)
                {
                    _nextSound = Time.time + SoundGap;
                    MannequinButton.PlaySound("recyclePanel");
                }
            }
            finally
            {
                _flying--;
            }
        }

        // Where a UI element is on the screen, in pixels.
        static Vector2 ScreenPoint(RectTransform rect)
        {
            if (rect == null)
                return Vector2.zero;
            Canvas canvas = rect.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera uiCamera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.WorldToScreenPoint(uiCamera, rect.position);
        }

        // The point in the room under a screen point, at flying height.
        static Vector3 OnTable(Vector2 screen, Vector3 fallback)
        {
            var camera = GameAccess.Member(GameAccess.Instance("GameManager"), "mainCamera") as Camera;
            if (camera == null)
                return fallback;
            Ray ray = camera.ScreenPointToRay(screen);
            var height = new Plane(Vector3.forward, new Vector3(0f, 0f, FlyZ));
            return height.Raycast(ray, out float distance) ? ray.GetPoint(distance) : fallback;
        }
    }
}