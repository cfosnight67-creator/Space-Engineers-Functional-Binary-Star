using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    internal static class StarLink
    {
        public static float Packed, Strength;
        public static volatile float[] ToStar;
        public static float SkyStrength; // like Strength, without the horizon fade
        static object _primary, _secondary, _manager;
        public static bool Active => _secondary != null;
        public static volatile double[] AimData;
        static Type _patched;
        static int _tick;

        static readonly Dictionary<string, Func<object, object>> _members = new Dictionary<string, Func<object, object>>();
        static Type _sector, _core;
        static MethodInfo _convert, _closestPlanet;

        static object Member(object o, Type t, string n)
        {
            string key = t.FullName + "." + n;
            Func<object, object> read;
            if (!_members.TryGetValue(key, out read))
            {
                var f = AccessTools.Field(t, n);
                if (f != null) read = f.GetValue;
                else
                {
                    var p = AccessTools.Property(t, n);
                    if (p != null) read = x => p.GetValue(x, null);
                }
                if (read != null) _members[key] = read;
            }
            return read?.Invoke(o);
        }
        static object Get(object o, string n) => Member(o, o.GetType(), n);
        static double[] V(object v) => new[] { "X", "Y", "Z" }.Select(n => Convert.ToDouble(Get(v, n))).ToArray();
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Cross(double[] a, double[] b) => new[] {
            a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        static double[] Unit(double[] a) { double l = Math.Sqrt(Dot(a, a)); return a.Select(x => x / l).ToArray(); }
        static double Power(object s)
        {
            object i = Get(s, "starInfo");
            double r = Convert.ToDouble(Get(i, "Radius"));
            return r * r * Convert.ToDouble(Get(i, "LightBrightness"));
        }

        static void Find()
        {
            // Build into locals: clearing the fields first let Real Stars update mid-scan
            // with no primary set, which blends both stars into the game sun.
            object manager = null, primary = null, secondary = null;
            foreach (var t in AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => AccessTools.GetTypesFromAssembly(a)).Where(t => t.Name == "SunManager"))
            {
                object m = Member(null, t, "Instance");
                var list = m == null ? null : Get(m, "sunComps") as IEnumerable;
                if (list == null) continue;
                var stars = list.Cast<object>().ToList();
                if (stars.Count < 2) continue;
                // Biggest radius first among equals: that one is the game's sun
                var order = stars.OrderByDescending(s => Math.Round(Power(s)))
                    .ThenByDescending(s => Convert.ToDouble(Get(Get(s, "starInfo"), "Radius"))).ToList();
                manager = m; primary = order[0]; secondary = order[1];
                if (_patched != t)
                {
                    var update = AccessTools.Method(primary.GetType(), "Update");
                    new Harmony("truebinarystar.primary").Patch(update,
                        postfix: new HarmonyMethod(typeof(StarLink), nameof(OnlyPrimary)));
                    _patched = t;
                }
            }
            _manager = manager; _primary = primary; _secondary = secondary;
        }

        static void OnlyPrimary(object __instance, List<float> starBrightness, bool __result)
        {
            if (Plugin.Enabled && _primary != null && !__result && starBrightness.Count > 0 && !ReferenceEquals(__instance, _primary))
                starBrightness[starBrightness.Count - 1] = 0f;
        }

        static float _sat = 0.35f, _bright = 1f;
        static double[] _custom;
        static string SettingsFile => Paths.Settings;

        static double[] Tint(double[] auto)
        {
            double[] c = _custom ?? auto;
            double gray = 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
            return c.Select(v => Math.Max(0, Math.Min(255, gray + (v - gray) * _sat))).ToArray();
        }

        public static void LoadSettings()
        {
            try
            {
                if (System.IO.File.Exists(SettingsFile))
                    foreach (var line in System.IO.File.ReadAllLines(SettingsFile)) Apply(line);
            }
            catch (Exception e) { Paths.Error(e.ToString()); }
        }

        static void Hook()
        {
            try
            {
                object u = Utilities();
                if (u == null) return;
                var ev = u.GetType().GetEvent("MessageEntered");
                var handler = Delegate.CreateDelegate(ev.EventHandlerType, typeof(StarLink).GetMethod("OnChat",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static));
                ev.RemoveEventHandler(u, handler);
                ev.AddEventHandler(u, handler);
            }
            catch (Exception e) { Paths.Error(e.ToString()); }
        }

        public static void Unhook()
        {
            try
            {
                object u = Utilities();
                if (u == null) return;
                var ev = u.GetType().GetEvent("MessageEntered");
                var handler = Delegate.CreateDelegate(ev.EventHandlerType, typeof(StarLink).GetMethod("OnChat",
                    BindingFlags.NonPublic | BindingFlags.Static));
                ev.RemoveEventHandler(u, handler);
                _patched = null; // patch again if the plugin is initialised again
            }
            catch (Exception e) { Paths.Error(e.ToString()); }
        }

        static object Utilities() => Member(null, AccessTools.TypeByName("Sandbox.ModAPI.MyAPIGateway"), "Utilities");

        static bool Apply(string command)
        {
            var p = command.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var any = System.Globalization.NumberStyles.Float;
            float a, b, c;
            int res;
            if (p.Length == 1 && (p[0] == "on" || p[0] == "off")) { Plugin.Enabled = p[0] == "on"; return true; }
            if (p.Length == 2 && p[0] == "res" && int.TryParse(p[1], out res)
                && (res == 1024 || res == 2048 || res == 4096 || res == 8192)) { Plugin.ShadowResolution = res; return true; }
            if (p.Length == 1 && p[0] == "reset") { _sat = 0.35f; _bright = 1f; _custom = null; return true; }
            if (p.Length == 2 && p[0] == "color" && p[1] == "auto") { _custom = null; return true; }
            if (p.Length == 2 && float.TryParse(p[1], any, inv, out a) && a >= 0 && a <= 4)
            {
                if (p[0] == "sat") { _sat = a; return true; }
                if (p[0] == "bright") { _bright = a; return true; }
            }
            if (p.Length == 4 && p[0] == "color" && float.TryParse(p[1], any, inv, out a)
                && float.TryParse(p[2], any, inv, out b) && float.TryParse(p[3], any, inv, out c))
            {
                _custom = new double[] { a, b, c };
                return true;
            }
            return false;
        }

        static void OnChat(string message, ref bool sendToOthers)
        {
            if (message != "/star2" && !message.StartsWith("/star2 ")) return;
            sendToOthers = false;
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string reply = "on, off, res 1024/2048/4096/8192, sat 0-4, bright 0-4, color R G B, color auto, reset";
                if (Apply(message.Substring(6)))
                {
                    string color = _custom == null ? "color auto" : string.Format(inv, "color {0} {1} {2}", _custom[0], _custom[1], _custom[2]);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SettingsFile));
                    System.IO.File.WriteAllLines(SettingsFile, new[] { "sat " + _sat.ToString(inv), "bright " + _bright.ToString(inv), color,
                        Plugin.Enabled ? "on" : "off", "res " + Plugin.ShadowResolution });
                    reply = (Plugin.Enabled ? "on" : "off") + ", res " + Plugin.ShadowResolution + ", sat " + _sat.ToString(inv)
                        + ", bright " + _bright.ToString(inv) + ", " + color;
                    if (Plugin.ShadowResolution != Plugin.StartResolution)
                        reply += " (restart the game to apply the new size)";
                }
                object u = Utilities();
                // The game implements ShowMessage explicitly, so look it up on the interface
                var show = u.GetType().GetInterfaces().Select(t => t.GetMethod("ShowMessage", new[] { typeof(string), typeof(string) }))
                    .FirstOrDefault(m => m != null) ?? u.GetType().GetMethod("ShowMessage", new[] { typeof(string), typeof(string) });
                show?.Invoke(u, new object[] { "Star2", reply });
            }
            catch (Exception e) { Paths.Error(e.ToString()); }
        }

        static bool _planetFailed;
        public static float[] Planet = new float[4]; // center relative to camera, radius

        static void SetPlanet(object camPos)
        {
            var next = new float[4];
            var find = _closestPlanet ?? (_closestPlanet = AccessTools.TypeByName("Sandbox.Game.Entities.MyGamePruningStructure")
                .GetMethods().First(m => m.Name == "GetClosestPlanet" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == camPos.GetType()));
            object planet = find.Invoke(null, new[] { camPos });
            if (planet != null)
            {
                double[] center = V(AccessTools.Method(Get(planet, "PositionComp").GetType(), "GetPosition", Type.EmptyTypes).Invoke(Get(planet, "PositionComp"), null));
                double[] eye = V(camPos);
                for (int i = 0; i < 3; i++) next[i] = (float)(center[i] - eye[i]);
                next[3] = Convert.ToSingle(Get(planet, "AverageRadius"));
            }
            Planet = next;
        }
        static double[] _good; static int _held;
        public static void Update(ref float x, ref float y, ref float z)
        {
            try
            {
                if (_tick++ % 300 == 0) { Find(); Hook(); }
                if (_secondary == null) { Strength = SkyStrength = 0f; return; }

                Type sector = _sector ?? (_sector = AccessTools.TypeByName("Sandbox.Game.World.MySector"));
                object camera = Member(null, sector, "MainCamera");
                if (camera == null) { Strength = SkyStrength = 0f; _secondary = null; return; } // world unloading
                object camPos = Get(camera, "Position");
                Type core = _core ?? (_core = _manager.GetType().Assembly.GetTypes().First(t => t.Name == "RealSunCore"));
                object session = Member(null, core, "Instance");
                object api = session == null ? null : Get(session, "RealSolarSystemsApi");
                if (api == null) { Strength = SkyStrength = 0f; _secondary = null; return; }
                double[] cam = V((_convert ?? (_convert = AccessTools.Method(api.GetType(), "ConvertRealPosToProxy"))).Invoke(api, new[] { camPos }));
                double[] axis = Unit(V(Get(_manager, "sunAxis")));
                double[] sun = V(Get(_manager, "cachedSunDir"));

                double[] d1 = V(Get(_primary, "sunPos")).Select((v, i) => v - cam[i]).ToArray();
                double[] d2 = V(Get(_secondary, "sunPos")).Select((v, i) => v - cam[i]).ToArray();
                double[] u = d1.Select((v, i) => v - axis[i] * Dot(d1, axis)).ToArray();
                double[] w = d2.Select((v, i) => v - axis[i] * Dot(d2, axis)).ToArray();
                double ang = Math.Atan2(Dot(Cross(u, w), axis), Dot(u, w));

                double[] side = Cross(axis, sun);
                double[] dir = Unit(sun.Select((v, i) => v * Math.Cos(ang) + side[i] * Math.Sin(ang)
                    + axis[i] * Dot(axis, sun) * (1 - Math.Cos(ang))).ToArray());
                if (_good != null && Dot(dir, _good) < 0.9998 && _held++ < 3) dir = _good; else { _good = dir; _held = 0; } //HOLD
                x = (float)dir[0]; y = (float)dir[1]; z = (float)dir[2];
                ToStar = new[] { x, y, z };

                double horizon = 1.0; // night is now worked out per pixel in the shader
                try { SetPlanet(camPos); } catch (Exception e) { Planet = new float[4]; if (!_planetFailed) { _planetFailed = true; Paths.Error("planet lookup failed: " + e); } }

                double ratio = Dot(d1, d1) / Dot(d2, d2) * Power(_secondary) / Power(_primary);
                double bigger = Convert.ToDouble(Get(Get(_secondary, "starInfo"), "Radius")) > Convert.ToDouble(Get(Get(_primary, "starInfo"), "Radius")) ? 1 : 0;
                double[] main = Unit(sun);
                AimData = new double[] { main[0], main[1], main[2], x, y, z, ratio, bigger };
                Strength = (float)(Math.Min(ratio, 4.0) * horizon) * _bright;
                // The scattering maths handles sunset itself, so the sky must not fade early
                SkyStrength = (float)Math.Min(ratio, 4.0) * _bright;

                object color = Get(Get(_secondary, "starInfo"), "EffectColor");
                double[] rgb = Tint(V(color).Select(v => v * 0.75 + 255 * 0.25).ToArray());
                Packed = (int)rgb[0] * 65536 + (int)rgb[1] * 256 + (int)rgb[2];
            }
            catch (Exception e)
            {
                Strength = SkyStrength = 0f; _secondary = null;
                Paths.Error(e.ToString());
            }
        }
    }
}