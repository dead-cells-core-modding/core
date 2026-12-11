using dc.h2d.col;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using ModCore.Hooks;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection.Emit;
using System.Text;

namespace TestRunner
{
    public class HarmonyXTest
    {
        private static int executionMarks;

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(400)]
        private static class Patch_1
        {
            static bool Prefix(Bounds b)
            {
                b.xMin = 114514;
                b.yMax = 123;
                return true;
            }
            static void Postfix(Bounds __instance)
            {
                __instance.xMax = 20071003;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(100)]
        private static class Patch_2
        {
            static bool Prefix(Bounds b)
            {
                b.xMin = 54250;
                return true;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(400)]
        private static class Patch_3
        {
            static bool Prefix(Bounds b)
            {
                b.xMin = 114514;
                b.yMax = 123;
                return true;
            }
            static void Postfix(Bounds __instance)
            {
                __instance.xMax = 20071003;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(300)]
        private static class NestedPatch_1
        {
            static void Prefix()
            {
                executionMarks |= 1 << 16;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(200)]
        private static class NestedPatch_2
        {
            static void Prefix()
            {
                executionMarks |= 1 << 17;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        [HarmonyPriority(100)]
        private static class NestedPatch_3
        {
            static void Prefix()
            {
                executionMarks |= 1 << 18;
            }
        }

        [HarmonyPatch(typeof(Bounds), nameof(Bounds.load))]
        private static class TranspilerPatch
        {
            [HarmonyTranspiler]
            static IEnumerable<CodeInstruction> Transpiler( IEnumerable<CodeInstruction> instructions )
            {
                var list = new List<CodeInstruction>(instructions);
                var field = AccessTools.Field(typeof(HarmonyXTest), nameof(executionMarks));

                list.Insert(0, new CodeInstruction(OpCodes.Ldsfld, field));
                list.Insert(1, new CodeInstruction(OpCodes.Ldc_I4, 1 << 19));
                list.Insert(2, new CodeInstruction(OpCodes.Or));
                list.Insert(3, new CodeInstruction(OpCodes.Stsfld, field));
                return list;
            }
        }

        [Fact]
        public void Test_1()
        {
            var inst = Harmony.CreateAndPatchAll(typeof(Patch_1));

            var original = typeof(Bounds).GetMethod(nameof(Bounds.load));
            var patcher = original.GetMethodPatcher();

            Assert.True(patcher is PseudocodeMethodPatcher);

            var b1 = new Bounds();

            b1.load(new()
            {
                xMin = 1,
                xMax = 2
            });

            Assert.Equal(114514, b1.xMin);
            Assert.Equal(20071003, b1.xMax);

            inst.UnpatchSelf();

            b1.load(new()
            {
                xMin = 1145
            });

            Assert.Equal(1145, b1.xMin);
        }

        [Fact]
        public void Test_2()
        {
            var inst1 = Harmony.CreateAndPatchAll(typeof(Patch_3));
            var inst2 = Harmony.CreateAndPatchAll(typeof(Patch_2));

            var original = typeof(Bounds).GetMethod(nameof(Bounds.load));
            var patcher = original.GetMethodPatcher();

            Assert.True(patcher is PseudocodeMethodPatcher);

            var b1 = new Bounds();
            b1.load(new());

            Assert.Equal(54250, b1.xMin);

            Hook_Bounds.load += Hook_Bounds_load;

            b1.load(new());

            Assert.Equal(54250, b1.xMin);
            Assert.Equal(749, b1.yMin);
            Assert.Equal(123, b1.yMax);

            Hook_Bounds.load -= Hook_Bounds_load;
            inst1.UnpatchSelf();
            inst2.UnpatchSelf();
        }

        [Fact]
        public void Test_3()
        {
            executionMarks = 0;

            var inst1 = Harmony.CreateAndPatchAll(typeof(NestedPatch_1));
            var inst2 = Harmony.CreateAndPatchAll(typeof(NestedPatch_2));
            var inst3 = Harmony.CreateAndPatchAll(typeof(NestedPatch_3));

            Hook_Bounds.load += NestedHook_1;
            Hook_Bounds.load += NestedHook_2;

            try
            {
                var b1 = new Bounds();
                b1.load(new());

                const int expected =
                    (1 << 16) | (1 << 17) | (1 << 18) |
                    (1 << 0) | (1 << 1);
                Assert.Equal(expected, executionMarks);
            }
            finally
            {
                Hook_Bounds.load -= NestedHook_2;
                Hook_Bounds.load -= NestedHook_1;
                inst3.UnpatchSelf();
                inst2.UnpatchSelf();
                inst1.UnpatchSelf();
            }
        }

        [Fact]
        public void Test_4()
        {
            executionMarks = 0;

            var inst = Harmony.CreateAndPatchAll(typeof(TranspilerPatch));
            try
            {
                var original = typeof(Bounds).GetMethod(nameof(Bounds.load));
                Assert.True(original.GetMethodPatcher() is PseudocodeMethodPatcher);

                var b1 = new Bounds();
                b1.load(new());

                Assert.Equal(1 << 19, executionMarks);
            }
            finally
            {
                inst.UnpatchSelf();
            }
        }

        private void NestedHook_1( Hook_Bounds.orig_load orig, Bounds self, Bounds b )
        {
            executionMarks |= 1 << 0;
            orig(self, b);
        }

        private void NestedHook_2( Hook_Bounds.orig_load orig, Bounds self, Bounds b )
        {
            executionMarks |= 1 << 1;
            orig(self, b);
        }

        private void Hook_Bounds_load(Hook_Bounds.orig_load orig, Bounds self, Bounds b)
        {
            b.xMin = 666;
            b.yMin = 749;
            orig(self, b);
        }
    }
}
