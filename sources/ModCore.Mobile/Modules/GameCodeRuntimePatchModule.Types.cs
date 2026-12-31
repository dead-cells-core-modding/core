using Hashlink;
using Hashlink.Marshaling;

namespace ModCore.Mobile.Modules
{
    internal unsafe partial class GameCodeRuntimePatchModule
    {
        private static (int GotTypes, int CopiedTypes) RedirectTypes( HL_module* module, nint baseAddress, GameCodeInfo info, WritablePages writable )
        {
            var code = module->code;
            var gotTypes = 0;
            var copiedTypes = 0;

            for (var i = 0; i < code->ntypes; i++)
            {
                var slot = info.TypeGOTSlots[i];
                var newType = code->types[i];
                if (slot == 0 || newType == null)
                {
                    continue;
                }

                var typeSlot = (HL_type**)unchecked((nint)((ulong)baseAddress + (ulong)slot));
                if (!writable.MakeWritable((nint)typeSlot))
                {
                    continue;
                }

                var oldType = *typeSlot;
                if (oldType != null && oldType != newType && writable.MakeWritable((nint)oldType))
                {
                    // Copy only the original hl_type prefix. The latest HL_type
                    // also has mark_bits after vobj_table, while the game's old
                    // type allocations only reserve the vobj_proto-sized prefix.
                    oldType->kind = newType->kind;
                    oldType->data = newType->data;
                    oldType->vobj_table = newType->vobj_table;
                    HashlinkMarshal.Module.RegisterTypeAlias((nint)oldType, HashlinkMarshal.Module.Types[i]);
                    copiedTypes++;
                }

                *typeSlot = newType;
                gotTypes++;
            }

            return (gotTypes, copiedTypes);
        }
    }
}
