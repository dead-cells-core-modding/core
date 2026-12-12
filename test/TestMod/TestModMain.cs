using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using ModCore.Events.Interfaces.VM;
using ModCore.Mixin;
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

        /// <summary>
        /// Incremented by the injector called from the rewritten function.
        /// </summary>
        public static int InjectCount;

        public override void Initialize()
        {
            Ref<int> a = Ref<int>.In(32);
            modIsLoaded = true;
        }

        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            // GameProxy is already loaded at this point, so the HashlinkFIndex of
            // the fixed target method can be read from its generated type.
            var method = typeof(dc.pow._CollectorSpin).GetMethod(
                nameof(dc.pow._CollectorSpin.s_getTierDamage),
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (method?.GetCustomAttribute<HashlinkFIndexAttribute>() is not { } fidx)
            {
                throw new InvalidOperationException(
                    "The fixed test function 'dc.pow._CollectorSpin.s_getTierDamage' was not found in GameProxy.");
            }

            // Exercise the high-level patch API by round-tripping every function
            // (create the patcher and apply it with no edits).
            foreach (var function in code.Functions)
            {
                new HlFunctionPatcher(function).Apply();
            }

            // Overwrite the target through the mixin API: the body is replaced with
            // a call to the overwrite method (emitted as a dynamic closure call).
            HlMixin.Apply(code, typeof(OverwriteMixin));

            // Inject a call at the head of the (already overwritten) target to
            // exercise the injector path.
            HlMixin.Apply(code, typeof(InjectMixin));

            ModifiedPseudocodeMethod = method;
            ModifiedFunctionIndex = fidx.Index;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class OverwriteMixin
        {
            [HlOverwrite(nameof(dc.pow._CollectorSpin.s_getTierDamage))]
            public static int GetTierDamage() => ModifiedSpecialValue;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class InjectMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage), At = HlInjectionPoint.Head)]
            public static void OnGetTierDamage() => InjectCount++;
        }
    }
}
