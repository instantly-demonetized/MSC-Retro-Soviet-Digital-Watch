using System;
using System.IO;
using System.Reflection;

namespace Elektronika55
{
    // The model, the dial picture and the note are inside the DLL (embedded resources).
    // A loose file with the same name in Mods\Assets\Elektronika55 wins, so anybody can still swap them.
    internal static class E55Res
    {
        public static byte[] Read(string name)
        {
            try
            {
                string file = Path.Combine(WatchSettings.Dir, name);
                if (File.Exists(file)) return File.ReadAllBytes(file);
            }
            catch (Exception) { }
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Elektronika55." + name);
            if (s == null) return null;
            using (s)
            {
                byte[] b = new byte[s.Length];
                int got = 0;
                while (got < b.Length) { int n = s.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                return b;
            }
        }

        // only a loose file in Mods\Assets\Elektronika55, never the built-in copy (null when there is none)
        public static byte[] ReadLoose(string name)
        {
            try
            {
                string file = Path.Combine(WatchSettings.Dir, name);
                if (File.Exists(file)) return File.ReadAllBytes(file);
            }
            catch (Exception) { }
            return null;
        }

        public static string[] Lines(string name)
        {
            byte[] b = Read(name);
            if (b == null) return null;
            return System.Text.Encoding.UTF8.GetString(b).Split('\n');
        }
    }
}
