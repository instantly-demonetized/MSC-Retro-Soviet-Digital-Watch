using System;
using System.Globalization;
using HutongGames.PlayMaker;
using UnityEngine;

namespace Elektronika55
{
    // One place that reads the game clock. Everything on the watch uses it. It only READS three or four
    // values the game already keeps (nothing is added to the game's own scripts).
    //
    // How My Summer Car keeps time (measured with the FsmDump log, 237 consecutive minutes, 20:04 to 00:01):
    //   "Time"         (int, on the sun's "Color" FSM)  = start of the current 2-hour block: 2,4,...,22,24
    //   "ClockMinutes" (global)                         = whole minutes inside that block: 0..119
    //   one in-game minute = exactly 5.000 s of game time; "SecondHour" never changes.
    //   so: hour = (Time + ClockMinutes / 60) % 24, minute = ClockMinutes % 60
    //   (Time = 24 means midnight; the weekday changes at that same moment.)
    // The game has no seconds, so seconds are counted from the moment a minute last changed.
    // v0.4: that moment ("phase") is remembered while the watch is lowered, so the seconds are right
    // again at once when you raise it. It is thrown away when the clock did something unexpected
    // (sleep, load) and found again at the next minute change.
    //
    // v0.5 (My Winter Car port, step 1): the arithmetic below is unchanged. Only the lookup (TryInit) is new:
    // it now says in Elektronika55_log.txt WHICH of the Summer lookups failed, and the first time one fails it
    // writes a one-off scan of every FSM that has a time-like variable, so we can see where Winter keeps its clock.
    internal static class GameClock
    {
        public static int Day;       // 1 = Monday ... 7 = Sunday, 0 = unknown
        public static int Hours;     // 0..23
        public static int Minutes;   // 0..59
        public static long TotalMinutes;   // counts up (whole game minutes seen since Reset)
        public static double SecondsF; // seconds inside the current minute, with decimals (0 until known)
        public static int Seconds;   // 0..59, or -1 until the minute phase is known
        public static bool Ready;    // false until the game's clock values were found
        public static bool Sleeping; // the player was asleep at the last Refresh

        private const double SecondsPerGameMinute = 5.0;
        private const double Slack = 0.1;     // how late a minute change may have been noticed (seconds)

        private static PlayMakerFSM colorFsm;
        private static FsmInt blockHour;
        private static FsmFloat clockMinutes;
        private static FsmInt dayVar;
        private static FsmBool sleepVar;
        private static float nextInitTry;

        private static int lastFrame = -1;
        private static int lastBlockHour = -1;
        private static int lastMinuteOfDay = -1;
        private static double lastT = -1.0;
        private static bool lastSleeping;
        private static bool havePhase;
        private static double phase;

        // diagnostics for the init lookup
        private static string lastFail = "";
        private static bool scanned;

        // "is the player asleep right now" - a single yes/no read, safe to call every frame
        public static bool SleepFlag { get { return sleepVar != null && sleepVar.Value; } }
        public static bool HasSleepFlag { get { return sleepVar != null; } }

        // total game seconds, always increasing
        public static double TotalSeconds { get { return TotalMinutes * 60.0 + SecondsF; } }

        // forget everything (a new game was loaded)
        public static void Reset()
        {
            colorFsm = null; blockHour = null; clockMinutes = null; dayVar = null; sleepVar = null;
            Ready = false; nextInitTry = 0f;
            lastFrame = -1; lastBlockHour = -1; lastMinuteOfDay = -1; lastT = -1.0;
            lastSleeping = false; havePhase = false; Sleeping = false;
            TotalMinutes = 0; SecondsF = 0.0; Seconds = -1;
            lastFail = ""; scanned = false;
        }

        // writes the reason once (not once a second) and, on the first failure, scans for the clock
        private static bool Fail(string why)
        {
            if (why != lastFail)
            {
                lastFail = why;
                E55Log.Write("GameClock init: " + why);
                ScanForClock();
            }
            return false;
        }

