using Server.MirObjects.Items;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// What an item requires before it can be worn lived inside <c>HumanObject.CanEquipItem</c>, a
    /// 160-line method that answered yes or no. The rules are a snapshot in, a reason out, so each
    /// one can be asserted on its own.
    /// </summary>
    public class ItemEquipRulesTests
    {
        private static ItemInfo Weapon() => new ItemInfo { Type = ItemType.Weapon, Weight = 10 };

        private static ItemInfo Info(ItemType type, byte weight = 10) => new ItemInfo { Type = type, Weight = weight };

        private static ItemWearer Wearer(
            MirClass mirClass = MirClass.Warrior,
            MirGender gender = MirGender.Male,
            int level = 30,
            int handWeight = 100,
            int wearWeight = 100,
            int currentHandWeight = 0,
            int currentWearWeight = 0,
            int replacedWeight = 0,
            bool ridingMount = false)
        {
            var stats = new Stats();
            stats[Stat.HandWeight] = handWeight;
            stats[Stat.WearWeight] = wearWeight;

            return new ItemWearer
            {
                Class = mirClass,
                Gender = gender,
                Level = level,
                Stats = stats,
                CurrentHandWeight = currentHandWeight,
                CurrentWearWeight = currentWearWeight,
                ReplacedWeight = replacedWeight,
                RidingMount = ridingMount,
            };
        }

        [Fact]
        public void WeaponIntoTheWeaponSlot_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(Weapon(), 10, EquipmentSlot.Weapon, Wearer()));
        }

        [Fact]
        public void WeaponIntoTheArmourSlot_IsSlotMismatch()
        {
            Assert.Equal(ItemActionReason.SlotMismatch,
                ItemEquipRules.CheckWear(Weapon(), 10, EquipmentSlot.Armour, Wearer()));
        }

        /// <summary>Every slot accepts exactly one item type, and an unlisted slot accepts nothing.</summary>
        [Fact]
        public void UnlistedSlot_IsSlotMismatch()
        {
            Assert.Equal(ItemActionReason.SlotMismatch,
                ItemEquipRules.CheckWear(Weapon(), 10, (EquipmentSlot)99, Wearer()));
        }

        /// <summary>Both bracelet slots are not equal: the right one also takes an amulet.</summary>
        [Fact]
        public void AmuletIntoTheRightBraceletSlot_IsAllowedButIntoTheLeft_IsSlotMismatch()
        {
            var amulet = Info(ItemType.Amulet);

            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(amulet, 10, EquipmentSlot.BraceletR, Wearer()));
            Assert.Equal(ItemActionReason.SlotMismatch,
                ItemEquipRules.CheckWear(amulet, 10, EquipmentSlot.BraceletL, Wearer()));
        }

        [Fact]
        public void ItemForTheOtherGender_IsGenderRestricted()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredGender = RequiredGender.Female;

            Assert.Equal(ItemActionReason.GenderRestricted,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(gender: MirGender.Male)));
        }

        [Fact]
        public void ItemForEitherGender_IsAllowed()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredGender = RequiredGender.None;

            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(gender: MirGender.Male)));
        }

        [Fact]
        public void ItemForAnotherClass_IsClassRestricted()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredClass = RequiredClass.Wizard;

            Assert.Equal(ItemActionReason.ClassRestricted,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(mirClass: MirClass.Warrior)));
        }

        /// <summary>
        /// Archers are a playable class and <see cref="RequiredClass"/> has an Archer flag, but the
        /// original switch had no case for them — an archer could wear anything class-restricted.
        /// </summary>
        [Fact]
        public void ArcherIsRestrictedLikeEveryOtherClass()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredClass = RequiredClass.Warrior;

            Assert.Equal(ItemActionReason.ClassRestricted,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(mirClass: MirClass.Archer)));
        }

        [Fact]
        public void ArcherItem_IsAllowedForAnArcher()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredClass = RequiredClass.Archer;

            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(mirClass: MirClass.Archer)));
        }

        [Fact]
        public void LevelBelowTheRequirement_IsLevelTooLow()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredType = RequiredType.Level;
            armour.RequiredAmount = 40;

            Assert.Equal(ItemActionReason.LevelTooLow,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(level: 39)));
        }

        /// <summary>A maximum-level requirement is the opposite rule, and refuses high levels.</summary>
        [Fact]
        public void LevelAboveAMaximumRequirement_IsLevelTooHigh()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredType = RequiredType.MaxLevel;
            armour.RequiredAmount = 20;

            Assert.Equal(ItemActionReason.LevelTooHigh,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, Wearer(level: 21)));
        }

        [Fact]
        public void StatBelowTheRequirement_IsRequirementNotMet()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredType = RequiredType.MinDC;
            armour.RequiredAmount = 15;

            var wearer = Wearer();
            wearer.Stats[Stat.MinDC] = 14;

            Assert.Equal(ItemActionReason.RequirementNotMet,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, wearer));
        }

        [Fact]
        public void StatMeetingTheRequirement_IsAllowed()
        {
            var armour = Info(ItemType.Armour);
            armour.RequiredType = RequiredType.MinDC;
            armour.RequiredAmount = 15;

            var wearer = Wearer();
            wearer.Stats[Stat.MinDC] = 15;

            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(armour, 10, EquipmentSlot.Armour, wearer));
        }

        [Fact]
        public void WeaponHeavierThanTheHandLimit_IsTooHeavy()
        {
            Assert.Equal(ItemActionReason.TooHeavy,
                ItemEquipRules.CheckWear(Weapon(), 101, EquipmentSlot.Weapon, Wearer(handWeight: 100)));
        }

        [Fact]
        public void ArmourHeavierThanTheWearLimit_IsTooHeavy()
        {
            Assert.Equal(ItemActionReason.TooHeavy,
                ItemEquipRules.CheckWear(Info(ItemType.Armour), 101, EquipmentSlot.Armour, Wearer(wearWeight: 100)));
        }

        /// <summary>The item being replaced comes off before the new one goes on.</summary>
        [Fact]
        public void WeightOfTheReplacedItemIsNotCountedTwice()
        {
            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(Weapon(), 100, EquipmentSlot.Weapon,
                    Wearer(handWeight: 100, currentHandWeight: 100, replacedWeight: 100)));
        }

        /// <summary>Mounting a horse forbids everything except lighting a torch.</summary>
        [Fact]
        public void ArmourWhileRidingAMount_IsRidingMountRestricted()
        {
            Assert.Equal(ItemActionReason.RidingMountRestricted,
                ItemEquipRules.CheckWear(Info(ItemType.Armour), 10, EquipmentSlot.Armour, Wearer(ridingMount: true)));
        }

        [Fact]
        public void TorchWhileRidingAMount_IsAllowed()
        {
            Assert.Equal(ItemActionReason.None,
                ItemEquipRules.CheckWear(Info(ItemType.Torch), 10, EquipmentSlot.Torch, Wearer(ridingMount: true)));
        }
    }
}
