using dc;
using dc.level;
using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using ModCore.Utilities;

namespace TestRunner
{
    public partial class EnumEqualityTest
    {
        [Fact]
        public void GameCode_GpCanBeUsedInStream_ComparesEnumsByValue()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            Assert.False(((HashlinkFunction)HashlinkMarshal.Module.GetFunctionByFIndex(587)).IsDotnetCompiled);

            Assert.False(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.RandomEquipment()));

            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.ForcedDarkness()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.DeathBombs()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.ExplodingDoors()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.BloodThirst()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.FullPoison()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.ChickenLightning()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.ExtraFlyingBois()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.InvisibleMobs()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.BulletHell()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.SpikedMushrooms()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInStream(new GameplayMod.SuperJumps()));
        }
    }
}
