using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;
using HashlinkNET.Bytecode.Editing.LowLevel;
using HaxeProxy.Runtime.Internals;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;

namespace ModCore.Mixin
{
    /// <summary>
    ///     Applies Minecraft-style mixins to HashLink bytecode. A mixin is a
    ///     <see cref="Type"/> whose static methods are annotated with
    ///     <see cref="HlInjectAttribute"/>, <see cref="HlOverwriteAttribute"/> or
    ///     <see cref="HlPatchAttribute"/>.
    ///     Targets are resolved from the loaded <c>GameProxy</c> assembly through
    ///     <see cref="HashlinkFIndexAttribute"/>, so this must run after
    ///     <c>GameProxy</c> has been loaded (for example during
    ///     <c>IOnModifyingHlCode</c>).
    /// </summary>
    public static class HlMixin
    {
        private const BindingFlags MixinMethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        private const BindingFlags TargetMethodFlags =
            BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance;

        /// <summary>
        ///     Applies every injector, overwrite and patch declared on
        ///     <paramref name="mixinType"/> to <paramref name="code"/>.
        /// </summary>
        /// <param name="code">The bytecode to patch.</param>
        /// <param name="mixinType">The mixin type.</param>
        /// <exception cref="InvalidOperationException">
        ///     A target cannot be resolved, or a mixin method has an invalid signature.
        /// </exception>
        public static void Apply( HlCode code, Type mixinType )
        {
            ArgumentNullException.ThrowIfNull(code);
            ArgumentNullException.ThrowIfNull(mixinType);

            ApplyCore(code, mixinType, null);
        }

        /// <summary>
        ///     Applies every injector, overwrite and patch declared on
        ///     <paramref name="mixinType"/> to <paramref name="function"/>, ignoring the
        ///     target declared by the attributes. Useful for functions that are not
        ///     exposed through <c>GameProxy</c>, such as generated test functions.
        /// </summary>
        /// <param name="function">The function to patch.</param>
        /// <param name="mixinType">The mixin type.</param>
        /// <exception cref="InvalidOperationException">
        ///     A mixin method has an invalid signature.
        /// </exception>
        public static void Apply( HlFunction function, Type mixinType )
        {
            ArgumentNullException.ThrowIfNull(function);
            ArgumentNullException.ThrowIfNull(mixinType);

            ApplyCore(function.Type.Code, mixinType, function);
        }

        private static void ApplyCore( HlCode code, Type mixinType, HlFunction? forcedFunction )
        {
            var mixin = mixinType.GetCustomAttribute<HlMixinAttribute>(false);
            var gameProxy = forcedFunction is null ? FindGameProxyAssembly() : null;
            Debug.Assert(
                forcedFunction is not null || gameProxy is not null,
                "GameProxy must be loaded before applying a mixin.");

            foreach (var method in mixinType.GetMethods(MixinMethodFlags))
            {
                var inject = method.GetCustomAttribute<HlInjectAttribute>(false);
                var overwrite = method.GetCustomAttribute<HlOverwriteAttribute>(false);
                var patch = method.GetCustomAttribute<HlPatchAttribute>(false);
                if (inject is null && overwrite is null && patch is null)
                {
                    continue;
                }

                var attributeCount = (inject is null ? 0 : 1) + (overwrite is null ? 0 : 1) + (patch is null ? 0 : 1);
                if (attributeCount > 1)
                {
                    throw new InvalidOperationException(
                        $"Mixin method '{mixinType.Name}.{method.Name}' has conflicting mixin attributes.");
                }

                if (!method.IsStatic)
                {
                    throw new InvalidOperationException(
                        $"Mixin method '{mixinType.Name}.{method.Name}' must be static.");
                }

                var targetClrType = overwrite?.Target ?? inject?.Target ?? patch?.Target ?? mixin?.Target;
                var targetTypeName = overwrite?.TargetType ?? inject?.TargetType ?? patch?.TargetType ?? mixin?.TargetType;
                var targetMethodName = overwrite?.TargetMethod ?? inject?.TargetMethod ?? patch?.TargetMethod ?? method.Name;
                var fIndex = overwrite?.FIndex ?? inject?.FIndex ?? patch?.FIndex ?? -1;

                var function = forcedFunction ??
                    ResolveFunction(code, gameProxy, targetClrType, targetTypeName, targetMethodName, fIndex);

                if (patch is not null)
                {
                    ApplyPatch(function, method);
                }
                else
                {
                    var callback = CreateCallback(method);
                    if (overwrite is not null)
                    {
                        ApplyOverwrite(function, method, callback);
                    }
                    else
                    {
                        ApplyInject(function, method, callback, inject!);
                    }
                }
            }
        }

