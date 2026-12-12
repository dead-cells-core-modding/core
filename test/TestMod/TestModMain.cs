using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using ModCore.Events.Interfaces.VM;
using ModCore.Mods;
using System.Reflection;

namespace TestMod
{
    public class TestModMain(ModInfo info) : ModBase(info), IOnModifyingHlCode
    {
        public static bool modIsLoaded = false;

        /// <summary>
        /// The value the rewritten function returns.
        /// </summary>
        public const int ModifiedSpecialValue = 0x0C0FFEE;

        /// <summary>
        /// A fixed GameProxy method whose opcodes are rewritten during code loading.
        /// </summary>
        public static MethodInfo? ModifiedPseudocodeMethod { get; private set; }

        /// <summary>
        /// The findex of <see cref="ModifiedPseudocodeMethod"/>.
        /// </summary>
        public static int ModifiedFunctionIndex { get; private set; }

        public override void Initialize()
        {
            Ref<int> a = Ref<int>.In(32);
            modIsLoaded = true;
        }

        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            // GameProxy is already loaded at this point, so the HashlinkFIndex of
            // the fixed target method can be read from its generated type.
            var asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "GameProxy");
            var method = asm?.GetType("dc.pow._CollectorSpin")
                ?.GetMethod("s_getTierDamage",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (method?.GetCustomAttribute<HashlinkFIndexAttribute>() is not { } fidx)
            {
                throw new InvalidOperationException(
                    "The fixed test function 'dc.pow._CollectorSpin.s_getTierDamage' was not found in GameProxy.");
            }

            var func = code.GetFunctionById(fidx.Index)
                ?? throw new InvalidOperationException($"Hashlink function {fidx.Index} was not found.");

            // Exercise the high-level patch API by round-tripping every function
            // (create the patcher and apply it with no edits).
            foreach (var function in code.Functions)
            {
                new HlFunctionPatcher(function).Apply();
            }

            // Clear the body and replace it with:
            //   register0 = ModifiedSpecialValue;
            //   return register0;
            var patch = new HlFunctionPatcher(func);
            patch.Instructions.Clear();
            patch.Instructions.Add(new HlInstruction(
                HlOpcodeKind.Int,
                HlOperand.Register(0),
                HlOperand.IntConstant(ModifiedSpecialValue)));
            patch.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret, HlOperand.Register(0)));
            patch.Apply();

            ModifiedPseudocodeMethod = method;
            ModifiedFunctionIndex = fidx.Index;
        }
    }
}
