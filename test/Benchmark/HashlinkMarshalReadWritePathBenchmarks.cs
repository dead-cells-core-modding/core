using BenchmarkDotNet.Attributes;
using dc.libs.heaps.slib;
using dc.ui.hud;
using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Proxy;
using Hashlink.Reflection.Types;
using System.Reflection;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using HaxeProxy.Runtime.Internals.Cache;

namespace DCCMBenchmark
{
    /// <summary>
    /// Breaks down the <see cref="HashlinkMarshal.ReadData"/> and
    /// <see cref="HashlinkMarshal.WriteData"/> paths for a reference-typed
    /// Haxe object field. The marshaling stages are measured directly so the
    /// wrapper, marshaler and conversion costs can be compared separately.
    /// </summary>
    [MemoryDiagnoser]
    public unsafe class HashlinkMarshalReadWritePathBenchmarks
    {
        private LifeBar target = null!;
        private HSpriteBatch sprite = null!;
        private DefaultHashlinkMarshaler marshaler = null!;
        private ObjFieldInfoCache fieldInfo;
        private HashlinkType fieldType = null!;
        private void* fieldValuePtr;
        private void* objectPtr;
        private ReaderWriterLockSlim gcLock = null!;

        [GlobalSetup]
        public void Setup()
        {
            GameBootstrap.EnsureInitialized();

            target = new LifeBar();
            sprite = new HSpriteBatch();
            target.sb = sprite;

            // Populate the field information cache so the benchmark measures
            // the field access, not the one-time field lookup.
            object? valueCache = null;
            _ = HaxeProxyHelper.GetFieldById<HSpriteBatch>(target, "sb",
                ref fieldInfo, ref valueCache);
            fieldType = fieldInfo.field!;
            fieldValuePtr = (void*)(target.HashlinkPointer + fieldInfo.offset);
            objectPtr = *(void**)fieldValuePtr;
            marshaler = (DefaultHashlinkMarshaler)HashlinkMarshal.DefaultMarshaler;

            // Use the actual lock instance held by HashlinkObjManager so the
            // benchmark measures the lock used by GetHandle.
            var managerType = typeof(HashlinkMarshal).Assembly.GetType(
                "Hashlink.Marshaling.ObjHandle.HashlinkObjManager", throwOnError: true)!;
            var gcLockField = managerType.GetField("gcLock",
                BindingFlags.NonPublic | BindingFlags.Static) ??
                throw new MissingFieldException(managerType.FullName, "gcLock");
            gcLock = (ReaderWriterLockSlim)gcLockField.GetValue(null)!;
        }

        // ---------------------------------------------------------------------
        // ReadData: HashlinkMarshal -> DefaultHashlinkMarshaler -> ConvertHashlinkObject
        // ---------------------------------------------------------------------

        [Benchmark]
        public object? Read_Path_ReadData()
        {
            return HashlinkMarshal.ReadData(fieldValuePtr, fieldType);
        }

        [Benchmark]
        public object? Read_Path_TryReadData()
        {
            return marshaler.TryReadData(fieldValuePtr, fieldType);
        }

        [Benchmark]
        public object? Read_Path_ConvertHashlinkObject()
        {
            return HashlinkMarshal.ConvertHashlinkObject(objectPtr);
        }

        // ---------------------------------------------------------------------
        // WriteData: HashlinkMarshal -> DefaultHashlinkMarshaler -> MarkUsed
        // ---------------------------------------------------------------------

        [Benchmark]
        public void Write_Path_WriteData()
        {
            HashlinkMarshal.WriteData(fieldValuePtr, sprite, fieldType);
        }

        [Benchmark]
        public bool Write_Path_TryWriteData()
        {
            return marshaler.TryWriteData(fieldValuePtr, sprite, fieldType);
        }

        [Benchmark]
        public void Write_Path_MarkUsed()
        {
            HashlinkMarshal.MarkUsed(sprite);
        }

        // ---------------------------------------------------------------------
        // Shared: both paths register the thread before touching the VM
        // ---------------------------------------------------------------------

        [Benchmark]
        public bool Shared_Path_EnsureThreadRegistered()
        {
            return HashlinkMarshal.EnsureThreadRegistered();
        }

        [Benchmark]
        public int Shared_Path_GetMemSize()
        {
            return HashlinkObjPtr.Get(objectPtr).GetMemSize();
        }

        [Benchmark]
        public int Shared_Path_hl_gc_get_memsize()
        {
            return HashlinkNative.hl_gc_get_memsize(objectPtr);
        }

        [Benchmark]
        public void Shared_Path_ReaderWriterLockSlim_EnterExitRead()
        {
            gcLock.EnterReadLock();
            gcLock.ExitReadLock();
        }
    }
}
