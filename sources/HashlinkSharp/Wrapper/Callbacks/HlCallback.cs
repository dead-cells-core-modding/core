using Hashlink.UnsafeUtilities;
using ModCore.Native;
using MonoMod.Core.Platforms;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Hashlink.Wrapper.Callbacks
{
    public unsafe class HlCallback
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PreCode
        {
            public fixed byte shellcode[Native.HlToCsCallbackStubSize];
            public nint realTarget;
        }
        private static readonly ExecutableMemoryManager<PreCode> memoryManager = new();

        private ExecutableMemoryManager<PreCode>.Cell* precode;
        private nint routerPtr;
        private nint realTarget;
        private Delegate? callback;
        private Delegate? target;
        private readonly MethodInfo callbackMI;
        private readonly HlCallbackInfo info = new();
        internal HlCallback( MethodInfo callbackMI )
        {
            this.callbackMI = callbackMI;
            info.callback = this;
        }

        public nint RedirectTarget {
            get => precode->value.realTarget == realTarget ? 0 : precode->value.realTarget;
            set {
                precode->value.realTarget = value == 0 ? realTarget : value;
                PlatformTriple.Current.System.FlushInstructionCache((nint)precode, (nuint) sizeof(PreCode));
            }
        }

        public Delegate? Target {
            get => target;
            set => info.entry = new(target = value!);
        }

        public nint NativePointer {
            get {
                if (routerPtr == 0)
                {
                    callback = callbackMI.CreateAnonymousDelegate(info, true);

                    precode = memoryManager.Alloc();
                    Native.Current.EmitHlToCsCallbackStub(
                        new Span<byte>(precode->value.shellcode, Native.HlToCsCallbackStubSize),
                        Native.Current.asm_hl2cs_store_return_ptr);

                    realTarget = Marshal.GetFunctionPointerForDelegate(callback);
                    precode->value.realTarget = realTarget;

                    routerPtr = (nint)precode->value.shellcode;

                    PlatformTriple.Current.System.FlushInstructionCache((nint)precode, (nuint)sizeof(PreCode));
                }
                return routerPtr;
            }
        }

        ~HlCallback()
        {
            if (precode != null)
            {
                memoryManager.Free(precode);
                precode = null;
            }
        }
    }
}
