using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Pseudocode.IR
{
    abstract class IRBase( params IRResult?[] values )
    {
        public IRResult?[] Values {
            get;
        } = values;

        public virtual bool HasSideEffects => Values.Any(x => x?.HasSideEffects ?? false);

        public TypeReference? Emit( EmitContext ctx, bool requestValue = false )
        {
            ctx.RequestValue = requestValue;
            var rt = Emit(ctx, ctx.DataContainer, ctx.IL);
            var hasRet = rt != null && (rt.Namespace != "System" || rt.Name != "Void");
            if (requestValue)
            {
                if (!hasRet)
                {
                    throw new InvalidOperationException("The instruction did not produce a return value, but a value was requested.");
                }
            }
            if (hasRet)
            {
                if (!requestValue)
                {
                    ctx.IL.Emit(OpCodes.Pop);
                    return null;
                }
            }
            return rt;
        }

        protected abstract TypeReference? Emit( EmitContext ctx, IDataContainer container,
            ILProcessor il );
    }
}
