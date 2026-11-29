using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The gender, class and level/stat requirement checks existed twice: in <c>CanEquipItem</c> and
    /// in <c>CanUseItem</c>. They had drifted — the equip copy was missing the archer case and the use
    /// copy had it — which is how an archer could wear class-restricted gear. This is the one copy.
    /// </summary>
    public class ItemRequirementRulesTests
    {
        private static ItemInfo Info(ItemType type = ItemType.Armour)
        {
            return new ItemInfo { Type = type, Weight = 10 };
        }

        private static ItemActionReason Check(ItemInfo info, MirClass mirClass = MirClass.Warrior, MirGender gender = MirGender.Male, int level = 30, Stats stats = null)
        {
            return ItemRequirementRules.CheckRequirements(info, gender, mirClass, level, stats ?? new Stats());
        }

        [Fact]
        public void MissingDefinition_IsItemNotFound()
        {
            Assert.Equal(ItemActionReason.ItemNotFound, Check(null));
        }

        [Fact]
        public void ItemForTheOtherGender_IsGenderRestricted()
        {
            var info = Info();
            info.RequiredGender = RequiredGender.Female;

            Assert.Equal(ItemActionReason.GenderRestricted, Check(info, gender: MirGender.Male));
            Assert.Equal(ItemActionReason.None, Check(info, gender: MirGender.Female));
        }

        [Fact]
        public void ItemForAnotherClass_IsClassRestricted()
        {
            var info = Info();
            info.RequiredClass = RequiredClass.Wizard;

            Assert.Equal(ItemActionReason.ClassRestricted, Check(info, mirClass: MirClass.Warrior));
            Assert.Equal(ItemActionReason.None, Check(info, mirClass: MirClass.Wizard));
        }

        /// <summary>
        /// The case that was missing from the equip copy. Archers are a playable class and
        /// <see cref="RequiredClass"/> has a flag for them, so they must be restricted like the rest.
        /// </summary>
        [Fact]
        public void ArcherIsRestrictedLikeEveryOtherClass()
        {
            var info = Info();
            info.RequiredClass = RequiredClass.Warrior;

            Assert.Equal(ItemActionReason.ClassRestricted, Check(info, mirClass: MirClass.Archer));
        }

        [Fact]
        public void LevelBelowTheRequirement_IsLevelTooLow()
        {
            var info = Info();
            info.RequiredType = RequiredType.Level;
            info.RequiredAmount = 40;

            Assert.Equal(ItemActionReason.LevelTooLow, Check(info, level: 39));
            Assert.Equal(ItemActionReason.None, Check(info, level: 40));
        }

        [Fact]
        public void LevelAboveAMaximumRequirement_IsLevelTooHigh()
        {
            var info = Info();
            info.RequiredType = RequiredType.MaxLevel;
            info.RequiredAmount = 20;

            Assert.Equal(ItemActionReason.LevelTooHigh, Check(info, level: 21));
            Assert.Equal(ItemActionReason.None, Check(info, level: 20));
        }

        [Fact]
        public void StatBelowTheRequirement_IsRequirementNotMet()
        {
            var info = Info();
            info.RequiredType = RequiredType.MinDC;
            info.RequiredAmount = 15;

            var stats = new Stats();
            stats[Stat.MinDC] = 14;

            Assert.Equal(ItemActionReason.RequirementNotMet, Check(info, stats: stats));
        }

        [Fact]
        public void StatMeetingTheRequirement_IsAllowed()
        {
            var info = Info();
            info.RequiredType = RequiredType.MinDC;
            info.RequiredAmount = 15;

            var stats = new Stats();
            stats[Stat.MinDC] = 15;

            Assert.Equal(ItemActionReason.None, Check(info, stats: stats));
        }

        [Fact]
        public void NoRequirement_HasNoReason()
        {
            Assert.Equal(ItemActionReason.None, Check(Info()));
        }
    }
}
