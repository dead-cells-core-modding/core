using ModCore.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using ModCore.Modules.Internals;
using Hashlink;
using Hashlink.Marshaling;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Registers the managed Android native function implementations used by the mobile game code.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe class MobileNativeHdllModule : CoreModule<MobileNativeHdllModule>, IOnCoreModuleInitializing
    {
        public override int Priority => ModulePriorities.NativeModuleResolver + 1;

        void IOnCoreModuleInitializing.OnCoreModuleInitializing()
        {
            var resolver = NativeModuleResolverModule.Instance;
            resolver.RegisterType("bilibili", typeof(MobileBilibiliHdll));
            resolver.RegisterType("mobile", typeof(MobileHdll));
            resolver.RegisterType("android", typeof(MobileAndroidHdll));
            resolver.RegisterType("util", typeof(MobileUtilHdll));
            resolver.RegisterType("userprefs", typeof(MobileUserPrefsHdll));
            resolver.RegisterType("std", typeof(MobileRegexpHdll));

            var libhl = HashlinkVM.Instance.LibhlHandle;
            if (libhl == 0)
            {
                return;
            }

            bufferStrPointer = NativeLibrary.GetExport(libhl, "hl_buffer_str");
            bufferAllocPointer = NativeLibrary.GetExport(libhl, "hl_alloc_buffer");
            bufferContentPointer = NativeLibrary.GetExport(libhl, "hl_buffer_content");

            if (NativeLibrary.TryGetExport(libhl, "hl_buffer_val", out var bufferValExport))
            {
                bufferValHook = NativeHooks.Instance.CreateHook(
                    bufferValExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&Hook_hl_buffer_val,
                    applyByDefault: true);
                bufferValOriginal = bufferValHook.Original;
            }
            if (NativeLibrary.TryGetExport(libhl, "hl_buffer_str", out var bufferStrExport))
            {
                bufferStrHook = NativeHooks.Instance.CreateHook(
                    bufferStrExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&Hook_hl_buffer_str,
                    applyByDefault: true);
                bufferStrOriginal = bufferStrHook.Original;
            }
            if (NativeLibrary.TryGetExport(libhl, "hl_value_to_string", out var valueToStringExport))
            {
                valueToStringHook = NativeHooks.Instance.CreateHook(
                    valueToStringExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint>)&Hook_hl_value_to_string,
                    applyByDefault: true);
                valueToStringOriginal = valueToStringHook.Original;
            }
        }

        private static nint bufferValOriginal;
        private static nint bufferStrOriginal;
        private static nint valueToStringOriginal;
        private static nint bufferAllocPointer;
        private static nint bufferContentPointer;
        private static nint bufferStrPointer;
        private static NativeHooks.HookHandle? bufferValHook;
        private static NativeHooks.HookHandle? bufferStrHook;
        private static NativeHooks.HookHandle? valueToStringHook;
        [ThreadStatic]
        private static int appendDepth;

        [StructLayout(LayoutKind.Sequential)]
        private struct HL_varray_layout
        {
            public HL_type* t;
            public HL_type* at;
            public int size;
            public int padding;
        }

        private static void AppendStringBytes( nint buffer, nint stringObject )
        {
            ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrPointer)(
                buffer, (nint)((HL_vstring*)stringObject)->bytes);
        }

        private static bool IsStringObjectType( HL_type* type )
        {
            return type != null && type->kind == TypeKind.HOBJ && type->data.obj != null &&
                   Marshal.PtrToStringUni((nint)type->data.obj->name) == "String";
        }

        private static bool IsOutputEnum( HL_type* type )
        {
            return type != null && type->kind == TypeKind.HENUM && type->data.tenum != null &&
                   type->data.tenum->nconstructs == 8 &&
                   Marshal.PtrToStringUni((nint)type->data.tenum->constructs[0].name) == "Const" &&
                   Marshal.PtrToStringUni((nint)type->data.tenum->constructs[1].name) == "Value";
        }

        private static void AppendText( nint buffer, string text )
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            var pointer = Marshal.StringToHGlobalUni(text);
            try
            {
                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrPointer)(buffer, pointer);
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        private static int TypeSize( HL_type* type )
        {
            return type->kind switch
            {
                TypeKind.HUI8 or TypeKind.HBOOL => 1,
                TypeKind.HUI16 => 2,
                TypeKind.HI32 or TypeKind.HF32 => 4,
                TypeKind.HI64 or TypeKind.HF64 or TypeKind.HGUID => 8,
                _ => 8,
            };
        }

        private static void AppendOutputEnum( nint buffer, nint value )
        {
            if (value == 0)
            {
                AppendText(buffer, "null");
                return;
            }

            var type = ((HL_vdynamic*)value)->type;
            if (type == null || type->kind != TypeKind.HENUM || type->data.tenum == null)
            {
                AppendText(buffer, "null");
                return;
            }

            var enumType = type->data.tenum;
            var enumValue = *(int*)((byte*)value + 8);
            if (enumValue < 0 || enumValue >= enumType->nconstructs)
            {
                AppendText(buffer, "null");
                return;
            }

            var construct = enumType->constructs + enumValue;
            var constructName = Marshal.PtrToStringUni((nint)construct->name) ?? "?";
            AppendText(buffer, constructName);
            if (construct->nparams == 0)
            {
                return;
            }

            AppendText(buffer, "(");
            for (var i = 0; i < construct->nparams; i++)
            {
                if (i != 0)
                {
                    AppendText(buffer, ",");
                }

                var paramType = construct->@params[i];
                var address = (byte*)value + construct->offsets[i];
                switch (paramType->kind)
                {
                    case TypeKind.HNULL:
                        AppendText(buffer, "null");
                        break;
                    case TypeKind.HBOOL:
                        AppendText(buffer, *address != 0 ? "true" : "false");
                        break;
                    case TypeKind.HUI8:
                        AppendText(buffer, (*address).ToString(CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HUI16:
                        AppendText(buffer, (*(ushort*)address).ToString(CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HI32:
                        AppendText(buffer, (*(int*)address).ToString(CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HI64:
                        AppendText(buffer, (*(long*)address).ToString(CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HF32:
                        AppendText(buffer, (*(float*)address).ToString("F9", CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HF64:
                        AppendText(buffer, (*(double*)address).ToString("G17", CultureInfo.InvariantCulture));
                        break;
                    case TypeKind.HOBJ:
                    {
                        var objectPointer = *(nint*)address;
                        if (IsStringObjectType(paramType))
                        {
                            if (objectPointer == 0)
                            {
                                AppendText(buffer, "null");
                            }
                            else
                            {
                                AppendStringBytes(buffer, objectPointer);
                            }
                        }
                        else
                        {
                            AppendText(buffer, "null");
                        }
                        break;
                    }
                    case TypeKind.HARRAY:
                    {
                        var arrayPointer = *(nint*)address;
                        if (arrayPointer == 0)
                        {
                            AppendText(buffer, "null");
                            break;
                        }
                        var array = (HL_varray_layout*)arrayPointer;
                        AppendText(buffer, "[");
                        var stride = TypeSize(array->at);
                        var data = (byte*)(array + 1);
                        for (var j = 0; j < array->size; j++)
                        {
                            if (j != 0)
                            {
                                AppendText(buffer, ",");
                            }
                            if (array->at->kind == TypeKind.HENUM)
                            {
                                AppendOutputEnum(buffer, *(nint*)(data + j * stride));
                            }
                            else
                            {
                                AppendText(buffer, "?");
                            }
                        }
                        AppendText(buffer, "]");
                        break;
                    }
                    case TypeKind.HENUM:
                        AppendOutputEnum(buffer, *(nint*)address);
                        break;
                    case TypeKind.HDYN:
                    {
                        var dynamicPointer = *(nint*)address;
                        if (dynamicPointer == 0)
                        {
                            AppendText(buffer, "null");
                        }
                        else
                        {
                            AppendOutputEnum(buffer, dynamicPointer);
                        }
                        break;
                    }
                    default:
                        AppendText(buffer, "null");
                        break;
                }
            }
            AppendText(buffer, ")");
        }

        private static void AppendValue( nint buffer, nint value )
        {
            if (++appendDepth > 16)
            {
                appendDepth--;
                return;
            }

            try
            {
                var module = HashlinkMarshal.Module;
                if (value == 0 || module == null)
                {
                    ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
                    return;
                }

                var stringType = module.KnownTypes.String.NativeType;
                var dynamic = (HL_vdynamic*)value;
                if (dynamic->type == stringType)
                {
                    AppendStringBytes(buffer, value);
                    return;
                }

                if (dynamic->type != null &&
                    dynamic->type->kind is TypeKind.HOBJ or TypeKind.HSTRUCT)
                {
                    var proto = HashlinkNative.hl_get_obj_proto(dynamic->type);
                    if (proto != null && proto->toStringFun != null)
                    {
                        var fn = (delegate* unmanaged[Cdecl]<nint, nint>)(nint)proto->toStringFun;
                        var result = fn(value);
                        if (result != 0)
                        {
                            var resultType = *(nint*)result;
                            if (resultType == (nint)stringType ||
                                (resultType > 0x10000 && resultType < 0x10000000000))
                            {
                                AppendStringBytes(buffer, result);
                            }
                            else
                            {
                                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrPointer)(buffer, result);
                            }
                            return;
                        }
                    }
                }

                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
            }
            finally
            {
                appendDepth--;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_hl_buffer_val( nint buffer, nint value )
        {
            try
            {
                AppendValue(buffer, value);
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "hl_buffer_val compatibility fallback");
                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_hl_buffer_str( nint buffer, nint value )
        {
            var originalValue = value;
            try
            {
                var module = HashlinkMarshal.Module;
                if (value != 0 && module != null &&
                    *(nint*)value == (nint)module.KnownTypes.String.NativeType)
                {
                    value = (nint)((HL_vstring*)value)->bytes;
                }
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "hl_buffer_str compatibility fallback");
                value = originalValue;
            }
            ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrOriginal)(buffer, value);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Hook_hl_value_to_string( nint value, nint length )
        {
            try
            {
                if (value != 0)
                {
                    var type = ((HL_vdynamic*)value)->type;
                    if (IsOutputEnum(type))
                    {
                        var buffer = ((delegate* unmanaged[Cdecl]<nint>)bufferAllocPointer)();
                        AppendOutputEnum(buffer, value);
                        return ((delegate* unmanaged[Cdecl]<nint, nint, nint>)bufferContentPointer)(buffer, length);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "hl_value_to_string Output compatibility failed");
            }
            return ((delegate* unmanaged[Cdecl]<nint, nint, nint>)valueToStringOriginal)(value, length);
        }

    }
}
