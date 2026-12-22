using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DressmakerAutoSew
{
    // A button on the mannequin screen: takes every unstitched piece off the mannequin and back to the menu.
    public static class RemoveAll
    {
        const float TotalTime = 2f;   // seconds for the whole dress
        const float MaxDelay = 0.2f;  // longest wait between two pieces
        const float SoundGap = 0.2f;  // shortest time between two sounds

        static bool _running;
        static GameObject _button;
        static bool _buttonFailed;

        public static void Run()
        {
            if (_running)
                return;
            var scene = GameAccess.Find("MannequinScene") as MonoBehaviour;
            if (scene == null || !GameAccess.SceneIs("Mannequin"))
            {
                Plugin.Log.LogInfo("Remove all: not in the mannequin scene.");
                return;
            }
            object game = GameAccess.Instance("GameManager");
            if (GameAccess.Bool(game, "CurrentDressFinished"))
            {
                Plugin.Log.LogInfo("Remove all: the dress is finished.");
                return;
            }

            List<object> pieces = RemovablePieces(game);
            if (pieces.Count == 0)
            {
                Plugin.Log.LogInfo("Remove all: no unstitched pieces on the mannequin.");
                return;
            }

            _running = true;
            AutoPlace.Runner().StartCoroutine(RemoveRoutine(scene, game, pieces));
        }

        // Runs every frame on the mannequin screen (hooked in Plugin.cs). Adds the button once per visit.
        public static void Tick(MonoBehaviour __instance)
        {
            if (_button != null)
            {
                MannequinButton.SetShown(_button, Plugin.Shows(Plugin.ShowRemoveAll));
                return;
            }
            if (_buttonFailed)
                return;
            try
            {
                MakeButton(__instance);
            }
            catch (System.Exception ex)
            {
                _buttonFailed = true;
                Plugin.Log.LogWarning("Remove all: couldn't add the button: " + ex.Message);
            }
        }

        // Two steps left of the colour button, with the seam ripper's picture.
        static void MakeButton(MonoBehaviour scene)
        {
            _button = MannequinButton.Make(scene, "AutoSewRemoveAll", "Return unstitched pieces to the menu", 2, Run);
            Sprite custom = Icons.Get(Icons.RemoveAll);
            if (custom != null)
            {
                MannequinButton.SetIcon(_button, custom, 0.8f);
                return;
            }
            Transform seamRip = _button.transform.parent.Find("SeamRip");
            Transform icon = seamRip != null ? MannequinButton.FindDeep(seamRip, "icon") : null;
            Image image = icon != null ? icon.GetComponent<Image>() : null;
            if (image == null)
                Plugin.Log.LogWarning("Remove all: couldn't find the seam ripper's picture.");
            else
            {
                MannequinButton.SetIcon(_button, image.sprite, 1f);
                MannequinButton.CrossIcon(_button, 0.85f);
            }
        }
        
        // A cut piece that's lying in the room: not on the mannequin and not in the menu.
        static bool IsLoose(object panel)
        {
            return GameAccess.Bool(panel, "HasBeenCut")
                && !GameAccess.Bool(panel, "PlacedOnMannequin")
                && GameAccess.Bool(panel, "IsWorld3D");
        }

        // Loose pieces, plus the pieces the seam ripper would take off: on the mannequin, not stitched, nothing sewn onto them.
        static List<object> RemovablePieces(object game)
        {
            var removable = new List<object>();
            object dress = GameAccess.Member(game, "activeDress");
            if (!(GameAccess.Member(dress, "PanelPieces") is IEnumerable panels))
                return removable;
            var accessoriesOn = AccessTools.Method(dress.GetType(), "GetAccessoriesOnPanel");
            foreach (object panel in panels)
            {
                if (IsLoose(panel))
                {
                    removable.Add(panel);
                    continue;
                }
                if (!GameAccess.Bool(panel, "PlacedOnMannequin") || !GameAccess.Bool(panel, "VisibleOnMannequin")
                    || GameAccess.Bool(panel, "HasBeenStitched"))
                    continue;
                var accessories = accessoriesOn?.Invoke(dress, new[] { panel }) as ICollection;
                if (accessories != null && accessories.Count > 0)
                    continue;
                removable.Add(panel);
            }
            return removable;
        }

        static IEnumerator RemoveRoutine(MonoBehaviour scene, object game, List<object> pieces)
        {
            float delay = Mathf.Min(TotalTime / pieces.Count, MaxDelay);
            float nextSound = 0f;
            int done = 0;
            try
            {
                foreach (object piece in pieces)
                {
                    if (!GameAccess.SceneIs("Mannequin"))
                        break;
                    bool onBody = GameAccess.Bool(piece, "PlacedOnMannequin") && !GameAccess.Bool(piece, "HasBeenStitched");
                    if (!onBody && !IsLoose(piece))
                        continue;

                    AutoMeasure.InvokeRequired(piece, "ShowRepresentation2D", -1);
                    if (Time.time >= nextSound)
                    {
                        nextSound = Time.time + SoundGap;
                        MannequinButton.PlaySound("useSeamripper");
                    }
                    done++;
                    yield return new WaitForSeconds(delay);
                }

                if (done > 0 && GameAccess.SceneIs("Mannequin"))
                    AfterRemoving(scene);
            }
            finally
            {
                _running = false;
            }
            Plugin.Log.LogInfo("Remove all: took off " + done + " of " + pieces.Count + " pieces.");
        }

        // What the seam ripper does after taking a piece off: sew buttons, scores, and hide the "finish dress?" prompt.
        static void AfterRemoving(MonoBehaviour scene)
        {
            AccessTools.Method(scene.GetType(), "UpdateSewButtons")?.Invoke(scene, new object[] { true });
            AccessTools.Method(scene.GetType(), "UpdateScores")?.Invoke(scene, null);
            var prompt = GameAccess.Member(scene, "finishDressPrompt") as GameObject;
            if (prompt != null && prompt.activeSelf)
                prompt.SetActive(false);
        }
    }
}