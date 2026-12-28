using System;
using HarmonyLib;

namespace BinaryStarPlugin
{
    // Shrinks star 2's culling box to the part that can shadow something on screen.
    // Only culling changes; the shadow maps are drawn with the same projection as before.
    internal static class Star2ViewCull
    {
        static bool _failed, _logged;
        static void Log(string t) { try { System.IO.File.AppendAllText(Environment.ExpandEnvironmentVariables(@"%APPDATA%\Pulsar\Legacy\Local\BinaryStarPlugin\cull.txt"), t); } catch { } }

        static object Get(object owner, Type type, string name)
        {
            var f = AccessTools.Field(type, name);
            return f != null ? f.GetValue(owner) : AccessTools.Property(type, name).GetValue(owner, null);
        }

        static double F(object v, string n) => Convert.ToDouble(AccessTools.Field(v.GetType(), n).GetValue(v));

        public static void Crop(double[] m, double half, double depth)
        {
            if (_failed) return;
            try
            {
                object env = Get(null, AccessTools.TypeByName("VRageRender.MyRender11"), "Environment");
                object matrices = Get(env, env.GetType(), "Matrices");
                object frustum = Get(matrices, matrices.GetType(), "ViewFrustumClippedD");
                var corners = (Array)AccessTools.Method(frustum.GetType(), "GetCorners", Type.EmptyTypes).Invoke(frustum, null);

                var p = new double[8][];
                for (int i = 0; i < 8; i++)
                {
                    object c = corners.GetValue(i);
                    p[i] = new[] { F(c, "X") - Star2ShadowState.CamX, F(c, "Y") - Star2ShadowState.CamY, F(c, "Z") - Star2ShadowState.CamZ };
                }
                if (Len(p[0]) > 1000) throw new Exception("unexpected frustum position");

                var fwd = new double[3];
                for (int i = 4; i < 8; i++)
                    for (int a = 0; a < 3; a++) fwd[a] += p[i][a];
                double fl = Len(fwd);
                for (int a = 0; a < 3; a++) fwd[a] /= fl;

                // farthest a pixel using this map can be from the camera
                double reach = Math.Sqrt(2 * half * half + depth * depth / 4);

                // start with the camera itself, then the four view edges out to that distance
                double minX = m[12], maxX = m[12], minY = m[13], maxY = m[13];
                for (int i = 4; i < 8; i++)
                {
                    double t = reach / (p[i][0] * fwd[0] + p[i][1] * fwd[1] + p[i][2] * fwd[2]);
                    double x = m[12], y = m[13];
                    for (int a = 0; a < 3; a++)
                    {
                        x += p[i][a] * t * m[a * 4];
                        y += p[i][a] * t * m[a * 4 + 1];
                    }
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }

                double pad = 3.0 / half; // 3 m of slack
                Narrow(m, 0, minX - pad, maxX + pad);
                Narrow(m, 1, minY - pad, maxY + pad);
            }
            catch (Exception e) { _failed = true; Log("view culling off: " + e + "\n"); }
            if (!_logged && !_failed) { _logged = true; Log("view culling active\n"); }
        }

        static double Len(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);

        static void Narrow(double[] m, int col, double min, double max)
        {
            min = Math.Max(-1, min);
            max = Math.Min(1, max);
            if (max - min < 0.001) return;
            double scale = 2 / (max - min), shift = -(max + min) / (max - min);
            for (int row = 0; row < 3; row++) m[row * 4 + col] *= scale;
            m[12 + col] = m[12 + col] * scale + shift;
        }
    }
}