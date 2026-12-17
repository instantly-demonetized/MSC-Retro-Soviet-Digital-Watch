using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Elektronika55
{
    // Things the watch remembers between game sessions, kept in  Mods\Assets\Elektronika55\Elektronika55.state
    // (plain text, one "name = value" per line).
    internal static class E55State
    {
        public static int AlarmH = 7, AlarmM = 0;
        public static bool AlarmOn;
        public static int TimerSet = 300;       // the timer's preset, in seconds


        // the game's own watch (the Torrox): seen = the player has got it (the game switched its watch model on); WearTorrox = the player chose
        // to wear it instead of the Elektronika (it only counts once the Torrox has been seen)
        public static bool TorroxSeen, WearTorrox;

        // Does the player have the watch yet?  true = yes (also for every game saved before this feature existed).
        // A NEW game sets it to false; the watch then lies in a small present box in the player's room (see UncleGift).
        // To try it again without a new game: set  owned = 0  in Elektronika55.state.
        public static bool Owned = true;

        // set by the mod's "new game" callback, picked up by the controller
        public static bool NewGamePending;

        private static string StatePath
        {
            get { return Path.Combine(WatchSettings.Dir, "Elektronika55.state"); }
        }

        // reads the file; returns false when there was none (first launch of the mod)
        public static bool Load()
        {
            AlarmH = 7; AlarmM = 0; AlarmOn = false; TimerSet = 300; Owned = true; TorroxSeen = false; WearTorrox = false;
            try
            {
                if (!File.Exists(StatePath)) return false;
                string[] lines = File.ReadAllLines(StatePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq < 0) continue;
                    string k = lines[i].Substring(0, eq).Trim().ToLowerInvariant();
                    string v = lines[i].Substring(eq + 1).Trim();
                    int n;
                    if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) continue;
                    if (k == "alarmh") AlarmH = Mathf.Clamp(n, 0, 23);
                    else if (k == "alarmm") AlarmM = Mathf.Clamp(n, 0, 59);
                    else if (k == "alarmon") AlarmOn = n != 0;
                    else if (k == "timerset") TimerSet = Mathf.Clamp(n, 0, 86340);
                    else if (k == "owned") Owned = n != 0;
                    else if (k == "torroxseen") TorroxSeen = n != 0;
                    else if (k == "torrox") WearTorrox = n != 0;
                }
            }
            catch (Exception e) { E55Log.Write("state read failed: " + e.Message); }
            return true;
        }

        public static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("alarmH = " + AlarmH);
                sb.AppendLine("alarmM = " + AlarmM);
                sb.AppendLine("alarmOn = " + (AlarmOn ? 1 : 0));
                sb.AppendLine("timerSet = " + TimerSet);
                sb.AppendLine("owned = " + (Owned ? 1 : 0));
                sb.AppendLine("torroxSeen = " + (TorroxSeen ? 1 : 0));
                sb.AppendLine("torrox = " + (WearTorrox ? 1 : 0));
                Directory.CreateDirectory(WatchSettings.Dir);
                File.WriteAllText(StatePath, sb.ToString());
            }
            catch (Exception e) { E55Log.Write("state save failed: " + e.Message); }
        }
    }
}
