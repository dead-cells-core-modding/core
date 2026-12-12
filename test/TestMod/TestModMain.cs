using HashlinkNET.Bytecode;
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

            var intIndex = code.Ints.IndexOf(ModifiedSpecialValue);
            if (intIndex < 0)
            {
                intIndex = code.Ints.Count;
                code.Ints.Add(ModifiedSpecialValue);
            }

            // Clear the body and replace it with:
            //   register0 = ints[intIndex];
            //   return register0;
            func.Opcodes =
            [
                new HlOpcode(HlOpcodeKind.Int, 0, intIndex),
                new HlOpcode(HlOpcodeKind.Ret, 0),
            ];

            // The debug info and assignments are sized to the original opcode
            // count, so they must be regenerated to match the new body or the
            // re-serialized stream would be misaligned.
            if (code.HasDebug)
            {
                var file = func.Debug is { Length: > 0 } debug
                    ? debug[0].FileName
                    : code.DebugFiles.FirstOrDefault();
                var line = func.Debug is { Length: > 0 } debug2 ? debug2[0].Line : 0;
                func.Debug =
                [
                    new HlFunDebug(file, line),
                    new HlFunDebug(file, line),
                ];
                func.Assigns = [];
            }

            ModifiedPseudocodeMethod = method;
            ModifiedFunctionIndex = fidx.Index;
        }
    }
}