        private static Assembly? FindGameProxyAssembly()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == "GameProxy")
                {
                    return assembly;
                }
            }

            return null;
        }

        private static HlFunction ResolveFunction(
            HlCode code,
            Assembly? gameProxy,
            Type? targetClrType,
            string? typeName,
            string? methodName,
            int fIndex )
        {
            if (fIndex >= 0)
            {
                var byIndex = code.GetFunctionById(fIndex);
                Debug.Assert(byIndex is not null, $"HashLink function {fIndex} was not found.");
                return byIndex ?? throw new InvalidOperationException($"HashLink function {fIndex} was not found.");
            }

            if ((targetClrType is null && typeName is null) || methodName is null)
            {
                throw new InvalidOperationException(
                    "A mixin target requires either a GameProxy type and method name or a function index.");
            }

            var type = targetClrType ?? gameProxy?.GetType(typeName!) ?? Type.GetType(typeName!);
            Debug.Assert(type is not null, $"Target GameProxy type '{typeName ?? targetClrType?.FullName}' was not found.");
            if (type is null)
            {
                throw new InvalidOperationException(
                    $"Target GameProxy type '{typeName ?? targetClrType?.FullName}' was not found.");
            }

            var method = type.GetMethod(methodName, TargetMethodFlags);
            if (method is null && !methodName.StartsWith("s_", StringComparison.Ordinal))
            {
                method = type.GetMethod("s_" + methodName, TargetMethodFlags);
            }
            Debug.Assert(method is not null, $"Target method '{typeName}.{methodName}' was not found.");
            if (method is null)
            {
                throw new InvalidOperationException($"Target method '{typeName}.{methodName}' was not found.");
            }

            var attribute = method.GetCustomAttribute<HashlinkFIndexAttribute>();
            Debug.Assert(
                attribute is not null,
                $"Target method '{typeName}.{methodName}' has no HashlinkFIndexAttribute.");
            if (attribute is null)
            {
                throw new InvalidOperationException(
                    $"Target method '{typeName}.{methodName}' has no HashlinkFIndexAttribute.");
            }

            var function = code.GetFunctionById(attribute.Index);
            Debug.Assert(
                function is not null,
                $"HashLink function {attribute.Index} for '{typeName}.{methodName}' was not found.");
            return function ?? throw new InvalidOperationException(
                $"HashLink function {attribute.Index} for '{typeName}.{methodName}' was not found.");
        }

        private static Delegate CreateCallback( MethodInfo method )
        {
            var parameters = method.GetParameters();
            var types = new Type[parameters.Length + 1];
            for (var i = 0; i < parameters.Length; i++)
            {
                types[i] = parameters[i].ParameterType;
            }

            types[^1] = method.ReturnType;
            return method.CreateDelegate(Expression.GetDelegateType(types));
        }

        private static void ApplyPatch( HlFunction function, MethodInfo mixinMethod )
        {
            if (mixinMethod.ReturnType != typeof(void))
            {
                throw new InvalidOperationException(
                    $"Patch method '{mixinMethod.Name}' must return void.");
            }

            var parameters = mixinMethod.GetParameters();
            if (parameters.Length != 1)
            {
                throw new InvalidOperationException(
                    $"Patch method '{mixinMethod.Name}' must take exactly one editor parameter.");
            }

            var parameterType = parameters[0].ParameterType;

            if (parameterType == typeof(HlCursor))
            {
                var patcher = new HlFunctionPatcher(function);
                mixinMethod.Invoke(null, [patcher.CreateCursor()]);
                patcher.Apply();
            }
            else if (parameterType == typeof(HlFunctionPatcher))
            {
                var patcher = new HlFunctionPatcher(function);
                mixinMethod.Invoke(null, [patcher]);
                patcher.Apply();
            }
            else if (parameterType == typeof(HlRawFunctionPatcher))
            {
                var patcher = new HlRawFunctionPatcher(function);
                mixinMethod.Invoke(null, [patcher]);
                patcher.Apply();
            }
            else
            {
                throw new InvalidOperationException(
                    $"Patch method '{mixinMethod.Name}' parameter must be HlCursor, " +
                    "HlFunctionPatcher or HlRawFunctionPatcher.");
            }
        }

        private static void ApplyOverwrite( HlFunction function, MethodInfo mixinMethod, Delegate callback )
        {
            var patcher = new HlFunctionPatcher(function);
            var parameterCount = mixinMethod.GetParameters().Length;

            if (parameterCount != patcher.ArgumentCount)
            {
                throw new InvalidOperationException(
                    $"Overwrite method '{mixinMethod.Name}' has {parameterCount} parameters but the target " +
                    $"method expects {patcher.ArgumentCount}.");
            }

            var targetReturnsValue = patcher.ReturnType.Value.Kind != HlTypeKind.Void;
            var mixinReturnsValue = mixinMethod.ReturnType != typeof(void);
            if (targetReturnsValue != mixinReturnsValue)
            {
                throw new InvalidOperationException(
                    $"Overwrite method '{mixinMethod.Name}' must return " +
                    $"{(targetReturnsValue ? "a value" : "void")} to match the target method.");
            }

            var arguments = BuildArguments(patcher, mixinMethod, -1);
            patcher.Instructions.Clear();
            var cursor = patcher.CreateCursor();

            HlOperand? output = null;
            if (targetReturnsValue)
            {
                var index = patcher.ArgumentCount + patcher.Variables.Count;
                patcher.Variables.Add(patcher.ReturnType);
                output = HlOperand.Register(index);
            }

            cursor.EmitCall(callback, arguments, output);

            // Ret always carries a register operand in HL bytecode; void methods ignore it.
            patcher.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret, output ?? HlOperand.Register(0)));

            patcher.Apply();
        }

        private readonly record struct InjectionSite( int InsertIndex, int InstructionIndex );

        private static void ApplyInject(
            HlFunction function,
            MethodInfo mixinMethod,
            Delegate callback,
            HlInjectAttribute inject )
        {
            var at = inject.At;
            var modifiesReturn = at is HlInjectionPoint.Return or HlInjectionPoint.Tail
                && mixinMethod.ReturnType != typeof(void);

            if (mixinMethod.ReturnType != typeof(void) && !modifiesReturn)
            {
                throw new InvalidOperationException(
                    $"Inject method '{mixinMethod.Name}' may only return a value when injecting at Return or Tail.");
            }

            var patcher = new HlFunctionPatcher(function);
            var sites = FindInjectionSites(patcher.Instructions, inject);

            if (sites.Count == 0)
            {
                if (at is HlInjectionPoint.Head or HlInjectionPoint.Tail or HlInjectionPoint.Return)
                {
                    throw new InvalidOperationException(
                        $"No injection site was found for mixin method '{mixinMethod.Name}'.");
                }

                return;
            }

            // Insert from the end so earlier insertion positions stay valid.
            for (var i = sites.Count - 1; i >= 0; i--)
            {
                var site = sites[i];
                var returnRegister = -1;
                HlOperand? returnOperand = null;

                if (at is HlInjectionPoint.Return or HlInjectionPoint.Tail)
                {
                    var ret = patcher.Instructions[site.InstructionIndex];
                    if (ret.Kind != HlOpcodeKind.Ret || ret.Operands.Count == 0 ||
                        ret.Operands[0].Kind != HlOperandKind.Register || ret.Operands[0].Value is not int register)
                    {
                        throw new InvalidOperationException(
                            $"Unable to determine the return register for mixin method '{mixinMethod.Name}'.");
                    }

                    returnRegister = register;
                    if (modifiesReturn)
                    {
                        returnOperand = ret.Operands[0];
                    }
                }

                var arguments = BuildArguments(patcher, mixinMethod, returnRegister);
                var cursor = patcher.CreateCursor(site.InsertIndex - 1);
                cursor.EmitCall(callback, arguments, returnOperand);
            }

            patcher.Apply();
        }

        private static List<InjectionSite> FindInjectionSites(
            IList<HlInstruction> instructions,
            HlInjectAttribute inject )
        {
            switch (inject.At)
            {
                case HlInjectionPoint.Head:
                    return [new(0, -1)];

                case HlInjectionPoint.Tail:
                {
                    var index = FindLastReturnIndex(instructions);
                    return [new(index, index)];
                }

                case HlInjectionPoint.Return:
                {
                    var indices = FindReturnIndices(instructions);
                    var sites = new List<InjectionSite>(indices.Count);
                    foreach (var index in indices)
                    {
                        sites.Add(new(index, index));
                    }

                    return sites;
                }

                default:
                {
                    var sites = new List<InjectionSite>();
                    for (var i = 0; i < instructions.Count; i++)
                    {
                        if (!MatchesInjectionSite(instructions[i], inject.At, inject.SiteTarget))
                        {
                            continue;
                        }

                        var insert = IsAfterInjectionPoint(inject.At) ? i + 1 : i;
                        sites.Add(new(insert, i));
                    }

                    if (inject.Ordinal >= 0)
                    {
                        return (uint)inject.Ordinal < (uint)sites.Count
                            ? [sites[inject.Ordinal]]
                            : [];
                    }

                    return sites;
                }
            }
        }

        private static bool IsAfterInjectionPoint( HlInjectionPoint at )
        {
            return at is HlInjectionPoint.AfterCall or HlInjectionPoint.AfterField or HlInjectionPoint.AfterNew;
        }

        private static bool MatchesInjectionSite( HlInstruction instruction, HlInjectionPoint at, string? siteTarget )
        {
            var kind = instruction.Kind;
            var matchesKind = at switch
            {
                HlInjectionPoint.BeforeCall or HlInjectionPoint.AfterCall =>
                    kind is HlOpcodeKind.Call0 or HlOpcodeKind.Call1 or HlOpcodeKind.Call2
                        or HlOpcodeKind.Call3 or HlOpcodeKind.Call4 or HlOpcodeKind.CallN
                        or HlOpcodeKind.CallMethod or HlOpcodeKind.CallThis or HlOpcodeKind.CallClosure,

                HlInjectionPoint.BeforeField or HlInjectionPoint.AfterField =>
                    kind is HlOpcodeKind.Field or HlOpcodeKind.SetField,

                HlInjectionPoint.BeforeNew or HlInjectionPoint.AfterNew =>
                    kind == HlOpcodeKind.New,

                _ => false,
            };

            return matchesKind && MatchesSiteTarget(instruction, siteTarget);
        }

        private static bool MatchesSiteTarget( HlInstruction instruction, string? siteTarget )
        {
            if (siteTarget is null)
            {
                return true;
            }

            foreach (var operand in instruction.Operands)
            {
                switch (operand.Kind)
                {
                    case HlOperandKind.Proto when operand.Value is HlObjProto proto:
                        if (proto.Name == siteTarget)
                        {
                            return true;
                        }
                        break;

                    case HlOperandKind.Function when operand.Value is HlFunction function:
                        if (function.Name == siteTarget)
                        {
                            return true;
                        }
                        break;

                    case HlOperandKind.Field when operand.Value is HlObjField field:
                        if (field.Name == siteTarget)
                        {
                            return true;
                        }
                        break;
                }
            }

            return false;
        }

        private static HlOperand[] BuildArguments(
            HlFunctionPatcher patcher,
            MethodInfo mixinMethod,
            int returnRegister )
        {
            var parameters = mixinMethod.GetParameters();
            var usesBindings = false;
            foreach (var parameter in parameters)
            {
                if (parameter.GetCustomAttribute<HlRegisterAttribute>() is not null ||
                    parameter.GetCustomAttribute<HlReturnAttribute>() is not null)
                {
                    usesBindings = true;
                    break;
                }
            }

            if (!usesBindings)
            {
                if (parameters.Length == 0)
                {
                    return [];
                }

                if (parameters.Length != patcher.ArgumentCount)
                {
                    throw new InvalidOperationException(
                        $"Mixin method '{mixinMethod.Name}' has {parameters.Length} parameters but the target " +
                        $"method expects {patcher.ArgumentCount}.");
                }

                var legacy = new HlOperand[parameters.Length];
                for (var i = 0; i < legacy.Length; i++)
                {
                    legacy[i] = HlOperand.Register(i);
                }

                return legacy;
            }

            var arguments = new HlOperand[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                var registerAttribute = parameter.GetCustomAttribute<HlRegisterAttribute>();
                var returnAttribute = parameter.GetCustomAttribute<HlReturnAttribute>();

                if (registerAttribute is not null && returnAttribute is not null)
                {
                    throw new InvalidOperationException(
                        $"Parameter '{parameter.Name}' cannot be both [HlRegister] and [HlReturn].");
                }

                if (registerAttribute is not null)
                {
                    arguments[i] = HlOperand.Register(registerAttribute.Index);
                }
                else if (returnAttribute is not null)
                {
                    if (returnRegister < 0)
                    {
                        throw new InvalidOperationException(
                            $"Parameter '{parameter.Name}' uses [HlReturn] but no return value is available " +
                            "at this injection point.");
                    }

                    arguments[i] = HlOperand.Register(returnRegister);
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Parameter '{parameter.Name}' must be annotated with [HlRegister] or [HlReturn] " +
                        "when any parameter is annotated.");
                }
            }

            return arguments;
        }

        private static List<int> FindReturnIndices( IList<HlInstruction> instructions )
        {
            var result = new List<int>();
            for (var i = 0; i < instructions.Count; i++)
            {
                if (instructions[i].Kind == HlOpcodeKind.Ret)
                {
                    result.Add(i);
                }
            }

            return result;
        }

        private static int FindLastReturnIndex( IList<HlInstruction> instructions )
        {
            for (var i = instructions.Count - 1; i >= 0; i--)
            {
                if (instructions[i].Kind == HlOpcodeKind.Ret)
                {
                    return i;
                }
            }

            throw new InvalidOperationException("The target method has no Ret instruction.");
        }
    }
}
