using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;
using HashlinkNET.Bytecode.Editing.LowLevel;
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
        private const BindingFlags TargetMethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        public static bool modIsLoaded = false;

        public const int ModifiedSpecialValue = 0x0C0FFEE;
        public const int LocalMagic = 0xABCD;
        public const int ExpectedReturnValue = ModifiedSpecialValue + 4 + LocalMagic;

        // --- real function (dc.pow._CollectorSpin.s_getTierDamage) ---

        public static MethodInfo? ModifiedPseudocodeMethod { get; private set; }
        public static int ModifiedFunctionIndex { get; private set; }
        public static int InjectCount;
        public static int CallInjectCount;
        public static int AfterCallCount;
        public static int TailCount;
        public static int CapturedLocal;
        public static int PatchedNopCount { get; private set; }
        public static bool HasSafeCast { get; private set; }
        public static bool EndsWithRet { get; private set; }

        // --- structural checks on real functions ---

        public static bool FieldInjectionPlaced { get; private set; }
        public static bool CallInjectionPlaced { get; private set; }
        public static bool NewInjectionPlaced { get; private set; }

        // --- generated, fully controlled functions ---

        public static int ControlledAddFunctionIndex { get; private set; }
        public static int ControlledOverwriteFunctionIndex { get; private set; }
        public static int ControlledDoubleFunctionIndex { get; private set; }

        public static int ControlledHeadCount;
        public static int ControlledArg;
        public static int ControlledOverwriteArg;

        public static void ResetRuntimeCounters()
        {
            InjectCount = 0;
            CallInjectCount = 0;
            AfterCallCount = 0;
            TailCount = 0;
            CapturedLocal = 0;
        }

        public static void ResetControlledCounters()
        {
            ControlledHeadCount = 0;
            ControlledArg = 0;
            ControlledOverwriteArg = 0;
        }

        public override void Initialize()
        {
            Ref<int> a = Ref<int>.In(32);
            modIsLoaded = true;
        }

        private static int GetFIndex( MethodInfo? method, string name )
        {
            return method?.GetCustomAttribute<HashlinkFIndexAttribute>()?.Index
                ?? throw new InvalidOperationException($"GameProxy method '{name}' was not found.");
        }

        private static HlTypeRef GetPrimitive( HlCode code, HlTypeKind kind )
        {
            for (var i = 0; i < code.Types.Count; i++)
            {
                if (code.Types[i].Kind == kind)
                {
                    return code.GetHlTypeRef(i);
                }
            }

            var type = new HlType(kind) { TypeIndex = code.Types.Count };
            code.Types.Add(type);
            return code.GetHlTypeRef(type.TypeIndex);
        }

        private static HlFunction CreateFunction(
            HlCode code,
            HlTypeRef[] arguments,
            HlTypeRef returnType,
            HlTypeRef[] locals,
            string name )
        {
            var functionType = new HlTypeWithFun(
                HlTypeKind.Fun,
                new HlTypeFun(arguments, returnType))
            {
                TypeIndex = code.Types.Count,
            };
            code.Types.Add(functionType);

            var fIndex = code.FunctionIndexes.Length;
            var function = new HlFunction(
                fIndex,
                code.GetHlTypeRef(functionType.TypeIndex),
                locals,
                [],
                name);
            code.Functions.Add(function);

            var indexes = code.FunctionIndexes;
            Array.Resize(ref indexes, fIndex + 1);
            indexes[fIndex] = code.Functions.Count - 1;
            code.FunctionIndexes = indexes;

            return function;
        }

        private static void SetBody( HlFunction function, Action<HlFunctionPatcher> build )
        {
            var patcher = new HlFunctionPatcher(function);
            patcher.Instructions.Clear();
            build(patcher);
            patcher.Apply();
        }

        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            var damageMethod = typeof(dc.pow._CollectorSpin).GetMethod(
                nameof(dc.pow._CollectorSpin.s_getTierDamage), TargetMethodFlags);
            var timeMethod = typeof(dc.pow._CollectorSpin).GetMethod(
                nameof(dc.pow._CollectorSpin.s_getTimeLeft), TargetMethodFlags);
            var createMethod = typeof(dc.en.mob._LeapingDuelyst).GetMethod(
                nameof(dc.en.mob._LeapingDuelyst.s_create), TargetMethodFlags);

            var damageFIndex = GetFIndex(damageMethod, "dc.pow._CollectorSpin.s_getTierDamage");
            var timeFIndex = GetFIndex(timeMethod, "dc.pow._CollectorSpin.s_getTimeLeft");
            var createFIndex = GetFIndex(createMethod, "dc.en.mob._LeapingDuelyst.s_create");

            // Round-trip every function through the high-level patcher. An empty patch
            // must be lossless, so the opcode hash must not change.
            foreach (var function in code.Functions)
            {
                var before = function.ComputeOpcodesHash();
                new HlFunctionPatcher(function).Apply();
                var after = function.ComputeOpcodesHash();
                if (before != after)
                {
                    throw new InvalidOperationException(
                        $"Empty patch changed the opcode hash of function {function.FunctionIndex} " +
                        $"('{function.Name}').");
                }
            }

            // 1) Real function: overwrite + entry/call/return injectors + auto-applied edits.
            HlMixin.Apply(code, typeof(OverwriteMixin));
            HlMixin.Apply(code, typeof(DamageAfterCallMixin));
            HlMixin.Apply(code, typeof(DamageBeforeCallMixin));
            HlMixin.Apply(code, typeof(DamageHeadMixin));
            HlMixin.Apply(code, typeof(DamageTailMixin));
            HlMixin.Apply(code, typeof(DamagePatchMixin));
            HlMixin.Apply(code, typeof(DamageCaptureLocalMixin));
            HlMixin.Apply(code, typeof(DamageReturnMixin));

            // 2) Real getter: verify field/call injection placement without invoking it.
            //    Call-site injectors run first so their injected CallClosure instructions
            //    do not become the ordinal-0 target of a later call-site injector.
            HlMixin.Apply(code, typeof(TimeAfterCallMixin));
            HlMixin.Apply(code, typeof(TimeBeforeCallMixin));
            HlMixin.Apply(code, typeof(TimeBeforeFieldMixin));
            HlMixin.Apply(code, typeof(TimeAfterFieldMixin));

            // 3) Real mob factory: verify New injection placement.
            HlMixin.Apply(code, typeof(NewBeforeMixin));
            HlMixin.Apply(code, typeof(NewAfterMixin));

            // 4) Generated, fully controlled functions: inspect their behavior by calling
            //    them through the native entry.
            var i32 = GetPrimitive(code, HlTypeKind.I32);
            var f64 = GetPrimitive(code, HlTypeKind.F64);

            // int AddOne(int x) { var saved = x; return x + 1; }
            // saved is kept in register 2 for the return injector to capture.
            var addFunction = CreateFunction(
                code, [i32], i32, [i32, i32, i32], "TestMod.AddOne");
            SetBody(addFunction, p =>
            {
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Mov,
                    HlOperand.Register(2), HlOperand.Register(0)));
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Int,
                    HlOperand.Register(1), HlOperand.IntConstant(1)));
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Add,
                    HlOperand.Register(0), HlOperand.Register(0), HlOperand.Register(1)));
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret, HlOperand.Register(0)));
            });
            HlMixin.Apply(addFunction, typeof(ControlledAddMixin));

            // int Identity(int x) { return x; } then overwritten.
            var overwriteFunction = CreateFunction(
                code, [i32], i32, [i32], "TestMod.OverwriteTarget");
            SetBody(overwriteFunction, p =>
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret, HlOperand.Register(0))));
            HlMixin.Apply(overwriteFunction, typeof(ControlledOverwriteMixin));

            // double Constant() { return 0.5; } then rewritten to value + 1.5.
            var doubleFunction = CreateFunction(
                code, [], f64, [f64], "TestMod.DoubleTarget");
            SetBody(doubleFunction, p =>
            {
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Float,
                    HlOperand.Register(0), HlOperand.FloatConstant(0.5)));
                p.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret, HlOperand.Register(0)));
            });
            HlMixin.Apply(doubleFunction, typeof(ControlledDoubleMixin));

            ControlledAddFunctionIndex = addFunction.FunctionIndex;
            ControlledOverwriteFunctionIndex = overwriteFunction.FunctionIndex;
            ControlledDoubleFunctionIndex = doubleFunction.FunctionIndex;

            // 5) Collect structural results.
            var damagePatch = new HlFunctionPatcher(
                code.GetFunctionById(damageFIndex)
                    ?? throw new InvalidOperationException($"Hashlink function {damageFIndex} was not found."));
            PatchedNopCount = damagePatch.Instructions.Count(i => i.Kind == HlOpcodeKind.Nop);
            HasSafeCast = damagePatch.Instructions.Any(i => i.Kind == HlOpcodeKind.SafeCast);
            EndsWithRet = damagePatch.Instructions.Count > 0 &&
                damagePatch.Instructions[^1].Kind == HlOpcodeKind.Ret;

            var timePatch = new HlFunctionPatcher(
                code.GetFunctionById(timeFIndex)
                    ?? throw new InvalidOperationException($"Hashlink function {timeFIndex} was not found."));
            var fieldIndex = timePatch.Instructions.FindIndex(i => i.Kind == HlOpcodeKind.Field);
            FieldInjectionPlaced = fieldIndex >= 2 &&
                timePatch.Instructions[fieldIndex - 2].Kind == HlOpcodeKind.GetGlobal &&
                fieldIndex + 1 < timePatch.Instructions.Count &&
                timePatch.Instructions[fieldIndex + 1].Kind == HlOpcodeKind.GetGlobal;

            var callIndex = timePatch.Instructions.FindIndex(i => i.Kind == HlOpcodeKind.Call2);
            CallInjectionPlaced = callIndex >= 2 &&
                timePatch.Instructions[callIndex - 2].Kind == HlOpcodeKind.GetGlobal &&
                callIndex + 1 < timePatch.Instructions.Count &&
                timePatch.Instructions[callIndex + 1].Kind == HlOpcodeKind.GetGlobal;

            var createPatch = new HlFunctionPatcher(
                code.GetFunctionById(createFIndex)
                    ?? throw new InvalidOperationException($"Hashlink function {createFIndex} was not found."));
            var newIndex = createPatch.Instructions.FindIndex(i => i.Kind == HlOpcodeKind.New);
            NewInjectionPlaced = newIndex >= 2 &&
                createPatch.Instructions[newIndex - 2].Kind == HlOpcodeKind.GetGlobal &&
                newIndex + 1 < createPatch.Instructions.Count &&
                createPatch.Instructions[newIndex + 1].Kind == HlOpcodeKind.GetGlobal;

            ModifiedPseudocodeMethod = damageMethod;
            ModifiedFunctionIndex = damageFIndex;
        }

        // ---------------------------------------------------------------------
        // dc.pow._CollectorSpin.s_getTierDamage
        // ---------------------------------------------------------------------

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class OverwriteMixin
        {
            [HlOverwrite(nameof(dc.pow._CollectorSpin.s_getTierDamage))]
            public static int GetTierDamage() => ModifiedSpecialValue;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageAfterCallMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage),
                At = HlInjectionPoint.AfterCall, Ordinal = 0)]
            public static void AfterCall() => AfterCallCount++;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageBeforeCallMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage),
                At = HlInjectionPoint.BeforeCall, Ordinal = 0)]
            public static void BeforeCall() => CallInjectCount++;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageHeadMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage), At = HlInjectionPoint.Head)]
            public static void OnHead() => InjectCount++;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageTailMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage), At = HlInjectionPoint.Tail)]
            public static void OnTail() => TailCount++;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamagePatchMixin
        {
            [HlPatch(nameof(dc.pow._CollectorSpin.s_getTierDamage))]
            public static void CursorPatch( HlCursor cursor )
            {
                cursor.Index = -1;
                cursor.Emit(HlOpcodeKind.Nop);
            }

            [HlPatch(nameof(dc.pow._CollectorSpin.s_getTierDamage))]
            public static void RawPatch( HlRawFunctionPatcher patcher )
            {
                patcher.Instructions.Insert(0, new HlRawInstruction(HlOpcodeKind.Nop));
            }

            [HlPatch(nameof(dc.pow._CollectorSpin.s_getTierDamage))]
            public static void SetLocal( HlFunctionPatcher patcher )
            {
                patcher.Instructions.Insert(0, new HlInstruction(
                    HlOpcodeKind.Int,
                    HlOperand.Register(0),
                    HlOperand.IntConstant(LocalMagic)));
            }
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageCaptureLocalMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage), At = HlInjectionPoint.Return)]
            public static void CaptureLocal( [HlRegister(0)] int local ) => CapturedLocal = local;
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class DamageReturnMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTierDamage), At = HlInjectionPoint.Return)]
            public static int ModifyReturn( [HlReturn] int value ) =>
                value + InjectCount + CallInjectCount + AfterCallCount + TailCount + CapturedLocal;
        }

        // ---------------------------------------------------------------------
        // dc.pow._CollectorSpin.s_getTimeLeft (structural placement)
        // ---------------------------------------------------------------------

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class TimeAfterCallMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTimeLeft),
                At = HlInjectionPoint.AfterCall, Ordinal = 0)]
            public static void AfterCall()
            {
            }
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class TimeBeforeCallMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTimeLeft),
                At = HlInjectionPoint.BeforeCall, Ordinal = 0)]
            public static void BeforeCall()
            {
            }
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class TimeBeforeFieldMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTimeLeft),
                At = HlInjectionPoint.BeforeField, Ordinal = 0)]
            public static void BeforeField()
            {
            }
        }

        [HlMixin(typeof(dc.pow._CollectorSpin))]
        private static class TimeAfterFieldMixin
        {
            [HlInject(nameof(dc.pow._CollectorSpin.s_getTimeLeft),
                At = HlInjectionPoint.AfterField, Ordinal = 0)]
            public static void AfterField()
            {
            }
        }

        // ---------------------------------------------------------------------
        // dc.en.mob._LeapingDuelyst.s_create (structural placement)
        // ---------------------------------------------------------------------

        [HlMixin(typeof(dc.en.mob._LeapingDuelyst))]
        private static class NewBeforeMixin
        {
            [HlInject(nameof(dc.en.mob._LeapingDuelyst.s_create),
                At = HlInjectionPoint.BeforeNew, Ordinal = 0)]
            public static void BeforeNew()
            {
            }
        }

        [HlMixin(typeof(dc.en.mob._LeapingDuelyst))]
        private static class NewAfterMixin
        {
            [HlInject(nameof(dc.en.mob._LeapingDuelyst.s_create),
                At = HlInjectionPoint.AfterNew, Ordinal = 0)]
            public static void AfterNew()
            {
            }
        }

        // ---------------------------------------------------------------------
        // Generated functions (targeted through HlMixin.Apply(HlFunction, Type))
        // ---------------------------------------------------------------------

        private static class ControlledAddMixin
        {
            [HlInject(At = HlInjectionPoint.Head)]
            public static void OnHead() => ControlledHeadCount++;

            [HlInject(At = HlInjectionPoint.Return)]
            public static int OnReturn( [HlReturn] int value, [HlRegister(2)] int argument )
            {
                ControlledArg = argument;
                return value + argument + 100;
            }
        }

        private static class ControlledOverwriteMixin
        {
            [HlOverwrite]
            public static int Triple( int value )
            {
                ControlledOverwriteArg = value;
                return value * 3;
            }
        }

        private static class ControlledDoubleMixin
        {
            [HlInject(At = HlInjectionPoint.Return)]
            public static double OnReturn( [HlReturn] double value ) => value + 1.5;
        }
    }
}
