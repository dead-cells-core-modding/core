using Mono.Cecil;
using System.Collections.Concurrent;

#nullable disable

namespace HashlinkNET.Compiler.Data
{
    internal class RuntimeImports
    {
        public TypeSystem typeSystem;
        public AssemblyNameReference runtimeName;

        // Per-type cache of compiler-generated fields (field info / func info),
        // so repeated field emissions do not linearly scan TypeDefinition.Fields.
        public readonly ConcurrentDictionary<TypeDefinition, ConcurrentDictionary<string, FieldDefinition>> fieldCache
            = new(ReferenceEqualityComparer.Instance);

        public TypeReference objBaseType;
        public TypeReference nativeArray;
        public TypeReference refType;
        public TypeReference enumType;
        public TypeReference arrowFuncCtxType;
        public TypeReference virtualType;
        public TypeReference dynType;
        public TypeReference bytesType;
        public TypeReference objectType;

        public TypeReference delegateInfoType;
        public FieldReference delegateInfoSelfField;
        public FieldReference delegateInfoTargetField;

        public TypeReference functionInfoCache;
        public TypeReference objFieldInfoCache;

        public MethodReference attrTypeBindingCtor;
        public MethodReference attrFIndexCtor;
        public MethodReference attrTIndexCtor;
        public MethodReference attrDynamic;
        public MethodReference attrDynamic2;
        public MethodReference attrObsolete;
        public MethodReference attrIgnoreAccessCheck;
        public MethodReference attrAlt;
        public MethodReference attrShouldUseNative;
        public MethodReference attrPseudocode;
        public MethodReference jsonIgnoreCtor;

        public MethodReference delegateDynInvokeMethod;
        public MethodReference objectGetTypeMethod;
        public MethodReference typeGetFromHandleMethod;
        public MethodReference objBaseCtorMethod;

        public MethodReference hCreateInstance;
        public MethodReference hGetFieldById;
        public MethodReference hGetValueFieldById;
        public MethodReference hSetFieldById;
        public MethodReference hSetValueFieldById;
        public MethodReference hGetGlobal;
        public MethodReference hGetProxy;
        public MethodReference hGetCallInfoById;
        public MethodReference hCreateEnumInstance;
        public MethodReference hToVirtual;
        public MethodReference hToObject;

        public MethodReference hAddHook;
        public MethodReference hRemoveHook;

        public TypeReference stringType;

        public TypeReference IAsyncResultType;
        public TypeReference AsyncCallbackType;

        public TypeReference nullType;
        public TypeReference valueTypeType;
        public TypeReference delegateType;
        public TypeReference delegateBaseType;
        public TypeReference enumBaseType;
        public TypeReference typeType;


        public TypeReference[] funcTypes;
        public TypeReference[] actionTypes;

        public MethodReference phDynGetMethod;
        public MethodReference phDynSetMethod;
        public MethodReference phSetGlobal;
        public TypeReference objectBaseType;
        public MethodReference hGetEnumIndex;
        public MethodReference hEnumEquality;
        public MethodReference hEnumInequality;
        public MethodReference objectEquals;
        public MethodReference hGetTypeIndexFromType;
        public MethodReference attrInitialValue;
        public MethodReference hGetNativeCall;
        public MethodReference hGetRef;
        public MethodReference hGetRawGlobal;

        public MethodReference phWrapException;
        public MethodReference phUnwrapException;
        public MethodReference phGetTypePointer;
        public MethodReference phGetVoidTypePointer;
        public MethodReference phCreateEmptyInstance;
        public MethodReference phGetRuntimeTypePointer;
        public MethodReference phGetTypeId;
        public MethodReference phUnref;
        public MethodReference phMakeRef;
        public MethodReference phMakeNullable;
        public MethodReference phNullNullable;
        public MethodReference phGetNullableValue;
        public MethodReference phAsHaxeString;
        public MethodReference phAsHaxeStringPtr;
        public MethodReference phCast;
        public MethodReference phCastSafe;
        public MethodReference phCompare;

        public MethodReference arrayGetItem;
        public MethodReference arraySetItem;
        public MethodReference arrayGetCount;

        public MethodReference refFrom;
        public MethodReference refValueGetter;
        public MethodReference refValueSetter;
        public MethodReference refReferenceGetter;

        public MethodReference unsafeRead;
        public MethodReference unsafeWrite;
        public MethodReference unsafeAsRef;
        public MethodReference unsafeIsNullRef;
        public MethodReference unsafeAreSame;
    }
}

