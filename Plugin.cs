using System;
using HarmonyLib;
using VRage.Plugins;

namespace BinaryStarPlugin
{
    public class Plugin : IPlugin
    {
        public static volatile bool Enabled = true;          // /star2 on|off
        public static volatile int ShadowResolution = 8192;  // /star2 res
        public static float OrbitAngleRadians = 0.6f;

        public void Init(object gameInstance)
        {
            StarLink.LoadSettings();
            try { new Harmony("BinaryStarPlugin").PatchAll(); }
            catch (Exception ex) { Paths.Error(ex.ToString()); }
        }

        public void Update()
        {
            ShaderLoader.Tick();
            if (Enabled) OrbitAngleRadians += 0.003f;
        }

        public void Dispose()
        {
            try
            {
                StarLink.Unhook();
                new Harmony("BinaryStarPlugin").UnpatchAll("BinaryStarPlugin");
                new Harmony("binarystar.primary").UnpatchAll("binarystar.primary");
            }
            catch (Exception ex) { Paths.Error(ex.ToString()); }
        }
    }
}
