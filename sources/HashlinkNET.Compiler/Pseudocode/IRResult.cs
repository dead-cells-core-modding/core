
using HashlinkNET.Compiler.Pseudocode.IR;
using Mono.Cecil;

namespace HashlinkNET.Compiler.Pseudocode
{
    class IRResult
    {
        public bool IsNone => IR is null;
        public IRBase? IR {
            get; set;
        }

        public bool HasSideEffects => IR?.HasSideEffects ?? false;

        public TypeReference? Emit( EmitContext ctx, bool requestValue = false )
        {
            if (IR == null && requestValue)
            {
                throw new InvalidOperationException("Cannot emit a value because the instruction produced no result.");
            }
            return IR?.Emit(ctx, requestValue);
        }

        public static implicit operator IRResult( IRBase? ir )
        {
            return new()
            {
                IR = ir
            };
        }
    }
}
