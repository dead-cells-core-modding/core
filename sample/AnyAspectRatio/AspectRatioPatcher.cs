using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing.LowLevel;
using ModCore.Mixin;
using Serilog;

namespace AnyAspectRatio
{
    /// <summary>
    /// Settings consumed by the <c>Main.onResize</c> bytecode patch. Mixin patch
    /// methods cannot take extra arguments, so the settings are held here.
    /// </summary>
    internal static class AspectRatioPatchSettings
    {
        /// <summary>
        /// Gets or sets a value indicating whether the stage size clamps should
        /// be removed.
        /// </summary>
        public static bool FillWindow { get; set; }

        /// <summary>
        /// Gets or sets the view scale multiplier.
        /// </summary>
        public static double Fov { get; set; } = 1.0;

        /// <summary>
        /// Gets or sets the logger used by the patch.
        /// </summary>
        public static ILogger Logger { get; set; } = Log.Logger;
    }

    /// <summary>
    /// Patches the size clamps and view scale inside <c>Main.onResize</c>. Only
    /// the individual instructions are edited, so the rest of the method keeps
    /// running normally.
    /// </summary>
    internal static class AspectRatioPatcher
    {
        /// <summary>
        /// Applies the requested edits to the function exposed through
        /// <paramref name="patcher"/>.
        /// </summary>
        /// <param name="patcher">The editor for <c>Main.onResize</c>.</param>
        public static void PatchOnResize( HlRawFunctionPatcher patcher )
        {
            var logger = AspectRatioPatchSettings.Logger;

            if (AspectRatioPatchSettings.FillWindow)
            {
                var count = PatchStageClamps(patcher);
                if (count == 2)
                {
                    logger.Information("Removed {count} stage size clamp(s) from Main.onResize", count);
                }
                else
                {
                    logger.Warning(
                        "Expected 2 stage size clamps in Main.onResize, found {count}; leaving them intact", count);
                }
            }

            if (AspectRatioPatchSettings.Fov != 1.0)
            {
                var count = PatchFov(patcher, AspectRatioPatchSettings.Fov);
                if (count == 1)
                {
                    logger.Information("Applied view scale {fov} to Main.onResize", AspectRatioPatchSettings.Fov);
                }
                else
                {
                    logger.Warning(
                        "Expected 1 view scale divisor in Main.onResize, found {count}; leaving it intact", count);
                }
            }
        }

        private static int PatchStageClamps( HlRawFunctionPatcher patcher )
        {
            var instructions = patcher.Instructions;
            var hits = new List<int>();

            for (var i = 1; i + 3 < instructions.Count; i++)
            {
                var previous = instructions[i - 1];
                var current = instructions[i];
                var next0 = instructions[i + 1];
                var next1 = instructions[i + 2];
                var next2 = instructions[i + 3];

                if (current.Kind != HlOpcodeKind.JSGte || !JumpsTo(instructions, current, i + 3))
                {
                    continue;
                }

                if (previous.Kind != HlOpcodeKind.ToInt ||
                    previous.Operands[0].Value != current.Operands[0].Value)
                {
                    continue;
                }

                if (next0.Kind != HlOpcodeKind.Mov ||
                    next0.Operands[1].Value != current.Operands[0].Value)
                {
                    continue;
                }

                if (next1.Kind != HlOpcodeKind.JAlways || !JumpsTo(instructions, next1, i + 4))
                {
                    continue;
                }

                if (next2.Kind != HlOpcodeKind.Mov ||
                    next2.Operands[0].Value != next0.Operands[0].Value ||
                    next2.Operands[1].Value != current.Operands[1].Value)
                {
                    continue;
                }

                hits.Add(i);
            }

            if (hits.Count != 2)
            {
                return hits.Count;
            }

            foreach (var i in hits)
            {
                // Both operands are the same register, so the "greater or equal"
                // test always succeeds and the clamp branch is always taken.
                instructions[i].Operands[0] = instructions[i].Operands[1];
            }

            return hits.Count;
        }

        private static int PatchFov( HlRawFunctionPatcher patcher, double fov )
        {
            var instructions = patcher.Instructions;
            var floats = patcher.Code.Floats;
            var hits = new List<int>();

            for (var i = 2; i + 1 < instructions.Count; i++)
            {
                var previous2 = instructions[i - 2];
                var floatConstant = instructions[i - 1];
                var current = instructions[i];
                var next = instructions[i + 1];

                if (current.Kind != HlOpcodeKind.SDiv)
                {
                    continue;
                }

                if (floatConstant.Kind != HlOpcodeKind.Float ||
                    floatConstant.Operands[0].Value != current.Operands[2].Value)
                {
                    continue;
                }

                if (previous2.Kind != HlOpcodeKind.ToSFloat ||
                    previous2.Operands[0].Value != current.Operands[1].Value)
                {
                    continue;
                }

                if (next.Kind != HlOpcodeKind.SetThis ||
                    next.Operands[1].Value != current.Operands[0].Value)
                {
                    continue;
                }

                var constantIndex = floatConstant.Operands[1].Value;
                if ((uint)constantIndex >= (uint)floats.Count || floats[constantIndex] != 4.0)
                {
                    continue;
                }

                hits.Add(i - 1);
            }

            if (hits.Count != 1)
            {
                return hits.Count;
            }

            var index = patcher.AddFloat(4.0 * fov);
            instructions[hits[0]].Operands[1] = index;
            return hits.Count;
        }

        private static bool JumpsTo(
            IList<HlRawInstruction> instructions,
            HlRawInstruction instruction,
            int targetIndex )
        {
            if (instruction.Operands.Count == 0)
            {
                return false;
            }

            var operand = instruction.Operands[^1];
            if (!operand.IsLabel)
            {
                return false;
            }

            var expected = targetIndex < instructions.Count ? instructions[targetIndex] : null;
            return ReferenceEquals(operand.Label?.Target, expected);
        }
    }

    /// <summary>
    /// Mixin that patches the size clamps and view scale in <c>Main.onResize</c>.
    /// </summary>
    [HlMixin(typeof(dc.Main))]
    internal static class MainOnResizeMixin
    {
        /// <summary>
        /// Applies the configured edits to the target function.
        /// </summary>
        /// <param name="patcher">The editor for <c>Main.onResize</c>.</param>
        [HlPatch("onResize")]
        public static void PatchOnResize( HlRawFunctionPatcher patcher )
        {
            AspectRatioPatcher.PatchOnResize(patcher);
        }
    }
}
