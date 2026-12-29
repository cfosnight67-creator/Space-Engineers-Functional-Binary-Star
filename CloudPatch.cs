using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    internal static class CloudShader
    {
        const string Entry = "void __pixel_shader";
        const string Lit = "float3 color = colorSample * shadingMultiplier;";

        public static bool Redirect(string path, ref string result)
        {
            if (!path.EndsWith(@"\Clouds\Clouds.hlsl", StringComparison.OrdinalIgnoreCase)) return false;
            lock (typeof(CloudShader))
            {
                try
                {
                    string source = File.ReadAllText(path);
                    if (!source.Contains(Entry) || !source.Contains(Lit))
                    {
                        Paths.Error("cloud shader doesn't match, left alone");
                        return true;
                    }
                    string dir = Path.GetDirectoryName(path);
                    string copy = Path.Combine(dir, "Clouds.TrueBinaryStar.hlsl");
                    File.WriteAllText(Path.Combine(dir, "Star2Clouds.hlsli"), Hlsl);
                    File.WriteAllText(copy, source
                        .Replace(Entry, "#include \"Star2Clouds.hlsli\"\n\n" + Entry)
                        .Replace(Lit, Lit + "\n    color += colorSample * Star2CloudLight(input.normal);"));
                    result = copy;
                }
                catch (Exception e) { Paths.Error(e.ToString()); }
            }
            return true;
        }

        // Same layout as the sky's view of the b7 buffer
        const string Hlsl = @"cbuffer Star2CloudConstants : register(b7)
{
    matrix _s2cViewProj;
    float4 _s2cParams;
    float3 S2CToLight;
    float  _s2cPad;
    matrix _s2cFar;
    matrix _s2cMid;
    float  S2CStrength;
    float3 _s2cPad2;
};

float3 Star2CloudLight(float3 normal)
{
    if (S2CStrength <= 0.0f || dot(S2CToLight, S2CToLight) < 0.0001f)
        return 0;
    uint packedRgb = (uint)_s2cParams.w;
    float3 tint = float3((packedRgb >> 16) & 255, (packedRgb >> 8) & 255, packedRgb & 255) / 255.0;
    float3 color = pow(tint, 2.2);
    color /= max(dot(color, float3(0.2126, 0.7152, 0.0722)), 0.05);
    float shade = pow(saturate(dot(normal, normalize(S2CToLight)) + 0.3), 3);
    return color * shade * S2CStrength;
}
";
    }

    [HarmonyPatch]
    internal static class CloudBindPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("VRageRender.MyCloudRenderer"), "Render");
        static void Prefix(object[] __args) => AtmosphereBindPatch.Postfix(__args);
    }

    // Draws extra copies of each planet's first cloud layer, slightly higher and turned
    internal static class CloudLayers
    {
        const int Extra = 2; // lower this to 1 or 0 for more FPS
        static readonly Dictionary<uint, List<uint>> _copies = new Dictionary<uint, List<uint>>();
        static readonly HashSet<uint> _planets = new HashSet<uint>();
        static readonly Dictionary<uint, uint> _source = new Dictionary<uint, uint>();
        static uint _nextId = uint.MaxValue - 100000;
        static bool _adding;

        static Type Renderer => AccessTools.TypeByName("VRageRender.MyCloudRenderer");

        static bool Exists(uint id) => ((IDictionary)AccessTools.Field(Renderer, "m_cloudLayers").GetValue(null)).Contains(id);

        [HarmonyPatch]
        internal static class Create
        {
            static MethodBase TargetMethod() => AccessTools.Method(Renderer, "CreateCloudLayer");

            static void Postfix(MethodBase __originalMethod, object[] __args)
            {
                if (_adding) return;
                try
                {
                    object s = __args[0];
                    Type t = s.GetType();
                    uint id = (uint)AccessTools.Field(t, "ID").GetValue(s);
                    uint planet = (uint)AccessTools.Field(t, "AtmosphereID").GetValue(s);
                    if (!_planets.Add(planet)) return;
                    _source[id] = planet;

                    double altitude = (double)AccessTools.Field(t, "Altitude").GetValue(s);
                    float turn = (float)AccessTools.Field(t, "InitialRotation").GetValue(s);
                    float speed = (float)AccessTools.Field(t, "AngularVelocity").GetValue(s);
                    var list = _copies[id] = new List<uint>();
                    _adding = true;
                    for (int i = 1; i <= Extra; i++)
                    {
                        object copy = s; // boxed struct, so take a fresh one each time
                        copy = AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(s, null);
                        uint newId = _nextId++;
                        AccessTools.Field(t, "ID").SetValue(copy, newId);
                        AccessTools.Field(t, "Altitude").SetValue(copy, altitude * (1.0 + 0.006 * i));
                        AccessTools.Field(t, "InitialRotation").SetValue(copy, turn + 2.1f * i);
                        AccessTools.Field(t, "AngularVelocity").SetValue(copy, speed * (1f + 0.35f * i));
                        __originalMethod.Invoke(null, new[] { copy });
                        list.Add(newId);
                    }
                }
                catch (Exception e) { Paths.Error("extra cloud layers failed: " + e); }
                finally { _adding = false; }
            }
        }

        [HarmonyPatch]
        internal static class Remove
        {
            static MethodBase TargetMethod() => AccessTools.Method(Renderer, "RemoveCloud");

            // The game would crash removing a layer twice
            static bool Prefix(uint __0) => __0 < uint.MaxValue - 100000 || Exists(__0);

            static void Postfix(MethodBase __originalMethod, uint __0, bool __1)
            {
                List<uint> list;
                if (!_copies.TryGetValue(__0, out list)) return;
                foreach (uint id in list)
                    if (Exists(id)) __originalMethod.Invoke(null, new object[] { id, __1 });
                if (__1) return; // still fading out
                _copies.Remove(__0);
                uint planet;
                if (_source.TryGetValue(__0, out planet)) { _planets.Remove(planet); _source.Remove(__0); }
            }
        }
    }
}