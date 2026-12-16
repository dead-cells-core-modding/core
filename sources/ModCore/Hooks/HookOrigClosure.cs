using Hashlink;
using Hashlink.Proxy;
using Hashlink.Proxy.Clousre;
using Hashlink.Reflection.Types;
using Hashlink.UnsafeUtilities;
using Hashlink.Wrapper.Callbacks;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ModCore.Hooks
{
    internal unsafe class HookOrigClosure : HashlinkClosure
    {
        [ThreadStatic]
        private static HL_vclosure[]? local_value_ptr;

        private static HashlinkObjPtr GetLocalValuePtr( HashlinkFuncType funcType )
        {
            local_value_ptr ??= GC.AllocateArray<HL_vclosure>(1, true);
            local_value_ptr[0].type = funcType.NativeType;

            Debug.Assert(local_value_ptr[0].fun == null);
            Debug.Assert(local_value_ptr[0].value == null);

            return HashlinkObjPtr.Get(Unsafe.AsPointer(ref local_value_ptr[0]));
        }
        public HookOrigClosure( HashlinkFuncType funcType, Delegate target ) :
            base(GetLocalValuePtr(funcType))
        {
            callback = HlCallbackFactory.GetHlCallback(
                funcType
                );
            callback.Target = target.CreateAdaptDelegate();
        }
        public override nint HashlinkPointer => 0;
    }
}
