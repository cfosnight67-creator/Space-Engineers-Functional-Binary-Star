using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace BinaryStarPlugin
{
    // Spotlights keep shadow slot 0. Star 2 uses slots 1-3.
    [HarmonyPatch]
    internal static class SpotlightSlotLimitPatch
    {
        static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.TypeByName("VRageRender.MyShadows"), "PrepareSpotlights");

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var hits = list.FindAll(i => i.opcode == OpCodes.Ldc_I4_4);
            if (hits.Count == 1) hits[0].opcode = OpCodes.Ldc_I4_1;
            Paths.Write("spotlight_patch.txt",
                hits.Count == 1 ? "OK: spotlights limited to 1" : "NOT APPLIED, matches=" + hits.Count);
            return list;
        }
    }
}
