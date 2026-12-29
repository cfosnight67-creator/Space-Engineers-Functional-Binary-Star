using System;
using HarmonyLib;
using VRage.Plugins;

namespace BinaryStarPlugin
{
    public class Plugin : IPlugin
    {
        public static volatile bool Enabled = true;          // /star2 on|off
        public static volatile int ShadowResolution = 4096;  // /star2 res, saved for next launch
        public static int StartResolution = 4096;            // size used until the game closes

        public void Init(object gameInstance)
        {
            StarLink.LoadSettings();
            StartResolution = ShadowResolution;
            ViewExpansion.Apply();
            CtcPatch.Apply();
            try { new Harmony("BinaryStarPlugin").PatchAll(); }
            catch (Exception ex) { Paths.Error(ex.ToString()); }
        }

        public void Update()
        {
            ShaderLoader.Tick();
            ProxyAtmosphere.Tick();
        }

        public void Dispose()
        {
            try
            {
                StarLink.Unhook();
                ProxyAtmosphere.Unhook();
                new Harmony("BinaryStarPlugin").UnpatchAll("BinaryStarPlugin");
                new Harmony("binarystar.views").UnpatchAll("binarystar.views");
                new Harmony("binarystar.primary").UnpatchAll("binarystar.primary");
            }
            catch (Exception ex) { Paths.Error(ex.ToString()); }
        }
    }
}
