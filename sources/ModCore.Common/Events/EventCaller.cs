using Mono.Cecil.Cil;
using MonoMod.Utils;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ModCore.Events
{
    internal delegate void ModuleEventCall( object self, nint refArg, nint resultRef );
    internal static class EventCaller<TEvent>
    {
        private static readonly ModuleEventCall call;

        public static bool IsCalled {
            get; set;
        }
        public static bool IsCallOnce => Attribute.Once;
        public static EventAttribute Attribute {
            get;
        }
        public static EventAttribute.EventKind Kind => Attribute.Kind;
        public static MethodInfo EventMethod {
            get;
        }

        private static ModuleEventCall GenerateCall( MethodInfo method )
        {
            var @params = method.GetParameters();
            if (@params.Length >= 2)
            {
                throw new NotSupportedException("Methods with multiple parameters are not supported");
            }

            DynamicMethodDefinition caller = new($"event_caller",
                typeof(void), [typeof(object), typeof(nint), typeof(nint)]);
            var il = caller.GetILProcessor();
            if (method.ReturnType != typeof(void))
            {
                il.Emit(OpCodes.Ldarg_2);
            }
            il.Emit(OpCodes.Ldarg_0);
            if (@params.Length == 1)
            {
                il.Emit(OpCodes.Ldarg_1);
                if (!@params[0].ParameterType.IsByRef)
                {
                    il.Emit(OpCodes.Ldobj, @params[0].ParameterType);
                }
            }
            il.Emit(OpCodes.Callvirt, method);
            if (method.ReturnType != typeof(void))
            {
                var ret = method.ReturnType;
                if (!ret.IsGenericType || ret.GetGenericTypeDefinition() != typeof(EventResult<>))
                {
                    throw new NotSupportedException("Invalid return value type");
                }
                else
                {
                    il.Emit(OpCodes.Stobj, ret);
                }
            }
            il.Emit(OpCodes.Ret);
            return caller.Generate().CreateDelegate<ModuleEventCall>();
        }

        private static MethodInfo FindEventMethod( Type type )
        {
            return type
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.DeclaredOnly)
                .First(x => x.GetParameters().Length < 2);
        }

        static EventCaller()
        {
            Attribute = typeof(TEvent).GetCustomAttribute<EventAttribute>() ??
                throw new InvalidOperationException($"Event type '{typeof(TEvent).FullName}' is missing the required EventAttribute.");
            EventMethod = FindEventMethod(typeof(TEvent));
            call = GenerateCall(EventMethod);
        }
        [StackTraceHidden]
        public static void Invoke( TEvent self, nint refOfarg, nint refOfResult )
        {
            IsCalled = true;
            call(self!, refOfarg, refOfResult);
        }
        [StackTraceHidden]
        public static unsafe void Invoke<TArg, TResult>( TEvent self, ref TArg argOnStack, out EventResult<TResult> resultOnStack ) where TArg : allows ref struct
        {
            Unsafe.SkipInit(out resultOnStack);
            Invoke(self!, (nint)Unsafe.AsPointer(ref argOnStack), (nint)Unsafe.AsPointer(ref resultOnStack));
        }
    }
}
