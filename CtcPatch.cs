using System;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    // "Always aim at sun": skip a hidden star, then take the brighter one, then the larger one.
    internal static class CtcPatch
    {
        static bool _failed;

        public static void Apply()
        {
            try
            {
                var type = AccessTools.TypeByName("SpaceEngineers.Game.EntityComponents.Blocks.MySunTrackingComponent");
                new Harmony("TrueBinaryStarPlugin").Patch(AccessTools.Method(type, "AimToSun"),
                    postfix: new HarmonyMethod(typeof(CtcPatch), nameof(Postfix)));
            }
            catch (Exception e) { Paths.Error("CTC patch failed: " + e); }
        }

        static object Read(object o, string n)
        {
            var p = AccessTools.Property(o.GetType(), n);
            return p != null ? p.GetValue(o, null) : AccessTools.Field(o.GetType(), n).GetValue(o);
        }
        static double[] Vec(object v) => new[] {
            Convert.ToDouble(Read(v, "X")), Convert.ToDouble(Read(v, "Y")), Convert.ToDouble(Read(v, "Z")) };
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        static void Postfix(object __instance)
        {
            var data = StarLink.AimData;
            if (!Plugin.Enabled || !StarLink.Active || data == null) return;
            try
            {
                object prediction = Read(Read(Read(__instance, "Entity"), "TargetingSystem"), "TargetPrediction");
                object target = Read(prediction, "TargetPosition");
                var sector = AccessTools.TypeByName("Sandbox.Game.World.MySector");
                var sunProperty = AccessTools.Property(sector, "DirectionToSunNormalized");
                object sunValue = sunProperty != null ? sunProperty.GetValue(null, null)
                    : AccessTools.Field(sector, "DirectionToSunNormalized").GetValue(null);
                double[] gameSun = Vec(sunValue), aim = Vec(target), from = new double[3];
                for (int i = 0; i < 3; i++) from[i] = aim[i] - gameSun[i] * 1000;

                double[] first = { data[0], data[1], data[2] }, second = { data[3], data[4], data[5] };
                bool useSecond = data[6] > 1.02 || (data[6] > 0.98 && data[7] > 0.5);
                double[] best = useSecond ? second : first, other = useSecond ? first : second;
                if (Hidden(from, best, target.GetType()) && !Hidden(from, other, target.GetType())) best = other;

                object result = Activator.CreateInstance(target.GetType(),
                    from[0] + best[0] * 1000, from[1] + best[1] * 1000, from[2] + best[2] * 1000);
                var property = AccessTools.Property(prediction.GetType(), "TargetPosition");
                if (property != null) property.SetValue(prediction, result, null);
                else AccessTools.Field(prediction.GetType(), "TargetPosition").SetValue(prediction, result);
            }
            catch (Exception e) { if (!_failed) { _failed = true; Paths.Error("CTC aim failed: " + e); } }
        }

        static bool Hidden(double[] from, double[] dir, Type vector)
        {
            var find = AccessTools.Method(AccessTools.TypeByName("Sandbox.Game.Entities.MyGamePruningStructure"),
                "GetClosestPlanet", new[] { vector.MakeByRefType() })
                ?? AccessTools.Method(AccessTools.TypeByName("Sandbox.Game.Entities.MyGamePruningStructure"),
                "GetClosestPlanet", new[] { vector });
            object planet = find.Invoke(null, new[] { Activator.CreateInstance(vector, from[0], from[1], from[2]) });
            if (planet == null) return false;
            object position = Read(planet, "PositionComp");
            double[] center = Vec(AccessTools.Method(position.GetType(), "GetPosition", Type.EmptyTypes).Invoke(position, null));
            double[] up = { from[0] - center[0], from[1] - center[1], from[2] - center[2] };
            double height = Math.Sqrt(Dot(up, up));
            if (height < 1) return false;
            double k = Math.Min(1.0, Convert.ToDouble(Read(planet, "AverageRadius")) / height);
            return Dot(dir, up) / height < -Math.Sqrt(1 - k * k);
        }
    }
}