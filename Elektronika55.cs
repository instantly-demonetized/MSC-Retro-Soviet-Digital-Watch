// Elektronika 55 - a wrist watch for My Summer Car (MSCLoader).  Version 1.1
// (v0.1 and v0.7 worked in game; everything newer is NOT TESTED yet)
//
// Hold U to raise the watch, and while holding it press:
//    6 = backlight     7 = alarm (open / switch on-off / stop ringing; [ ] change the time)     8 = stopwatch (start / stop)
// Lower the watch and it is back on the main screen.
//
// Everything (model, dial, note, logo) is inside the DLL. Optional in <game folder>\Mods\Assets\Elektronika55\ : Elektronika55.cfg, melodies\*.ogg, loose copies of e55.obj / face.png / note.png (they win over the built-in ones)
// Log: <game folder>\Elektronika55_log.txt
//
// Written in old C# style on purpose (the game runs an old Mono).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

using MSCLoader;
using UnityEngine;

namespace Elektronika55
{
    public class Elektronika55Mod : Mod
    {
        public override Game SupportedGames { get { return Game.MySummerCar_And_MyWinterCar; } }
        public override string ID { get { return "Elektronika55"; } }
        public override string Name { get { return "Retro Soviet Digital Watch (Elektronika 55)"; } }
        public override string Author { get { return "id3m"; } }
        internal const string Ver = "1.2s";      // the one place the version is written: add " build N" here while testing
        public override string Version { get { return Ver; } }
        public override byte[] Icon { get { return E55Logo.Png(); } }
        public override string Description { get { return "Soviet digital wrist watch with alarm, stopwatch and backlight. Hold the watch key, then 6 = mode, 7 = light, 8 = stopwatch, 9 = alarm on/off or stopwatch reset."; } }

        public override void ModSetup()
        {
            SetupFunction(Setup.ModSettings, Mod_Settings);
            SetupFunction(Setup.OnLoad, Mod_OnLoad);
            // "new game" callback: looked up by name, so a MSCLoader without it still builds (then a new game
            // simply gives the watch at once)
            try
            {
                Setup ns = (Setup)Enum.Parse(typeof(Setup), "OnNewGame");
                SetupFunction(ns, Mod_OnNewGame);
            }
            catch (Exception) { }
        }

        private void Mod_Settings()
        {
            E55Options.Create();
        }

        private void Mod_OnLoad()
        {
            E55Log.Write("Elektronika 55 v" + Ver);
            EnsureController();
        }

        private void Mod_OnNewGame()
        {
            E55State.NewGamePending = true;
            E55State.TorroxSeen = false; E55State.WearTorrox = false;                    // a new game: no Torrox yet
            EnsureController();
        }

        private static void EnsureController()
        {
            if (GameObject.Find("Elektronika55Controller") != null) return;
            GameObject go = new GameObject("Elektronika55Controller");
            go.AddComponent<WatchController>();
        }
    }

    internal static class E55Log
    {
        private static string path;
        public static void Write(string s)
        {
            try
            {
                if (path == null) path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Elektronika55_log.txt");
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\r\n");
            }
            catch (Exception) { }
        }
    }

    // user settings, kept in Elektronika55.cfg  (plain text, one "name = value" per line)
    internal class WatchSettings
    {
        public float posX = -0.022f, posY = 0.00503f, posZ = 0f;      // move, in the watch's own units
        public float rotX = 1075.676f, rotY = -9.24898f, rotZ = 716.623f;      // turn, degrees
        public float scale = 0.89095f;            // 1 = automatic size (placement is fixed now: edit these in the cfg by hand)
        public bool lockToWrist = true;     // ride on the arm's own wrist bone instead of the stock watch's place: far from the map centre
                                            // the game rounds every object's position on its own, so anything sitting at its own place shivers
                                            // against the arm. On the bone's own place the rounding is the same one, so the watch holds still.
                                            // Set locktowrist = 0 in the cfg to go back to the stock watch's place.
        public int version = 0;             // cfg format; settings other than the placement are only read from version 5 on
        public int secondsStep = 10;        // main screen: the small digits change in steps of this many game seconds
        public float minRedraw = 0.08f;     // the screen picture is redrawn at most this often (real seconds)
        public float screenScale = 1f;    // size of the screen picture: 0.5 = half (cheaper), 1 = full
        public float alarmCheckSeconds = 30f; // lowered watch with the alarm on: look at the clock this often (real seconds)
        public bool colonBlink = true;
        public bool mipmaps = true;
        public int aniso = 8;
        public float mipBias = 0f;
        public bool flatGlass = true;       // paint the LCD glass one flat colour (the photo's grain shimmers)
        public float dialLift = 0.003f;     // how far the face floats in front of the case (model units)
        public float screenLift = 0.001f;   // how far the screen floats in front of the face (only matters at the screen's edge)
        public bool startWithWatch = false; // menu option: the player has the watch from the start (no present box)
        public float giftYaw = 345f, noteDX = -0.0075f, noteDY = 0.001f, noteDZ = 0.1003f, noteYaw = 35f;
        public bool hourlyBeep = false;     // two short beeps on the full game hour (menu option)
        public float lightSeconds = 3f;
        public float lightIntensity = 0.12f;
        public float lightBoost = 1.12f;    // (no longer used)
        public float flickerPower = 0.8f;    // set by the menu: 1 = the digits nearly vanish, the backlight dips hard, digits glitch
        public float flickerSeconds = 45f;  // the screen now and then fades / flickers for half a second: about once per this many raised seconds (0 = never)
        public int strap = 0;                // set by the menu: 0 black, 1 olive, 2 navy, 3 tartan (Highlander; was grey linen), (4 was sand, removed in 1.1), 5 orange, 6 red, 7 Finnish stripes, 8 brown canvas, 9 leather, 10 the player's own picture (strap.png)
        public float wearAmount = 1f;        // set by the menu: how fast use wears the watch (0 = never)
        public float wander = 0.25f;         // set by the menu: how much the LCD contrast drifts through the day (0 = never)
        public float lightDark = 0.3f, lightBright = 1.0f;   // surroundings brighter than lightBright: the backlight does (almost) nothing; darker than lightDark: full glow
        public float lightGlow = 0.8f;      // how bright the screen glows (dim green) with the light on
        public float volume = 0.6f;
        public float alarmSeconds = 20f;
        public float melodyChance = 0.35f;  // chance per alarm of playing a melody (.ogg file) instead of the Morse S beeps
        // where the present box lies in a new game (world position of the floor spot) and its longest side in metres
        public float giftX = -1.7868f, giftY = 0.0309f, giftZ = 6.9265f;   // the player's house yard
        public float giftSize = 0.075f;
        public string giftAnchor = ""; // empty = the box lies at giftX/Y/Z; otherwise it is put next to the object whose name (letters only, lower case) contains this (shortest name wins)
        public float giftOffset = 0.35f;     // metres to the side of that object
        public string giftNote = "I know you lost the Torrox I gave you for coming of age. I said you shouldn't wear it at the disco. Now, as punishment, you have to wear this watch until you find it. Dad.";   // subtitle when you look at the note
        public float noteSize = 0.06f;      // longest side of the note in metres
        public int antiAliasing = 0;        // 0 = leave the game's own setting; 2 / 4 / 8 = ask for that much multisampling (whole game!)
        public float alarmViewSeconds = 5f; // (no longer used: modes change with button 6 only)
        public int alarmStepMinutes = 10;
        public int timerStepSeconds = 60;
        public bool weekdayFromPC = false;  // weekday mark from the PC calendar instead of the game's day
        public string watchKey = "U";
        public KeyCode alarmUpKey = KeyCode.RightBracket;
        public KeyCode alarmDownKey = KeyCode.LeftBracket;

