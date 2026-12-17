using System;
using MSCLoader;
using UnityEngine;

namespace Elektronika55
{
    // The mod's page in MSCLoader's settings. Created from the mod's ModSettings function (same calls as BetterJonnez).
    // Every getter works even if the menu was never created (it then returns the default), so nothing can fail here.
    // These values replace the matching lines of Elektronika55.cfg (the cfg keeps only placement, texts and the gift spot).
    internal static class E55Options
    {
        private static SettingsKeybind keyWatch;

        // the watch's buttons (rebindable on MSCLoader's Keybinds screen): 0 mode, 1 light, 2 stopwatch start/stop, 3 alarm on/off + reset, 4 alarm up, 5 alarm down
        private static SettingsKeybind[] keys = new SettingsKeybind[6];
        private static bool[] keyPrev = new bool[6];
        private static readonly int[] StrapStyles = { 0, 1, 2, 3, 5, 6, 8, 9, 7, 10 };     // menu place -> strap style (4, sand, is no longer offered)
        private static SettingsSliderInt secondsMode, strapMode, vintageMode, alarmStepMode, timerStepMode;
        private static SettingsSliderInt melodyChance, alarmSeconds, glow, glowSeconds;
        private static SettingsSlider volume;
        private static SettingsCheckBox weekdayPc, hourly, startWith;

        private static void AddKey(int i, string id, string name, KeyCode def)
        {
            try { keys[i] = Keybind.Add(id, name, def); }
            catch (Exception e) { E55Log.Write("keybind " + id + " could not be created: " + e.Message); }
        }

        public static void Create()
        {
            AddKey(0, "e55KeyMode", "Mode (6): clock, alarm, stopwatch, timer", KeyCode.Alpha6);
            AddKey(1, "e55KeyLight", "Light (7)", KeyCode.Alpha7);
            AddKey(2, "e55KeyStart", "Start / stop: stopwatch, timer (8)", KeyCode.Alpha8);
            AddKey(3, "e55KeyAlarm", "Alarm on / off, reset (9)", KeyCode.Alpha9);
            AddKey(4, "e55KeyUp", "Alarm and timer time up (])", KeyCode.RightBracket);
            AddKey(5, "e55KeyDown", "Alarm and timer time down ([)", KeyCode.LeftBracket);

            Settings.AddHeader("Elektronika 55: general", false, true);
            startWith = Settings.AddCheckBox("e55StartWith", "Start with the watch (no present box)", false, null, true);
            string[] alarmStepLabels = { "5 min", "10 min", "15 min" };
            alarmStepMode = Settings.AddSlider("e55AlarmStep", "Alarm time step", 0, 2, 1, null, alarmStepLabels, true);
            timerStepMode = Settings.AddSlider("e55TimerStepMins", "Timer time step", 0, 9, 0, null, Labels(1, 1, 10, " min"), true);   // 1 to 10 min

            Settings.AddHeader("Elektronika 55: appearance", false, true);
            string[] strapLabels = { "Black", "Khaki", "Navy", "Highlander", "Orange", "Red", "Coffee brown", "Leather", "Finnish pattern", "Custom (strap.png)" };
            // 1.1: Sand is gone (Coffee brown is the old brown). The menu has 10 places; StrapStyles says which strap style each one is. The setting got a new name
            // (e55Strap2) because the old numbers (with Sand in them) would land on the wrong strap; everyone starts on Black once.
            strapMode = Settings.AddSlider("e55Strap2", "Strap", 0, 9, 0, null, strapLabels, true);
            // 1.1: one slider for how worn the watch is (it replaces three: wear from use, flicker and glitches, contrast drift)
            string[] vintageLabels = { "Mint", "Used", "Dad's drawer", "Flea market find" };
            vintageMode = Settings.AddSlider("e55Vintage", "Vintage (wear, flicker, glitches, contrast drift)", 0, 3, 2, null, vintageLabels, true);

            Settings.AddHeader("Elektronika 55: display", false, true);
            string[] secLabels = { "Economy: seconds change every 10 s", "Normal: every 2 s", "Smooth: every second (uses more CPU while raised)" };
            secondsMode = Settings.AddSlider("e55Seconds", "Seconds update (game seconds)", 0, 2, 0, null, secLabels, true);
            weekdayPc = Settings.AddCheckBox("e55WeekdayPc", "Weekday follows the PC calendar", false, null, true);
            glow = Settings.AddSlider("e55GlowPct", "Backlight brightness", 0, 18, 10, null, Labels(30, 5, 19, "%"), true);          // 30 to 120 %
            glowSeconds = Settings.AddSlider("e55GlowSecs", "Backlight stays on", 0, 9, 2, null, Labels(1, 1, 10, " sec"), true);      // 1 to 10 sec

            Settings.AddHeader("Elektronika 55: sound", false, true);
            volume = Settings.AddSlider("e55Volume", "Alarm volume", 0f, 1f, 0.6f, null, 2, true);
            hourly = Settings.AddCheckBox("e55Hourly", "Hourly beep (two short beeps)", false, null, true);
            melodyChance = Settings.AddSlider("e55MelodyPct", "Chance of a melody instead of beeps", 0, 20, 7, null, Labels(0, 5, 21, "%"), true);   // 0 to 100 %
            alarmSeconds = Settings.AddSlider("e55AlarmSecs", "Alarm rings for", 0, 23, 3, null, Labels(5, 5, 24, " sec"), true);      // 5 to 120 sec
        }

