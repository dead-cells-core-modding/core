using HarmonyLib.Public.Patching;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;
using System.Reflection;

namespace ModCore.Hooks
{
    /// <summary>
    /// Harmony patcher for pseudocode-generated methods. Prefixes and postfixes
    /// are applied after the leading self-call guard (<c>calli</c> then <c>ret</c>).
    /// </summary>
    internal class PseudocodeMethodPatcher( MethodBase original ) : MethodPatcher(original)
    {
        private static readonly FieldInfo? ilHookStateField =
            typeof(ILHook).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic);

        private ILHook? ilHook;

        public override DynamicMethodDefinition? PrepareOriginal() => null;

        public override DynamicMethodDefinition CopyOriginal() => new(Original);

        public override MethodBase DetourTo( MethodBase replacement )
        {
            ilHook ??= new ILHook(Original, Manipulate, false);
            ilHook.Undo();
            ilHook.Apply();
            return GetEndOfChain(ilHook) ?? Original;
        }

        private void Manipulate( ILContext ctx )
        {
            var guard = TryExtractHeadGuard(ctx.Body);
            HarmonyManipulator.Manipulate(Original, ctx);
            if (guard != null)
            {
                RestoreHeadGuard(ctx.Body, guard);
            }

            if (!TryFindHeadGuard(ctx.Body.Instructions, out _))
            {
                throw new BadImageFormatException(
                    $"Method '{Original.DeclaringType?.FullName}.{Original.Name}' lost its required calli/ret head guard.");
            }
        }

        private static MethodBase? GetEndOfChain( ILHook hook )
        {
            var state = ilHookStateField?.GetValue(hook);
            return state?.GetType()
                .GetField("EndOfChain", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?
                .GetValue(state) as MethodBase;
        }

        private static int IndexOf( IList<Instruction> instructions, Code code, int start = 0 )
        {
            for (var i = start; i < instructions.Count; i++)
            {
                if (instructions[i].OpCode.Code == code)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool TryFindHeadGuard( IList<Instruction> instructions, out int retIndex )
        {
            var calliIndex = IndexOf(instructions, Code.Calli);
            retIndex = calliIndex < 0 ? -1 : IndexOf(instructions, Code.Ret, calliIndex + 1);
            return retIndex >= 0 && retIndex + 1 < instructions.Count;
        }

        private static List<Instruction>? TryExtractHeadGuard( Mono.Cecil.Cil.MethodBody body )
        {
            var instructions = body.Instructions;
            if (!TryFindHeadGuard(instructions, out var retIndex))
            {
                return null;
            }

            var guard = instructions.Take(retIndex + 1).ToList();
            var guardSet = guard.ToHashSet();
            if (body.ExceptionHandlers.Any(x =>
                guardSet.Contains(x.TryStart) ||
                guardSet.Contains(x.TryEnd) ||
                guardSet.Contains(x.HandlerStart) ||
                guardSet.Contains(x.HandlerEnd)))
            {
                return null;
            }

            foreach (var instruction in guard)
            {
                instructions.Remove(instruction);
            }
            return guard;
        }

        private static void RestoreHeadGuard( Mono.Cecil.Cil.MethodBody body, List<Instruction> guard )
        {
            var instructions = body.Instructions;
            var patchedStart = instructions.FirstOrDefault();
            for (var i = 0; i < guard.Count; i++)
            {
                instructions.Insert(i, guard[i]);
            }

            if (patchedStart == null)
            {
                return;
            }

            var guardSet = guard.ToHashSet();
            foreach (var instruction in guard)
            {
                switch (instruction.Operand)
                {
                    case ILLabel { Target: { } target } label when !guardSet.Contains(target):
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
