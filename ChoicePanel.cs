using System;
using HutongGames.PlayMaker;
using MSCLoader;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Elektronika55
{
    // The one-time choice when the player has the game's own watch (the Torrox). The card is MSCLoader's own message box (ModUI), so it looks
    // exactly like the rest of the mod menus. While it is open the game is frozen (time and the player's look/walk, via the game's global
    // "PlayerStop" switch, the one the game uses itself in menus). The component exists only while the card is open.
    internal class ChoicePanel : MonoBehaviour
    {
        public delegate void ChoiceHandler(int which);
        public ChoiceHandler OnChoice;

        private float oldScale = 1f;
        private bool done, shown;
        private FsmBool playerStop, playerInMenu;
        private bool oldStop, oldInMenu;
        private GameObject dim;
        private CursorLockMode oldLock;
        private bool oldVisible;
        private List<Behaviour> looks = new List<Behaviour>();

        private void Awake()
        {
            oldScale = Time.timeScale;
            Time.timeScale = 0f;
            try
            {
                playerStop = PlayMakerGlobals.Instance.Variables.GetFsmBool("PlayerStop");
                if (playerStop != null) { oldStop = playerStop.Value; playerStop.Value = true; }
            }
            catch (Exception) { playerStop = null; }
            try
            {
                playerInMenu = PlayMakerGlobals.Instance.Variables.GetFsmBool("PlayerInMenu");   // the game's 'a menu is open' switch (may not exist)
                if (playerInMenu != null) { oldInMenu = playerInMenu.Value; playerInMenu.Value = true; }
            }
            catch (Exception) { playerInMenu = null; }
            try
            {
                // belt and braces: the player's mouse-look scripts are switched off while the card is open
                GameObject pl = GameObject.Find("PLAYER");
                if (pl != null)
                {
                    MonoBehaviour[] all = pl.GetComponentsInChildren<MonoBehaviour>(false);
                    for (int i = 0; i < all.Length; i++)
                        if (all[i] != null && all[i].enabled && all[i].GetType().Name == "MouseLook") { all[i].enabled = false; looks.Add(all[i]); }
                }
            }
            catch (Exception e) { E55Log.Write("mouse look not frozen: " + e.Message); }
            oldLock = Cursor.lockState; oldVisible = Cursor.visible;
            try
            {
                // the screen goes almost black behind the card (a canvas below MSCLoader's own, so the card stays bright)
                dim = new GameObject("Elektronika55Dim");
                Canvas c = dim.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = -5;
                GameObject img = new GameObject("Dim");
                img.transform.SetParent(dim.transform, false);
                Image im = img.AddComponent<Image>();
                im.color = new Color(0f, 0f, 0f, 0.9f);
                RectTransform rt = im.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            catch (Exception e) { E55Log.Write("dim failed: " + e.Message); }
        }

        private void OnDestroy()
        {
            Time.timeScale = oldScale > 0f ? oldScale : 1f;
            try { if (playerStop != null) playerStop.Value = oldStop; } catch (Exception) { }
            try { if (playerInMenu != null) playerInMenu.Value = oldInMenu; } catch (Exception) { }
            for (int i = 0; i < looks.Count; i++) if (looks[i] != null) looks[i].enabled = true;
            if (dim != null) UnityEngine.Object.Destroy(dim);
            Cursor.lockState = oldLock; Cursor.visible = oldVisible;
        }

        private void Update()
        {
            if (done) return;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;       // the mouse is free for the buttons (the game locks it again every frame)
            if (Time.timeScale != 0f) Time.timeScale = 0f;                        // something else (the game, MSCLoader) may set it back
            if (!shown)
            {
                shown = true;
                try
                {
                    MsgBoxBtn wear = ModUI.CreateMessageBoxBtn("1. WEAR THE TORROX", delegate { Finish(1); }, false);
                    MsgBoxBtn keep = ModUI.CreateMessageBoxBtn("2. KEEP OLD WATCH", delegate { Finish(2); }, false);
                    ModUI.ShowCustomMessage("After the fight with the drunk you pick up the watch. It looks suspiciously like the one Dad gave you. At least now you can show the old man you found it after all. You wipe the dirt off it and...", "The Torrox", new MsgBoxBtn[] { wear, keep });
                }
                catch (Exception e)
                {
                    E55Log.Write("choice card failed: " + e.Message + " (keys 1 / 2 still work)");
                }
            }
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) Press(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) Press(2);
        }

        // a key press clicks the matching button of MSCLoader's box (so the box closes too); if the button cannot be found, just finish
        private void Press(int which)
        {
            try
            {
                string label = which == 1 ? "WEAR THE TORROX" : "KEEP OLD WATCH";
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(Button));
                for (int i = 0; i < all.Length; i++)
                {
                    Button b = all[i] as Button;
                    if (b == null || !b.gameObject.activeInHierarchy) continue;
                    Text t = b.GetComponentInChildren<Text>();
                    if (t != null && t.text != null && t.text.ToUpperInvariant().IndexOf(label) >= 0) { b.onClick.Invoke(); return; }
                }
                E55Log.Write("choice card: button '" + label + "' not found, finishing without it");
            }
            catch (Exception e) { E55Log.Write("choice card key press failed: " + e.Message); }
            Finish(which);
        }

        private void LateUpdate()
        {
            if (done) return;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;       // after the game's own scripts, which lock it every frame
        }

        private void Finish(int which)
        {
            if (done) return;
            done = true;
            E55Log.Write("choice card answered: " + which);
            if (OnChoice != null) OnChoice(which);
            UnityEngine.Object.Destroy(this);
        }
    }
}
