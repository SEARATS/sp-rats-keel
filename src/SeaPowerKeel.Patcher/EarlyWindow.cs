using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using SeaPowerKeel.Loading;

namespace SeaPowerKeel.Patcher
{
    /// <summary>
    /// The loading window from the first moment a DLL of Keel runs: the patcher opens it, before BepInEx has prepared the game's assemblies,
    /// which on a slow disk takes many seconds more. It shows only that the game is opening; Keel's own window opens in its place and
    /// closes it (KeelNames.EarlyWindowSlot). The window's source is Keel's; it uses no Unity type, which would stop BepInEx here.
    /// </summary>
    internal static class EarlyWindow
    {
        public static void Open(string config, Action<string> warn)
        {
            Dictionary<string, string> set = Settings(config);
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || Get(set, "Show").Equals("false", StringComparison.OrdinalIgnoreCase))
                return;
            DateTime started;
            try { started = Process.GetCurrentProcess().StartTime; }
            catch (Exception) { started = DateTime.Now; }
            var options = new OverlayOptions { Early = true };
            if (float.TryParse(Get(set, "Scale"), NumberStyles.Float, CultureInfo.InvariantCulture, out float scale)) options.Scale = scale;
            if (float.TryParse(Get(set, "Opacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out float opacity)) options.Opacity = opacity;
            if (Enum.TryParse(Get(set, "Spot"), out Spot spot)) options.Spot = spot;
            var window = new Overlay(new Progress(() => (DateTime.Now - started).TotalSeconds), options);
            window.Start(warn);
            AppDomain.CurrentDomain.SetData(KeelNames.EarlyWindowSlot, (Func<bool, int[]>)window.HandOver);
        }

        private static string Get(Dictionary<string, string> set, string key) => set.TryGetValue(key, out string value) ? value : "";

        // [Loading window] of Keel's settings file, read as text: BepInEx's own reader is not there yet.
        private static Dictionary<string, string> Settings(string config)
        {
            var set = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inside = false;
            foreach (string raw in config.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("["))
                    inside = line.Equals("[Loading window]", StringComparison.OrdinalIgnoreCase);
                else if (inside && eq > 0 && !line.StartsWith("#"))
                    set[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return set;
        }
    }
}

namespace SeaPowerKeel.Loading
{
    // What the window asks Keel for in the game: none of it is there yet.
    internal static class LoadingWindow
    {
        internal static volatile bool MissionRunning, OnMenuSubPage, ExternalProgress, MakeWay, SummaryReady, OverlayGone, GameDrawsSummary;
        internal static long SceneLoadedTicks;
        internal static int SummaryX, SummaryY, SummaryW, SummaryH;
        internal static float SummaryScale;
        internal static string Alert => null;
        internal static string PreparationStatus => null;
    }
}
