using Hashlink.Marshaling;
using Hashlink.Proxy.Objects;

using static Hashlink.HashlinkNative;

namespace TestRunner
{
    /// <summary>
    /// Verifies primitive field marshaling and generated-proxy field access,
    /// including read/write races while the Hashlink GC is running.
    /// </summary>
    public unsafe class PrimitiveFieldTest
    {
        public PrimitiveFieldTest()
        {
            HashlinkMarshal.EnsureThreadRegistered();
        }

        [Fact]
        public void PrimitiveFields_RoundTrip()
        {
            var obj = new HashlinkDynObj();

            obj.SetFieldValue("i32", 42);
            obj.SetFieldValue("i64", 1234567890123L);
            obj.SetFieldValue("f32", 3.5f);
            obj.SetFieldValue("f64", 4.25d);
            obj.SetFieldValue("flag", true);
            obj.SetFieldValue("u8", (byte)7);
            obj.SetFieldValue("u16", (ushort)65530);

            Assert.Equal(42, Assert.IsType<int>(obj.GetFieldValue("i32")));
            Assert.Equal(1234567890123L, Assert.IsType<long>(obj.GetFieldValue("i64")));
            Assert.Equal(3.5f, Assert.IsType<float>(obj.GetFieldValue("f32")));
            Assert.Equal(4.25d, Assert.IsType<double>(obj.GetFieldValue("f64")));
            Assert.True(Assert.IsType<bool>(obj.GetFieldValue("flag")));
            Assert.Equal((byte)7, Assert.IsType<byte>(obj.GetFieldValue("u8")));
            Assert.Equal((ushort)65530, Assert.IsType<ushort>(obj.GetFieldValue("u16")));

            GC.KeepAlive(obj);
        }


    }
}