        public static string Dir
        {
            get { return Path.Combine(Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Mods"), "Assets"), "Elektronika55"); }
        }
        public static string FilePath { get { return Path.Combine(Dir, "Elektronika55.cfg"); } }

        private static float F(string s, float def)
        {
            float r;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            return def;
        }

        private static KeyCode K(string s, KeyCode def)
        {
            try { return (KeyCode)Enum.Parse(typeof(KeyCode), s, true); }
            catch (Exception) { return def; }
        }

        public static WatchSettings Load()
        {
            WatchSettings s = new WatchSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                string[] lines = File.ReadAllLines(FilePath);
                // an old cfg (before version 5) keeps only the placement: its other settings were tuned for older builds
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim();
                    if (l.StartsWith("version")) { int eq0 = l.IndexOf('='); if (eq0 > 0) s.version = (int)F(l.Substring(eq0 + 1).Trim(), 0f); }
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim();
                    if (l.Length == 0 || l[0] == '#') continue;
                    int eq = l.IndexOf('=');
                    if (eq < 0) continue;
                    string k = l.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = l.Substring(eq + 1).Trim();
                    bool placement = k == "posx" || k == "posy" || k == "posz" || k == "rotx" || k == "roty" || k == "rotz" || k == "scale" || k == "locktowrist";
                    if (!placement && s.version < 5) continue;
                    if (k == "posx") s.posX = F(v, s.posX);
                    else if (k == "posy") s.posY = F(v, s.posY);
                    else if (k == "posz") s.posZ = F(v, s.posZ);
                    else if (k == "rotx") s.rotX = F(v, s.rotX);
                    else if (k == "roty") s.rotY = F(v, s.rotY);
                    else if (k == "rotz") s.rotZ = F(v, s.rotZ);
                    else if (k == "scale") s.scale = F(v, s.scale);
                    else if (k == "locktowrist") s.lockToWrist = F(v, 1f) != 0f;
                    else if (k == "screenscale") s.screenScale = Mathf.Clamp(F(v, s.screenScale), 0.5f, 1f);
                    else if (k == "alarmcheckseconds") s.alarmCheckSeconds = Mathf.Clamp(F(v, s.alarmCheckSeconds), 1f, 120f);
                    else if (k == "secondsstep") s.secondsStep = Mathf.Clamp((int)F(v, s.secondsStep), 1, 30);
                    else if (k == "minredraw") s.minRedraw = Mathf.Max(0.02f, F(v, s.minRedraw));
                    else if (k == "colonblink") s.colonBlink = F(v, 1f) != 0f;
                    else if (k == "mipmaps") s.mipmaps = F(v, 1f) != 0f;
                    else if (k == "aniso") s.aniso = Mathf.Clamp((int)F(v, s.aniso), 1, 16);
                    else if (k == "mipbias") s.mipBias = F(v, s.mipBias);
                    else if (k == "flatglass") s.flatGlass = F(v, 1f) != 0f;
                    else if (k == "diallift") s.dialLift = F(v, s.dialLift);
                    else if (k == "screenlift") s.screenLift = F(v, s.screenLift);
                    else if (k == "flickerseconds") s.flickerSeconds = Mathf.Max(0f, F(v, s.flickerSeconds));
                    else if (k == "lightseconds") s.lightSeconds = F(v, s.lightSeconds);
                    else if (k == "lightintensity") s.lightIntensity = F(v, s.lightIntensity);
                    else if (k == "lightboost") s.lightBoost = F(v, s.lightBoost);
                    else if (k == "lightdark") s.lightDark = F(v, s.lightDark);
                    else if (k == "lightbright") s.lightBright = F(v, s.lightBright);
                    else if (k == "lightglow") s.lightGlow = Mathf.Clamp(F(v, s.lightGlow), 0.1f, 2f);
                    else if (k == "volume") s.volume = Mathf.Clamp01(F(v, s.volume));
                    else if (k == "melodychance") s.melodyChance = Mathf.Clamp01(F(v, s.melodyChance));
                    else if (k == "giftx") s.giftX = F(v, s.giftX);
                    else if (k == "gifty") s.giftY = F(v, s.giftY);
                    else if (k == "giftz") s.giftZ = F(v, s.giftZ);
                    else if (k == "giftyaw") s.giftYaw = F(v, s.giftYaw);
                    else if (k == "notedx") s.noteDX = F(v, s.noteDX);
                    else if (k == "notedy") s.noteDY = F(v, s.noteDY);
                    else if (k == "notedz") s.noteDZ = F(v, s.noteDZ);
                    else if (k == "noteyaw") s.noteYaw = F(v, s.noteYaw);
                    else if (k == "giftanchor") s.giftAnchor = v.Trim().ToLowerInvariant();
                    else if (k == "giftoffset") s.giftOffset = Mathf.Clamp(F(v, s.giftOffset), 0f, 3f);
                    else if (k == "giftnote") s.giftNote = v;
                    else if (k == "notesize") s.noteSize = Mathf.Clamp(F(v, s.noteSize), 0.02f, 0.3f);
                    else if (k == "giftsize") s.giftSize = Mathf.Clamp(F(v, s.giftSize), 0.02f, 0.5f);
                    else if (k == "antialiasing") s.antiAliasing = (int)F(v, 0f);
                    else if (k == "alarmseconds") s.alarmSeconds = Mathf.Max(1f, F(v, s.alarmSeconds));
                    else if (k == "alarmviewseconds") s.alarmViewSeconds = Mathf.Max(1f, F(v, s.alarmViewSeconds));
                    else if (k == "alarmstepminutes") s.alarmStepMinutes = Mathf.Clamp((int)F(v, s.alarmStepMinutes), 1, 60);
                    else if (k == "weekdayfrompc") s.weekdayFromPC = F(v, 0f) != 0f;
                    else if (k == "watchkey") s.watchKey = v;
                    else if (k == "alarmupkey") s.alarmUpKey = K(v, s.alarmUpKey);
                    else if (k == "alarmdownkey") s.alarmDownKey = K(v, s.alarmDownKey);
                }
            }
            catch (Exception e) { E55Log.Write("cfg read failed: " + e.Message); }
            return s;
        }
    }

    // The on-screen message box. A separate component so that it costs nothing while it is switched off.
    internal class StatusHud : MonoBehaviour
    {
        public WatchController Owner;

        private void OnGUI()
        {
            if (Owner == null) return;
            string text = Owner.HudText();
            if (text == null) return;
            GUI.color = Color.white;
            GUI.Box(new Rect(10, 10, 600, 20 + 18 * (text.Split('\n').Length)), "");
            GUI.Label(new Rect(18, 14, 590, 400), text);
        }
    }

    public class WatchController : MonoBehaviour
    {
        // where the game's own watch sits (measured with the F7 dump); used when it cannot be read
        private static readonly Vector3 StockPos = new Vector3(0.104659796f, 0.0164940134f, 0.21886462f);
        private static readonly Vector3 StockEuler = new Vector3(286.83197f, 136.526f, 346.6174f);
        private static readonly Vector3 StockScale = new Vector3(0.6f, 0.6f, 0.6f);
        // middle of the stock watch (case + strap) and its width, in the same units
        private static readonly Vector3 StockCenter = new Vector3(-0.0019f, -0.0044f, -0.0085f);
        private const float StockWidth = 0.0609f;

        private const string BreathPath = "Pivot/AnimPivot/Camera/FPSCamera/FPSCamera/Watch/Animate/BreathAnim";

        private WatchSettings cfg;
        private KeyCode watchKey = KeyCode.U;
        private string status = "";
        private float statusUntil;
        private StatusHud hud;

        // scene objects
        private Transform breath;
        private Transform stock;
        private GameObject mount;       // sits where the stock watch sits
        private Transform model;        // the watch itself
        private Transform visual;       // the object that is switched on and off: the watch mesh when it rides the wrist bone, else the model
        private Shader litShader, plainShader;
        private Color litColor, baseColor = Color.white;
        private float flick = 1f, flickStart = -1f, nextFlick;
        private Material faceMat, screenMat;
        private Texture2D screenTex;
        private LcdPainter painter;
        private WatchLogic logic;
        private E55Audio audio;
        private float autoScale = 0.05f;
        private float nextSearch, nextOptions;
        private float nextBackground;
        private float nextUi;
        private bool built;
        private bool hudOn;
        private bool bgSleeping;
        private MeshRenderer watchR;
        private UncleGift gift;
        private float promptAt;

        // state
        private bool wasHeld;
        private bool failed;
        private long shownSig;
        private bool haveShown;
        private float lastRedraw = -10f;
        private float lightUntil;
        private bool lightApplied;

        private void Start()
        {
            cfg = WatchSettings.Load();
            try { watchKey = (KeyCode)Enum.Parse(typeof(KeyCode), cfg.watchKey, true); }
            catch (Exception) { watchKey = KeyCode.U; }

            hud = gameObject.AddComponent<StatusHud>();
            hud.Owner = this;
            hud.enabled = false;
            hudOn = false;

            E55Log.Write("---- start, version " + Elektronika55Mod.Ver);
            bool stateFound = E55State.Load();
            if (!stateFound)
            {
                E55State.Save();         // first launch of the mod: from now on the state is on disk (existing games own the watch)
                E55Log.Write("first launch: state file created, watch owned");
            }
        }

