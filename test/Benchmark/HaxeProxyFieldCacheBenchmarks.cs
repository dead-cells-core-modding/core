using BenchmarkDotNet.Attributes;
using System.Runtime.CompilerServices;
using dc.libs.heaps.slib;
using dc.ui.hud;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using HaxeProxy.Runtime.Internals.Cache;

namespace DCCMBenchmark
{
    /// <summary>
    /// Compares generated HaxeProxy field access with and without the per-instance
    /// value cache. The helper methods mirror the arguments a GameProxy getter or
    /// setter emits: a normal accessor passes <c>ref cachedFieldValue_&lt;name&gt;</c>,
    /// while the no-cache variants pass a null reference.
    /// </summary>
    [MemoryDiagnoser]
    public class HaxeProxyFieldCacheBenchmarks
    {
        private LifeBar target = null!;
        private HSpriteBatch sprite = null!;
        private ObjFieldInfoCache fieldInfo;
        private object? valueCache;

        [GlobalSetup]
        public void Setup()
        {
            GameBootstrap.EnsureInitialized();

            target = new LifeBar();
            sprite = new HSpriteBatch();
            target.sb = sprite;

            // Populate the field info and value cache so the helper benchmarks
            // measure the access path instead of the one-time field lookup.
            _ = HaxeProxyHelper.GetFieldById<HSpriteBatch>(target, "sb",
                ref fieldInfo, ref valueCache);
        }

        // ---------------------------------------------------------------------
        // Getter
        // ---------------------------------------------------------------------

        [Benchmark(Baseline = true)]
        public object? Proxy_GetField()
        {
            return target.sb;
        }

        [Benchmark]
        public object? Helper_GetField_WithValueCache()
        {
            return HaxeProxyHelper.GetFieldById<HSpriteBatch>(target, "sb",
                ref fieldInfo, ref valueCache);
        }

        [Benchmark]
        public object? Helper_GetField_NoValueCache()
        {
            return HaxeProxyHelper.GetFieldById<HSpriteBatch>(target, "sb",
                ref fieldInfo, ref Unsafe.NullRef<object?>());
        }

        // ---------------------------------------------------------------------
        // Setter
        // ---------------------------------------------------------------------

        [Benchmark]
        public void Proxy_SetField()
        {
            target.sb = sprite;
        }

        [Benchmark]
        public void Helper_SetField_WithValueCache()
        {
            HaxeProxyHelper.SetFieldById(target, sprite, "sb",
                ref fieldInfo, ref valueCache);
        }

        [Benchmark]
        public void Helper_SetField_NoValueCache()
        {
            HaxeProxyHelper.SetFieldById(target, sprite, "sb",
                ref fieldInfo, ref Unsafe.NullRef<object?>());
        }
    }
}
