using Hashlink.Proxy;
using Hashlink.Proxy.Clousre;
using MonoMod.Utils;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Hashlink.UnsafeUtilities
{
    static class UtilityDelegates
    {
        private record AnnoymousId( MethodInfo Info, bool HasTarget );

        private static readonly ModuleBuilder moduleBuilder = AssemblyBuilder.DefineDynamicAssembly(
            new("UtilityDelegates"), AssemblyBuilderAccess.Run).DefineDynamicModule("MainModule");

        private static readonly MethodInfo MI_generalDelegateFunc_Invoke = typeof(Func<object?[], object?>).GetMethod("Invoke")!;
        private static readonly MethodInfo MI_castObject = typeof(UtilityDelegates).GetMethod(nameof(CastObject), BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly MethodInfo MI_castObjectEx = typeof(UtilityDelegates).GetMethod(nameof(CastObjectEx), BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly ConcurrentDictionary<int, Type> anonymousGenericDelegates = [];
        private static readonly ConcurrentDictionary<AnnoymousId, Type> anonymousGenericInstDelegates = [];
        private static readonly ConcurrentDictionary<AnnoymousId, Type> anonymousDelegateTypes = [];
        private static readonly ConcurrentDictionary<Type, MethodInfo> adaptDelegatesEx = [];
        private static readonly ConcurrentDictionary<(MethodInfo, Type?), MethodInfo> adaptDelegates = [];
        private static readonly ConcurrentDictionary<Type, MethodInfo> closureDelegates = [];
        private static readonly HashSet<(MethodInfo, Type)> safeCastList = [];

        private static int delegateCount = 0;


        internal static T? CastObjectEx<T>( object obj ) where T : class, IExtraDataItem
        {
            if (obj is IExtraData ied)
            {
                return ied.GetData<T>();
            }
            return CastObject<T>(obj);
        }

        internal static T? CastObject<T>( object obj )
        {
            if (obj == null)
            {
                return default;
            }
            if (obj is T t)
            {
                return t;
            }
            else if (typeof(T).BaseType == typeof(MulticastDelegate))
            {
                if (obj is Delegate del)
                {
                    return (T)(object)del.CreateAdaptDelegate(typeof(T));
                }
                else if (obj is HashlinkClosure cl)
                {
                    return (T)(object)cl.CreateDelegate(typeof(T));
                }
            }

            return (T)(dynamic)obj;
        }
        private static Type CreateGenericDelegate( int argCount )
        {
            var s = argCount;
            var hasRet = (argCount & 1) == 1;
            argCount >>= 1;

            var gpNames = new string[argCount + (hasRet ? 1 : 0)];
            if (hasRet)
            {
                gpNames[^1] = "TReturn";
            }
            for (int i = 0; i < argCount; i++)
            {
                gpNames[i] = "TArg" + i;
            }

            var typeBuilder = moduleBuilder.DefineType(
            "AnonymousDelegate" + s,
            TypeAttributes.Class | TypeAttributes.Public | TypeAttributes.Sealed,
            typeof(MulticastDelegate));

            var gp = typeBuilder.DefineGenericParameters(gpNames);

            typeBuilder.DefineConstructor(
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
                CallingConventions.Standard,
               [typeof(object), typeof(IntPtr)])
                .SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
                "Invoke",
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
                hasRet ? gp[^1] : typeof(void),
                hasRet ? gp[..^1] : gp
                ).
                SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
               "BeginInvoke",
               MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
               typeof(IAsyncResult),
               [.. (hasRet ? gp[..^1] : gp), typeof(AsyncCallback), typeof(object)]
               ).
               SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
              "EndInvoke",
              MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
              typeof(void),
              [typeof(IAsyncResult)]
              ).
              SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            return typeBuilder.CreateType();
        }
        private static Type CreateDelegate( string name, Type ret, params Type[] args )
        {
            var typeBuilder = moduleBuilder.DefineType(
            (name.Length > 512 ? name[..511] : name) + Interlocked.Increment(ref delegateCount),
            TypeAttributes.Class | TypeAttributes.Public | TypeAttributes.Sealed,
            typeof(MulticastDelegate));

            typeBuilder.DefineConstructor(
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
                CallingConventions.Standard,
               [typeof(object), typeof(IntPtr)])
                .SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
                "Invoke",
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
                ret,
                args
                ).
                SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
               "BeginInvoke",
               MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
               typeof(IAsyncResult),
               [.. args, typeof(AsyncCallback), typeof(object)]
               ).
               SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            typeBuilder.DefineMethod(
              "EndInvoke",
              MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
              ret,
              [typeof(IAsyncResult)]
              ).
              SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            return typeBuilder.CreateType();
        }
        private static Type CreateMethodDelegate( AnnoymousId id )
        {
            var m = id.Info;
            var hasRet = m.ReturnType != typeof(void);
            var pte = (id.HasTarget && m is DynamicMethod dm) ? dm.GetParameters().Skip(1).Select(x => x.ParameterType) :
                 m.GetParameters().Select(x => x.ParameterType);
            Type[] ptypes = hasRet ? [.. pte, m.ReturnType] : [.. pte];
            var pcount = hasRet ? ptypes.Length - 1 : ptypes.Length;

            if (ptypes.Length == 0)
            {
                return typeof(Action);
            }
            var dtype = anonymousGenericDelegates.GetOrAdd(
                pcount << 1 | (hasRet ? 1 : 0), CreateGenericDelegate);
            return dtype.MakeGenericType(ptypes);
        }
        private static Type CreateMethodDelegateNoGeneric( AnnoymousId id )
        {
            var m = id.Info;
            return CreateDelegate("Delegate+" + m.Name, m.ReturnType,
                [
                    ..m.GetParameters().Skip((id.HasTarget && m is DynamicMethod) ? 1 : 0)
                        .Select(x => x.ParameterType)
                ]);
        }
        public static Delegate CreateAnonymousDelegate( this MethodInfo info, object? target,
            bool noGeneric = false )
        {
            var id = new AnnoymousId(info, target != null);
            foreach (var v in info.GetParameters())
            {
                if (v.ParameterType.IsByRef ||
                    v.ParameterType.IsByRefLike)
                {
                    noGeneric = true;
                }
            }
            if (noGeneric)
            {
                return info.CreateDelegate(anonymousDelegateTypes.GetOrAdd(
                    id, CreateMethodDelegateNoGeneric
                    ), target);
            }
            else
            {
                return info.CreateDelegate(anonymousGenericInstDelegates.GetOrAdd(
                    id, CreateMethodDelegate
                    ), target);
            }
        }
        private static MethodInfo CreateAdaptDelegateEx( Type type )
        {
            var invoke = type.GetMethod("Invoke")!;
            var ps = invoke.GetParameters();

            var dm = new DynamicMethod("general_delegate", invoke.ReturnType,
                [typeof(Delegate), .. ps.Select(x => x.ParameterType)], true);
            var ilg = dm.GetILGenerator();
            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldc_I4, ps.Length);
            ilg.Emit(OpCodes.Newarr, typeof(object));
            for (int i = 0; i < ps.Length; i++)
            {
                ilg.Emit(OpCodes.Dup);
                ilg.Emit(OpCodes.Ldc_I4, i);
                ilg.Emit(OpCodes.Ldarg, i + 1);
                ilg.Emit(OpCodes.Box, ps[i].ParameterType);
                ilg.Emit(OpCodes.Stelem_Ref);
            }
            ilg.Emit(OpCodes.Callvirt, MI_generalDelegateFunc_Invoke);
            if (dm.ReturnType == typeof(void))
            {
                ilg.Emit(OpCodes.Pop);
            }
            else
            {
                if (dm.ReturnType != typeof(object))
                {
                    ilg.Emit(OpCodes.Unbox_Any, dm.ReturnType);
                }
            }
            ilg.Emit(OpCodes.Ret);
            return dm;
        }
        private static MethodInfo CreateAdaptDelegate( (MethodInfo, Type?) v )
        {
            (var m, var type) = v;
            var invoke = type?.GetDelegateInvoke() ?? m;
            Type[] ps = [.. invoke.GetParameters().Select(x => x.ParameterType)];
            Type[] ts = [.. m.GetParameters().Select(x => x.ParameterType)];

            for (int i = 0; i < ps.Length; i++)
            {
                var pt = ps[i];
                var tt = ts[i];
                if (type == null)
                {
                    if (pt.IsByRef || pt.IsByRefLike)
                    {
                        ps[i] = ts[i] = typeof(nint);
                    }
                    else if (!pt.IsValueType)
                    {
                        ps[i] = typeof(object);
                    }
                }
                else if (tt == typeof(nint) &&
                    pt.IsByRefLike) //HRef -> Ref
                {
                    ts[i] = pt;
                }
            }


            var dm = new DynamicMethod("adapt_delegate", invoke.ReturnType,
                [typeof(DelegateInfo), .. ps], true);
            var ilg = dm.GetILGenerator();

            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldfld, DelegateInfo.FI_self);

            for (int i = 0; i < ps.Length; i++)
            {
                ilg.Emit(OpCodes.Ldarg, i + 1);
                var t = ts[i];
                var pt = ps[i];
                if (t.IsValueType != pt.IsValueType)
                {
                    if (t.IsValueType)
                    {
                        ilg.Emit(OpCodes.Unbox_Any, t);
                    }
                    else
                    {
                        ilg.Emit(OpCodes.Box, pt);
                    }
                }
                if (!t.IsValueType && !t.IsByRef)
                {
                    ilg.Emit(OpCodes.Call, ts[i].IsAssignableTo(typeof(IExtraDataItem)) ?
                        MI_castObjectEx.MakeGenericMethod(ts[i]) :
                        MI_castObject.MakeGenericMethod(ts[i]));
                }

            }

            Debug.Assert(m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>() == null);

            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldfld, DelegateInfo.FI_invokePtr);
            ilg.EmitCalli(OpCodes.Calli, CallingConventions.HasThis, m.ReturnType, ts, null);
            if (!m.ReturnType.IsValueType)
            {
                ilg.Emit(OpCodes.Call, invoke.ReturnType.IsAssignableTo(typeof(IExtraDataItem)) ?
                        MI_castObjectEx.MakeGenericMethod(invoke.ReturnType) :
                        MI_castObject.MakeGenericMethod(invoke.ReturnType));
            }
            ilg.Emit(OpCodes.Ret);
            return dm;
        }
        public static Delegate CreateAdaptDelegateEx( Type delegateType, Func<object?[], object?> target )
        {
            return adaptDelegatesEx.GetOrAdd(delegateType, CreateAdaptDelegateEx).CreateDelegate(delegateType, target);
        }
        public static Delegate CreateAdaptDelegate( this Delegate target, Type? targetType = null )
        {
            if (targetType?.IsAssignableTo(target.GetType()) ?? false)
            {
                return target;
            }
            var tinvoke = target.GetType().GetDelegateInvoke();
            var m = adaptDelegates.GetOrAdd((tinvoke, targetType), CreateAdaptDelegate);
            var di = new DelegateInfo(target);
            if (targetType == null)
            {
                return m.CreateAnonymousDelegate(di);
            }
            else
            {
                return m.CreateDelegate(targetType, di);
            }
        }
        public static MethodInfo CreateAdaptMethod( MethodInfo method )
        {
            return adaptDelegates.GetOrAdd((method, null), CreateAdaptDelegate);
        }

        public static T CreateAdaptDelegate<T>( this Delegate target ) where T : Delegate
        {
            return (T)target.CreateAdaptDelegate(typeof(T));
        }
        private static MethodInfo CreateClosureDelegate( Type type )
        {
            var invoke = type.GetMethod("Invoke")!;
            var ps = invoke.GetParameters();

            Debug.Assert(ps.Length > 0);

            Type[] ts = [.. ps.Skip(1).Select(x => x.ParameterType)];

            var dm = new DynamicMethod("bind_delegate", invoke.ReturnType,
                [typeof(ClosureInfo), .. ts], true);
            var ilg = dm.GetILGenerator();

            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldfld, ClosureInfo.FI_target);
            ilg.Emit(OpCodes.Ldfld, DelegateInfo.FI_self);

            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldfld, ClosureInfo.FI_first);

            for (int i = 0; i < ts.Length; i++)
            {
                ilg.Emit(OpCodes.Ldarg, i + 1);
            }

            ilg.Emit(OpCodes.Ldarg_0);
            ilg.Emit(OpCodes.Ldfld, ClosureInfo.FI_target);
            ilg.Emit(OpCodes.Ldfld, DelegateInfo.FI_invokePtr);
            ilg.EmitCalli(OpCodes.Calli, CallingConventions.HasThis, invoke.ReturnType,
                [ps[0].ParameterType, .. ts],
                null);
            ilg.Emit(OpCodes.Ret);
            return dm;
        }
        public static Delegate Bind( this MethodInfo target, object? self, Type? targetType = null )
        {
            if (targetType != null)
            {
                return target.CreateDelegate(targetType, self);
            }
            else
            {
                return target.CreateAnonymousDelegate(self);
            }
        }
        public static Delegate Bind( this Delegate target, object? self, Type? targetType = null )
        {
            var cd = closureDelegates.GetOrAdd(target.GetType(), CreateClosureDelegate);
            var ci = new ClosureInfo()
            {
                first = self,
                target = new(target)
            };
            if (targetType != null)
            {
                return cd.CreateAnonymousDelegate(ci).CreateAdaptDelegate(targetType);
                //return cd.CreateDelegate(targetType, ci);
            }
            else
            {
                return cd.CreateAnonymousDelegate(ci);
            }
        }
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetMethodDescriptor")]
        public extern static RuntimeMethodHandle GetDynamicMethodHandle( this DynamicMethod method );
        public static T Bind<T>( this Delegate target, object? self ) where T : Delegate
        {
            return (T)target.Bind(self, typeof(T));
        }
    }
}