        private void Say(string s, float seconds)
        {
            status = s;
            statusUntil = Time.realtimeSinceStartup + seconds;
            SetHud(true);
        }

        private void SetHud(bool on)
        {
            if (hud == null || on == hudOn) return;
            hudOn = on;
            hud.enabled = on;
        }

        // text for the on-screen box, or null when there is nothing to show
        public string HudText()
        {
            return Time.realtimeSinceStartup < statusUntil ? status : null;
        }

        // ------------------------------------------------------------------ building the watch
        private bool Build()
        {
            if (breath == null)
            {
                GameObject player = GameObject.Find("PLAYER");
                if (player == null) return false;
                breath = player.transform.Find(BreathPath);
                if (breath == null) return false;
            }

            string[] objLines = E55Res.Lines("e55.obj");
            byte[] faceBytes = E55Res.Read("face.png");
            if (objLines == null) throw new Exception("the model (e55.obj) is missing from the DLL");
            if (faceBytes == null) throw new Exception("the dial picture (face.png) is missing from the DLL");

            // the game's own watch: copy its place, then keep it hidden
            stock = breath.Find("WristwatchHand");
            Vector3 pos = StockPos, euler = StockEuler, scl = StockScale;
            if (stock != null)
            {
                pos = stock.localPosition;
                euler = stock.localEulerAngles;
                scl = stock.localScale;
            }

            ObjLoader obj = ObjLoader.Load(objLines);
            autoScale = StockWidth / Mathf.Max(0.0001f, obj.CaseSize.x);
            E55Log.Write("model loaded, case size " + obj.CaseSize.ToString() + ", auto scale " + autoScale.ToString("0.#####"));

            mount = new GameObject("E55Mount");
            mount.transform.parent = breath;
            mount.transform.localPosition = pos;
            mount.transform.localEulerAngles = euler;
            mount.transform.localScale = scl;

            GameObject m = new GameObject("E55Model");
            m.transform.parent = mount.transform;
            model = m.transform;

            E55Log.Write("game anti-aliasing = " + QualitySettings.antiAliasing + "x");
            if (cfg.antiAliasing == 2 || cfg.antiAliasing == 4 || cfg.antiAliasing == 8)
            {
                if (QualitySettings.antiAliasing < cfg.antiAliasing)
                {
                    QualitySettings.antiAliasing = cfg.antiAliasing;
                    E55Log.Write("anti-aliasing raised to " + QualitySettings.antiAliasing + "x");
                }
            }

            // v0.5: case, face and screen are ONE mesh (three materials), so nothing can move against anything else.
            Material steel = MakeSteel();
            GameObject watchGo;
            if (obj.Dial != null)
            {
                // the face: a picture that never changes
                Texture2D faceTex = new Texture2D(2, 2, TextureFormat.ARGB32, cfg.mipmaps);
                if (!faceTex.LoadImage(faceBytes)) throw new Exception("face.png could not be read");
                SetupTexture(faceTex);
                faceMat = MakeDiffuse(faceTex);
                E55Log.Write("face picture " + faceTex.width + "x" + faceTex.height);

                // the screen: a small separate picture, the only thing that is redrawn
                painter = new LcdPainter(faceTex.GetPixels32(), faceTex.width, faceTex.height, cfg.flatGlass, cfg.screenScale);
                screenTex = new Texture2D(painter.Width, painter.Height, TextureFormat.RGB24, cfg.mipmaps);
                SetupTexture(screenTex);
                screenTex.SetPixels32(painter.Work);
                screenTex.Apply(cfg.mipmaps);
                screenMat = MakeDiffuse(screenTex);
                // backlight = the screen glows dim green by itself (a self-lit shader); no lamp, so nothing else is lit
                plainShader = screenMat.shader;
                litShader = FindShader(new string[] { "Legacy Shaders/Self-Illumin/Diffuse", "Self-Illumin/Diffuse", "Sprites/Default" });
                litColor = new Color(0.55f * cfg.lightGlow, 1f * cfg.lightGlow, 0.62f * cfg.lightGlow, 1f);
                E55Log.Write("backlight shader: " + (litShader != null ? litShader.name : "none found (colour only)"));
                E55Log.Write("screen picture " + screenTex.width + "x" + screenTex.height);

                float fw = faceTex.width, fh = faceTex.height;
                float u0 = LcdPainter.GlassX0 / fw, u1 = (LcdPainter.GlassX0 + LcdPainter.GlassW) / fw;
                float vTop = 1f - LcdPainter.GlassY0 / fh, vBottom = 1f - (LcdPainter.GlassY0 + LcdPainter.GlassH) / fh;
                // the face has a hole under the screen, 6 picture pixels smaller than the screen on every side
                Mesh glued = obj.BuildGlued(u0, vBottom, u1, vTop, 6f / fw, 6f / fh, cfg.dialLift, cfg.screenLift);
                watchGo = NewPart("Watch", glued, 0f);
                watchR = watchGo.GetComponent<MeshRenderer>();
                obj.SplitStrap(glued, ObjLoader.StrapVisible);
                watchR.sharedMaterials = new Material[] { steel, faceMat, screenMat, MakeNylon() };
                E55Log.Write("glued mesh: " + glued.vertexCount + " vertices, " + glued.subMeshCount + " sub-meshes");
            }
            else
            {
                watchGo = NewPart("Watch", obj.Case, 0f);
                watchR = watchGo.GetComponent<MeshRenderer>();
                watchR.sharedMaterial = steel;
            }
            NoShadows(watchR);

            // sound and the watch's brain
            audio = new E55Audio();
            ApplyOptions();
            audio.Init(gameObject, cfg.volume);      // on the mod's own always-active object (the watch's parents may be switched off)
            audio.LoadMelodies(Path.Combine(WatchSettings.Dir, "melodies"), cfg.melodyChance);
            logic = new WatchLogic(cfg, audio);

            // same layer as the arm, otherwise the arm camera does not draw it
            SetLayer(mount, breath.gameObject.layer);

            ApplyPose();
            visual = model;
            if (cfg.lockToWrist) LockToWrist();
            haveShown = false;
            lightApplied = false;
            wasHeld = false;
            GameClock.Reset();
            GameClock.Refresh();
            built = true;
            playerFsm = FindPlayerFsm();
            E55Log.Write(playerFsm != null ? "game watch button handling found" : "game watch button handling NOT found: the watch key U is read directly");
            E55Log.Write("watch built under " + breath.name + ", layer " + breath.gameObject.layer);
            return true;
        }

        // no shadows on or from the watch: on something this small the game's shadow map only makes noise
        private static void NoShadows(Renderer r)
        {
            r.receiveShadows = false;
            try
            {
                PropertyInfo p = typeof(Renderer).GetProperty("shadowCastingMode");
                if (p != null) p.SetValue(r, Enum.ToObject(p.PropertyType, 0), null);      // 0 = Off
                else
                {
                    PropertyInfo c = typeof(Renderer).GetProperty("castShadows");
                    if (c != null) c.SetValue(r, false, null);
                }
            }
            catch (Exception e) { E55Log.Write("shadows off failed: " + e.Message); }
        }

        private GameObject NewPart(string name, Mesh mesh, float lift)
        {
            GameObject go = new GameObject(name);
            go.transform.parent = model;
            go.transform.localPosition = new Vector3(0f, 0f, lift);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private void SetupTexture(Texture2D t)
        {
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = cfg.mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear;
            t.anisoLevel = cfg.aniso;
            t.mipMapBias = cfg.mipBias;
        }

        private static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++) SetLayer(go.transform.GetChild(i).gameObject, layer);
        }