        private static bool TryInit()
        {
            float rt = Time.realtimeSinceStartup;
            if (rt < nextInitTry) return false;
            nextInitTry = rt + 1f;

            GameObject map = GameObject.Find("MAP");
            if (map == null) return Fail("no object MAP");
            Transform sun = map.transform.Find("SUN/Pivot/SUN");
            if (sun == null) return Fail("no MAP/SUN/Pivot/SUN");
            PlayMakerFSM[] all = sun.GetComponents<PlayMakerFSM>();
            if (all == null || all.Length == 0) return Fail("no FSM on the sun object");

            PlayMakerFSM color = null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].FsmName == "Color") color = all[i];
            }
            if (color == null) color = all[0];

            // Find* returns null when the variable does not exist (Get* may hand back a fresh empty variable instead,
            // which would look like a working clock stuck at zero)
            FsmInt bh = color.FsmVariables.FindFsmInt("Time");
            FsmFloat cm = PlayMakerGlobals.Instance.Variables.FindFsmFloat("ClockMinutes");
            if (bh == null) return Fail("no int 'Time' on FSM " + color.FsmName);
            if (cm == null) return Fail("no global float ClockMinutes");

            colorFsm = color;
            blockHour = bh;
            clockMinutes = cm;
            dayVar = PlayMakerGlobals.Instance.Variables.FindFsmInt("GlobalDay");
            sleepVar = PlayMakerGlobals.Instance.Variables.FindFsmBool("PlayerSleeps");   // null if the game has none
            lastBlockHour = -1;
            havePhase = false;
            lastT = -1.0;
            Ready = true;
            lastFail = "";
            E55Log.Write("GameClock ready: " + PathOf(sun) + " [" + color.FsmName + "]  Time=" + bh.Value
                + "  ClockMinutes=" + cm.Value.ToString("0.###", CultureInfo.InvariantCulture)
                + "  dayVar=" + (dayVar != null) + "  sleepVar=" + (sleepVar != null));
            return true;
        }

        // once, after the first failure: where does this game keep its clock?
        // Lists the global clock variables and every FSM that has an int/float whose name looks like time, hour, minute or clock.
        private static void ScanForClock()
        {
            if (scanned) return;
            scanned = true;
            try
            {
                FsmVariables g = PlayMakerGlobals.Instance.Variables;
                E55Log.Write("clock globals: ClockHours=" + GF(g, "ClockHours") + " ClockMinutes=" + GF(g, "ClockMinutes")
                    + " GlobalTime=" + GF(g, "GlobalTime") + " TimeRotationHour=" + GF(g, "TimeRotationHour")
                    + " TimeRotationMinute=" + GF(g, "TimeRotationMinute") + " GlobalHour=" + GI(g, "GlobalHour")
                    + " GlobalDay=" + GI(g, "GlobalDay"));

                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(PlayMakerFSM));
                int hits = 0;
                for (int i = 0; i < all.Length && hits < 60; i++)
                {
                    PlayMakerFSM f = all[i] as PlayMakerFSM;
                    if (f == null) continue;
                    string line = null;
                    FsmInt[] ints = f.FsmVariables.IntVariables;
                    for (int k = 0; k < ints.Length; k++)
                        if (Interesting(ints[k].Name)) line += " " + ints[k].Name + "(int)=" + ints[k].Value;
                    FsmFloat[] fl = f.FsmVariables.FloatVariables;
                    for (int k = 0; k < fl.Length; k++)
                        if (Interesting(fl[k].Name)) line += " " + fl[k].Name + "(float)=" + fl[k].Value.ToString("0.###", CultureInfo.InvariantCulture);
                    if (line != null)
                    {
                        hits++;
                        E55Log.Write("clock scan: " + PathOf(f.transform) + " [" + f.FsmName + "]" + line);
                    }
                }
                E55Log.Write("clock scan done: " + hits + " FSMs");
            }
            catch (Exception e) { E55Log.Write("clock scan failed: " + e.Message); }
        }

        private static bool Interesting(string n)
        {
            if (n == null) return false;
            string s = n.ToLowerInvariant();
            return s == "time" || s.IndexOf("hour") >= 0 || s.IndexOf("minute") >= 0 || s.IndexOf("clock") >= 0;
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            for (t = t.parent; t != null; t = t.parent) p = t.name + "/" + p;
            return p;
        }

        private static string GF(FsmVariables g, string name)
        {
            FsmFloat v = g.FindFsmFloat(name);
            return v == null ? "missing" : v.Value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string GI(FsmVariables g, string name)
        {
            FsmInt v = g.FindFsmInt(name);
            return v == null ? "missing" : v.Value.ToString();
        }

        // how many whole minute boundaries (phase + 5 s * k) lie in the time span (from, to]
        private static long Boundaries(double ph, double from, double to)
        {
            return (long)Math.Floor((to - ph) / SecondsPerGameMinute) - (long)Math.Floor((from - ph) / SecondsPerGameMinute);
        }

        public static void Refresh()
        {
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;

            // the scene was reloaded (old objects destroyed): look everything up again
            if (Ready && (colorFsm == null || blockHour == null || clockMinutes == null)) Ready = false;
            if (!Ready && !TryInit()) return;

            Day = (dayVar != null) ? dayVar.Value : 0;
            if (Day < 1 || Day > 7) Day = 0;

            int block = blockHour.Value;
            int cm = Mathf.Clamp(Mathf.FloorToInt(clockMinutes.Value + 0.001f), 0, 119);

            Hours = (block + cm / 60) % 24;
            Minutes = cm % 60;

            double now = Time.time;
            bool sleepingNow = SleepFlag;

            int minuteOfDay = Hours * 60 + Minutes;
            bool haveLast = lastMinuteOfDay >= 0 && lastT >= 0.0;
            int passed = 0;                       // whole game minutes since the previous Refresh
            if (haveLast)
            {
                passed = (minuteOfDay - lastMinuteOfDay + 1440) % 1440;
                TotalMinutes += passed;
            }
            lastMinuteOfDay = minuteOfDay;

            if (havePhase)
            {
                if (!haveLast || sleepingNow || lastSleeping)
                {
                    havePhase = false;            // sleeping: the clock runs 60x faster, the old phase means nothing
                }
                else
                {
                    // does the clock agree with the remembered phase? (either of two guesses, because a minute change
                    // can be noticed up to Slack seconds late)
                    long a = Boundaries(phase, lastT, now), b = Boundaries(phase - Slack, lastT, now);
                    if (passed != a && passed != b) havePhase = false;           // something unexpected happened
                    else if (passed > 0) phase = Math.Min(phase + passed * SecondsPerGameMinute, now);   // a frame can only be late, never early
                }
            }
            if (!havePhase && haveLast && !sleepingNow && !lastSleeping && passed == 1 && (now - lastT) <= Slack)
            {
                phase = now;                      // a minute change seen within one short frame: this is the phase
                havePhase = true;
            }
            lastT = now;
            lastSleeping = sleepingNow;
            Sleeping = sleepingNow;

            if (!havePhase)
            {
                Seconds = -1;
                SecondsF = 0.0;
            }
            else
            {
                double e = (now - phase) % SecondsPerGameMinute;
                if (e < 0.0) e += SecondsPerGameMinute;
                double sf = e / SecondsPerGameMinute * 60.0;
                if (sf > 59.999) sf = 59.999;
                SecondsF = sf;
                Seconds = Mathf.Clamp((int)sf, 0, 59);
            }
        }
    }
}
