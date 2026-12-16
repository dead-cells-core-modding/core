using BenchmarkDotNet.Attributes;
using dc.libs.heaps.slib;
using dc.ui.hud;
using Hashlink.Marshaling;
using Hashlink.Reflection.Types;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using HaxeProxy.Runtime.Internals.Cache;

namespace DCCMBenchmark
{
    /// <summary>
    /// Isolates the calls made by a generated GameProxy field accessor after the
    /// field information cache has been populated. The getter path calls
    /// <see cref="HashlinkMarshal.ReadData"/> and then
    /// <see cref="HaxeProxyHelper.GetProxy{T}"/>; the setter path calls
    /// <see cref="HashlinkMarshal.WriteData"/>.
    /// </summary>
    [MemoryDiagnoser]
    public unsafe class HaxeProxyFieldAccessCallBenchmarks
    {
        private LifeBar target = null!;
        private HSpriteBatch sprite = null!;
        private ObjFieldInfoCache fieldInfo;
        private HashlinkType fieldType = null!;
        private void* fieldValuePtr;
        private object? readValue;

        [GlobalSetup]
        public void Setup()
        {
            GameBootstrap.EnsureInitialized();

            target = new LifeBar();
            sprite = new HSpriteBatch();
            target.sb = sprite;

            // Populate the field information cache so the measured calls only
            // cover the access path, not the one-time field lookup.
            object? valueCache = null;
            _ = HaxeProxyHelper.GetFieldById<HSpriteBatch>(target, "sb",
                ref fieldInfo, ref valueCache);
            fieldType = fieldInfo.field!;
            fieldValuePtr = (void*)(target.HashlinkPointer + fieldInfo.offset);

            // Same object the getter passes to GetProxy<T> after ReadData.
            readValue = HashlinkMarshal.ReadData(fieldValuePtr, fieldType);
        }

        // ---------------------------------------------------------------------
        // Getter path: HashlinkMarshal.ReadData -> HaxeProxyHelper.GetProxy<T>
        // ---------------------------------------------------------------------

        [Benchmark]
        public object? Getter_Call_ReadData()
        {
            return HashlinkMarshal.ReadData(fieldValuePtr, fieldType);
        }

        [Benchmark]
        public object? Getter_Call_GetProxy()
        {
            return HaxeProxyHelper.GetProxy<HSpriteBatch>(readValue);
        }

        // ---------------------------------------------------------------------
        // Setter path: HashlinkMarshal.WriteData
        // ---------------------------------------------------------------------

        [Benchmark]
        public void Setter_Call_WriteData()
        {
            HashlinkMarshal.WriteData(fieldValuePtr, sprite, fieldType);
        }
    }
}
