using System;
using HarmonyLib;
using VRage.Plugins;

namespace TrueBinaryStarPlugin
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
            try { new Harmony("TrueBinaryStarPlugin").PatchAll(); }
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
                new Harmony("TrueBinaryStarPlugin").UnpatchAll("TrueBinaryStarPlugin");
                new Harmony("truebinarystar.views").UnpatchAll("truebinarystar.views");
                new Harmony("truebinarystar.primary").UnpatchAll("truebinarystar.primary");
            }
            catch (Exception ex) { Paths.Error(ex.ToString()); }
        }
    }
}
