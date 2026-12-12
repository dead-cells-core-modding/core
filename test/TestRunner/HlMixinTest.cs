using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using TestMod;

namespace TestRunner
{
    /// <summary>
    /// Calls real HashLink functions through their native entries and verifies the
    /// resulting behavior. Behavior tests use dedicated generated functions where
    /// possible; real game functions are used for overwrite and structural checks.
    /// </summary>
    public class HlMixinTest
    {
        [Fact]
        public void OverwriteAndEntryInjections_BehaveCorrectly()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var function = (HashlinkFunction)HashlinkMarshal.Module
                .GetFunctionByFIndex(TestModMain.ModifiedFunctionIndex);
            Assert.False(function.IsDotnetCompiled);

            var del = function.CreateDelegate<Func<int>>();

            TestModMain.ResetRuntimeCounters();
            var result = del();

            Assert.Equal(TestModMain.ExpectedReturnValue, result);
            Assert.Equal(1, TestModMain.InjectCount);
            Assert.Equal(1, TestModMain.CallInjectCount);
            Assert.Equal(1, TestModMain.AfterCallCount);
            Assert.Equal(1, TestModMain.TailCount);
            Assert.Equal(TestModMain.LocalMagic, TestModMain.CapturedLocal);
        }

        [Fact]
        public void GeneratedFunction_HeadAndReturnBehavior()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var function = (HashlinkFunction)HashlinkMarshal.Module
                .GetFunctionByFIndex(TestModMain.ControlledAddFunctionIndex);
            Assert.False(function.IsDotnetCompiled);

            var del = function.CreateDelegate<Func<int, int>>();

            TestModMain.ResetControlledCounters();
            // Body returns x + 1; the return injector adds the captured local (x) and 100.
            Assert.Equal(111, del(5));
            Assert.Equal(1, TestModMain.ControlledHeadCount);
            Assert.Equal(5, TestModMain.ControlledArg);
        }

        [Fact]
        public void GeneratedFunction_OverwriteBehavior()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var function = (HashlinkFunction)HashlinkMarshal.Module
                .GetFunctionByFIndex(TestModMain.ControlledOverwriteFunctionIndex);
            Assert.False(function.IsDotnetCompiled);

            var del = function.CreateDelegate<Func<int, int>>();

            TestModMain.ResetControlledCounters();
            Assert.Equal(21, del(7));
            Assert.Equal(7, TestModMain.ControlledOverwriteArg);
        }

        [Fact]
        public void GeneratedFunction_DoubleReturnRewrite()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var function = (HashlinkFunction)HashlinkMarshal.Module
                .GetFunctionByFIndex(TestModMain.ControlledDoubleFunctionIndex);
            Assert.False(function.IsDotnetCompiled);

            var del = function.CreateDelegate<Func<double>>();

            // Body returns 0.5; the return injector adds 1.5.
            Assert.Equal(2.0, del(), 6);
        }

        [Fact]
        public void RealFunction_FieldAndCallInjections_ArePlaced()
        {
            Assert.True(TestModMain.FieldInjectionPlaced,
                "BeforeField/AfterField did not insert calls around the first field read.");
            Assert.True(TestModMain.CallInjectionPlaced,
                "BeforeCall/AfterCall did not insert calls around the first call.");
        }

        [Fact]
        public void RealFunction_NewInjections_ArePlaced()
        {
            Assert.True(TestModMain.NewInjectionPlaced,
                "BeforeNew/AfterNew did not insert calls around the New instruction.");
        }

        [Fact]
        public void Patchers_AreAppliedToNativeBody()
        {
            Assert.True(TestModMain.PatchedNopCount >= 2);
            Assert.True(TestModMain.HasSafeCast);
            Assert.True(TestModMain.EndsWithRet);
        }
    }
}
