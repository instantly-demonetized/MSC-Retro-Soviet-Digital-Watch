using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Elektronika55
{
    // The watch's beeps. No sound files: the sounds are made from square waves when the mod starts.
    //   button beep : one short beep
    //   alarm       : three short beeps (Morse "S"), then a pause, repeating
    //   melodies    : 8 melodies are built in (Melodies.cs, played by MelodySynth: made sample by sample when the alarm rings, in small
    //                 slices so the game does not hitch). Extra .ogg files in the "melodies" folder join the list.
    //                 .ogg files in the "melodies" folder. Every alarm has a melodyChance of playing the next melody of a
    //                 shuffled list (each file once before any repeats) instead of the Morse S. An ogg is only read from the
    //                 disk at the moment the alarm rings and thrown away when it stops: nothing is kept in memory meanwhile.
    internal class E55Audio
    {
        private const int Rate = 22050;
        private const float Hz = 2048f;
        private AudioSource source;
        private AudioClip beepClip, hourClip;
        private AudioClip alarmClip;

        private readonly List<string> melodyFiles = new List<string>();
        private readonly List<int> bag = new List<int>();
        private readonly System.Random rng = new System.Random();
        private float melodyChance = 0.35f;
        private int lastPicked = -1;
        private AudioClip playingMelody;
        private WWW playingWww;
        private MelodySynth synth;                 // a built-in melody that is being made right now
        private float[] synthBuf;
        private int synthDone, synthSkip;
        private int synthIndex;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        public void Init(GameObject host, float volume)
        {
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.volume = volume;
            try
            {
                // 2D sound (same loudness wherever the camera is). Property only exists in newer Unity versions.
                PropertyInfo p = typeof(AudioSource).GetProperty("spatialBlend");
                if (p != null) p.SetValue(source, 0f, null);
                else
                {
                    PropertyInfo old = typeof(AudioSource).GetProperty("panLevel");     // older Unity name
                    if (old != null) old.SetValue(source, 0f, null);
                }
            }
            catch (Exception) { }

            beepClip = MakeClip("E55_beep", new int[] { 70 });
            hourClip = MakeClip("E55_hour", new int[] { 60, -110, 60 });
            alarmClip = MakeClip("E55_alarm", new int[] { 90, -90, 90, -90, 90, -700 });
            E55Log.Write("audio ready: beep " + beepClip.length.ToString("0.00") + " s, alarm " + alarmClip.length.ToString("0.00") + " s, volume " + volume.ToString("0.00"));
        }

        public void SetLevels(float volume, float chance)
        {
            if (source != null && !(source.isPlaying && source.loop)) source.volume = volume;     // not in the middle of a ringing alarm
            melodyChance = chance;
        }

        // two short beeps on the full hour
        public void HourBeep()
        {
            if (source == null || hourClip == null || (source.isPlaying && source.loop)) return;
            source.PlayOneShot(hourClip);
        }

        // only remembers the file names (no reading, no decoding)
        public void LoadMelodies(string dir, float chance)
        {
            melodyChance = chance;
            try
            {
                if (!Directory.Exists(dir)) { E55Log.Write("no melodies folder: " + dir); return; }
                melodyFiles.AddRange(Directory.GetFiles(dir, "*.ogg"));
                E55Log.Write("melodies found: " + melodyFiles.Count + " (chance " + chance.ToString("0.00") + " per alarm)");
            }
            catch (Exception e) { E55Log.Write("melody search failed: " + e.Message); }
        }

        // next file of the shuffled list (every file once before any repeats)
        private int PickNext()
        {
            if (bag.Count == 0)
            {
                for (int i = 0; i < Melodies.Count + melodyFiles.Count; i++) bag.Add(i);
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    int t = bag[i]; bag[i] = bag[j]; bag[j] = t;
                }
                if (bag.Count > 1 && bag[bag.Count - 1] == lastPicked)       // never the same one twice in a row
                {
                    int t = bag[0]; bag[0] = bag[bag.Count - 1]; bag[bag.Count - 1] = t;
                }
            }
            int pick = bag[bag.Count - 1];
            bag.RemoveAt(bag.Count - 1);
            lastPicked = pick;
            return pick;
        }

        // reads one ogg file; returns null when it cannot be read (the alarm then falls back to Morse S)
        private AudioClip LoadOgg(string path)
        {
            try
            {
                WWW w = new WWW(new Uri(path).AbsoluteUri);
                DateTime until = DateTime.UtcNow.AddSeconds(3);
                while (!w.isDone && DateTime.UtcNow < until) System.Threading.Thread.Sleep(1);
                if (!w.isDone || !string.IsNullOrEmpty(w.error))
                {
                    E55Log.Write("melody not loaded: " + Path.GetFileName(path) + ": " + (w.isDone ? w.error : "timeout"));
                    w.Dispose();
                    return null;
                }
                AudioClip clip = null;
                MethodInfo m = typeof(WWW).GetMethod("GetAudioClip", new Type[] { typeof(bool), typeof(bool) });
                if (m != null) clip = (AudioClip)m.Invoke(w, new object[] { false, false });
                else
                {
                    PropertyInfo p = typeof(WWW).GetProperty("audioClip");
                    if (p != null) clip = (AudioClip)p.GetValue(w, null);
                }
                if (clip == null) { E55Log.Write("melody not decoded: " + Path.GetFileName(path)); w.Dispose(); return null; }
                playingWww = w;
                return clip;
            }
            catch (Exception e)
            {
                E55Log.Write("melody failed: " + Path.GetFileName(path) + ": " + e.Message);
                return null;
            }
        }

        private void FreeMelody()
        {
            if (playingMelody != null) { UnityEngine.Object.Destroy(playingMelody); playingMelody = null; }
            if (playingWww != null) { playingWww.Dispose(); playingWww = null; }
        }

        // lengths in milliseconds; positive = tone, negative = silence
        private static AudioClip MakeClip(string name, int[] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += Mathf.Abs(parts[i]) * Rate / 1000;
            float[] data = new float[total];
            int pos = 0;
            float period = Rate / Hz;
            for (int i = 0; i < parts.Length; i++)
            {
                int n = Mathf.Abs(parts[i]) * Rate / 1000;
                if (parts[i] > 0)
                {
                    int fade = Mathf.Min(100, n / 4);
                    for (int k = 0; k < n; k++)
                    {
                        float ph = (k % period) / period;
                        float v = ph < 0.5f ? 0.3f : -0.3f;
                        if (k < fade) v *= (float)k / fade;
                        else if (k > n - fade) v *= (float)(n - k) / fade;
                        data[pos + k] = v;
                    }
                }
                pos += n;
            }
            AudioClip clip = CreateClip(name, data.Length);
            clip.SetData(data, 0);
            return clip;
        }

        // The AudioClip.Create call has a different shape in different Unity versions, so pick whichever exists.
        private static AudioClip CreateClip(string name, int samples)
        {
            MethodInfo[] all = typeof(AudioClip).GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Name != "Create") continue;
                ParameterInfo[] p = all[i].GetParameters();
                if (p.Length == 6 && p[0].ParameterType == typeof(string) && p[4].ParameterType == typeof(bool) && p[5].ParameterType == typeof(bool))
                    return (AudioClip)all[i].Invoke(null, new object[] { name, samples, 1, Rate, false, false });
            }
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Name != "Create") continue;
                ParameterInfo[] p = all[i].GetParameters();
                if (p.Length == 5 && p[0].ParameterType == typeof(string) && p[4].ParameterType == typeof(bool))
                    return (AudioClip)all[i].Invoke(null, new object[] { name, samples, 1, Rate, false });
            }
            throw new Exception("no usable AudioClip.Create found");
        }

        // one short beep (does not interrupt a ringing alarm)
        public void Beep()
        {
            if (source == null) return;
            source.PlayOneShot(beepClip);
        }

        public void StartAlarm()
        {
            if (source == null) return;
            source.Stop();
            AudioClip clip = alarmClip;
            string what = "Morse S";
            FreeMelody();
            synth = null; synthBuf = null;
            if (rng.NextDouble() < melodyChance)
            {
                int pick = PickNext();
                if (pick < Melodies.Count)
                {
                    // a built-in melody: made in slices by Pump(), then played
                    try
                    {
                        synth = Melodies.Make(pick);
                        synthIndex = pick;
                        synthBuf = new float[synth.Length];
                        synthDone = 0;
                        synthSkip = synth.Loops ? synth.Length : 0;         // a looped melody is made twice: the first lap only warms it up
                        E55Log.Write("alarm: melody " + Melodies.Names[pick] + " is being made (" + synth.Length + " samples" + (synth.Loops ? ", looped" : "") + ")");
                        return;
                    }
                    catch (Exception e) { E55Log.Write("melody failed: " + e.Message); synth = null; synthBuf = null; }
                }
                else
                {
                    string file = melodyFiles[pick - Melodies.Count];
                    AudioClip m = LoadOgg(file);
                    if (m != null) { clip = m; playingMelody = m; what = "melody " + Path.GetFileName(file); }
                }
            }
            source.clip = clip;
            source.loop = true;
            source.Play();
            E55Log.Write("alarm sound started (" + what + "), isPlaying=" + source.isPlaying + ", volume=" + source.volume
                + ", listener volume=" + AudioListener.volume + ", listener pause=" + AudioListener.pause);
        }

        // called every frame; does nothing unless a built-in melody is being made. Works for at most about 4 ms per frame.
        public void Pump()
        {
            if (synth == null) return;
            try
            {
                watch.Reset(); watch.Start();
                while (watch.ElapsedMilliseconds < 4)
                {
                    if (synthSkip > 0)
                    {
                        int n = Mathf.Min(1024, synthSkip);
                        synth.Skip(n); synthSkip -= n;
                        continue;
                    }
                    int left = synthBuf.Length - synthDone;
                    if (left <= 0) break;
                    int m = Mathf.Min(1024, left);
                    synth.Fill(synthBuf, synthDone, m);
                    synthDone += m;
                    if (synthDone >= synthBuf.Length) break;
                }
                if (synthDone >= synthBuf.Length)
                {
                    AudioClip clip = CreateClip("E55_melody", synthBuf.Length);
                    clip.SetData(synthBuf, 0);
                    playingMelody = clip;
                    synth = null; synthBuf = null;
                    source.clip = clip;
                    source.loop = true;
                    source.Play();
                    E55Log.Write("alarm sound started (built-in melody " + Melodies.Names[synthIndex] + "), isPlaying=" + source.isPlaying + ", volume=" + source.volume);
                }
            }
            catch (Exception e)
            {
                E55Log.Write("melody could not be made: " + e.Message);
                synth = null; synthBuf = null;
                source.clip = alarmClip; source.loop = true; source.Play();      // the Morse S instead
            }
        }

        public void StopAlarm()
        {
            if (source == null) return;
            synth = null; synthBuf = null;
            source.loop = false;
            source.Stop();
            source.clip = null;
            FreeMelody();
        }
    }
}
