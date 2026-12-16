using System.Runtime.CompilerServices;
using dc.libs.heaps.slib;
using dc.ui.hud;
using Hashlink.Marshaling;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using HaxeProxy.Runtime.Internals.Cache;

namespace TestRunner
{
    /// <summary>
    /// Simulates a GameProxy-generated field accessor that does not use a
    /// per-instance value cache. A generated getter/setter normally passes
    /// <c>ref cachedFieldValue_&lt;name&gt;</c> to <see cref="HaxeProxyHelper"/>.
    /// These tests pass a null reference instead and verify that reference-typed
    /// fields on a regular Haxe object type are still read and written correctly.
    /// </summary>
    public class HaxeProxyNoValueCacheTest
    {
        // =========================================================================
        // GameProxy-like accessors without a value cache
        // =========================================================================

        private static T? GetFieldWithoutValueCache<T>( HaxeProxyBase self,
            string name, ref ObjFieldInfoCache cache )
            where T : class
        {
            return (T?)HaxeProxyHelper.GetFieldById<T>(self, name, ref cache,
                ref Unsafe.NullRef<object?>());
        }

        private static void SetFieldWithoutValueCache( HaxeProxyBase self,
            object? value, string name, ref ObjFieldInfoCache cache )
        {
            HaxeProxyHelper.SetFieldById(self, value, name, ref cache,
                ref Unsafe.NullRef<object?>());
        }

        private static LifeBar CreateLifeBar()
        {
            HashlinkMarshal.EnsureThreadRegistered();
            return new LifeBar();
        }

        private static HSpriteBatch CreateSpriteBatch()
        {
            HashlinkMarshal.EnsureThreadRegistered();
            return new HSpriteBatch();
        }

        // =========================================================================
        // Read: reading a reference field without a value cache
        // =========================================================================

        [Fact]
        public void Read_ObjectField_NoValueCache_Unset()
        {
            var obj = CreateLifeBar();
            var cache = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj, null, "sb", ref cache);

            Assert.Null(GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache));
        }

        [Fact]
        public void Read_ObjectField_NoValueCache_RepeatedRead()
        {
            var obj = CreateLifeBar();
            var sb = CreateSpriteBatch();
            var cache = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj, sb, "sb", ref cache);

            for (var i = 0; i < 32; i++)
            {
                var value = GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache);
                Assert.NotNull(value);
                Assert.Equal(sb.HashlinkPointer, value.HashlinkPointer);
            }
        }

        // =========================================================================
        // Write + Read: writing a reference field without a value cache
        // =========================================================================

        [Fact]
        public void WriteRead_ObjectField_NoValueCache_NonNull()
        {
            var obj = CreateLifeBar();
            var sb = CreateSpriteBatch();
            var cache = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj, sb, "sb", ref cache);

            var value = GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache);
            Assert.NotNull(value);
            Assert.Equal(sb.HashlinkPointer, value.HashlinkPointer);
        }

        [Fact]
        public void WriteRead_ObjectField_NoValueCache_ClearToNull()
        {
            var obj = CreateLifeBar();
            var sb = CreateSpriteBatch();
            var cache = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj, sb, "sb", ref cache);
            SetFieldWithoutValueCache(obj, null, "sb", ref cache);

            Assert.Null(GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache));
        }

        [Fact]
        public void WriteRead_ObjectField_NoValueCache_Overwrite()
        {
            var obj = CreateLifeBar();
            var sb1 = CreateSpriteBatch();
            var sb2 = CreateSpriteBatch();
            var cache = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj, sb1, "sb", ref cache);
            var read1 = GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache);
            Assert.NotNull(read1);
            Assert.Equal(sb1.HashlinkPointer, read1.HashlinkPointer);

            SetFieldWithoutValueCache(obj, sb2, "sb", ref cache);
            var read2 = GetFieldWithoutValueCache<HSpriteBatch>(obj, "sb", ref cache);
            Assert.NotNull(read2);
            Assert.Equal(sb2.HashlinkPointer, read2.HashlinkPointer);
        }

        [Fact]
        public void WriteRead_ObjectField_NoValueCache_TwoInstances()
        {
            var obj1 = CreateLifeBar();
            var obj2 = CreateLifeBar();
            var sb1 = CreateSpriteBatch();
            var sb2 = CreateSpriteBatch();
            var cache1 = new ObjFieldInfoCache();
            var cache2 = new ObjFieldInfoCache();

            SetFieldWithoutValueCache(obj1, sb1, "sb", ref cache1);
            SetFieldWithoutValueCache(obj2, sb2, "sb", ref cache2);

            var read1 = GetFieldWithoutValueCache<HSpriteBatch>(obj1, "sb", ref cache1);
            Assert.NotNull(read1);
            Assert.Equal(sb1.HashlinkPointer, read1.HashlinkPointer);

            var read2 = GetFieldWithoutValueCache<HSpriteBatch>(obj2, "sb", ref cache2);
            Assert.NotNull(read2);
            Assert.Equal(sb2.HashlinkPointer, read2.HashlinkPointer);
        }
    }
}
