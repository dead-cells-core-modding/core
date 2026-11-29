using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Diagnostics;

namespace HashlinkNET.Compiler.Pseudocode.IR.EnumOpt
{
    internal class IR_MakeEnum(
        MethodReference ctor,
        params IRResult[] args
        ) : IRBase(args)
    {
        public readonly IRResult[] args = args;
        protected override TypeReference? Emit( EmitContext ctx, IDataContainer container, ILProcessor il )
        {
            Debug.Assert(ctor.Parameters.Count == args.Length);
            for (int i = 0; i < args.Length; i++)
            {
                new IR_Cast(args[i], ctor.Parameters[i].ParameterType, false).Emit(ctx, true);
            }

            il.Emit(OpCodes.Newobj, ctor);
            return ctor.DeclaringType;
        }
    }
}