        private static Shader FindShader(string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Shader s = Shader.Find(names[i]);
                if (s != null) return s;
            }
            return null;
        }

        private Material MakeSteel()
        {
            Shader sh = FindShader(new string[] { "Legacy Shaders/Diffuse", "Diffuse", "Standard" });
            Material mat = new Material(sh);
            mat.color = new Color(0.55f, 0.56f, 0.58f);
            return mat;
        }

        private Material strapMat;
        private int strapShown = -1;

        // muted, dyed-nylon colours (a real strap is never a pure primary)
        private static Color StrapColor(int i)
        {
            switch (i)
            {
                case 1: return new Color(0.30f, 0.32f, 0.22f);       // olive drab
                case 2: return new Color(0.12f, 0.16f, 0.27f);       // navy
                case 3: return new Color(0.40f, 0.41f, 0.42f);       // grey
                case 5: return new Color(0.74f, 0.37f, 0.14f);       // orange
                case 6: return new Color(0.46f, 0.15f, 0.14f);       // brick red
                default: return new Color(0.11f, 0.11f, 0.12f);      // black (a little blue, like the real thing)
            }
        }

        // Finnish-style woven pattern (7), drawn on a grid of 8-pixel cells (the weave rib is one cell): 32 cells along the strap, 64 across,
        // the same top and bottom. Bands from the edge: blue edge, red points, blue line, dots, blue line, then rows of tall stepped
        // diamonds (blue core, red, white rings). Our own drawing in the folk style, not a copy of any particular design.
        private static Color PatternCell(int cu, int cv)
        {
            Color B = new Color(0.06f, 0.20f, 0.45f), R = new Color(0.62f, 0.13f, 0.12f), W = new Color(0.80f, 0.81f, 0.83f);
            int r = cv < 32 ? cv : 63 - cv;
            if (r <= 1) return B;
            if (r == 2) return W;
            if (r <= 6)
            {
                int k = r - 3;                                        // 0..3: the red points widen away from the edge
                return Mathf.Abs((cu % 8) - 3.5f) <= k + 0.5f ? R : W;
            }
            if (r == 7 || r == 11) return B;
            if (r == 8 || r == 10 || r == 12) return W;
            if (r == 9) return (cu % 2 == 0) ? B : W;
            float dr = 31.5f - r;                                     // 0.5 in the middle .. 18.5 at the outer row of the zone
            float d = Mathf.Abs((cu % 16) - 7.5f) + dr * 0.45f;
            if (d >= 8.5f) return W;
            int ring = (int)d % 4;
            return ring == 0 ? B : (ring == 3 ? W : R);
        }

        // across the strap (v 0..1): the colour of the dyed yarn (styles other than 7 only; 7 is the pattern above)
        private static Color StrapAcross(int style, float v)
        {
            return StrapColor(style);
        }

        // NATO-style nylon: a fine herringbone weave with raised edges, painted in the strap colour; 256 x 512 pixels
        // (u along the strap, v across it). Made again when the menu's strap colour changes.
        // Straps 0..9 are pictures (assets\strapN.jpg; 7 is the embroidered Finnish pattern, 256 x 512, repeating along the strap); 10 is the player's own
        // picture, strap.png (or strap.jpg) in Mods\Assets\Elektronika55: left to right runs along the strap and repeats, top to bottom
        // runs across its width once. A missing or unreadable file falls through to the drawn version below (black for 10).
        private Texture2D LoadStrapPicture(int style)
        {
            string name = style == 10 ? "strap.png" : "strap" + style + ".jpg";
            byte[] b;
            if (style == 10)
            {
                // the player's own strap.png, then strap.jpg; with neither (no Assets folder at all), the Finnish flag built into the DLL
                b = E55Res.ReadLoose("strap.png");
                if (b == null) { name = "strap.jpg"; b = E55Res.ReadLoose(name); }
                if (b == null)
                {
                    name = "strap.png";
                    b = E55Res.Read(name);
                    if (b != null) E55Log.Write("custom strap: no strap.png or strap.jpg in " + WatchSettings.Dir + ": the built-in Finnish flag is used");
                }
            }
            else b = E55Res.Read(name);
            if (b == null)
            {
                if (style == 10) E55Log.Write("custom strap: no strap.png or strap.jpg in " + WatchSettings.Dir + ", and no built-in flag");
                else E55Log.Write("strap picture " + name + " is not in the mod: the drawn version is used");
                return null;
            }
            if (style != 10) E55Log.Write("strap picture " + name + " loaded (" + b.Length + " bytes)");
            Texture2D t = new Texture2D(4, 4, TextureFormat.RGB24, true);
            if (!t.LoadImage(b))
            {
                E55Log.Write("strap picture " + name + " could not be read");
                UnityEngine.Object.Destroy(t);
                return null;
            }
            t.wrapMode = StrapOnce(style) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = cfg.aniso;
            return t;
        }

        // The nylon pictures (black, navy, orange, red) are used once: the picture covers the visible stub of strap, from the case outward
        // (ObjLoader.StrapVisible long, the strap's full width across), and its last column carries on under the arm. All the other
        // pictures repeat along the strap, StrapRepeat long each.
        private const float StrapRepeat = 0.351f;
        private static bool StrapOnce(int style) { return style == 0 || style == 2 || style == 5 || style == 6; }
        private static bool StrapCanvas(int style) { return style == 1 || style == 3 || style == 8; }
        // how many times bigger the weave is drawn: olive, grey linen and brown (the owner asked for 2.5 to 3 times); sand stays as it was
        // sand: 2 times, so that the visible strap (1.7 pictures long at 1) lies inside one picture and its joining line is not seen
        // (13 Nov, after the owner's look in the game: olive and grey linen bigger again, 4.5 times; brown stays at 3)
        private const float BigWeave = 3f, SandWeave = 2f, HugeWeave = 4.5f, TartanWeave = 2.5f;    // tartan (3): the twill is drawn 2.5 times bigger so that it can be seen
        // leather (plain, no stitching; the picture is the grain turned 90 degrees and cut 288 x 459): 2 times, the same reason as sand
        private static float WeaveZoom(int style) { return (style == 9) ? SandWeave : ((style == 1) ? HugeWeave : (style == 3 ? TartanWeave : (style == 8 ? BigWeave : 1f))); }

        // How strongly the picture's own light and dark detail is turned into relief, and how shiny each kind of strap is
        private static float StrapBump(int style) { return style == 9 ? 0.7f : (style == 3 ? 1.6f : StrapCanvas(style) ? 0.8f : (style == 7 ? 1.6f : (style == 10 ? 0.6f : 0.9f))); }
        private static void StrapShine(int style, out float spec, out float shin)
        {
            if (style == 9) { spec = 0.30f; shin = 0.45f; }                  // leather
            else if (StrapCanvas(style)) { spec = 0.05f; shin = 0.15f; }     // cloth: nearly matte
            else if (style == 7 || style == 10) { spec = 0.15f; shin = 0.25f; }
            else { spec = 0.22f; shin = 0.28f; }                             // nylon: a soft sheen
        }

        // A relief (normal map) worked out from the picture's brightness: the weave, the cloth threads and the leather grain catch the
        // light. Written so that both ways this Unity can read it agree (x in red and alpha, y in green, z in blue).
        // Pictures over 2 million pixels (a big custom one) get none, to keep the change of strap quick.
        private Texture2D MakeNormalMap(Texture2D src, int style)
        {
            int w = src.width, h = src.height;
            if (w * h > 2000000) return null;
            Color32[] px = src.GetPixels32();
            float[] lum = new float[w * h];
            for (int i = 0; i < lum.Length; i++) lum[i] = (px[i].r * 0.30f + px[i].g * 0.59f + px[i].b * 0.11f) / 255f;
            float[] gx = new float[w * h], gy = new float[w * h];
            double sum = 0;
            for (int y = 0; y < h; y++)
            {
                int ym = y > 0 ? y - 1 : 0, yp = y < h - 1 ? y + 1 : h - 1;
                for (int x = 0; x < w; x++)
                {
                    int xm = x > 0 ? x - 1 : 0, xp = x < w - 1 ? x + 1 : w - 1;
                    float dx = lum[y * w + xp] - lum[y * w + xm];
                    float dy = lum[yp * w + x] - lum[ym * w + x];
                    gx[y * w + x] = dx; gy[y * w + x] = dy;
                    sum += dx * dx + dy * dy;
                }
            }
            float k = StrapBump(style) / ((float)Math.Sqrt(sum / (w * h)) + 0.0001f);      // the average slope comes out the same for every picture
            Color32[] o = new Color32[w * h];
            for (int i = 0; i < o.Length; i++)
            {
                float nx = -gx[i] * k, ny = -gy[i] * k;
                float nz = 1f / Mathf.Sqrt(nx * nx + ny * ny + 1f);
                nx *= nz; ny *= nz;
                byte bx = (byte)Mathf.Clamp(nx * 127.5f + 127.5f, 0f, 255f);
                o[i] = new Color32(bx, (byte)Mathf.Clamp(ny * 127.5f + 127.5f, 0f, 255f), (byte)Mathf.Clamp(nz * 127.5f + 127.5f, 0f, 255f), bx);
            }
            Texture2D n = new Texture2D(w, h, TextureFormat.ARGB32, true);
            n.SetPixels32(o);
            n.Apply(true);
            n.wrapMode = src.wrapMode;
            n.filterMode = FilterMode.Trilinear;
            n.anisoLevel = cfg.aniso;
            return n;
        }

        private Texture2D MakeNylonTexture(int style)
        {
            Texture2D photo = LoadStrapPicture(style);          // 7 too: the embroidered Finnish picture (assets\strap7.jpg); the drawn pattern below is the fallback
            if (photo != null) return photo;
            int W = 256, H = 512;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, true);
            Color32[] px = new Color32[W * H];
            System.Random r = new System.Random(55);
            Color[] across = new Color[H];
            for (int y = 0; y < H; y++) across[y] = StrapAcross(style, (y + 0.5f) / H);
            for (int y = 0; y < H; y++)
            {
                float edge = (y < 10 || y >= H - 10) ? 0.86f : 1f;            // the woven edge is a little darker
                for (int x = 0; x < W; x++)
                {
                    int half = (x / 32) % 2;                                   // the herringbone turns every 32 pixels
                    int d = half == 0 ? (x + y) : (x - y + 4 * H);
                    float g = (d % 8) / 7f;                                    // a rib every 8 pixels
                    float val = (0.62f + 0.34f * g * g + (float)(r.NextDouble() - 0.5) * 0.07f) / 0.78f * edge;
                    Color c = style == 7 ? PatternCell(x / 8, y / 8) : across[y];
                    px[y * W + x] = new Color32((byte)Mathf.Clamp(c.r * val * 255f, 0f, 255f), (byte)Mathf.Clamp(c.g * val * 255f, 0f, 255f), (byte)Mathf.Clamp(c.b * val * 255f, 0f, 255f), 255);
                }
            }
            t.SetPixels32(px);
            t.Apply(true);
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = cfg.aniso;
            return t;
        }

        // The strap's own material: the game's bumped specular shader if it has one (relief and shine), else plainer ones. The log
        // says which was found.
        private Material MakeNylon()
        {
            Shader sh = FindShader(new string[] { "Legacy Shaders/Bumped Specular", "Legacy Shaders/Bumped Diffuse", "Legacy Shaders/Diffuse", "Diffuse", "Standard", "Unlit/Texture" });
            Material m = new Material(sh);
            m.color = Color.white;
            E55Log.Write("strap shader: " + sh.name + (m.HasProperty("_BumpMap") ? " (relief)" : " (no relief)") + (m.HasProperty("_SpecColor") ? " (shine)" : " (no shine)"));
            strapMat = m;
            FillStrap(m, cfg.strap);
            return m;
        }

        private void ChangeStrap()
        {
            FillStrap(strapMat, cfg.strap);
        }

        private void FillStrap(Material m, int style)
        {
            strapShown = style;
            Texture oldMain = m.mainTexture;
            Texture oldBump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            Texture2D tex = MakeNylonTexture(style);
            Vector2 scale = StrapOnce(style) ? new Vector2(1f, 1f) : new Vector2(ObjLoader.StrapVisible / StrapRepeat, 1f);
            Vector2 offset = new Vector2(0f, 0f);
            float zoom = WeaveZoom(style);
            if (zoom > 1f)
            {
                // a bigger weave: less of the picture across the strap and along it, taken from the middle of the width
                scale = new Vector2(scale.x / zoom, scale.y / zoom);
                offset = new Vector2(0f, (1f - 1f / zoom) * 0.5f);
            }
            m.mainTexture = tex;
            m.mainTextureScale = scale;
            m.mainTextureOffset = offset;
            if (m.HasProperty("_BumpMap"))
            {
                Texture2D bumpSrc = tex;
                int bumpStyle = style;
                Vector2 bumpScale = scale, bumpOffset = offset;
                Texture2D weave = null;
                if (style == 10)
                {
                    // the player's own picture only gives the colour: its relief is always that of the coffee brown strap's weave
                    weave = LoadStrapPicture(8);
                    if (weave != null)
                    {
                        float z8 = WeaveZoom(8);
                        bumpSrc = weave; bumpStyle = 8;
                        bumpScale = new Vector2(ObjLoader.StrapVisible / StrapRepeat / z8, 1f / z8);
                        bumpOffset = new Vector2(0f, (1f - 1f / z8) * 0.5f);
                    }
                }
                m.SetTexture("_BumpMap", MakeNormalMap(bumpSrc, bumpStyle));
                m.SetTextureScale("_BumpMap", bumpScale);
                m.SetTextureOffset("_BumpMap", bumpOffset);
                if (weave != null) UnityEngine.Object.Destroy(weave);
            }
            if (m.HasProperty("_SpecColor"))
            {
                float spec, shin;
                StrapShine(style, out spec, out shin);
                m.SetColor("_SpecColor", new Color(spec, spec, spec, 1f));
                m.SetFloat("_Shininess", shin);
            }
            if (oldMain != null) UnityEngine.Object.Destroy(oldMain);
            if (oldBump != null) UnityEngine.Object.Destroy(oldBump);
        }

        private Material MakeDiffuse(Texture2D tex)
        {
            Shader sh = FindShader(new string[] { "Legacy Shaders/Diffuse", "Diffuse", "Standard", "Unlit/Texture" });
            Material mat = new Material(sh);
            mat.color = Color.white;
            mat.mainTexture = tex;
            return mat;
        }

        // ------------------------------------------------------------------ placing it
        private void ApplyPose()
        {
            if (model == null) return;
            float s = autoScale * cfg.scale;
            model.localPosition = StockCenter + new Vector3(cfg.posX, cfg.posY, cfg.posZ);
            model.localRotation = Quaternion.Euler(cfg.rotX, cfg.rotY, cfg.rotZ);
            model.localScale = new Vector3(s, s, s);
        }

        // ------------------------------------------------------------------ holding still on the wrist
        // Far from the middle of the map the game can only keep a position in steps of about a tenth of a millimetre, and it rounds every
        // object on its own. Two objects standing apart therefore shiver against each other by about a pixel, the arm's own bones included.
        // Two objects standing on the SAME spot get the very same rounding and never shiver. So the watch is moved onto the wrist bone's own
        // spot, and the step from that spot to where the watch is seen is baked into the mesh instead, where no rounding happens.
        // What stays: the skin around the watch is pulled by several bones at once, and those still shiver against each other.
        private void LockToWrist()
        {
            try
            {
                if (breath == null || watchR == null) return;
                Transform w = watchR.transform;
                Transform bone = FindWristBone(w);
                if (bone == null) { E55Log.Write("wrist bone not found: the watch keeps the stock watch's place"); return; }
                if (!Under(breath, bone) || !Under(breath, w)) { E55Log.Write("wrist bone is not under the arm: the watch keeps the stock watch's place"); return; }

                MeshFilter mf = w.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                Vector3[] vs = mesh != null ? mesh.vertices : null;
                if (vs == null || vs.Length == 0) { E55Log.Write("no mesh to move onto the bone: the watch keeps the stock watch's place"); return; }

                // where the watch sits as seen from the bone. Worked out from the local steps only (small numbers), not through the world.
                Matrix4x4 M = RelativeTo(breath, bone).inverse * RelativeTo(breath, w);
                Matrix4x4 N = M.inverse.transpose;
                for (int i = 0; i < vs.Length; i++) vs[i] = M.MultiplyPoint3x4(vs[i]);
                Vector3[] ns = mesh.normals;
                bool haveNormals = ns != null && ns.Length == vs.Length;
                if (haveNormals) for (int i = 0; i < ns.Length; i++) ns[i] = N.MultiplyVector(ns[i]).normalized;
                mesh.vertices = vs;
                if (haveNormals) mesh.normals = ns;

                // the arm is a mirrored object (its scale is negative), so the baked mesh is mirrored too and its faces must be turned round
                float det = Det3(M);
                if (det < 0f)
                {
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        int[] tr = mesh.GetTriangles(s);
                        for (int i = 0; i + 2 < tr.Length; i += 3) { int t = tr[i]; tr[i] = tr[i + 2]; tr[i + 2] = t; }
                        mesh.SetTriangles(tr, s);
                    }
                }
                mesh.RecalculateBounds();

                w.parent = bone;
                w.localPosition = Vector3.zero;
                w.localRotation = Quaternion.identity;
                w.localScale = Vector3.one;
                w.gameObject.layer = bone.gameObject.layer;
                visual = w;
                E55Log.Write("watch moved onto the wrist bone " + bone.name + " (faces turned round: " + (det < 0f) + ")");
            }
            catch (Exception e)
            {
                E55Log.Write("moving the watch onto the wrist bone failed: " + e.Message + " (the watch keeps the stock watch's place)");
            }
        }

        // the arm's own bone nearest the watch: by the usual path first, then, failing that, the nearest bone of the arm's skinned mesh
        private Transform FindWristBone(Transform watchT)
        {
            Transform b = breath.Find("hand 1/Armature/Bone/Bone_001");
            if (b != null) return b;
            SkinnedMeshRenderer[] skins = breath.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Vector3 at = watchT.position;
            Transform best = null;
            float bestDist = 0f;
            for (int i = 0; i < skins.Length; i++)
            {
                Transform[] bones = skins[i].bones;
                if (bones == null) continue;
                for (int j = 0; j < bones.Length; j++)
                {
                    if (bones[j] == null) continue;
                    float d = (bones[j].position - at).sqrMagnitude;
                    if (best == null || d < bestDist) { best = bones[j]; bestDist = d; }
                }
            }
            if (best != null) E55Log.Write("wrist bone found by distance: " + best.name + " (" + (Mathf.Sqrt(bestDist) * 100f).ToString("0.0") + " cm from the watch)");
            return best;
        }

        private static bool Under(Transform root, Transform t)
        {
            for (Transform x = t; x != null; x = x.parent) if (x == root) return true;
            return false;
        }

        // the place of t as seen from root, built out of the local steps between them
        private static Matrix4x4 RelativeTo(Transform root, Transform t)
        {
            Matrix4x4 m = Matrix4x4.identity;
            for (Transform x = t; x != null && x != root; x = x.parent)
                m = Matrix4x4.TRS(x.localPosition, x.localRotation, x.localScale) * m;
            return m;
        }

        private static float Det3(Matrix4x4 m)
        {
            return m.m00 * (m.m11 * m.m22 - m.m12 * m.m21)
                 - m.m01 * (m.m10 * m.m22 - m.m12 * m.m20)
                 + m.m02 * (m.m10 * m.m21 - m.m11 * m.m20);
        }

        // ------------------------------------------------------------------ every frame
        // Lowered watch: one key check per frame, and nothing else unless the alarm is on, in which case the clock
        // is looked at once every alarmCheckSeconds (30 s). Raised watch: the screen is redrawn only when
        // something on it changed, at most every minRedraw seconds.
        private void Update()
        {
            if (failed) return;
            try
            {
                if (audio != null) audio.Pump();
                float optNow = Time.realtimeSinceStartup;
                if (optNow >= nextOptions)
                {
                    nextOptions = optNow + 1f;                 // the menu is only open while the game is paused: once a second is plenty
                    ApplyOptions();
                    if (cfg.startWithWatch && !E55State.Owned) GiveWatchNow();
                    ApplyWorn();
                    WatchGameTorrox();
                }
                if (E55State.NewGamePending) HandleNewGame();
                if (!E55State.Owned) { GiftFrame(); return; }

                if (!built)
                {
                    float t = Time.realtimeSinceStartup;
                    if (t < nextSearch) return;
                    nextSearch = t + 1f;
                    breath = null; stock = null;
                    if (!Build()) return;
                }

                if (wear > 0f && GameClock.SleepFlag) { wear = 0f; wearLowered = 0f; E55Log.Write("slept: wear reset"); }
                // the watch is up exactly when the game's own arm is up (its "PlayerFunctions" FSM is raising or holding the watch), so the
                // watch key is whatever the player set in the game's controls; U is read directly only if that FSM is not found
                bool held = playerFsm != null ? GameWatchHeld() : E55Options.KeyHeld(watchKey);
                if (forcedOffAt > 0f && Time.realtimeSinceStartup >= forcedOffAt) FinishForcedRaise();
                if (forcedUntil > 0f)
                {
                    // first pick-up: the arm goes up by itself for a moment (see StartForcedRaise)
                    if (Time.realtimeSinceStartup < forcedUntil)
                    {
                        held = true;
                        if (!forcedStarted) StartForcedRaise();
                    }
                    else { forcedUntil = 0f; EndForcedRaise(); }
                }
                if (TorroxNow()) held = false;          // the player wears the Torrox: the game's own watch, nothing of mine
                if (held != wasHeld)
                {
                    wasHeld = held;
                    if (held) OnRaise(); else OnLower();
                }

                if (held) RaisedFrame();
                else if (hudOn || logic.NeedsBackground) LoweredFrame();
            }
            catch (Exception e)
            {
                failed = true;
                Say("Elektronika 55 stopped: " + e.Message, 20f);
                E55Log.Write("ERROR " + e.ToString());
            }
        }

        // a new game: no watch yet (it is in the present box), alarm back to default
        private void HandleNewGame()
        {
            E55State.NewGamePending = false;
            if (choicePanel != null) { UnityEngine.Object.Destroy(choicePanel); choicePanel = null; }
            choosing = false;
            wear = 0f; wearLowered = 0f; forcedUntil = 0f; forcedStarted = false; forcedOffAt = 0f; forcedActivated.Clear();
            E55State.Owned = cfg.startWithWatch;           // menu option: have the watch from the start
            E55State.AlarmH = 7; E55State.AlarmM = 0; E55State.AlarmOn = false; E55State.TimerSet = 300;
            E55State.Save();
            if (logic != null) logic.ResetForNewGame();
            gift = null;
            if (wasHeld) { wasHeld = false; if (logic != null) OnLower(); }
            if (visual != null) visual.gameObject.SetActive(E55State.Owned);        // in the box, or on the wrist
            E55Log.Write("new game or menu reset: watch owned = " + E55State.Owned);
        }

        // menu option 'start with the watch': the box and the note vanish, the watch is on the wrist
        private void GiveWatchNow()
        {
            if (gift != null) gift.Cancel();
            gift = null;
            E55State.Owned = true;
            E55State.Save();
            if (visual != null) visual.gameObject.SetActive(true);
            E55Log.Write("watch given at once (menu option)");
        }

        // only runs while the player does not own the watch yet
        private void GiftFrame()
        {
            if (gift == null)
            {
                gift = new UncleGift(new Vector3(cfg.giftX, cfg.giftY, cfg.giftZ), cfg.giftSize, cfg.giftAnchor, cfg.giftOffset, cfg.giftNote, cfg.noteSize);
                gift.BoxYaw = cfg.giftYaw; gift.NoteDX = cfg.noteDX; gift.NoteDY = cfg.noteDY; gift.NoteDZ = cfg.noteDZ; gift.NoteYaw = cfg.noteYaw;
            }
            float now = Time.realtimeSinceStartup;
            gift.Tick(now);
            if (gift.Prompt != null && !gift.GameText && now >= promptAt) { promptAt = now + 0.2f; Say(gift.Prompt, 0.4f); }   // fallback when the game's own text is not reachable
            else if (hudOn && now >= statusUntil) SetHud(false);
            if (gift.Delivered)
            {
                gift = null;
                if (visual != null) visual.gameObject.SetActive(true);
                forcedUntil = Time.realtimeSinceStartup + 3.5f;
            }
        }

        private void RaisedFrame()
        {
            float now = Time.realtimeSinceStartup;
            if (hudOn && now >= statusUntil) SetHud(false);
            if (forcedUntil <= 0f) wear = Mathf.Min(1.5f, wear + (now - wearTick) * WearPerSecond);
            wearTick = now;
            if (stock != null && stock.gameObject.activeSelf) { NoteTorrox(); stock.gameObject.SetActive(false); }     // the game may switch it on a moment late
            if (choosing && choicePanel == null) OpenChoice();

            GameClock.Refresh();
            logic.Tick();

            if (logic.Buttons()) nextUi = 0f;
            if (logic.LightRequested) { audio.Beep(); lightUntil = Time.time + cfg.lightSeconds; lightW = BacklightStrength(); lightApplied = false; }
            ApplyLight(Time.time < lightUntil);
            if (cfg.flickerSeconds > 0f || We() > 0.05f) Flicker(now);
            ApplyInk(now);

            if (now >= nextUi)
            {
                nextUi = now + 0.04f;
                UpdateScreen();
            }
        }

        private void LoweredFrame()
        {
            float now = Time.realtimeSinceStartup;
            if (hudOn && now >= statusUntil) SetHud(false);
            if (!logic.NeedsBackground) return;

            // one yes/no read per frame (only while an alarm is on): the moment a sleep starts, look at once
            bool due = now >= nextBackground || (!bgSleeping && GameClock.SleepFlag);
            if (!due) return;
            nextBackground = now + logic.Poll();
            bgSleeping = GameClock.Sleeping;
        }

        // ---- wear: the more the watch is used, the more the LCD misbehaves. Every raise adds a little, every raised second adds
        // a little; it heals very slowly while the watch is down (lazily, worked out at the next raise) and sleeping resets it.
        private const float WearPerRaise = 0.05f, WearPerSecond = 0.006f, WearHealPerSecond = 1f / 2400f;
        private float wear, wearLowered, wearTick;
        private bool forcedStarted;
        private float forcedOffAt;
        private System.Collections.Generic.List<GameObject> forcedActivated = new System.Collections.Generic.List<GameObject>();

        // How the game raises its watch (read from the log of build 5): the "PlayerFunctions" FSM waits for the WATCH button, then switches
        // the watch objects on, plays the clip "hand_watch_on" on the Animate object, and while the button is held waits in "Watch ON".
        // Letting go plays "hand_watch_off" and switches the objects off again. The button itself cannot be sent from here, so for the
        // first pick-up the same two clips are played directly, and the game's own FSM is left alone (it stays in "Initiate").
        private void StartForcedRaise()
        {
            forcedStarted = true;
            try
            {
                Transform animate = breath != null ? breath.parent : null;
                if (animate == null) { E55Log.Write("forced raise: no Animate object"); return; }
                forcedActivated.Clear();
                // start at whatever holds the watch: riding the wrist bone it hangs under the arm's own bones, which also have to be on
                Transform from = (visual != null && visual != model && visual.parent != null) ? visual.parent : animate;
                for (Transform t = from; t != null && !t.gameObject.activeInHierarchy; t = t.parent)
                    if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); forcedActivated.Add(t.gameObject); }
                Animation a = animate.GetComponent<Animation>();
                if (a != null) a.Play("hand_watch_on");
                E55Log.Write("forced raise started (switched on " + forcedActivated.Count + " objects)");
            }
            catch (Exception e) { E55Log.Write("forced raise failed: " + e.Message); }
        }

        private PlayMakerFSM playerFsm;

        private PlayMakerFSM FindPlayerFsm()
        {
            try
            {
                Transform t = breath;
                for (int i = 0; i < 6 && t != null; i++, t = t.parent)
                {
                    PlayMakerFSM[] f = t.GetComponents<PlayMakerFSM>();
                    for (int k = 0; k < f.Length; k++)
                        if (f[k].FsmName == "PlayerFunctions") return f[k];
                }
            }
            catch (Exception) { }
            return null;
        }

        // the game's arm is up: raising ("Anim on") or held ("Watch ON" / "Watch ON 2")
        private bool GameWatchHeld()
        {
            string s = playerFsm.ActiveStateName;
            return s == "Anim on" || s == "Watch ON" || s == "Watch ON 2";
        }

        // the player's own button handling is idle ("Initiate") unless the player is raising the watch themselves
        private bool GameWatchIdle()
        {
            try { return playerFsm == null || playerFsm.ActiveStateName == "Initiate"; }
            catch (Exception) { return true; }
        }

        private void EndForcedRaise()
        {
            if (!forcedStarted) return;
            forcedStarted = false;
            if (!GameWatchIdle()) { forcedActivated.Clear(); E55Log.Write("forced raise: the player raised the watch too, left to the game"); return; }
            try
            {
                Transform animate = breath != null ? breath.parent : null;
                Animation a = animate != null ? animate.GetComponent<Animation>() : null;
                if (a != null) a.Play("hand_watch_off");
            }
            catch (Exception e) { E55Log.Write("forced lower failed: " + e.Message); }
            forcedOffAt = Time.realtimeSinceStartup + 0.5f;
        }

        private void FinishForcedRaise()
        {
            forcedOffAt = 0f;
            for (int i = 0; i < forcedActivated.Count; i++) if (forcedActivated[i] != null && GameWatchIdle()) forcedActivated[i].SetActive(false);
            forcedActivated.Clear();
        }

        private float forcedUntil;             // the first time the watch is taken from the box it is held up by itself for a moment

        private float We() { return Mathf.Min(1f, wear * cfg.wearAmount); }
        private float BaseFlickPower() { return cfg.flickerPower > 0f ? cfg.flickerPower : 0.5f; }
        private float FlickPower() { return Mathf.Min(1f, BaseFlickPower() + 0.45f * We()); }
        private float FlickBaseGap() { return (cfg.flickerSeconds > 0f ? cfg.flickerSeconds : 120f) / (1f + 4f * We()); }

        // ---- the game's own watch (the Torrox). When the player has it (the game switches its watch model on when the arm is raised), a small
        // choice appears once on the raised watch: 1 = wear the Torrox (the Elektronika is put away), 2 = keep the Elektronika. The menu
        // switch 'watch to wear' changes the choice later.
        private bool choosing;

        private bool TorroxNow()
        {
            if (!E55State.TorroxSeen) return false;
            return E55State.WearTorrox;
        }

        private void ApplyWorn()
        {
            if (visual == null) return;
            bool want = E55State.Owned && !TorroxNow();
            if (visual.gameObject.activeSelf != want) visual.gameObject.SetActive(want);
        }

        // The game's own flag for the Torrox: the bool 'Owned' in the FSM 'Data' of the object 'Wristwatch' (saved as WristwatchOwned). It is
        // watched once a second until the Torrox has been seen; as soon as it is true the choice card is offered (it opens on the next raise
        // of the arm). The value is logged when it changes.
        private HutongGames.PlayMaker.FsmBool torroxOwnedFlag;
        private float nextOwnedScan;
        private int lastOwnedFlag = -1;

        private void WatchGameTorrox()
        {
            if (E55State.TorroxSeen) return;
            float now = Time.realtimeSinceStartup;
            if (torroxOwnedFlag == null)
            {
                if (now < nextOwnedScan) return;
                nextOwnedScan = now + 5f;
                try
                {
                    UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(PlayMakerFSM));
                    for (int i = 0; i < all.Length && torroxOwnedFlag == null; i++)
                    {
                        PlayMakerFSM f = all[i] as PlayMakerFSM;
                        if (f == null || f.FsmName != "Data" || f.gameObject.name != "Wristwatch") continue;
                        torroxOwnedFlag = f.FsmVariables.FindFsmBool("Owned");
                    }
                }
                catch (Exception e) { E55Log.Write("Torrox flag search failed: " + e.Message); }
                if (torroxOwnedFlag == null) return;
                E55Log.Write("found the game's Wristwatch 'Owned' flag");
            }
            int v = torroxOwnedFlag.Value ? 1 : 0;
            if (v == lastOwnedFlag) return;
            E55Log.Write("the game's Wristwatch Owned = " + v);
            if (v == 1) NoteTorrox();
            lastOwnedFlag = v;
        }

        private void NoteTorrox()
        {
            if (E55State.TorroxSeen) return;
            E55State.TorroxSeen = true;
            choosing = true;
            E55State.Save();
            E55Log.Write("the player has the Torrox: choice offered");
        }

        private ChoicePanel choicePanel;

        // the card in the middle of the screen (see ChoicePanel); it pauses the game while it is open
        private void OpenChoice()
        {
            choicePanel = gameObject.AddComponent<ChoicePanel>();
            choicePanel.OnChoice = OnChoiceMade;
            SetHud(false);
        }

        private void OnChoiceMade(int which)
        {
            choicePanel = null;
            choosing = false;
            if (which == 1)
            {
                E55State.WearTorrox = true;
                E55State.Save();
                E55Log.Write("choice: wear the Torrox");
                if (stock != null) stock.gameObject.SetActive(true);
                ApplyWorn();
            }
            else
            {
                E55State.WearTorrox = false;
                E55State.Save();
                E55Log.Write("choice: keep the Elektronika");
            }
        }

        private void OnRaise()
        {
            nextUi = 0f;
            E55Options.SyncButtons(new KeyCode[] { KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, cfg.alarmUpKey, cfg.alarmDownKey });
            float t0 = Time.realtimeSinceStartup;
            if (wearLowered > 0f) wear = Mathf.Max(0f, wear - (t0 - wearLowered) * WearHealPerSecond);
            if (forcedUntil <= 0f) wear = Mathf.Min(1.5f, wear + WearPerRaise);
            wearTick = t0;
            if (wear > 0f) E55Log.Write("wear " + wear.ToString("0.00") + " (effect " + We().ToString("0.00") + ")");
            logic.OnRaise();
            // the game switches its own watch on once the watch quest is done: keep it hidden
            if (stock != null && stock.gameObject.activeSelf) { NoteTorrox(); stock.gameObject.SetActive(false); }
            haveShown = false;
        }

        private void OnLower()
        {
            wearLowered = Time.realtimeSinceStartup;
            logic.OnLower();
            flickInk = 1f; glitchNow = 0; glitchDrawn = 0; inkNow = wanderNow; forceRedraw = false;
            if (painter != null) { painter.Fade = inkNow; painter.Glitch = 0; painter.Lit = false; }
            lightUntil = 0f;
            ApplyLight(false);
            flickStart = -1f; flick = 1f; PaintScreenColor();
            nextBackground = 0f;          // look at the clock straight away, then settle into the slow rhythm
        }

        // the menu's values go into cfg (and the few things that were computed from them)
        private void ApplyOptions()
        {
            E55Options.Fill(cfg);
            litColor = new Color(0.55f * cfg.lightGlow, 1f * cfg.lightGlow, 0.62f * cfg.lightGlow, 1f);
            if (strapMat != null && cfg.strap != strapShown) ChangeStrap();
            if (audio != null) audio.SetLevels(cfg.volume, cfg.melodyChance);
        }

        private void ApplyLight(bool on)
        {
            if (on == lightApplied) return;
            lightApplied = on;
            if (screenMat == null) return;
            if (litShader != null) screenMat.shader = (on && lightW > 0.15f) ? litShader : plainShader;
            baseColor = on ? Color.Lerp(Color.white, litColor, lightW) : Color.white;
            forceRedraw = true;                                  // the glass edges change their tint
            PaintScreenColor();                                  // only the screen; the face, case and arm are not touched
        }

        private void PaintScreenColor()
        {
            if (screenMat != null) screenMat.color = new Color(baseColor.r * flick, baseColor.g * flick, baseColor.b * flick, 1f);
        }

        // now and then (random, about every flickerSeconds raised seconds) the LCD misbehaves for 0.9 s: the digits go pale
        // against the glass (a real LCD loses contrast, it does not go dark), the backlight (if on) dips, and some digits glitch
        // (missing or extra segments, a wrong digit). Between events this is one float compare per frame.
        private const float FlickLen = 0.9f;
        private void Flicker(float now)
        {
            if (flickStart < 0f)
            {
                float baseGap = FlickBaseGap();
                if (nextFlick == 0f) nextFlick = now + baseGap * UnityEngine.Random.Range(0.4f, 1.6f);
                if (nextFlick > now + baseGap * 1.6f) nextFlick = now + baseGap * UnityEngine.Random.Range(0.4f, 1.6f);   // the watch got worse since this was planned
                if (now < nextFlick) return;
                flickStart = now;
            }
            float t = now - flickStart;
            float ink = 1f, light = 1f; int gl = 0;
            float pw = FlickPower();
            float len = FlickLen * (1f + We());
            if (t < len)
            {
                float dip = Mathf.Sin(t / len * 3.14159f);
                float jit = (((int)(t * 30f)) % 4 == 2) ? 0.45f : 1f;          // stutter on top of the dip
                ink = 1f - pw * 0.93f * dip * jit;
                light = 1f - pw * 0.75f * dip * jit;
                if (t > 0.12f && t < len - 0.1f && pw > 0.3f && (((int)(t * 12f)) & 1) == 0) gl = 1 + (int)(t * 12f);
            }
            else { flickStart = -1f; nextFlick = now + FlickBaseGap() * UnityEngine.Random.Range(0.4f, 1.6f); }
            if (!lightApplied) light = 1f;                                      // without the backlight only the contrast changes
            if (Mathf.Abs(light - flick) > 0.02f || (light == 1f && flick != 1f)) { flick = light; PaintScreenColor(); }
            flickInk = ink; glitchNow = gl;
        }

        // contrast = the flicker dip times a slow drift through the game day (two slow waves that never quite line up), so the
        // watch is sometimes easy and sometimes hard to read. Checked once a second; redraws only when the picture would change.
        private float flickInk = 1f, wanderNow = 1f, wanderNext;
        private int glitchDrawn;
        private void ApplyInk(float now)
        {
            if (now >= wanderNext)
            {
                wanderNext = now + 1f;
                if (cfg.wander <= 0f || GameClock.Hours < 0) wanderNow = 1f;
                else
                {
                    float h = GameClock.Hours + Mathf.Max(0, GameClock.Minutes) / 60f;
                    float a = Mathf.Sin(h * 0.5236f + 1.3f) * 0.6f + Mathf.Sin(h * 1.37f + 0.4f) * 0.4f;       // about -1 .. 1
                    wanderNow = 1f - cfg.wander * (0.5f + 0.5f * a);
                }
            }
            float target = flickInk * wanderNow * (1f - 0.25f * We());
            if (Mathf.Abs(target - inkNow) > 0.03f || (target == 1f && inkNow != 1f) || glitchNow != glitchDrawn)
            {
                inkNow = target; glitchDrawn = glitchNow; forceRedraw = true;
            }
        }

        // how much of the backlight the surroundings allow: 1 in the dark, about 0 in a well lit place.
        // Estimated when the light button is pressed (not every frame): ambient light + the lights of the scene that reach the camera.
        // This is a guess about the game's lighting: the number is written to the log so it can be tuned (lightDark / lightBright in the cfg).
        private float lightW = 1f;
        private float BacklightStrength()
        {
            float b = 0f;
            try
            {
                Camera cam = Camera.main;
                if (cam == null) return 1f;
                Vector3 p = cam.transform.position;
                Color amb = RenderSettings.ambientLight;
                b = (0.3f * amb.r + 0.59f * amb.g + 0.11f * amb.b);
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(typeof(Light));
                for (int i = 0; i < all.Length; i++)
                {
                    Light l = (Light)all[i];
                    if (l == null || !l.enabled || !l.gameObject.activeInHierarchy || l.intensity <= 0f) continue;
                    float lum = l.intensity * (0.3f * l.color.r + 0.59f * l.color.g + 0.11f * l.color.b);
                    if (l.type == LightType.Directional)
                    {
                        Vector3 to = -l.transform.forward;
                        if (to.y <= 0.05f) continue;                                        // sun / moon below the horizon
                        if (Physics.Raycast(p, to, 60f)) continue;     // a roof or a wall is in the way
                        b += lum * to.y;
                    }
                    else
                    {
                        Vector3 d = l.transform.position - p;
                        float dist = d.magnitude;
                        if (dist >= l.range || l.range <= 0.01f) continue;
                        float f = 1f - dist / l.range;
                        if (l.type == LightType.Spot && Vector3.Angle(l.transform.forward, -d) > l.spotAngle * 0.5f) continue;
                        b += lum * f * f;
                    }
                }
            }
            catch (Exception e) { E55Log.Write("brightness estimate failed: " + e.Message); return 1f; }
            float w = 1f - Mathf.Clamp01((b - cfg.lightDark) / Mathf.Max(0.01f, cfg.lightBright - cfg.lightDark));
            E55Log.Write("backlight: surroundings brightness " + b.ToString("0.00") + " -> backlight strength " + w.ToString("0.00"));
            return w;
        }


        private bool forceRedraw;
        private float inkNow = 1f;
        private int glitchNow;

        private void UpdateScreen()
        {
            if (painter == null || screenTex == null) return;

            logic.Compute();
            long sig = logic.Signature();
            if (haveShown && sig == shownSig && !forceRedraw) return;
            if (haveShown && Time.realtimeSinceStartup - lastRedraw < cfg.minRedraw) return;
            forceRedraw = false;
            painter.Fade = inkNow;
            painter.Glitch = glitchNow;
            painter.GlitchPercent = (int)(45f + 45f * FlickPower());
            painter.Lit = lightApplied;

            painter.ClearGlass();
            logic.Draw(painter);

            screenTex.SetPixels32(painter.Work);
            screenTex.Apply(cfg.mipmaps);

            shownSig = sig;
            haveShown = true;
            lastRedraw = Time.realtimeSinceStartup;
        }
    }
}
