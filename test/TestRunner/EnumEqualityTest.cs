using dc;
using dc.hxsl;
using dc.level;
using dc.tool;
using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using ModCore.Utilities;

namespace TestRunner
{
    public class EnumEqualityTest
    {
        [Fact]
        public void GameCode_GpCanBeUsedInCustom_ComparesEnumsByValue()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            Assert.False(((HashlinkFunction)HashlinkMarshal.Module.GetFunctionByFIndex(586)).IsDotnetCompiled);

            Assert.False(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.ChickenLightning()));

            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.ForcedDarkness()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.DeathBombs()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.ExplodingDoors()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.BloodThirst()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.FullPoison()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.ExtraFlyingBois()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.InvisibleMobs()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.BulletHell()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.SpikedMushrooms()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.SuperJumps()));
            Assert.True(_CustomGameData.s_gpCanBeUsedInCustom(new GameplayMod.RandomEquipment()));
        }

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

        [Fact]
        public unsafe void NativeEnumCompare_CollisionModeNone_FreshVsCanonical()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var fresh = new CollisionMode.None();
            var canonical = (CollisionMode)dc._Type.s_createEnum(
                CollisionMode.Class, "None".AsHaxeString(), null);

            Assert.NotNull(canonical);
            Assert.NotEqual(fresh.HashlinkPointer, canonical.HashlinkPointer);
            Assert.True(fresh == canonical);
            Assert.Equal(0, HashlinkNative.hl_dyn_compare(
                (HL_vdynamic*)fresh.HashlinkPointer,
                (HL_vdynamic*)canonical.HashlinkPointer));
        }

        [Fact]
        public void ParameterizedEnum_Equals_ComparesConstructorParameters()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var a = new VarQualifier.Range(0.5, 1.0);
            var b = new VarQualifier.Range(0.5, 1.0);
            var c = new VarQualifier.Range(0.5, 2.0);

            Assert.True(a == b);
            Assert.True(a.Equals(b));
            Assert.False(a == c);
            Assert.Equal(a.GetHashCode(), b.GetHashCode());
        }

        [Fact]
        public void ParameterizedEnum_Equals_DistinguishesConstructorAndParams()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var perk = new InventItemKind.Perk("Sword".AsHaxeString());
            var samePerk = new InventItemKind.Perk("Sword".AsHaxeString());
            var otherPerk = new InventItemKind.Perk("Shield".AsHaxeString());
            var weapon = new InventItemKind.Weapon("Sword".AsHaxeString());

            Assert.True(perk == samePerk);
            Assert.False(perk == otherPerk);
            Assert.False(perk == weapon);
        }
    }
}

