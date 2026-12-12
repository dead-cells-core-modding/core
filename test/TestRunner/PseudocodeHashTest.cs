using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using HaxeProxy.Runtime;
using TestMod;

namespace TestRunner
{
    /// <summary>
    /// Tests around the pseudocode opcode hash. <see cref="TestModMain"/> rewrites
    /// the opcodes of a fixed function during code loading through
    /// <c>IOnModifyingHlCode</c>, so the generated pseudocode body is stale.
    /// </summary>
    public class PseudocodeHashTest
    {
        [Fact]
        public void UseCSharpVersionCode_Throws_WhenOpcodesWereModified()
        {
            var method = TestModMain.ModifiedPseudocodeMethod;
            Assert.NotNull(method);

            var ex = Assert.Throws<InvalidOperationException>(
                () => HaxeProxyUtils.UseCSharpVersionCode(method!, false));

            Assert.Contains("modified", ex.Message);
        }

        [Fact]
        public void ModifiedFunction_ReturnsSpecialValue_FromNativeOpcodes()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var function = (HashlinkFunction)HashlinkMarshal.Module
                .GetFunctionByFIndex(TestModMain.ModifiedFunctionIndex);

            var del = function.CreateDelegate<Func<int>>();

            Assert.Equal(TestModMain.ModifiedSpecialValue + 1, del());
            Assert.True(TestModMain.InjectCount >= 1);
            Assert.True(TestModMain.CallInjectCount >= 1);
            Assert.True(TestModMain.LocalCaptured);
            Assert.True(TestModMain.CursorPatchApplied);
            Assert.True(TestModMain.RawPatchApplied);
        }
    }
}
