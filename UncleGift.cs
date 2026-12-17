using System;
using HutongGames.PlayMaker;
using UnityEngine;

namespace Elektronika55
{
    // The watch as a present for a NEW game: a small box lies at a fixed spot (cfg giftX/Y/Z). It is made from the game's own
    // "holiday present" mesh and material (so it looks the same, only smaller: cfg giftSize = longest side in metres).
    // It lies at the cfg coordinates giftX/Y/Z (the player's house). If cfg giftAnchor names an object, it lies next to that
    // object instead, and the coordinates are only the fallback when no such object turns up within 40 s.
    // If the game's present cannot be found, a plain red box is used instead.
    // Look at it and press the game's Use key (F) to open it.
    // The controller only calls Tick while the player does not own the watch yet; afterwards this costs nothing.
    internal class UncleGift
    {
        public bool Delivered;
        public string Prompt;            // text to show while the player looks at the box, otherwise null
        public bool GameText;            // true when the prompt is written into the game's own interaction text
        // placement (set from the cfg right after construction)
        public float BoxYaw = 20f;
        public float NoteDX = 0.11f, NoteDY = 0.001f, NoteDZ = -0.07f, NoteYaw = 35f;     // the note's place relative to the box spot
        public bool Ready { get { return box != null; } }
        public Vector3 Spot { get { return spot; } }
        private float boxLift;

        private const string PromptText = "OLD GIFT FROM DAD";
        private Vector3 spot;
        private readonly float size;
        private readonly string anchor, note;
        private readonly float offset;
        private bool spotFound;
        private FsmString guiText, guiSub;
        private FsmBool guiUse;
        private bool ourText;
        private GameObject box;
        private Collider boxCollider;
        private bool looking;
        private int lookAt;                  // 0 nothing, 1 the box, 2 the note
        private GameObject paper;
        private Collider paperCollider;
        private readonly float noteSize;
        private float startAt = -1f;
        private float nextCheck;
        private Transform cam;
        private FsmBool playerStop;

        public UncleGift(Vector3 floorSpot, float longestSide, string anchorName, float sideOffset, string noteText, float noteLongest)
        {
            spot = floorSpot; size = longestSide; anchor = anchorName; offset = sideOffset; note = noteText; noteSize = noteLongest;
            PlayMakerGlobals g = PlayMakerGlobals.Instance;
            guiText = g.Variables.GetFsmString("GUIinteraction");
            guiUse = g.Variables.GetFsmBool("GUIuse");
            guiSub = g.Variables.GetFsmString("GUIsubtitle");
        }

        public void Tick(float now)
        {
            if (Delivered) return;

            if (box == null)
            {
                if (startAt < 0f) startAt = now + 5f;                  // let the game finish loading / the intro run
                if (now < startAt || now < nextCheck) return;
                nextCheck = now + 0.5f;
                if (!FindRig()) return;
                if (!spotFound)
                {
                    if (anchor == null || anchor.Length == 0) { }          // no anchor: the cfg coordinates are used at once
                    else if (!FindSpotByAnchor())
                    {
                        if (now < startAt + 40f) { nextCheck = now + 2f; return; }   // keep looking for a while
                        E55Log.Write("no object named like '" + anchor + "' found: using the cfg coordinates " + spot.ToString());
                    }
                    spotFound = true;
                }
                if (playerStop != null && playerStop.Value) { startAt = now + 3f; return; }   // player frozen (intro, sleep): wait
                box = MakeBox();
                boxCollider = box.GetComponentInChildren<Collider>();
                boxCollider.isTrigger = true;                           // you cannot bump into it, only look at it
                E55Log.Write("gift box placed at " + spot.ToString());
                try { MakePaper(); }
                catch (Exception e) { E55Log.Write("note failed: " + e.Message); if (paper != null) UnityEngine.Object.Destroy(paper); paper = null; paperCollider = null; }
                return;
            }

            if (now >= nextCheck)
            {
                nextCheck = now + 0.25f;
                int was = lookAt;
                lookAt = 0;
                // the ray is only cast when the player is close to the box
                if ((cam.position - spot).sqrMagnitude < 16f) lookAt = WhatIsLooked();
                looking = lookAt == 1;
                GameText = guiText != null && guiUse != null;
                if (lookAt == 2 && was != 2 && guiSub != null) guiSub.Value = note;      // exactly what the fridge note does
                Prompt = looking ? PromptText : (lookAt == 2 && guiSub == null ? note : null);
                if (!looking && ourText) ClearText();
                if (lookAt != 2 && was == 2 && guiSub != null && guiSub.Value == note) guiSub.Value = "";     // the note's text goes when the player looks away
            }
            if (looking && GameText)
            {
                guiText.Value = PromptText;        // written every frame, like the game's own objects do
                guiUse.Value = true;
                ourText = true;
            }
            if (looking && UsePressed()) Pick();
        }

