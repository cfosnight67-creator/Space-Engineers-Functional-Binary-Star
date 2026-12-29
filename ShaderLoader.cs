using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    [HarmonyPatch]
    internal static class ShaderLoader
    {
        static readonly object _lock = new object();
        static readonly Dictionary<string, string> _done = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static volatile bool _hooked, _seenLightDir, _seenAtmosphere;
        static int _ticks;

        static void Log(string s) => Paths.Append("shader_loader.txt", DateTime.Now + " " + s);

        // Called every game update. If LightDir was compiled before the hook
        // was installed, ask the renderer to reload its shaders, once.
        public static void Tick()
        {
            if (!_hooked || _ticks > 300 || ++_ticks != 300 || (_seenLightDir && _seenAtmosphere)) return;
            try
            {
                var proxy = AccessTools.TypeByName("VRageRender.MyRenderProxy");
                var reload = proxy == null ? null : AccessTools.Method(proxy, "ReloadEffects", Type.EmptyTypes);
                if (reload == null)
                {
                    Log("LightDir not seen, and MyRenderProxy.ReloadEffects() was not found");
                    return;
                }
                reload.Invoke(null, null);
            }
            catch (Exception e) { Log(e.ToString()); }
        }

        static IEnumerable<MethodBase> TargetMethods()
        {
            var t = AccessTools.TypeByName("VRageRender.MyShaderCompiler");
            var found = AccessTools.GetDeclaredMethods(t).Where(m =>
                (m.Name == "Compile" || m.Name == "PreprocessShader") &&
                m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == typeof(string))
                .Cast<MethodBase>().ToList();
            _hooked = found.Count > 0;
            return found;
        }

        static void Prefix(ref string __0)
        {
            if (__0 == null) return;
            // The game can mix separators, e.g. Shaders\Lighting/LightDir.hlsl
            var path = __0.Replace('/', '\\');
            if (CloudShader.Redirect(path, ref __0)) return;
            bool lightDir = path.EndsWith(@"\Lighting\LightDir.hlsl", StringComparison.OrdinalIgnoreCase);
            bool atmosphere = path.EndsWith(@"\Atmosphere\AtmosphereGBuffer.hlsl", StringComparison.OrdinalIgnoreCase) || path.EndsWith(@"\Atmosphere\AtmosphereEnv.hlsl", StringComparison.OrdinalIgnoreCase);
            if (!lightDir && !atmosphere) return;
            if (lightDir) _seenLightDir = true; else _seenAtmosphere = true;
            lock (_lock)
            {
                string result;
                if (!_done.TryGetValue(path, out result))
                {
                    result = lightDir ? Build(path) : AtmospherePatch.Build(path);
                    _done[path] = result;
                }
                __0 = result;
            }
        }

        static string Build(string original)
        {
            try
            {
                var source = File.ReadAllText(original);
                if (source.Contains("Star2ShadowMap"))
                {
                    return original;
                }
                var patched = ShaderPatch.Apply(source);
                if (patched == null)
                {
                    Log("LightDir doesn't match the expected lines, star 2 lighting is off");
                    return original;
                }
                var dir = Path.GetDirectoryName(original);
                var copy = Path.Combine(dir, "LightDir.TrueBinaryStar.hlsl");
                File.WriteAllText(Path.Combine(dir, "Star2.hlsli"), Hlsl);
                File.WriteAllText(copy, patched);
                return copy;
            }
            catch (Exception e)
            {
                Log(e.ToString());
                return original;
            }
        }

        const string Hlsl = @"// True binary star lighting. Include after Light.hlsli.
Texture2D<float> Star2ShadowMap : register(t30);
Texture2D<float> Star2ShadowMapFar : register(t31);
Texture2D<float> Star2ShadowMapMid : register(t32);
Texture2D<float> Star2ShadowMapHorizon : register(t33);

cbuffer Star2ShadowConstants : register(b7)
{
    matrix Star2ViewProj;
    float  Star2ShadowEnabled;
    float  Star2ShadowBias;
    float2 _star2ParamsPad;
    float3 Star2ToLight;
    float  _star2ToLightPad;
    matrix Star2FarViewProj;
    matrix Star2MidViewProj;
    float4 _star2Sky;
    float4 Star2Planet;
    matrix Star2HorizonViewProj;
};

float SampleStar2Cascade(Texture2D<float> map, matrix viewProj, float bias, float3 worldPos, out float weight)
{
    weight = 0.0f;
    float4 clipPos = mul(float4(worldPos, 1.0f), viewProj);
    float3 ndc = clipPos.xyz / max(clipPos.w, 0.0001f);
    float2 uv = float2(ndc.x * 0.5f + 0.5f, -ndc.y * 0.5f + 0.5f);
    if (any(uv <= 0.0f) || any(uv >= 1.0f) || ndc.z <= 0.0f || ndc.z >= 1.0f)
        return 1.0f;

    uint w, h;
    map.GetDimensions(w, h);
    bias *= 8192.0f / (float)w; // bigger texels need more bias
    int2 size = int2(w, h);
    int2 baseTexel = int2(floor(uv * size - 0.5f));
    float2 f = frac(uv * size - 0.5f);
    float sum = 0.0f;
    [unroll]
    for (int oy = -1; oy <= 2; oy++)
    {
        [unroll]
        for (int ox = -1; ox <= 2; ox++)
        {
            int2 t = clamp(baseTexel + int2(ox, oy), int2(0, 0), size - 1);
            float wx = ox == -1 ? 1.0f - f.x : (ox == 2 ? f.x : 1.0f);
            float wy = oy == -1 ? 1.0f - f.y : (oy == 2 ? f.y : 1.0f);
            sum += (ndc.z - bias <= map.Load(int3(t, 0))) ? wx * wy : 0.0f;
        }
    }
    float edge = min(min(uv.x, 1.0f - uv.x), min(uv.y, 1.0f - uv.y));
    weight = smoothstep(0.0f, 0.1f, edge);
    return sum / 9.0f;
}

float SampleStar2Shadow(float3 worldPos)
{
    if (Star2ShadowEnabled < 0.5f)
        return 1.0f;

    float nearW, farW;
    float nearLit = SampleStar2Cascade(Star2ShadowMap, Star2ViewProj, Star2ShadowBias, worldPos, nearW);
    nearW *= 1.0f - smoothstep(5.0f, 10.0f, length(worldPos)); // NEAR BLEND
    float farLit = SampleStar2Cascade(Star2ShadowMapFar, Star2FarViewProj, _star2ParamsPad.x, worldPos, farW);
    farW *= 1.0f - smoothstep(320.0f, 400.0f, length(worldPos)); // FAR CUTOFF
    float midW;
    float midLit = SampleStar2Cascade(Star2ShadowMapMid, Star2MidViewProj, 0.00003f, worldPos, midW);
    midW *= 1.0f - smoothstep(40.0f, 50.0f, length(worldPos)); // MID BLEND
    float horizonW;
    float horizonLit = SampleStar2Cascade(Star2ShadowMapHorizon, Star2HorizonViewProj, 0.0000625f, worldPos, horizonW);
    horizonW *= 1.0f - smoothstep(1600.0f, 2000.0f, length(worldPos)); // HORIZON CUTOFF
    return lerp(lerp(lerp(lerp(1.0f, horizonLit, horizonW), farLit, farW), midLit, midW), nearLit, nearW);
}

// Evaluates Star 2 diffuse + specular lighting using the engine's CalculateLight BRDF
float3 EvalStar2Light(SurfaceInterface input, float sun2Shadow)
{
    if (length(Star2ToLight) < 0.0001f) return 0;
    float3 toLight = normalize(Star2ToLight);
    uint packedRgb = (uint)_star2ParamsPad.y; float3 tint = float3((packedRgb >> 16) & 255, (packedRgb >> 8) & 255, packedRgb & 255) / 255.0; float3 color = dot(frame_.Light.directionalLightColor, float3(0.2126, 0.7152, 0.0722)) * pow(tint, 2.2) * _star2ToLightPad;
    float3 star2Lit = CalculateLight(
        input,
        toLight,
        color,
        frame_.Light.directionalLightSpecularColor * _star2ToLightPad,
        frame_.Light.directionalLightGlossFactor,
        frame_.Light.directionalLightDiffuseFactor,
        frame_.Light.directionalLightSpecularFactor
    );
    float day = 1.0f;
    if (Star2Planet.w > 0.0f)
    {
        float3 d = input.position - Star2Planet.xyz;
        float dist = max(length(d), 1.0f);
        float s = saturate(Star2Planet.w / dist);
        float limit = -sqrt(1.0f - s * s);
        day = smoothstep(limit - 0.08f, limit + 0.04f, dot(d / dist, toLight));
    }
    return star2Lit * saturate(sun2Shadow) * day;
}

";
    }
}
