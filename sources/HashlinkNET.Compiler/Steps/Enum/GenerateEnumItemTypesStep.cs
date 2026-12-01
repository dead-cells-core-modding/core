using HashlinkNET.Bytecode;
using HashlinkNET.Compiler.Data;
using HashlinkNET.Compiler.Utils;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HashlinkNET.Compiler.Steps.Enum
{
    internal class GenerateEnumItemTypesStep : GenerateTypeCompileStep
    {
        public override void Execute( IDataContainer container, HlCode code, GlobalData gdata,
            RuntimeImports rdata, HlType type )
        {
            var te = ((HlTypeWithEnum)type).Enum;
            var ei = container.GetData<EnumClassData>(type);
            var isCtx = ei is ArrowFuncContextData;
            var enumType = ei.TypeDef;

            var itemTypes = ei.ItemTypes = new TypeDefinition[te.Constructs.Length];
            var itemCtors = ei.ItemCtors = new MethodReference[te.Constructs.Length];
            var itemParamProperties = ei.ItemParamProperties =
                new PropertyDefinition[te.Constructs.Length][];

            if (isCtx && te.Constructs.Length != 1)
            {
                throw new NotSupportedException($"Arrow function context enum type '{enumType.Name}' must have exactly one construct, but has {te.Constructs.Length}.");
            }
            for (int i = 0; i < te.Constructs.Length; i++)
            {
                var ec = te.Constructs[i];
                TypeDefinition td;
                if (isCtx)
                {
                    td = enumType;
                }
                else
                {
                    td = new TypeDefinition("", ec.GetEnumItemName(), TypeAttributes.Class, enumType)
                    {
                        Methods =
                    {
                        new("get_Index", MethodAttributes.HideBySig | MethodAttributes.SpecialName |
                            MethodAttributes.Public | MethodAttributes.Virtual, ei.IndexType)
                        {
                            Body =
                            {
                                Instructions =
                                {
                                    Instruction.Create(OpCodes.Ldc_I4, i),
                                    Instruction.Create(OpCodes.Ret)
                                }
                            }
                        }
                    }
                    };
                    td.Properties.Add(new("Index", PropertyAttributes.None, ei.IndexType)
                    {
                        GetMethod = td.Methods[0]
                    });
                    addedTypes.Add(new(td,
                        AddTypeKind.AddToTypesList,
                        HaxeProxy.Runtime.Internals.HaxeProxyBindingAttribute.GetSubTypeId(type.TypeIndex, i))
                        );
                    enumType.NestedTypes.Add(td);
                    td.IsNestedPublic = true;
                }

                itemTypes[i] = td;
                itemParamProperties[i] = [];

                const MethodAttributes ctorAttrs =
                    MethodAttributes.SpecialName | MethodAttributes.RTSpecialName | MethodAttributes.Public;

                void EmitAllocation( MethodDefinition ctor )
                {
                    var ilp = ctor.Body.GetILProcessor();
                    ilp.Emit(OpCodes.Ldarg_0);
                    ilp.Emit(OpCodes.Ldc_I4, type.TypeIndex);
                    ilp.Emit(OpCodes.Ldc_I4, i);
                    ilp.Emit(OpCodes.Call, rdata.hCreateEnumInstance);
                    ilp.Emit(OpCodes.Call, rdata.objBaseCtorMethod);
                }

                // Parameterless constructor used by the EnumAlloc opcode
                // (allocation only; fields are filled by SetEnumField).
                var allocCtor = new MethodDefinition(".ctor", ctorAttrs,
                    gdata.Module.TypeSystem.Void)
                {
                    HasThis = true
                };
                td.Methods.Add(allocCtor);
                EmitAllocation(allocCtor);
                allocCtor.Body.GetILProcessor().Emit(OpCodes.Ret);
                itemCtors[i] = allocCtor;
                container.AddData(td, new CtorData(allocCtor));

                if (ec.Params.Length > 0)
                {
                    // Constructor with the enum construct parameters, emitted
                    // as a natural C# 'new EnumItem(args)' call site.
                    var ctor = new MethodDefinition(".ctor", ctorAttrs,
                        gdata.Module.TypeSystem.Void)
                    {
                        HasThis = true
                    };
                    td.Methods.Add(ctor);
                    EmitAllocation(ctor);
                    var ilp = ctor.Body.GetILProcessor();
                    var paramProperties = new PropertyDefinition[ec.Params.Length];
                    itemParamProperties[i] = paramProperties;

                    for (int j = 0; j < ec.Params.Length; j++)
                    {
                        var pd = new PropertyDefinition("Param" + j, PropertyAttributes.None,
                            container.GetTypeRef(ec.Params[j].Value));
                        pd.CheckDynamic(rdata, pd.PropertyType);
                        GeneralUtils.EmitFieldGetterSetter(
                            td, pd, container, (j | i << 16).ToString());
                        td.Properties.Add(pd);
                        paramProperties[j] = pd;

                        var mp = new ParameterDefinition("p" + j, ParameterAttributes.None, pd.PropertyType);

                        ctor.Parameters.Add(mp);
                        ilp.Emit(OpCodes.Ldarg_0);
                        ilp.Emit(OpCodes.Ldarg, mp);
                        ilp.Emit(OpCodes.Callvirt, pd.SetMethod);
                    }
                    ilp.Emit(OpCodes.Ret);
                    itemCtors[i] = ctor;
                }
            }

        }

        public override bool Filter( HlType type )
        {
            return type is HlTypeWithEnum;
        }


    }
}