        private void ClearText()
        {
            ourText = false;
            if (guiText != null && guiText.Value == PromptText) guiText.Value = "";
            if (guiUse != null) guiUse.Value = false;
        }

        private static string Letters(string n)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(n.Length);
            for (int i = 0; i < n.Length; i++) if (char.IsLetter(n[i])) sb.Append(char.ToLowerInvariant(n[i]));
            return sb.ToString();
        }

        // finds the object (shortest matching name wins), then puts the spot beside it on whatever surface is below
        private bool FindSpotByAnchor()
        {
            if (anchor == null || anchor.Length == 0) return false;
            UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(typeof(Transform));
            Transform best = null; int bestLen = int.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = (Transform)all[i];
                string n = Letters(t.name);
                if (n.IndexOf(anchor) < 0 || n.Length >= bestLen) continue;
                best = t; bestLen = n.Length;
            }
            if (best == null) return false;
            Vector3 side = best.right; side.y = 0f;
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            Vector3 p = best.position + side * offset;
            Vector3 floor = new Vector3(p.x, best.position.y, p.z);
            RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 0.6f, Vector3.down, 1.8f);
            float bestD = 1e9f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.isTrigger || c.transform.IsChildOf(best)) continue;
                if (hits[i].distance < bestD) { bestD = hits[i].distance; floor = hits[i].point; }
            }
            spot = floor;
            E55Log.Write("gift box next to '" + best.name + "' at " + best.position.ToString() + ", spot " + spot.ToString());
            return true;
        }

        private static bool UsePressed()
        {
            try { if (Input.GetButtonDown("Use")) return true; }          // the game's own "Use" button
            catch (Exception) { }
            return Input.GetKeyDown(KeyCode.F);
        }

        public static Transform FindCam()
        {
            GameObject p = GameObject.Find("PLAYER");
            if (p == null) return null;
            Transform c = p.transform.Find("Pivot/AnimPivot/Camera/FPSCamera/FPSCamera");
            if (c == null && Camera.main != null) c = Camera.main.transform;
            return c;
        }

        private bool FindRig()
        {
            if (cam != null) return true;
            cam = FindCam();
            if (cam == null) return false;
            playerStop = PlayMakerGlobals.Instance.Variables.GetFsmBool("PlayerStop");   // may be null: then we simply wait
            return true;
        }

        // 1 = looking at the box, 2 = at the note, 0 = neither (something solid in the way counts as neither)
        private int WhatIsLooked()
        {
            RaycastHit[] hits = Physics.RaycastAll(cam.position, cam.forward, 3f);
            float boxDist = 1e9f, paperDist = 1e9f, solidDist = 1e9f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c == boxCollider) boxDist = Mathf.Min(boxDist, hits[i].distance);
                else if (paperCollider != null && c == paperCollider) paperDist = Mathf.Min(paperDist, hits[i].distance);
                else if (!c.isTrigger) solidDist = Mathf.Min(solidDist, hits[i].distance);
            }
            if (boxDist < solidDist && boxDist <= paperDist) return 1;
            if (paperDist < solidDist) return 2;
            return 0;
        }

        // ---- the note: a small hand-made paper (two quads with a slightly curled corner) lying beside the box.
        // The Finnish handwriting is a picture, assets/note.png (edit it to change the text). Looking at the note shows the
        // English text through the game's subtitle, like the fridge note does.
        private void MakePaper()
        {
            float h = noteSize, w = h * 512f / 724f;          // the picture is 512 x 724
            const int nx = 4, nz = 6;
            Vector3[] v = new Vector3[(nx + 1) * (nz + 1) * 2];
            Vector2[] uv = new Vector2[v.Length];
            int per = (nx + 1) * (nz + 1);
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                {
                    float fx = (float)ix / nx, fz = (float)iz / nz;
                    float curl = Mathf.Max(0f, fx + fz - 1.1f);       // the far right corner lifts a little
                    float y = 0.0008f + 0.012f * curl * curl;
                    int k = iz * (nx + 1) + ix;
                    v[k] = new Vector3((fx - 0.5f) * w, y, (fz - 0.5f) * h);
                    uv[k] = new Vector2(fx, fz);
                    v[per + k] = new Vector3((fx - 0.5f) * w, y - 0.0006f, (fz - 0.5f) * h);
                    uv[per + k] = new Vector2(0.5f, 0.03f);          // underside: a blank spot of the picture
                }
            int[] tri = new int[nx * nz * 12];
            int t = 0;
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int a = iz * (nx + 1) + ix, b = a + (nx + 1), c = b + 1, d = a + 1;
                    tri[t++] = a; tri[t++] = b; tri[t++] = c; tri[t++] = a; tri[t++] = c; tri[t++] = d;                       // top (seen from above)
                    tri[t++] = per + a; tri[t++] = per + c; tri[t++] = per + b; tri[t++] = per + a; tri[t++] = per + d; tri[t++] = per + c;   // underside
                }
            Mesh mesh = new Mesh();
            mesh.name = "E55_note";
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();

            Shader sh = Shader.Find("Legacy Shaders/Diffuse");
            if (sh == null) sh = Shader.Find("Diffuse");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            Material mat = new Material(sh);
            byte[] noteBytes = E55Res.Read("note.png");
            if (noteBytes != null)
            {
                Texture2D tex = new Texture2D(4, 4, TextureFormat.RGB24, true);
                tex.LoadImage(noteBytes);
                tex.wrapMode = TextureWrapMode.Clamp;
                mat.mainTexture = tex;
            }
            else { mat.color = new Color(0.93f, 0.9f, 0.8f); E55Log.Write("note.png not found: plain paper"); }

            GameObject root = new GameObject("E55_Note");
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = root.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            BoxCollider bc = root.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.004f, 0f);
            bc.size = new Vector3(w, 0.012f, h);
            bc.isTrigger = true;                                      // never bumps into anything, only looked at
            root.transform.position = spot + new Vector3(NoteDX, NoteDY, NoteDZ);
            root.transform.rotation = Quaternion.Euler(0f, NoteYaw, 0f);
            paper = root;
            paperCollider = bc;
            E55Log.Write("note placed at " + root.transform.position.ToString());
        }

        // the player chose to have the watch from the start (menu): no box, no note
        public void Cancel()
        {
            if (box != null) UnityEngine.Object.Destroy(box);
            if (paper != null) UnityEngine.Object.Destroy(paper);
            if (ourText) ClearText();
            Delivered = true;
            Prompt = null;
        }

        private void Pick()
        {
            if (box != null) UnityEngine.Object.Destroy(box);
            if (paper != null) UnityEngine.Object.Destroy(paper);
            Delivered = true;
            Prompt = null;
            if (ourText) ClearText();
            E55State.Owned = true;
            E55State.Save();
            E55Log.Write("gift opened: the player now owns the watch");
        }

        // the game's own present: the "mesh" child of MISC/holiday present(...)  (seen with the look dump)
        private static Transform FindPresentMesh()
        {
            GameObject misc = GameObject.Find("MISC");
            if (misc == null) return null;
            Transform t = misc.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform c = t.GetChild(i);
                if (!c.name.StartsWith("holiday present")) continue;
                Transform m = c.Find("mesh");
                if (m != null && m.GetComponent<MeshFilter>() != null && m.GetComponent<MeshRenderer>() != null) return m;
            }
            return null;
        }

        // a small cardboard gift box with a sliding lid (near cube): the lid is a little wider than the body and covers its top third
        private GameObject MakeBox()
        {
            float s = size, Ht = size * 0.95f;
            GameObject root = new GameObject("E55_UncleGift");
            root.transform.position = spot;
            root.transform.rotation = Quaternion.Euler(0f, BoxYaw, 0f);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "base";
            UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.parent = root.transform;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = new Vector3(s * 0.94f, Ht * 0.96f, s * 0.94f);
            body.transform.localPosition = new Vector3(0f, Ht * 0.48f, 0f);
            body.GetComponent<Renderer>().sharedMaterial = CardboardMaterial();

            GameObject lid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lid.name = "lid";
            UnityEngine.Object.DestroyImmediate(lid.GetComponent<Collider>());
            lid.transform.parent = root.transform;
            lid.transform.localRotation = Quaternion.identity;
            lid.transform.localScale = new Vector3(s, Ht * 0.3f, s);
            lid.transform.localPosition = new Vector3(0f, Ht * 0.85f, 0f);
            lid.GetComponent<Renderer>().sharedMaterial = CardboardMaterial();

            BoxCollider bc = root.AddComponent<BoxCollider>();           // one collider for the whole box
            bc.center = new Vector3(0f, Ht * 0.5f, 0f);
            bc.size = new Vector3(s, Ht, s);

            boxLift = 0f;
            E55Log.Write("gift box = cardboard box with a sliding lid, width " + size.ToString("0.00") + " m");
            return root;
        }

        private static Material seamMat;
        private static Material SeamMaterial()
        {
            if (seamMat != null) return seamMat;
            Shader sh = Shader.Find("Legacy Shaders/Diffuse");
            if (sh == null) sh = Shader.Find("Diffuse");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            seamMat = new Material(sh);
            seamMat.color = new Color(0.22f, 0.16f, 0.1f);
            return seamMat;
        }

        // same mesh and material as the game's present, scaled so that its longest side is 'size' metres, lying on the floor
        private GameObject CopyPresent(Transform src)
        {
            Mesh mesh = src.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null) return null;
            mesh = CardboardMesh(mesh);          // the same shape, but with fresh UVs for the cardboard picture (the game's own UVs only pick colours)
            if (mesh == null) { E55Log.Write("the present mesh cannot be read: plain cardboard box"); return null; }

            GameObject root = new GameObject("E55_UncleGift");
            root.transform.position = spot;
            root.transform.rotation = Quaternion.Euler(270f, BoxYaw, 0f);      // the game's presents lie like this (mesh is Z-up)

            GameObject m = new GameObject("mesh");
            m.transform.parent = root.transform;
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            Vector3 ls = src.lossyScale;
            Bounds lb = mesh.bounds;
            float longest = Mathf.Max(lb.size.x * Mathf.Abs(ls.x), Mathf.Max(lb.size.y * Mathf.Abs(ls.y), lb.size.z * Mathf.Abs(ls.z)));
            float k = longest > 0.0001f ? size / longest : 1f;
            m.transform.localScale = new Vector3(ls.x * k, ls.y * k, ls.z * k);
            m.AddComponent<MeshFilter>().sharedMesh = mesh;
            m.AddComponent<MeshRenderer>().sharedMaterial = CardboardMaterial();
            BoxCollider bc = m.AddComponent<BoxCollider>();
            bc.center = lb.center;
            bc.size = lb.size;

            // stand it on the floor: find its lowest corner and lift by the difference
            float minY = 1e9f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = lb.center + new Vector3(((i & 1) == 0 ? -1f : 1f) * lb.extents.x, ((i & 2) == 0 ? -1f : 1f) * lb.extents.y, ((i & 4) == 0 ? -1f : 1f) * lb.extents.z);
                minY = Mathf.Min(minY, m.transform.TransformPoint(corner).y);
            }
            boxLift = spot.y - minY;
            root.transform.position = new Vector3(spot.x, spot.y + boxLift, spot.z);
            E55Log.Write("gift box = copy of the game's present (" + src.parent.name + "), longest side " + size.ToString("0.00") + " m, mesh " + mesh.name);
            return root;
        }

        private static Texture2D boxTex;
        private static Texture2D BoxTexture()
        {
            if (boxTex != null) return boxTex;
            byte[] b = E55Res.Read("box.png");
            if (b == null) return null;
            Texture2D t = new Texture2D(4, 4, TextureFormat.RGB24, true);
            if (!t.LoadImage(b)) return null;
            t.wrapMode = TextureWrapMode.Repeat;
            boxTex = t;
            return t;
        }

        private static Material cardMat;
        private static Material CardboardMaterial()
        {
            if (cardMat != null) return cardMat;
            Shader sh = Shader.Find("Legacy Shaders/Diffuse");
            if (sh == null) sh = Shader.Find("Diffuse");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            Material m = new Material(sh);
            Texture2D t = BoxTexture();
            if (t != null) m.mainTexture = t; else { m.color = new Color(0.62f, 0.52f, 0.38f); E55Log.Write("box.png missing: plain brown"); }
            cardMat = m;
            return m;
        }

        // flat-shaded copy of the mesh, each triangle mapped from its dominant axis (box-like projection), about one picture per half of the longest side
        // returns null if the game's mesh is not readable
        private static Mesh CardboardMesh(Mesh src)
        {
            Vector3[] v = src.vertices;
            int[] t = src.triangles;
            if (v == null || v.Length == 0 || t == null || t.Length == 0) return null;
            Bounds b = src.bounds;
            float tile = Mathf.Max(0.0001f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 0.5f);
            Vector3[] nv = new Vector3[t.Length];
            Vector3[] nn = new Vector3[t.Length];
            Vector2[] uv = new Vector2[t.Length];
            int[] nt = new int[t.Length];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], c = v[t[i + 1]], d = v[t[i + 2]];
                Vector3 n = Vector3.Cross(c - a, d - a).normalized;
                Vector3 an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = k == 0 ? a : (k == 1 ? c : d);
                    nv[i + k] = p; nn[i + k] = n; nt[i + k] = i + k;
                    if (an.x >= an.y && an.x >= an.z) uv[i + k] = new Vector2(p.y / tile, p.z / tile);
                    else if (an.y >= an.z) uv[i + k] = new Vector2(p.x / tile, p.z / tile);
                    else uv[i + k] = new Vector2(p.x / tile, p.y / tile);
                }
            }
            Mesh m = new Mesh();
            m.vertices = nv; m.normals = nn; m.uv = uv; m.triangles = nt;
            m.RecalculateBounds();
            return m;
        }

        // fallback: a small red wrapped box
        private GameObject PlainBox()
        {
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = "E55_UncleGift";
            b.transform.localScale = new Vector3(size, size * 0.39f, size * 0.67f);
            boxLift = size * 0.195f;
            b.transform.position = spot + new Vector3(0f, boxLift, 0f);
            b.transform.rotation = Quaternion.Euler(0f, BoxYaw, 0f);
            b.GetComponent<Renderer>().sharedMaterial = CardboardMaterial();
            AddStrip(b.transform, new Vector3(1.04f, 1.04f, 0.14f));
            AddStrip(b.transform, new Vector3(0.10f, 1.04f, 1.04f));
            return b;
        }

        private static void AddStrip(Transform parent, Vector3 localScale)
        {
            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.Destroy(s.GetComponent<Collider>());
            s.transform.parent = parent;
            s.transform.localPosition = Vector3.zero;
            s.transform.localRotation = Quaternion.identity;
            s.transform.localScale = localScale;
            s.GetComponent<Renderer>().material.color = new Color(0.9f, 0.78f, 0.25f);
        }
    }
}
