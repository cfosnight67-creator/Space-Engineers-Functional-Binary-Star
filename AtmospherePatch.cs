using System;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    // Adds star 2's scattering to the sky: the game's own atmosphere function, run a second time.
    internal static class AtmospherePatch
    {
        const string Include = "#include \"AtmosphereCommon.hlsli\"";
        const string EnvDraw = "float4 atmoColor = ComputeAtmosphere(V, position, directionalLightVec, depth, native_depth, PASS_COUNT);";
        const string Draw = "output = ComputeAtmosphere(input.V, input.position, frame_.Light.directionalLightVec, input.depth, input.native_depth, PASS_COUNT);";

        // Returns the original path if anything doesn't look as expected
        public static string Build(string original)
        {
            try
            {
                var source = File.ReadAllText(original);
                bool env = original.EndsWith("AtmosphereEnv.hlsl", StringComparison.OrdinalIgnoreCase);
                if (!source.Contains(Include) || !source.Contains(env ? EnvDraw : Draw))
                {
                    Paths.Append("shader_loader.txt", "atmosphere shader doesn't match the expected lines, star 2 sky is off");
                    return original;
                }
                var dir = Path.GetDirectoryName(original);
                var copy = Path.Combine(dir, Path.GetFileNameWithoutExtension(original) + ".TrueBinaryStar.hlsl");
                File.WriteAllText(Path.Combine(dir, "Star2Atmosphere.hlsli"), Hlsl);
                File.WriteAllText(copy, source
                    .Replace(Include, Include + "\n#include \"Star2Atmosphere.hlsli\"")
                    .Replace(EnvDraw, EnvDraw + "\n    atmoColor.rgb += Star2Sky(V, position, depth, native_depth, PASS_COUNT);")
                    .Replace(Draw, Draw + "\n\toutput.rgb += Star2Sky(input.V, input.position, input.depth, input.native_depth, PASS_COUNT);\n\tif (S2SkyStrength > 0.0f && !IsDepthForeground(input.native_depth)) output.rgb *= float3(0.85, 0.93, 1.15);"));
                return copy;
            }
            catch (Exception e)
            {
                Paths.Error(e.ToString());
                return original;
            }
        }

        // The cbuffer must match Star2ShadowConstantsData field for field
        const string Hlsl = @"cbuffer Star2SkyConstants : register(b7)
{
    matrix _s2ViewProj;
    float4 _s2Params;
    float3 S2ToLight;
    float  _s2ToLightPad;
    matrix _s2FarViewProj;
    matrix _s2MidViewProj;
    float  S2SkyStrength;
    float3 _s2SkyPad;
};

float3 Star2Sky(float3 V, float3 position, float depth, float native_depth, int steps)
{
    if (S2SkyStrength <= 0.0f || dot(S2ToLight, S2ToLight) < 0.0001f)
        return 0;

    uint packedRgb = (uint)_s2Params.w;
    float3 tint = float3((packedRgb >> 16) & 255, (packedRgb >> 8) & 255, packedRgb & 255) / 255.0;
    float3 color = pow(tint, 2.2);
    color /= max(dot(color, float3(0.2126, 0.7152, 0.0722)), 0.05);

    // The game passes the direction the light travels, so flip the direction to the star
    float4 sky = ComputeAtmosphere(V, position, -normalize(S2ToLight), depth, native_depth, steps);
    return sky.rgb * color * S2SkyStrength;
}
";
    }

    // Makes star 2's constants visible to the atmosphere pixel shader
    [HarmonyPatch]
    internal static class AtmosphereBindPatch
    {
        static bool _failed;

        static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.TypeByName("VRageRender.MyAtmosphereRenderer"), "RenderBegin");

        static object Field(object owner, string name)
        {
            for (Type t = owner.GetType(); t != null; t = t.BaseType)
            {
                var f = AccessTools.Field(t, name);
                if (f != null) return f.GetValue(owner);
            }
            return null;
        }

        internal static void Postfix(object[] __args)
        {
            if (_failed || Star2ShadowState.ConstantBuffer == null) return;
            try
            {
                object rc = __args[0];
                object ps = AccessTools.Property(rc.GetType(), "PixelShader").GetValue(rc, null);
                object stage = Field(ps, "m_shaderStage");
                object buffer = null;
                foreach (var p in Star2ShadowState.ConstantBuffer.GetType().GetProperties(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                    if (p.PropertyType.Name == "Buffer") { buffer = p.GetValue(Star2ShadowState.ConstantBuffer, null); break; }
                foreach (var m in stage.GetType().GetMethods())
                {
                    var args = m.GetParameters();
                    if (m.Name != "SetConstantBuffer" || args.Length != 2 || args[1].ParameterType.Name != "Buffer") continue;
                    m.Invoke(stage, new[] { (object)Star2ShadowState.ShadowCbSlot, buffer });
                    break;
                }
            }
            catch (Exception e) { _failed = true; Paths.Error(e.ToString()); }
        }
    }
}
