using System.Collections.Concurrent;
using System.Threading;
using dc.hl;
using dc.hxd.fs;
using Hashlink.Marshaling;
using Hashlink.Proxy;
using Hashlink.Proxy.Objects;
using Hashlink.Proxy.DynamicAccess;
using HaxeProxy.Runtime;

using static Hashlink.HashlinkNative;

namespace TestRunner
{
    /// <summary>
    /// Tests for managed classes that are exposed to Hashlink as custom Haxe
    /// types: instance fields, static fields, dynamic access and overrides.
    /// </summary>
    public unsafe class CustomHaxeTypeTest
    {
        private class CustomFileEntry : FileEntry
        {
            public int INSTANCE_INT = 123;
            public double INSTANCE_DOUBLE = 1.5;
            public CustomFileEntry? CHILD = null;

            public class StaticClass : Class
            {
                public int STATIC_INT = 7;
            }

            public new static StaticClass Class { get; } = new();

            public bool OverrideCalled;

            public override int getSign()
            {
                OverrideCalled = true;
                return 4242;
            }

            public override void load(HlAction onReady)
            {
                onReady();
            }
        }

        public CustomHaxeTypeTest()
        {
            HashlinkMarshal.EnsureThreadRegistered();
        }

        [Fact]
        public void CustomType_InstanceFields_ReadWriteThroughHashlink()
        {
            var instance = new CustomFileEntry();
            var hashlinkObject = (HashlinkObject)instance.HashlinkObj;

            Assert.True(hashlinkObject.HasField("INSTANCE_INT"));
            Assert.True(hashlinkObject.HasField("INSTANCE_DOUBLE"));
            Assert.False(hashlinkObject.HasField("MISSING_FIELD"));

            Assert.Equal(123, Assert.IsType<int>(hashlinkObject.GetFieldValue("INSTANCE_INT")));
            Assert.Equal(1.5, Assert.IsType<double>(hashlinkObject.GetFieldValue("INSTANCE_DOUBLE")));

            hashlinkObject.SetFieldValue("INSTANCE_INT", 321);
            hashlinkObject.SetFieldValue("INSTANCE_DOUBLE", 2.5);

            Assert.Equal(321, instance.INSTANCE_INT);
            Assert.Equal(2.5, instance.INSTANCE_DOUBLE);
            Assert.Equal(321, Assert.IsType<int>(hashlinkObject.GetFieldValue("INSTANCE_INT")));
            Assert.Equal(2.5, Assert.IsType<double>(hashlinkObject.GetFieldValue("INSTANCE_DOUBLE")));

            GC.KeepAlive(instance);
        }

        [Fact]
        public void CustomType_DynamicAccess_ReadWriteInstanceFields()
        {
            var instance = new CustomFileEntry();
            var dynamicObject = instance.HashlinkObj.AsDynamic();

            dynamicObject.INSTANCE_INT = 777;
            dynamicObject.INSTANCE_DOUBLE = 3.25;

            Assert.Equal(777, instance.INSTANCE_INT);
            Assert.Equal(3.25, instance.INSTANCE_DOUBLE);
            Assert.Equal(777, (int)dynamicObject.INSTANCE_INT);
            Assert.Equal(3.25, (double)dynamicObject.INSTANCE_DOUBLE);

            GC.KeepAlive(instance);
        }

        [Fact]
        public void CustomType_StaticFields_ReadWriteThroughClass()
        {
            dynamic classObject = HaxeProxyUtils
                .GetClass<Class>(typeof(CustomFileEntry))
                .HashlinkObj;

            Assert.Equal(7, (int)classObject.STATIC_INT);

            classObject.STATIC_INT = 99;

            Assert.Equal(99, CustomFileEntry.Class.STATIC_INT);
            Assert.Equal(99, (int)classObject.STATIC_INT);

            GC.KeepAlive(classObject);
        }

        [Fact]
        public void CustomType_OverrideMethod_IsUsedFromHashlink()
        {
            var instance = new CustomFileEntry();
            var hashlinkObject = (HashlinkObject)instance.HashlinkObj;

            var dynamicObject = hashlinkObject.AsDynamic();
            Assert.Equal(4242, (int)dynamicObject.getSign());
            Assert.True(instance.OverrideCalled);

            var closure = hashlinkObject.GetFieldValue("getSign") as Hashlink.Proxy.Clousre.HashlinkClosure;
            Assert.NotNull(closure);
            Assert.Equal(4242, (int)closure.DynamicInvoke()!);

            GC.KeepAlive(instance);
        }

        [Fact]
        public void CustomType_AsHaxe_ReturnsManagedInstance()
        {
            var instance = new CustomFileEntry();
            var proxy = instance.HashlinkObj.AsHaxe<CustomFileEntry>();

            Assert.Same(instance, proxy);
            Assert.Equal(instance.HashlinkPointer, proxy.HashlinkPointer);

            GC.KeepAlive(instance);
        }

    }
}
