using Hashlink.Events.Interfaces;
using Hashlink.Proxy;
using Hashlink.Proxy.Clousre;
using Hashlink.Proxy.Objects;
using Hashlink.Proxy.Values;
using Hashlink.Reflection.Types;
using Hashlink.Reflection.Types.Special;
using ModCore.Collections;
using ModCore.Events;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Hashlink.Marshaling
{
    public unsafe class DefaultHashlinkMarshaler : IHashlinkMarshaler
    {
        public static IHashlinkMarshaler Instance { get; } = new DefaultHashlinkMarshaler(false);
        public static IHashlinkMarshaler IgnoreCustomMarshalerInstance { get; } = new DefaultHashlinkMarshaler(true);
        private readonly bool ignoreCustomMarshaler;
        private readonly ConcurrentDictionary<Type, HashlinkFuncType> customDelegateFuncType = [];
        private struct CustomFuncType
        {
            public HL_type type;
            public HL_type_func func;
        }
        private readonly PinnedArrayList<CustomFuncType> customDelegateFuncList = new();

        [ThreadStatic]
        private static Dictionary<Type, HashlinkType>? type2hltypeCache;

        private HashlinkFuncType CreateCustomDelegateFuncType( Type delType )
        {
            ref CustomFuncType f = ref customDelegateFuncList.Add(new());
            f.type.kind = TypeKind.HFUN;
            f.type.data.func = (HL_type_func*)Unsafe.AsPointer(ref f.func);

            var delInvoke = delType.GetMethod("Invoke");

            Debug.Assert(delInvoke != null);

            var p = delInvoke.GetParameters();

            f.func.ret = GetHashlinkTypeNoNull(delInvoke.ReturnType).NativeType;

            var args = (HL_type**)NativeMemory.AllocZeroed((nuint)(p.Length * sizeof(HL_type*)));

            for (int i = 0; i < p.Length; i++)
            {
                args[i] = GetHashlinkTypeNoNull(p[i].ParameterType).NativeType;
            }

            f.func.args = args;
            f.func.nargs = p.Length;

            return HashlinkMarshal.Module.GetMemberFrom<HashlinkFuncType>(Unsafe.AsPointer(ref f.type));
        }

        private void WriteDynamicValue( HL_vdynamic* dyn, object val, HashlinkType type )
        {
            var b = (byte*)&dyn->val;
            HashlinkMarshal.WriteData(b, val, type, this);
        }

        protected DefaultHashlinkMarshaler( bool ignoreCustomMarshaler )
        {
            this.ignoreCustomMarshaler = ignoreCustomMarshaler;
        }
        public virtual object? TryReadData( void* target, HashlinkType type )
        {
            Debug.Assert(type != null);

            var typeKind = type.TypeKind;
            switch (typeKind)
            {
                case TypeKind.HBOOL:
                    return (object?)(*(byte*)target != 0);
                case TypeKind.HUI8:
                    return (object?)*(byte*)target;
                case TypeKind.HUI16:
                    return (object?)*(ushort*)target;
                case TypeKind.HI32:
                    return (object?)*(int*)target;
                case TypeKind.HI64:
                    return (object?)*(long*)target;
                case TypeKind.HF32:
                    return (object?)*(float*)target;
                case TypeKind.HF64:
                    return (object?)*(double*)target;
                case TypeKind.HTYPE:
                case TypeKind.HABSTRACT:
                case TypeKind.HBYTES:
                    return (object?)*(nint*)target;
                case TypeKind.HREF:
                    return (object?)*(nint*)target;
                case TypeKind.HNULL:
                default:
                    if (typeKind.IsManagedPointer())
                    {
                        return HashlinkMarshal.ConvertHashlinkObject(*(void**)target);
                    }
                    else if (typeKind.IsRawPointer())
                    {
                        return (object?)*(nint*)target;
                    }
                    else
                    {
                        throw new NotImplementedException($"Reading a Hashlink value of type kind '{typeKind}' is not implemented.");
                    }
            }
        }

        public virtual bool TryWriteData( void* target, object? value, HashlinkType type )
        {
            HashlinkMarshal.EnsureThreadRegistered();

            Debug.Assert(type != null);

            if (!ignoreCustomMarshaler && value is IHashlinkCustomMarshaler customMarshaler)
            {
                return customMarshaler.TryWriteData(target, type);
            }

            if (value is IHashlinkPointer hlptr)
            {
                HashlinkMarshal.MarkUsed(hlptr);
                Unsafe.WriteUnaligned(target, hlptr.HashlinkPointer);
                return true;
            }


            if (value is null)
            {
                Unsafe.WriteUnaligned(target, (nint)0);
                return true;
            }

            var typeKind = type.TypeKind;

            if (value is Delegate del)
            {
                if (type is not HashlinkFuncType ft)
                {
                    ft = (HashlinkFuncType) HashlinkMarshal.GetHashlinkType(value.GetType(), this)!;
                }
                var cl = new HashlinkClosure(ft, del);
                * (nint*)target = cl.HashlinkPointer;
                Debug.Assert(HashlinkMarshal.ConvertHashlinkObject(HashlinkObjPtr.Get(*(nint*)target)) == cl);
                return true;
            }
            else if (value is string str && typeKind is not TypeKind.HBYTES)
            {
                var hstr = new HashlinkString(str);
                if (typeKind is TypeKind.HBYTES)
                {
                    *(nint*)target = HashlinkMarshal.GetDyn((nint)((HL_vstring*)hstr.HashlinkPointer)->bytes);
                }
                else
                {
                    *(nint*)target = hstr.HashlinkPointer;
                }
                
                return true;
            }


            if (typeKind is TypeKind.HUI8)
            {
                *(byte*)target = (byte)value;
            }
            else if (typeKind is TypeKind.HUI16)
            {
                *(ushort*)target = (ushort)value;
            }
            else if (typeKind is TypeKind.HI32)
            {
                *(int*)target = (int)value;
            }
            else if (typeKind is TypeKind.HI64)
            {
                *(long*)target = (long)value;
            }
            else if (typeKind is TypeKind.HF32)
            {
                if (value is not float)
                {
                    *(float*)target = ((IConvertible)value).ToSingle(null);
                }
                else
                {
                    *(float*)target = (float)value;
                }
            }
            else if (typeKind is TypeKind.HF64)
            {
                if (value is not double)
                {
                    *(double*)target = ((IConvertible)value).ToDouble(null);
                }
                else
                {
                    *(double*)target = (double)value;
                }
            }
            else if (typeKind is TypeKind.HBOOL)
            {
                *(byte*)target = (byte)((bool)value ? 1 : 0);
            }
            else if (typeKind is TypeKind.HREF)
            {
                *(nint*)target = (nint)value;
            }
            else if (typeKind is TypeKind.HDYN)
            {
                if (
                    (value is bool vb && HashlinkValueDynObjPoolInst.boolPool.TryGetValue(vb ? 1 : 0, out var ptr))
                    || (value is int vi32 && HashlinkValueDynObjPoolInst.i32Pool.TryGetValue(vi32, out ptr))
                    || (value is ushort vui16 && HashlinkValueDynObjPoolInst.ui16Pool.TryGetValue(vui16, out ptr))
                    || (value is byte vui8 && HashlinkValueDynObjPoolInst.u8Pool.TryGetValue(vui8, out ptr))
                    )
                { // Fast Path
                    Debug.Assert(ptr != 0);
                    *(nint*)target = ptr;
                }
                else
                { // Slow Path
                    var vt = HashlinkMarshal.GetHashlinkType(value.GetType(), this) ??
                        throw new InvalidOperationException($"Cannot resolve a Hashlink type for value of type '{value.GetType().Name}'.");

                    Debug.Assert(vt.TypeKind.IsBox());

                    var dptr = hl_alloc_dynamic(
                        vt.NativeType
                        );

                    WriteDynamicValue(dptr, value, vt);

                    *(nint*)target = (nint)dptr;
                }
            }
            else if (typeKind is TypeKind.HNULL)
            {
                *(nint*)target = HashlinkMarshal.GetDyn(value);
            }
            else if (typeKind is TypeKind.HABSTRACT or TypeKind.HTYPE)
            {
                *(nint*)target = (nint)value;
            }
            else if (typeKind is TypeKind.HBYTES)
            {
                *(nint*)target = (nint)value;
            }
            else
            {
                return false;
            }
            return true;
        }

        private object GetObjectFromPtr( HashlinkObjPtr ptr )
        {
            if (ptr.Type == NETExcepetionError.ErrorType)
            {
                return new HashlinkNETExceptionObj(ptr);
            }
            else if (ptr.Type == HashlinkMarshal.Module.KnownTypes.String.NativeType)
            {
                return new HashlinkString(ptr);
            }
            return new HashlinkObject(ptr);
        }
        public virtual object? TryConvertHashlinkObject( void* target )
        {
            var ptr = HashlinkObjPtr.Get(target);

            var kind = ptr.TypeKind;

            var result = kind switch
            {
                <= TypeKind.HBYTES => HashlinkMarshal.ReadData(
                    &((HL_vdynamic*)target)->val, HashlinkMarshal.GetHashlinkType(ptr.Type)
                    ),
                TypeKind.HVIRTUAL => new HashlinkVirtual(ptr),
                TypeKind.HOBJ => GetObjectFromPtr(ptr),
                TypeKind.HABSTRACT => (nint)((HL_vdynamic*)target)->val.ptr,
                TypeKind.HFUN => new HashlinkClosure(ptr),
                TypeKind.HREF => (nint)((HL_vdynamic*)target)->val.ptr,
                TypeKind.HENUM => new HashlinkEnum(ptr),
                TypeKind.HARRAY => new HashlinkArray(ptr),
                TypeKind.HDYNOBJ => new HashlinkDynObj(ptr),
                TypeKind.HNULL or TypeKind.HDYN => HashlinkMarshal.ReadData(
                    &((HL_vdynamic*)target)->val, HashlinkMarshal.GetHashlinkType(ptr.Type->data.tparam)
                    ),

                _ => throw new InvalidOperationException($"Unrecognized type {kind}")
            };
            return result;
        }

        public HashlinkType GetHashlinkTypeNoNull( Type type )
        {
            return GetHashlinkType(type) ?? throw new InvalidOperationException($"No Hashlink type mapping exists for CLR type '{type.FullName}'.");
        }

        private HashlinkType? GetHashlinkTypePrim( Type type )
        {
            var kt = HashlinkMarshal.Module.KnownTypes;
            if (type == typeof(int) || type == typeof(uint))
            {
                return kt.I32;
            }
            else if (type == typeof(long) || type == typeof(ulong))
            {
                return kt.I64;
            }
            else if (type == typeof(float))
            {
                return kt.F32;
            }
            else if (type == typeof(double))
            {
                return kt.F64;
            }
            else if (type == typeof(byte) || type == typeof(sbyte))
            {
                return kt.I8;
            }
            else if (type == typeof(bool))
            {
                return kt.Bool;
            }
            else if (type == typeof(short) || type == typeof(ushort))
            {
                return kt.I16;
            }
            else if (type == typeof(void))
            {
                return kt.Void;
            }
            else if (type == typeof(nint))
            {
                return kt.Bytes;
            }
            return null;
        }

        public HashlinkType? GetHashlinkType( Type type )
        {
            HashlinkType? hltype;

            if (type.IsValueType)
            {

                hltype = GetHashlinkTypePrim(type);

                if (hltype != null)
                {
                    return hltype;
                }
            }

            type2hltypeCache ??= [];
            if (!type2hltypeCache.TryGetValue(type, out hltype))
            {
                hltype = GetHashlinkTypeNoCache(type);
                if (hltype == null)
                {
                    return null;
                }
                type2hltypeCache.Add(type, hltype);
            }
            return hltype;
        }
        public HashlinkType? GetHashlinkTypeNoCache( Type type )
        {
            var kt = HashlinkMarshal.Module.KnownTypes;

            if (type.IsValueType)
            {
                var hltype = GetHashlinkTypePrim(type);

                if (hltype != null)
                {
                    return hltype;
                }
            }

            var result = EventSystem.BroadcastEvent<IOnResolveHashlinkType, Type, HashlinkType>(type);
            if (result.HasValue)
            {
                return result.Value;
            }
            else if (type.IsAssignableTo(typeof(Delegate)))
            {
                return customDelegateFuncType.GetOrAdd(type, CreateCustomDelegateFuncType);
            }
            else if (type.IsAssignableTo(typeof(IExtraDataItem)) ||
                type.IsAssignableTo(typeof(HashlinkObj)) ||
                type == typeof(object))
            {
                return kt.Dynamic;
            }
            return null;
        }
    }
}
