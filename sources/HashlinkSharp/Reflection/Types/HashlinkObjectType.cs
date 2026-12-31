using Hashlink.Marshaling;
using Hashlink.Proxy;
using Hashlink.Proxy.Objects;
using Hashlink.Reflection.Members.Object;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Hashlink.Reflection.Types
{
    public unsafe class HashlinkObjectType( HashlinkModule module, HL_type* type ) :
        HashlinkSpecialType<HL_type_obj>(module, type)
    {
        private HashlinkObjectType? cachedSuper;
        private int? cachedFieldsCount;
        private string? cachedName;
        private HashlinkObjectField[]? cachedFields;
        private HashlinkObjectProto[]? cachedProtos;
        private HashlinkObjectBinding[]? cachedBindings;
        private HashlinkObject? cachedGlobalValue;

        private readonly ConcurrentDictionary<string, HashlinkObjectField?> cachedFieldLookup = [];
        private readonly ConcurrentDictionary<string, HashlinkObjectProto?> cachedProtoLookup = [];
        public HashlinkObjectType? Super => TypeData->super != null ?
            cachedSuper ??= GetMemberFrom<HashlinkObjectType>(TypeData->super) :
            null;
        public override string Name => cachedName ??= new(TypeData->name);
        public override HashlinkObj CreateInstance()
        {
            return new HashlinkObject(this);
        }

        public HashlinkObjectProto[] Protos {
            get {
                var protos = cachedProtos;
                if (protos == null)
                {
                    protos = new HashlinkObjectProto[TypeData->nproto];
                    for (int i = 0; i < TypeData->nproto; i++)
                    {
                        protos[i] = GetMemberFrom<HashlinkObjectProto>(TypeData->proto + i);
                        protos[i].DeclaringType = this;
                    }

                    protos = Interlocked.CompareExchange(ref cachedProtos, protos, null) ?? protos;
                }
                return protos;
            }
        }
        public HashlinkObjectBinding[] Bindings {
            get {
                var bindings = cachedBindings;
                if (bindings == null)
                {
                    bindings = new HashlinkObjectBinding[TypeData->nbindings];
                    for (int i = 0; i < TypeData->nbindings; i++)
                    {
                        bindings[i] = new(Module, TypeData->bindings + i * 2, this)
                        {
                            DeclaringType = this
                        };
                    }

                    bindings = Interlocked.CompareExchange(ref cachedBindings, bindings, null) ?? bindings;
                }
                return bindings;
            }
        }
        public int TotalFieldsCount => cachedFieldsCount ??= (Super?.TotalFieldsCount ?? 0) + TypeData->nfields;
        public HashlinkObjectField[] Fields {
            get {
                var fields = cachedFields;
                if (fields == null)
                {
                    fields = new HashlinkObjectField[TypeData->nfields];
                    for (int i = 0; i < TypeData->nfields; i++)
                    {
                        fields[i] = GetMemberFrom<HashlinkObjectField>(TypeData->fields + i);
                        fields[i].Index = (Super?.TotalFieldsCount ?? 0) + i;
                        fields[i].DeclaringType = this;
                    }

                    fields = Interlocked.CompareExchange(ref cachedFields, fields, null) ?? fields;
                }
                return fields;
            }
        }

        public HashlinkObject GlobalValue {
            get {
                if (TypeIndex >= 0)
                {
                    var t = (HashlinkObjectType)HashlinkMarshal.Module.Types[TypeIndex];
                    if (t != this)
                    {
                        return t.GlobalValue;
                    }
                }
                return (nint)TypeData->global_value != 0 ?
                    Utils.TryGetFromPointerWithCache((nint)(*TypeData->global_value), ref cachedGlobalValue) :
                    throw new InvalidOperationException($"Hashlink type '{Name}' has no global value.");
            }
            set {
                ArgumentNullException.ThrowIfNull(value);
                *TypeData->global_value = (void*)value.HashlinkPointer;
                cachedGlobalValue = value;
            }
        }

        public bool HasField( string name )
        {
            return TryFindField(name, out _);
        }
        public HashlinkObjectField? FindField( string name )
        {
            return TryFindField(name, out var field) ? field : null;
        }
        public bool TryFindField( string name, [NotNullWhen(true)] out HashlinkObjectField? field )
        {
            field = cachedFieldLookup.GetOrAdd(name, name =>
            {
                return Fields.FirstOrDefault(x => x.Name == name);
            });
            if (field == null && Super != null)
            {
                return Super.TryFindField(name, out field);
            }
            return field != null;
        }

        private HashlinkObjectField? FindFieldByIdImpl( ref int idx )
        {
            var result = Super?.FindFieldByIdImpl(ref idx);
            if (result != null)
            {
                return result;
            }
            if (idx < Fields.Length)
            {
                return Fields[idx];
            }
            else
            {
                idx -= Fields.Length;
                return null;
            }
        }
        public HashlinkObjectField FindFieldById( int idx )
        {
            return FindFieldByIdImpl(ref idx) ?? throw new ArgumentOutOfRangeException(nameof(idx));
        }

        public HashlinkObjectProto? FindProtoById( int idx )
        {
            if (idx < 0)
            {
                return null;
            }
            return Protos.FirstOrDefault(x => x.ProtoIndex == idx) ?? Super?.FindProtoById(idx);
        }

        public bool HasProto( string name )
        {
            return TryFindProto(name, out _);
        }
        public HashlinkObjectProto? FindProto( string name )
        {
            return TryFindProto(name, out var field) ? field : null;
        }
        public bool TryFindProto( string name, [NotNullWhen(true)] out HashlinkObjectProto? field )
        {
            field = cachedProtoLookup.GetOrAdd(name, name =>
            {
                return Protos.FirstOrDefault(x => x.Name == name);
            });
            if (field == null && Super != null)
            {
                return Super.TryFindProto(name, out field);
            }
            return field != null;
        }

    }
}
