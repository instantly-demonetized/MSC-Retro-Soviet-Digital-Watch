using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Elektronika55
{
    // What the watch "thinks". Hold the watch key (U) and press:
    //    6 = mode (main -> alarm -> stopwatch -> timer -> main)     7 = light (the controller does it)
    //    8 = start / pause / resume: the timer on the timer screen, otherwise the stopwatch (and it jumps to the stopwatch screen)
    //    9 = alarm screen: alarm on / off      stopwatch screen: reset to zero      timer screen: stop and back to the set time
    //    [ and ] on the alarm screen set the alarm time (and switch the alarm on); on the timer screen they set the time (1 minute
    //    steps, only while the timer is stopped).  Any button silences a ringing alarm or timer.
    // Lowering the watch always brings the main screen back.
    internal class WatchLogic
    {
        public const int ViewMain = 0, ViewAlarm = 1, ViewStopwatch = 2, ViewTimer = 3;

        private readonly WatchSettings cfg;
        private readonly E55Audio audio;

        // ---- kept between game sessions ----
        public int AlarmH = 7, AlarmM = 0;
        public bool AlarmOn;

        // ---- live state ----
        public int View;
        private bool ringing;
        private float ringUntil;

        // stopwatch: 0 = zero, 1 = running, 2 = stopped. Counts in GAME seconds.
        private int swState;
        private double swStart, swAccum;

        // timer: 0 = stopped (shows the set time), 1 = running, 2 = paused. Counts down in GAME seconds; rings like the alarm at zero.
        private int tmState;
        private double tmEnd, tmRemain;
        private int timerSet = 300;

        private int lastMinuteOfDay = -1;
        private bool wakeFlagSet;
        private float repeatNext;
        private bool stateDirty;
        private DateTime dateCached;
        private float dateCachedAt = -100f;

        // what is on the display (filled by Compute)
        public int BigH, BigM, Small0, Small1, DateDay, Weekday, Pointer;
        public bool Colon, Bell, Runner, TimerIcon;   // Runner / TimerIcon: the arrows under the runner and T icons (stopwatch / timer state)

        public bool Ringing { get { return ringing; } }

        // When the watch is lowered, something still has to be watched only if the alarm is on (a running
        // stopwatch needs nothing: it just compares two clock readings when you look at it).
        public bool NeedsBackground { get { return AlarmOn || ringing || wakeFlagSet || cfg.hourlyBeep || tmState == 1; } }

        public WatchLogic(WatchSettings settings, E55Audio audioPlayer)
        {
            cfg = settings;
            audio = audioPlayer;
            LoadState();
        }

        // ------------------------------------------------------------------ saved state
        // the alarm setting lives in E55State (one state file for everything the watch remembers)
        private void LoadState()
        {
            AlarmH = E55State.AlarmH; AlarmM = E55State.AlarmM; AlarmOn = E55State.AlarmOn; timerSet = E55State.TimerSet;
        }

        private void SaveState()
        {
            stateDirty = false;
            E55State.AlarmH = AlarmH; E55State.AlarmM = AlarmM; E55State.AlarmOn = AlarmOn; E55State.TimerSet = timerSet;
            E55State.Save();
        }

        // a new game starts with the alarm off at 7:00
        public void ResetForNewGame()
        {
            AlarmH = 7; AlarmM = 0; AlarmOn = false; stateDirty = false; View = ViewMain;
            timerSet = 300; tmState = 0; swState = 0; swAccum = 0.0;
        }

        private void MarkDirty()
        {
            stateDirty = true;          // written to disk when the watch is lowered
        }

        // ------------------------------------------------------------------ the watch is raised / lowered
        public void OnRaise()
        {
            if (swState != 1 && tmState != 1) View = ViewMain;        // a running stopwatch or timer keeps whatever view it was left on
        }

        public void OnLower()
        {
            if (swState != 1 && tmState != 1) View = ViewMain;
            if (stateDirty) SaveState();
        }

        // ------------------------------------------------------------------ clock bookkeeping (call GameClock.Refresh first)
        public void Tick()
        {
            if (!GameClock.Ready) return;
            float now = Time.realtimeSinceStartup;

            int minuteOfDay = GameClock.Hours * 60 + GameClock.Minutes;
            if (lastMinuteOfDay < 0) lastMinuteOfDay = minuteOfDay;
            int passed = (minuteOfDay - lastMinuteOfDay + 1440) % 1440;

            // did the clock cross the alarm minute since the last look? (works however long ago that was)
            if (AlarmOn && !ringing && passed > 0)
            {
                int alarmMin = AlarmH * 60 + AlarmM;
                int fromAlarm = (alarmMin - lastMinuteOfDay + 1440) % 1440;   // 1..passed means crossed
                if (fromAlarm >= 1 && fromAlarm <= passed) StartRinging(now);
            }
            // hourly beep: the clock crossed a full hour just now (not after a long sleep or a load, and not while asleep)
            if (cfg.hourlyBeep && !ringing && passed > 0 && passed <= 15 && minuteOfDay / 60 != lastMinuteOfDay / 60
                && !GameClock.SleepFlag && !GameClock.Sleeping) audio.HourBeep();
            lastMinuteOfDay = minuteOfDay;

            // the timer ran out (also while the watch is down: Poll looks often enough)
            if (tmState == 1 && !ringing && GameClock.TotalSeconds >= tmEnd)
            {
                tmState = 0;
                E55Log.Write("timer rings");
                StartRinging(now);
            }

            if (ringing && now > ringUntil) StopRinging();

            // the wake-up request is withdrawn as soon as the sleep is over (BetterMSC clears it itself when
            // it ends the sleep; this only makes sure it can never stay switched on)
            if (wakeFlagSet && !GameClock.SleepFlag)
            {
                SleepBridge.Set(false);
                wakeFlagSet = false;
            }

        }

        // For the lowered watch: look at the clock once, and say how many real seconds may pass before the next look.
        //   normal           : cfg.alarmCheckSeconds (30)
        //   asleep (60x)     : 0.2 s, so the alarm still wakes you on time
        //   ringing          : 0.5 s (only to switch the sound off after alarmSeconds)
        // Without the game's "PlayerSleeps" flag the delay is worked out from how far away the alarm is.
        public float Poll()
        {
            GameClock.Refresh();
            Tick();
            if (ringing || wakeFlagSet) return 0.5f;
            // a running timer: look again when it is about to run out (one game second is 1/12 of a real second)
            float tmGap = 1000f;
            if (tmState == 1) tmGap = Mathf.Clamp((float)(tmEnd - GameClock.TotalSeconds) / 12f, 0.25f, cfg.alarmCheckSeconds);
            // with the hourly beep on, look more often shortly before each full hour
            float hourGap = cfg.alarmCheckSeconds;
            if (cfg.hourlyBeep) hourGap = Mathf.Clamp((60 - GameClock.Minutes) * 0.075f, 0.25f, cfg.alarmCheckSeconds);
            if (GameClock.HasSleepFlag)
            {
                if (GameClock.Sleeping) return 0.2f;
                return Mathf.Min(Mathf.Min(cfg.alarmCheckSeconds, hourGap), tmGap);
            }
            int alarmMin = AlarmH * 60 + AlarmM;
            int now = GameClock.Hours * 60 + GameClock.Minutes;
            int r = (alarmMin - now + 1440) % 1440;
            return Mathf.Min(Mathf.Min(Mathf.Clamp(r * 0.075f, 0.25f, cfg.alarmCheckSeconds), hourGap), tmGap);
        }

        private void StartRinging(float now)
        {
            ringing = true;
            ringUntil = now + cfg.alarmSeconds;
            audio.StartAlarm();
            E55Log.Write("alarm rings (sleeping=" + GameClock.SleepFlag + ")");
            if (GameClock.SleepFlag && SleepBridge.Set(true)) wakeFlagSet = true;
        }

        private void StopRinging()
        {
            ringing = false;
            audio.StopAlarm();
        }

        // ------------------------------------------------------------------ buttons (only while the watch is raised)
        // returns true when something was pressed (so the screen is redrawn at once)
        public bool LightRequested;      // set by Buttons(): the light button (7) was pressed (and did not just silence the alarm)

        public bool Buttons()
        {
            float now = Time.realtimeSinceStartup;
            LightRequested = false;
            bool held6, held7, held8, held9;
            bool k6 = E55Options.ButtonDown(0, KeyCode.Alpha6, out held6), k7 = E55Options.ButtonDown(1, KeyCode.Alpha7, out held7);
            bool k8 = E55Options.ButtonDown(2, KeyCode.Alpha8, out held8), k9 = E55Options.ButtonDown(3, KeyCode.Alpha9, out held9);
            bool pressed = k6 || k7 || k8 || k9;

            if (pressed && ringing)
            {
                StopRinging();                // while the alarm rings, any button only silences it
                audio.Beep();
                return true;
            }

            if (k6)
            {
                audio.Beep();                 // mode: main -> alarm -> stopwatch -> timer -> main
                View = (View + 1) % 4;
            }

            if (k7) LightRequested = true;    // the controller lights the screen (and beeps)

            if (k8)
            {
                audio.Beep();
                double t = GameClock.TotalSeconds;
                if (View == ViewTimer)
                {
                    if (tmState == 1) { tmRemain = Math.Max(0.0, tmEnd - t); tmState = 2; }         // running: pause
                    else if (tmState == 0 && timerSet <= 0) { }                                      // 0:00 set: nothing to count
                    else
                    {
                        if (tmState == 0) tmRemain = timerSet;                                       // stopped: from the set time
                        tmEnd = t + tmRemain; tmState = 1;                                           // paused: resume
                    }
                }
                else
                {
                    View = ViewStopwatch;
                    if (swState == 1) { swAccum += t - swStart; swState = 2; }     // running: pause
                    else { swStart = t; swState = 1; }                              // zero or paused: start / resume
                }
            }

            if (k9)
            {
                if (View == ViewAlarm) { audio.Beep(); AlarmOn = !AlarmOn; MarkDirty(); }
                else if (View == ViewStopwatch) { audio.Beep(); swState = 0; swAccum = 0.0; swStart = 0.0; }
                else if (View == ViewTimer && tmState != 1) { audio.Beep(); if (tmState == 0) { timerSet = 0; MarkDirty(); } tmState = 0; }      // running: nothing; paused: back to the set time; stopped: clear to 0:00
            }

            bool upHeld, downHeld;
            bool up = E55Options.ButtonDown(4, cfg.alarmUpKey, out upHeld), down = E55Options.ButtonDown(5, cfg.alarmDownKey, out downHeld);
            if (View == ViewTimer && tmState == 0)
            {
                if (up || down) repeatNext = now + 0.4f;
                else if ((upHeld || downHeld) && now >= repeatNext) { up = upHeld; down = downHeld; repeatNext = now + 0.1f; }
                if (up || down)
                {
                    pressed = true;
                    timerSet = Mathf.Clamp(timerSet + (up ? cfg.timerStepSeconds : -cfg.timerStepSeconds), 0, 86340);
                    MarkDirty();
                }
            }
            if (View == ViewAlarm)
            {
                if (up || down) repeatNext = now + 0.4f;
                else if ((upHeld || downHeld) && now >= repeatNext) { up = upHeld; down = downHeld; repeatNext = now + 0.1f; }
                if (up || down)
                {
                    pressed = true;
                    int total = AlarmH * 60 + AlarmM + (up ? cfg.alarmStepMinutes : -cfg.alarmStepMinutes);
                    total = (total % 1440 + 1440) % 1440;
                    AlarmH = total / 60; AlarmM = total % 60;
                    AlarmOn = true;
                    MarkDirty();
                }
            }
            return pressed;
        }

        // ------------------------------------------------------------------ what to show
        public void Compute()
        {
            float now = Time.realtimeSinceStartup;
            bool blinkOn = ((int)(now * 2f) % 2) == 0;

            BigH = BigM = -1; Small0 = Small1 = -1; DateDay = 0; Weekday = 0; Pointer = -1;
            Colon = true; Bell = AlarmOn;
            // the arrow under the runner icon: blinks while the stopwatch runs, steady when paused, hidden at zero
            Runner = swState == 2 || (swState == 1 && blinkOn);
            TimerIcon = tmState == 2 || (tmState == 1 && blinkOn);
            if (ringing) Bell = blinkOn;

            if (View == ViewMain)
            {
                BigH = GameClock.Hours;
                BigM = GameClock.Minutes;
                SetSeconds(GameClock.Seconds);
                DateDay = PcDay(now);                             // the real date of the PC
                Weekday = cfg.weekdayFromPC ? PcWeekday(now) : GameClock.Day;
                if (cfg.colonBlink) Colon = blinkOn;
            }
            else if (View == ViewAlarm)
            {
                BigH = AlarmH;
                BigM = AlarmM;
                Pointer = 0;
            }
            else if (View == ViewTimer)
            {
                double rem = tmState == 1 ? tmEnd - GameClock.TotalSeconds : (tmState == 2 ? tmRemain : (double)timerSet);
                if (rem < 0.0) rem = 0.0;
                long total = (long)Math.Ceiling(rem);                 // shows 0:00:01 until the very last second
                BigH = (int)((total / 3600) % 100);
                BigM = (int)((total / 60) % 60);
                int sec = (int)(total % 60);
                Small0 = sec / 10 % 10; Small1 = sec % 10;
                if (tmState == 0) TimerIcon = true;                   // on its own screen the arrow also says "timer mode"
                if (cfg.colonBlink && tmState == 1) Colon = blinkOn;
            }
            else
            {
                double t = swAccum;
                if (swState == 1) t += GameClock.TotalSeconds - swStart;
                if (t < 0.0) t = 0.0;
                long total = (long)t;
                BigH = (int)((total / 3600) % 100);
                BigM = (int)((total / 60) % 60);
                int sec = (int)(total % 60);                      // exact game seconds, no stepping
                Small0 = sec / 10 % 10; Small1 = sec % 10;
                if (swState == 0) Runner = true;                  // on its own screen the arrow also says "stopwatch mode"
                if (cfg.colonBlink && swState == 1) Colon = blinkOn;
            }
        }

        private void SetSeconds(int s)
        {
            if (s < 0) { Small0 = -2; Small1 = -2; return; }
            s = (s / cfg.secondsStep) * cfg.secondsStep;
            Small0 = s / 10 % 10; Small1 = s % 10;
        }

        // the PC's date is looked up at most once a second (DateTime.Now is not free)
        private int PcDay(float now)
        {
            RefreshDate(now);
            return dateCached.Day;
        }

        private int PcWeekday(float now)
        {
            RefreshDate(now);
            int w = (int)dateCached.DayOfWeek;
            return w == 0 ? 7 : w;
        }

        private void RefreshDate(float now)
        {
            if (now - dateCachedAt < 1f) return;
            dateCachedAt = now;
            dateCached = DateTime.Now;
        }

        // a number that changes whenever anything visible changes
        public long Signature()
        {
            long h = 17;
            h = h * 31 + View;
            h = h * 31 + BigH; h = h * 31 + BigM;
            h = h * 31 + Small0; h = h * 31 + Small1;
            h = h * 31 + DateDay; h = h * 31 + Weekday; h = h * 31 + Pointer;
            h = h * 31 + (Colon ? 1 : 0); h = h * 31 + (Bell ? 1 : 0); h = h * 31 + (Runner ? 1 : 0); h = h * 31 + (TimerIcon ? 1 : 0);
            return h;
        }

        public void Draw(LcdPainter p)
        {
            p.DrawBigTime(BigH, BigM);
            if (Colon) p.DrawColon();
            if (Small0 == -2) p.DrawSeconds(-1);
            else
            {
                if (Small0 >= 0) p.DrawSmall(0, Small0);
                if (Small1 >= 0) p.DrawSmall(1, Small1);
            }
            p.DrawDate(DateDay);
            p.DrawWeekday(Weekday);
            p.DrawPointer(Pointer);
            if (Runner) p.DrawPointer(1);
            if (TimerIcon) p.DrawPointer(2);
            if (Bell) p.DrawBell();
        }
    }

    // Wakes the player through BetterMSC's sleep script, if that mod is installed. Looked up by name,
    // so this mod works without BetterMSC (then the alarm just does not wake you).
    internal static class SleepBridge
    {
        private static FieldInfo field;
        private static bool searched;

        public static bool Set(bool value)
        {
            try
            {
                if (!searched)
                {
                    searched = true;
                    Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length && field == null; i++)
                    {
                        Type[] types;
                        try { types = asms[i].GetTypes(); }
                        catch (Exception) { continue; }
                        for (int j = 0; j < types.Length; j++)
                        {
                            if (types[j].Name != "SleepScript") continue;
                            FieldInfo f = types[j].GetField("StopSleep", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                            if (f != null && f.FieldType == typeof(bool)) { field = f; break; }
                        }
                    }
                    E55Log.Write(field != null ? "found " + field.DeclaringType.FullName + ".StopSleep" : "SleepScript.StopSleep not found (BetterMSC not installed?)");
                }
                if (field == null) return false;
                field.SetValue(null, value);
                E55Log.Write("StopSleep = " + value);
                return true;
            }
            catch (Exception e)
            {
                E55Log.Write("SleepBridge failed: " + e.Message);
                return false;
            }
        }
    }
}
