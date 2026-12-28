using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace BinaryStarPlugin
{
    // Makes room for more views in the DX11 renderer. Star 2's shadow maps use the new ids.
    // Ids 19+ are the ones MyViewIds already maps to shadow projections 4+.
    internal static class ViewExpansion
    {
        const int Original = 19;
        const int ViewCount = 22;
        const int SingleDepthId = 9; // first spotlight view, template for detail settings
        static bool _resized, _patched;
        public static bool Ready { get; private set; }

        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void Apply()
        {
            try
            {
                var harmony = new Harmony("binarystar.views");
                // Find everything first, so a missing method means nothing is patched
                var patches = new[]
                {
                    P(Method("VRage.Render.Scene.MyScene", "get_ViewCount"), post: nameof(ViewCountPostfix)),
                    P(Method("VRage.Render.Scene.MyActor", "Construct"), post: nameof(ActorPostfix)),
                    P(Method("VRage.Render11.Scene.MyScene11", "AllocateGroupData"), post: nameof(GroupAllocatedPostfix)),
                    P(Method("VRage.Render11.Scene.MyScene11", "FreeGroupData"), pre: nameof(GroupFreedPrefix)),
                    P(Type_("VRage.Render11.GeometryStage2.StaticGroup.MyStaticGroup").GetConstructor(All, null, Type.EmptyTypes, null),
                        post: nameof(StaticGroupPostfix)),
                    P(Method("VRage.Render11.GeometryStage2.Rendering.MyGeometryRenderer", "SetLoddingSetting"), post: nameof(LoddingPostfix)),
                    P(Method("VRageRender.MyGeometryRendererOld", "InitFrame"), post: nameof(OldRendererPostfix)),
                    P(Method("VRage.Render11.Culling.MyCullManager", "InitFrame"), pre: nameof(FramePrefix)),
                };
                foreach (var p in patches)
                    harmony.Patch(p.Item1, p.Item2, p.Item3);
                _patched = true;
            }
            catch (Exception e) { Paths.Error("view expansion not applied: " + e); }
        }

        static Tuple<MethodBase, HarmonyMethod, HarmonyMethod> P(MethodBase target, string pre = null, string post = null)
        {
            if (target == null) throw new MissingMethodException("a view expansion target was not found");
            return Tuple.Create(target,
                pre == null ? null : new HarmonyMethod(typeof(ViewExpansion), pre),
                post == null ? null : new HarmonyMethod(typeof(ViewExpansion), post));
        }

        static Type Type_(string name)
        {
            var t = AccessTools.TypeByName(name);
            if (t == null) throw new TypeLoadException(name);
            return t;
        }

        static MethodInfo Method(string type, string name) => AccessTools.Method(Type_(type), name);

        // Replaces owner.field with a longer copy. Slots are filled by make(oldArray) if given.
        static void Grow(Type type, object owner, string field, Func<Array, object> make = null)
        {
            var f = type.GetField(field, All);
            if (f == null) throw new MissingFieldException(type.Name, field);
            var old = (Array)f.GetValue(owner);
            if (old == null || old.Length >= ViewCount) return;
            var element = old.GetType().GetElementType();
            var bigger = Array.CreateInstance(element, ViewCount);
            Array.Copy(old, bigger, old.Length);
            for (int i = old.Length; i < ViewCount; i++)
            {
                if (make != null) bigger.SetValue(make(old), i);
                else if (element.IsClass && old.GetValue(0) != null)
                    bigger.SetValue(Activator.CreateInstance(old.GetValue(0).GetType(), true), i);
            }
            f.SetValue(owner, bigger);
        }

        static object Manager(string typeName)
        {
            var field = Type_("VRage.Render11.Common.MyManagers").GetFields(All)
                .FirstOrDefault(f => f.IsStatic && f.FieldType.Name == typeName);
            var value = field?.GetValue(null);
            if (value == null) throw new MissingFieldException("MyManagers", typeName);
            return value;
        }

        // Arrays that already exist. Render thread, before this frame's queries are built.
        static void FramePrefix(object __instance)
        {
            if (_resized) return;
            _resized = true;
            try
            {
                object queries = __instance.GetType().GetField("m_cullQueries", All).GetValue(__instance);
                Grow(queries.GetType(), queries, "CullQueries");
                // Passes are allocated per frame, so these slots stay empty
                Grow(queries.GetType(), queries, "RenderingPasses", old => null);

                object geometry = Manager("MyGeometryRenderer");
                foreach (var name in new[] { "m_visibleStaticGroups", "m_visibleInstances",
                                             "m_instanceRenderData", "m_staticGroupsRenderData" })
                    Grow(geometry.GetType(), geometry, name);
                Grow(geometry.GetType(), geometry, "m_loddingSetting", old => old.GetValue(SingleDepthId));

                object scheduler = Manager("MyRenderScheduler");
                Grow(scheduler.GetType(), scheduler, "m_lastCullStats");
                Grow(scheduler.GetType(), scheduler, "m_oldPrepareJob");

                var stats = Type_("VRage.Render11.Tools.MyRendererStats");
                Grow(stats, null, "ViewCullStats");
                Grow(stats, null, "m_viewRenderStats");
                Ready = _patched;
                Paths.Error("info: view arrays enlarged to " + ViewCount);
            }
            catch (Exception e) { Paths.Error("view expansion failed: " + e); }
        }

        static void ViewCountPostfix(ref int __result)
        {
            if (__result == Original) __result = ViewCount;
        }

        // Actors are reused, so this also catches ones first built before the patch
        static void ActorPostfix(object __instance)
        {
            var type = __instance.GetType();
            Grow(type, __instance, "<OccludedState>k__BackingField");
            Grow(type, __instance, "FrameInView");
        }

        static void GroupAllocatedPostfix(object __result)
        {
            Grow(__result.GetType(), __result, "RenderCullData", old =>
            {
                var element = old.GetType().GetElementType();
                object data = element.GetMethod("Create", All).Invoke(null, null);
                var results = element.GetField("ActiveResults", All);
                results.SetValue(data, Activator.CreateInstance(results.GetValue(old.GetValue(0)).GetType(), true));
                return data;
            });
        }

        // The game clears only the first 19 before returning the group to its pool
        static void GroupFreedPrefix(object data)
        {
            var cullData = (Array)data.GetType().GetField("RenderCullData", All).GetValue(data);
            for (int i = Original; i < cullData.Length; i++)
            {
                object item = cullData.GetValue(i);
                var type = item.GetType();
                type.GetField("IterationOffset", All).SetValue(item, 0);
                type.GetField("ActiveActorsLastFrame", All).SetValue(item, 0);
                foreach (var name in new[] { "CulledActors", "ActiveActors", "ActiveResults" })
                {
                    object list = type.GetField(name, All).GetValue(item);
                    AccessTools.Method(list.GetType(), "Clear", Type.EmptyTypes).Invoke(list, null);
                }
                cullData.SetValue(item, i);
            }
        }

        static void StaticGroupPostfix(object __instance) => Grow(__instance.GetType(), __instance, "m_renderData");

        static void LoddingPostfix(object __instance)
        {
            var settings = (Array)__instance.GetType().GetField("m_loddingSetting", All).GetValue(__instance);
            for (int i = Original; i < settings.Length; i++)
                settings.SetValue(settings.GetValue(SingleDepthId), i);
        }

        static void OldRendererPostfix(object __instance)
        {
            var list = (IList)__instance.GetType().GetField("m_workList", All).GetValue(__instance);
            while (list.Count < ViewCount) list.Add(null);
        }
    }
}
