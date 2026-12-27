using System;
using System.IO;
using HarmonyLib;

namespace BinaryStarPlugin
{
    internal static class Paths
    {
        public static string Settings => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "BinaryStar", "star2_settings.txt");

        // Problems only, written to SpaceEngineers.log
        public static void Error(string message)
        {
            try
            {
                var type = AccessTools.TypeByName("VRage.Utils.MyLog");
                object log = AccessTools.Property(type, "Default")?.GetValue(null, null)
                    ?? AccessTools.Field(type, "Default")?.GetValue(null);
                AccessTools.Method(type, "WriteLine", new[] { typeof(string) })
                    ?.Invoke(log, new object[] { "BinaryStar: " + message });
            }
            catch (Exception) { } // logging must never crash the game
        }
    }
}