        // labels "from + step * i" + unit, for the sliders that show a value with its unit (the slider value itself is the index 0..count-1)
        private static string[] Labels(int from, int step, int count, string unit)
        {
            string[] l = new string[count];
            for (int i = 0; i < count; i++) l[i] = (from + step * i).ToString() + unit;
            return l;
        }

        private static bool KeyNow(int i, KeyCode fallback)
        {
            return keys[i] != null ? keys[i].GetKeybind() : Input.GetKey(fallback);
        }

        // true on the frame the button goes down (call once per frame for each button); 'held' says whether it is still down
        public static bool ButtonDown(int i, KeyCode fallback, out bool held)
        {
            held = KeyNow(i, fallback);
            bool d = held && !keyPrev[i];
            keyPrev[i] = held;
            return d;
        }

        // when the watch is raised: a button already down then does not count as a press
        public static void SyncButtons(KeyCode[] fallbacks)
        {
            for (int i = 0; i < keyPrev.Length; i++) keyPrev[i] = KeyNow(i, fallbacks[i]);
        }

        public static bool KeyHeld(KeyCode fallback)
        {
            return keyWatch != null ? keyWatch.GetKeybind() : Input.GetKey(fallback);
        }

        public static void Fill(WatchSettings cfg)
        {
            if (secondsMode == null) return;           // no menu: the cfg values stay
            int m = (int)secondsMode.GetValue();
            cfg.secondsStep = m == 2 ? 1 : (m == 1 ? 2 : 10);
            cfg.strap = StrapStyles[Mathf.Clamp((int)strapMode.GetValue(), 0, StrapStyles.Length - 1)];
            // Vintage: 0 Mint (nothing), 1 Used, 2 Dad's drawer (the default, the same as the old defaults), 3 Flea market find
            int v = Mathf.Clamp((int)vintageMode.GetValue(), 0, 3);
            cfg.flickerSeconds = v == 0 ? 0f : (v == 1 ? 90f : (v == 2 ? 45f : 20f));
            cfg.flickerPower = v == 0 ? 0f : (v == 1 ? 0.55f : (v == 2 ? 0.8f : 1f));
            cfg.wearAmount = v == 0 ? 0f : (v == 1 ? 0.6f : (v == 2 ? 1f : 1.6f));
            cfg.wander = v == 0 ? 0f : (v == 3 ? 0.45f : 0.25f);
            cfg.lightGlow = (30 + 5 * (int)glow.GetValue()) / 100f;
            cfg.lightSeconds = 1 + (int)glowSeconds.GetValue();
            cfg.weekdayFromPC = weekdayPc.GetValue();
            cfg.volume = volume.GetValue();
            cfg.melodyChance = 5 * (int)melodyChance.GetValue() / 100f;
            cfg.alarmSeconds = 5 * (1 + (int)alarmSeconds.GetValue());
            cfg.hourlyBeep = hourly.GetValue();
            int ast = (int)alarmStepMode.GetValue();
            cfg.alarmStepMinutes = ast == 0 ? 5 : (ast == 1 ? 10 : 15);
            cfg.timerStepSeconds = 60 * (1 + (int)timerStepMode.GetValue());
            cfg.startWithWatch = startWith.GetValue();
        }



    }
}
