using System;
using System.Runtime.InteropServices;
using HarmonyLib;
using VRage.Plugins;

namespace BinaryStarPlugin
{
    public class Plugin : IPlugin
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_F9 = 0x78;

        public static bool Enabled = true;
        public static float OrbitAngleRadians = 0.6f;
        private bool _f9WasDown;

        public void Init(object gameInstance)
        {
            try { new Harmony("BinaryStarPlugin").PatchAll(); }
            catch (Exception ex) { Paths.Write("harmony_error.txt", ex.ToString()); }
        }

        public void Update()
        {
            ShaderLoader.Tick();
            bool down = (GetAsyncKeyState(VK_F9) & 0x8000) != 0;
            if (down && !_f9WasDown) Enabled = !Enabled;
            _f9WasDown = down;
            if (Enabled) OrbitAngleRadians += 0.003f;
        }

        public void Dispose() { }
    }
}
