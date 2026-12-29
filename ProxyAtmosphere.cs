using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    // Real Solar Systems draws a distant planet's glow for one sun. This draws it again for star 2.
    internal static class ProxyAtmosphere
    {
        static readonly Harmony _harmony = new Harmony("truebinarystar.proxy");
        static readonly HashSet<Type> _seen = new HashSet<Type>();
        static int _ticks;
        static bool _billboardHooked, _failed;
        [ThreadStatic] static bool _second;
        static float _r, _g, _b, _strength;

        public static void Tick()
        {
            if (_failed || _ticks++ % 300 != 0) return;
            try
            {
                foreach (var t in AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a => AccessTools.GetTypesFromAssembly(a)).Where(t => t.Name == "PlanetProxyInstance"))
                {
                    if (!_seen.Add(t)) continue;
                    if (!_billboardHooked)
                    {
                        var add = AccessTools.TypeByName("VRage.Game.MyTransparentGeometry").GetMethods().First(m =>
                            m.Name == "AddBillboard" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType.Name == "MyBillboard");
                        _harmony.Patch(add, prefix: new HarmonyMethod(typeof(ProxyAtmosphere), nameof(Recolor)));
                        _billboardHooked = true;
                    }
                    _harmony.Patch(AccessTools.Method(t, "Draw"), postfix: new HarmonyMethod(typeof(ProxyAtmosphere), nameof(DrawAgain)));
                }
            }
            catch (Exception e) { _failed = true; Paths.Error("distant atmosphere off: " + e); }
        }

        public static void Unhook() => _harmony.UnpatchAll("truebinarystar.proxy");

        static object Member(object owner, Type type, string name)
        {
            var f = AccessTools.Field(type, name);
            return f != null ? f.GetValue(owner) : AccessTools.Property(type, name).GetValue(owner, null);
        }

        static void DrawAgain(object __instance)
        {
            var dir = StarLink.ToStar;
            if (_second || _failed || dir == null || !Plugin.Enabled || !StarLink.Active || StarLink.SkyStrength <= 0.001f) return;
            try
            {
                var coreType = __instance.GetType().Assembly.GetTypes().First(t => t.Name == "RealSolarSystemsCore");
                object core = Member(null, coreType, "Instance");
                object api = Member(core, coreType, "RealStarsApi");
                var field = AccessTools.Field(api.GetType(), "_getCurrentRealSunDirection");
                object original = field.GetValue(api);

                var vector = field.FieldType.GetGenericArguments()[0];
                object toStar = Activator.CreateInstance(vector, (double)dir[0], (double)dir[1], (double)dir[2]);
                var fake = Expression.Lambda(field.FieldType, Expression.Constant(toStar, vector)).Compile();

                int p = (int)StarLink.Packed;
                _r = (float)Math.Pow(((p >> 16) & 255) / 255.0, 2.2);
                _g = (float)Math.Pow(((p >> 8) & 255) / 255.0, 2.2);
                _b = (float)Math.Pow((p & 255) / 255.0, 2.2);
                float lum = Math.Max(0.2126f * _r + 0.7152f * _g + 0.0722f * _b, 0.05f);
                _r /= lum; _g /= lum; _b /= lum;
                _strength = StarLink.SkyStrength;

                try
                {
                    field.SetValue(api, fake);
                    _second = true;
                    AccessTools.Method(__instance.GetType(), "Draw").Invoke(__instance, null);
                }
                finally { _second = false; field.SetValue(api, original); }
            }
            catch (Exception e) { _failed = true; Paths.Error("distant atmosphere off: " + e); }
        }

        // Only touches the billboards made during the second draw
        static void Recolor(object __0)
        {
            if (!_second) return;
            var color = AccessTools.Field(__0.GetType(), "Color");
            object c = color.GetValue(__0);
            foreach (var pair in new[] { Tuple.Create("X", _r), Tuple.Create("Y", _g), Tuple.Create("Z", _b) })
            {
                var part = AccessTools.Field(c.GetType(), pair.Item1);
                part.SetValue(c, (float)part.GetValue(c) * pair.Item2);
            }
            color.SetValue(__0, c);
            var intensity = AccessTools.Field(__0.GetType(), "ColorIntensity");
            intensity.SetValue(__0, (float)intensity.GetValue(__0) * _strength);
        }
    }
}