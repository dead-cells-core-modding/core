using HarmonyLib.Public.Patching;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;
using System.Reflection;

namespace ModCore.Hooks
{
    /// <summary>
    /// Harmony patcher for methods whose body was generated from Hashlink
    /// pseudocode. The generated body starts with a fixed self-call guard that
    /// ends with an early <c>calli ...; ret;</c>. Harmony prefixes and postfixes
    /// must be injected into the code that follows that guard.
    /// </summary>
    internal class PseudocodeMethodPatcher : MethodPatcher
    {
        private static readonly FieldInfo? ilHookStateField =
            typeof(ILHook).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic);

        private ILHook? ilHook;

        public PseudocodeMethodPatcher( MethodBase original ) : base(original)
        {
        }

        public override DynamicMethodDefinition? PrepareOriginal()
        {
            return null;
        }

        public override DynamicMethodDefinition CopyOriginal()
        {
            return new DynamicMethodDefinition(Original);
        }

        public override MethodBase DetourTo( MethodBase replacement )
        {
            ilHook ??= new ILHook(Original, Manipulate, false);
            ilHook.Undo();
            ilHook.Apply();
            return GetEndOfChain(ilHook) ?? Original;
        }

        private static MethodBase? GetEndOfChain( ILHook hook )
        {
            var state = ilHookStateField?.GetValue(hook);
            if (state == null)
            {
                return null;
            }

            var endOfChainField = state.GetType().GetField("EndOfChain",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return endOfChainField?.GetValue(state) as MethodBase;
        }

        private void Manipulate( ILContext ctx )
        {
            var body = ctx.Body;
            var guard = TryExtractHeadGuard(body);
            if (guard == null)
            {
                HarmonyManipulator.Manipulate(Original, ctx);
                return;
            }

            HarmonyManipulator.Manipulate(Original, ctx);
            RestoreHeadGuard(body, guard);
        }

        /// <summary>
        /// Removes the generated self-call guard from the head of the body.
        /// Returns <see langword="null"/> when the body does not match the
        /// expected shape so callers can fall back to default Harmony behavior.
        /// </summary>
        private static List<Instruction>? TryExtractHeadGuard( Mono.Cecil.Cil.MethodBody body )
        {
            var instructions = body.Instructions;
            if (instructions.Count == 0)
            {
                return null;
            }

            var calliIndex = -1;
            for (var i = 0; i < instructions.Count; i++)
            {
                if (instructions[i].OpCode.Code == Code.Calli)
                {
                    calliIndex = i;
                    break;
                }
            }
            if (calliIndex < 0)
            {
                return null;
            }

            var retIndex = -1;
            for (var i = calliIndex + 1; i < instructions.Count; i++)
            {
                if (instructions[i].OpCode.Code == Code.Ret)
                {
                    retIndex = i;
                    break;
                }
            }
            if (retIndex < 0 || retIndex + 1 >= instructions.Count)
            {
                return null;
            }

            var guard = new List<Instruction>(retIndex + 1);
            for (var i = 0; i <= retIndex; i++)
            {
                guard.Add(instructions[i]);
            }

            var guardSet = new HashSet<Instruction>(guard);
            foreach (var handler in body.ExceptionHandlers)
            {
                if (guardSet.Contains(handler.TryStart) ||
                    guardSet.Contains(handler.TryEnd) ||
                    guardSet.Contains(handler.HandlerStart) ||
                    guardSet.Contains(handler.HandlerEnd))
                {
                    return null;
                }
            }

            foreach (var instruction in guard)
            {
                instructions.Remove(instruction);
            }
            return guard;
        }

        /// <summary>
        /// Re-inserts the guard at the start of the patched body. The guard's
        /// fall-through branch is retargeted to the patched body so prefixes and
        /// postfixes are applied only after the guard has passed.
        /// </summary>
        private static void RestoreHeadGuard( Mono.Cecil.Cil.MethodBody body, List<Instruction> guard )
        {
            var instructions = body.Instructions;
            var patchedStart = instructions.Count > 0 ? instructions[0] : null;

            for (var i = 0; i < guard.Count; i++)
            {
                instructions.Insert(i, guard[i]);
            }

            if (patchedStart == null)
            {
                return;
            }

            var guardSet = new HashSet<Instruction>(guard);
            foreach (var instruction in guard)
            {
                switch (instruction.Operand)
                {
                    case ILLabel label when label.Target != null && !guardSet.Contains(label.Target):
                        label.Target = patchedStart;
                        break;
                    case Instruction target when !guardSet.Contains(target):
                        instruction.Operand = patchedStart;
                        break;
                }
            }
        }
    }
}
