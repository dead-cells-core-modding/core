using HashlinkNET.Compiler.Data.Interfaces;
using HashlinkNET.Compiler.Utils;
using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Diagnostics;

namespace HashlinkNET.Compiler.Pseudocode.IR
{
    class IR_GetGlobal(
        IGlobalValue? globalValue,
        int index,
        bool isRaw
        ) : IRBase
    {
        public int index = index;
        public bool isRaw = isRaw;
        public IGlobalValue? globalValue = globalValue;
        protected override TypeReference? Emit( EmitContext ctx, IDataContainer container, ILProcessor il )
        {
            if (globalValue?.GlobalClassProp != null)
            {
                il.Emit(OpCodes.Call, globalValue.GlobalClassProp.GetMethod);
                return globalValue.GlobalClassType;
            }
            if (isRaw)
            {
                il.Emit(OpCodes.Ldc_I4, index);
                il.Emit(OpCodes.Call, ctx.RuntimeImports.hGetRawGlobal);
                return ctx.TypeSystem.IntPtr;
            }
            else
            {
                il.Emit(OpCodes.Ldc_I4, index);
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Call, ctx.RuntimeImports.hGetGlobal);
                return ctx.RuntimeImports.objBaseType;
            }
        }
    }
}

