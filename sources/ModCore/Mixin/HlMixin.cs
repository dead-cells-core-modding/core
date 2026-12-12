using HashlinkNET.Bytecode;
using HashlinkNET.Bytecode.Editing;
using HaxeProxy.Runtime.Internals;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;

namespace ModCore.Mixin
{
    /// <summary>
    ///     Applies Minecraft-style mixins to HashLink bytecode. A mixin is a
    ///     <see cref="Type"/> whose static methods are annotated with
    ///     <see cref="HlInjectAttribute"/> or <see cref="HlOverwriteAttribute"/>.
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
        ///     Applies every injector and overwrite declared on <paramref name="mixinType"/>
        ///     to <paramref name="code"/>.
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

            var mixin = mixinType.GetCustomAttribute<HlMixinAttribute>(false);
            var gameProxy = FindGameProxyAssembly();
            Debug.Assert(gameProxy is not null, "GameProxy must be loaded before applying a mixin.");

            foreach (var method in mixinType.GetMethods(MixinMethodFlags))
            {
                var inject = method.GetCustomAttribute<HlInjectAttribute>(false);
                var overwrite = method.GetCustomAttribute<HlOverwriteAttribute>(false);
                if (inject is null && overwrite is null)
                {
                    continue;
                }

                if (inject is not null && overwrite is not null)
                {
                    throw new InvalidOperationException(
                        $"Mixin method '{mixinType.Name}.{method.Name}' cannot be both an injector and an overwrite.");
                }

                if (!method.IsStatic)
                {
                    throw new InvalidOperationException(
                        $"Mixin method '{mixinType.Name}.{method.Name}' must be static.");
                }

                var targetClrType = overwrite?.Target ?? inject?.Target ?? mixin?.Target;
                var targetTypeName = overwrite?.TargetType ?? inject?.TargetType ?? mixin?.TargetType;
                var targetMethodName = overwrite?.TargetMethod ?? inject?.TargetMethod ?? method.Name;
                var fIndex = overwrite?.FIndex ?? inject?.FIndex ?? -1;

                var function = ResolveFunction(code, gameProxy, targetClrType, targetTypeName, targetMethodName, fIndex);
                var callback = CreateCallback(method);

                if (overwrite is not null)
                {
                    ApplyOverwrite(function, method, callback);
                }
                else
                {
                    ApplyInject(function, method, callback, inject!.At);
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

            var arguments = BuildArguments(patcher, parameterCount);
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
            patcher.Instructions.Add(output is null
                ? new HlInstruction(HlOpcodeKind.Ret)
                : new HlInstruction(HlOpcodeKind.Ret, output));

            patcher.Apply();
        }

        private static void ApplyInject(
            HlFunction function,
            MethodInfo mixinMethod,
            Delegate callback,
            HlInjectionPoint at )
        {
            if (mixinMethod.ReturnType != typeof(void))
            {
                throw new InvalidOperationException(
                    $"Inject method '{mixinMethod.Name}' must return void.");
            }

            var patcher = new HlFunctionPatcher(function);
            var arguments = BuildArguments(patcher, mixinMethod.GetParameters().Length);

            switch (at)
            {
                case HlInjectionPoint.Head:
                    patcher.CreateCursor(-1).EmitCall(callback, arguments);
                    break;

                case HlInjectionPoint.Tail:
                {
                    var index = FindLastReturnIndex(patcher.Instructions);
                    patcher.CreateCursor(index - 1).EmitCall(callback, arguments);
                    break;
                }

                case HlInjectionPoint.Return:
                {
                    var indices = FindReturnIndices(patcher.Instructions);
                    for (var i = indices.Count - 1; i >= 0; i--)
                    {
                        patcher.CreateCursor(indices[i] - 1).EmitCall(callback, arguments);
                    }
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(at), at, "Unknown injection point.");
            }

            patcher.Apply();
        }

        private static HlOperand[] BuildArguments( HlFunctionPatcher patcher, int parameterCount )
        {
            if (parameterCount == 0)
            {
                return [];
            }

            if (parameterCount != patcher.ArgumentCount)
            {
                throw new InvalidOperationException(
                    $"Mixin method has {parameterCount} parameters but the target method expects " +
                    $"{patcher.ArgumentCount}.");
            }

            var arguments = new HlOperand[parameterCount];
            for (var i = 0; i < parameterCount; i++)
            {
                arguments[i] = HlOperand.Register(i);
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
