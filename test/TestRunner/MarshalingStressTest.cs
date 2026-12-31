using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Proxy;
using Hashlink.Proxy.Objects;

namespace TestRunner
{
    public unsafe class MarshalingStressTest
    {
        [Fact]
        public void DynamicPool_SmallInt_SurvivesHashlinkGc()
        {
            var pooled = HashlinkMarshal.GetDyn(42);
            Assert.NotEqual(0, pooled);

            HashlinkNative.hl_gc_major();

            var actual = HashlinkMarshal.ConvertHashlinkObject(HashlinkObjPtr.Get(pooled));
            Assert.Equal(42, actual);
        }
    }
}
