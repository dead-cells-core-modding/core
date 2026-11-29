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

            var ot = (HlTypeWithObj)type;
            var info = container.GetData<ObjClassData>(type);
            var td = info.TypeDef;

            var toString = td.FindMethod("toString");
            if (toString is not null)
            {
                toString.IsVirtual = true;
                toString.Name = "ToString";
                info.ToString = toString;
            }

            if (info.Compare is null)
            {
                info.Compare = FindMethodDefR(td, "__compare");
            }
            if (info.Cast is null)
            {
                info.Cast = FindMethodDefR(td, "__cast");
                Debug.Assert(info.Cast != null || td.FullName != "dc.hl.types.ArrayObj");
            }

        }
    }
}
