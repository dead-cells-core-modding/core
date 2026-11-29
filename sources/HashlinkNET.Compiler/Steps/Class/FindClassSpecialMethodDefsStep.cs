using HashlinkNET.Bytecode;
using HashlinkNET.Compiler.Data;
using HashlinkNET.Compiler.Utils;
using Mono.Cecil;
using System.Diagnostics;

namespace HashlinkNET.Compiler.Steps.Class
{
    class FindClassSpecialMethodDefsStep : ForeachHlTypeCompileStep
    {
        public override bool Filter( HlType type )
        {
            return type.Kind == HlTypeKind.Obj || type.Kind == HlTypeKind.Struct;
        }

        private MethodDefinition? FindMethodDefR( TypeDefinition td, string name )
        {
            var result = td.FindMethod(name);
            if (result != null)
            {
                return result;
            }
            if (td.BaseType is TypeDefinition pd)
            {
                return FindMethodDefR(pd, name);
            }
            return null;
        }

        public override void Execute( IDataContainer container, HlCode code, GlobalData gdata,
            RuntimeImports rdata, HlType type )
        {
            var info = container.GetData<ObjClassData>(type);
            var td = info.TypeDef;

            if (info.ToString is null)
            {
                info.ToString = FindMethodDefR(td, "toString");
            }

            if (info.Compare is null)
            {
                info.Compare = FindMethodDefR(td, "__compare");
            }
            if (info.Cast is null)
            {
                info.Cast = FindMethodDefR(td, "__cast");
            }

        }
    }
}
