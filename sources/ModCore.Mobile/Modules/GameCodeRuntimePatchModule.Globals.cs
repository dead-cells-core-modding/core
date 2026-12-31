using Hashlink;

namespace ModCore.Mobile.Modules
{
    internal unsafe partial class GameCodeRuntimePatchModule
    {
        private static int RedirectGlobals( HL_module* module, nint baseAddress, GameCodeInfo info, WritablePages writable )
        {
            var code = module->code;
            var newGlobals = (byte*)module->globals_data;
            var globalIndexByAddress = new Dictionary<nint, int>(info.GlobalAddresses.Length);
            var preserved = 0;

            for (var i = 0; i < code->nglobals; i++)
            {
                var oldAddress = info.GlobalAddresses[i];
                var oldPtr = (byte*)((ulong)baseAddress + (ulong)oldAddress);
                var newPtr = newGlobals + module->globals_indexes[i];
                globalIndexByAddress[oldAddress] = i;

                var existingValue = *(nint*)oldPtr;
                if (existingValue != 0)
                {
                    *(nint*)newPtr = existingValue;
                    preserved++;
                }

                var gotSlot = info.GlobalGOTSlots[i];
                if (gotSlot == 0)
                {
                    continue;
                }

                var gotPtr = (nint*)((nint)((ulong)baseAddress + (ulong)gotSlot));
                if (!writable.MakeWritable((nint)gotPtr))
                {
                    Logger.Warning("Failed to make global GOT slot 0x{Slot:X} writable", (nint)gotPtr);
                    continue;
                }

                *gotPtr = (nint)newPtr;
            }

            for (var i = 0; i < info.GlobalAbsSlots.Length; i++)
            {
                if (!globalIndexByAddress.TryGetValue(info.GlobalAbsAddresses[i], out var index))
                {
                    continue;
                }

                var slotPtr = (nint*)((ulong)baseAddress + (ulong)info.GlobalAbsSlots[i]);
                if (!writable.MakeWritable((nint)slotPtr))
                {
                    continue;
                }

                *slotPtr = (nint)(newGlobals + module->globals_indexes[index]);
            }

            return preserved;
        }
    }
}
