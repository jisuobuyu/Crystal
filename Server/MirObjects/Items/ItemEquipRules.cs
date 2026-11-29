namespace Server.MirObjects.Items
{
    /// <summary>A snapshot of the wearer, so the wear rules can be asked without a player.</summary>
    public sealed class ItemWearer
    {
        public MirClass Class { get; init; }
        public MirGender Gender { get; init; }
        public int Level { get; init; }

        /// <summary>The wearer's own stats; the hand and wear weight limits are read from it.</summary>
        public Stats Stats { get; init; }

        /// <summary>Weight already carried in the hands and on the body, before this change.</summary>
        public int CurrentHandWeight { get; init; }

        public int CurrentWearWeight { get; init; }

        /// <summary>Weight of the item already in the target slot, which comes off first.</summary>
        public int ReplacedWeight { get; init; }

        public bool RidingMount { get; init; }
    }

    /// <summary>
    /// Whether an item may be worn in a slot. These rules lived inside
    /// <c>HumanObject.CanEquipItem</c>, which answered yes or no and gave no reason; the order below
    /// is the order that method checked in, so an item refused for two reasons is still refused for
    /// the same first one.
    /// </summary>
    public static class ItemEquipRules
    {
        /// <summary>
        /// Can <paramref name="info"/> be worn in <paramref name="slot"/> by this wearer?
        /// </summary>
        /// <param name="weight">
        /// The item's own weight. Passed rather than read from <c>info</c> because a stackable
        /// item's weight is its unit weight times its count.
        /// </param>
        public static ItemActionReason CheckWear(ItemInfo info, int weight, EquipmentSlot slot, ItemWearer wearer)
        {
            if (info == null || wearer == null) return ItemActionReason.ItemNotFound;

            var type = AcceptedType(slot);

            if (type == null || (info.Type != type && !(slot == EquipmentSlot.BraceletR && info.Type == ItemType.Amulet)))
            {
                return ItemActionReason.SlotMismatch;
            }

            if (wearer.Gender == MirGender.Male && !info.RequiredGender.HasFlag(RequiredGender.Male)) return ItemActionReason.GenderRestricted;
            if (wearer.Gender == MirGender.Female && !info.RequiredGender.HasFlag(RequiredGender.Female)) return ItemActionReason.GenderRestricted;

            if (!MeetsClass(info.RequiredClass, wearer.Class)) return ItemActionReason.ClassRestricted;

            switch (info.RequiredType)
            {
                case RequiredType.Level:
                    if (wearer.Level < info.RequiredAmount) return ItemActionReason.LevelTooLow;
                    break;
                case RequiredType.MaxLevel:
                    if (wearer.Level > info.RequiredAmount) return ItemActionReason.LevelTooHigh;
                    break;
                default:
                    if (RequiredStat(info.RequiredType) is Stat stat && wearer.Stats[stat] < info.RequiredAmount)
                    {
                        return ItemActionReason.RequirementNotMet;
                    }
                    break;
            }

            var limit = info.Type == ItemType.Weapon || info.Type == ItemType.Torch ? Stat.HandWeight : Stat.WearWeight;
            var carried = info.Type == ItemType.Weapon || info.Type == ItemType.Torch ? wearer.CurrentHandWeight : wearer.CurrentWearWeight;

            if (weight - wearer.ReplacedWeight + carried > wearer.Stats[limit]) return ItemActionReason.TooHeavy;

            if (wearer.RidingMount && info.Type != ItemType.Torch) return ItemActionReason.RidingMountRestricted;

            return ItemActionReason.None;
        }

        /// <summary>The one item type each slot accepts; <c>null</c> means the slot accepts nothing.</summary>
        private static ItemType? AcceptedType(EquipmentSlot slot)
        {
            switch (slot)
            {
                case EquipmentSlot.Weapon: return ItemType.Weapon;
                case EquipmentSlot.Armour: return ItemType.Armour;
                case EquipmentSlot.Helmet: return ItemType.Helmet;
                case EquipmentSlot.Torch: return ItemType.Torch;
                case EquipmentSlot.Necklace: return ItemType.Necklace;
                case EquipmentSlot.BraceletL: return ItemType.Bracelet;
                case EquipmentSlot.BraceletR: return ItemType.Bracelet;
                case EquipmentSlot.RingL:
                case EquipmentSlot.RingR: return ItemType.Ring;
                case EquipmentSlot.Amulet: return ItemType.Amulet;
                case EquipmentSlot.Boots: return ItemType.Boots;
                case EquipmentSlot.Belt: return ItemType.Belt;
                case EquipmentSlot.Stone: return ItemType.Stone;
                case EquipmentSlot.Mount: return ItemType.Mount;
                default: return null;
            }
        }

        /// <summary>
        /// Whether the item's class flag includes this class. The original switch had no archer case,
        /// so an archer passed every class restriction; the flag exists and is honoured here.
        /// </summary>
        private static bool MeetsClass(RequiredClass required, MirClass mirClass)
        {
            switch (mirClass)
            {
                case MirClass.Warrior: return required.HasFlag(RequiredClass.Warrior);
                case MirClass.Wizard: return required.HasFlag(RequiredClass.Wizard);
                case MirClass.Taoist: return required.HasFlag(RequiredClass.Taoist);
                case MirClass.Assassin: return required.HasFlag(RequiredClass.Assassin);
                case MirClass.Archer: return required.HasFlag(RequiredClass.Archer);
                default: return true;
            }
        }

        /// <summary>The stat a non-level requirement reads, or <c>null</c> for the level pair.</summary>
        private static Stat? RequiredStat(RequiredType requiredType)
        {
            switch (requiredType)
            {
                case RequiredType.MaxAC: return Stat.MaxAC;
                case RequiredType.MaxMAC: return Stat.MaxMAC;
                case RequiredType.MaxDC: return Stat.MaxDC;
                case RequiredType.MaxMC: return Stat.MaxMC;
                case RequiredType.MaxSC: return Stat.MaxSC;
                case RequiredType.MinAC: return Stat.MinAC;
                case RequiredType.MinMAC: return Stat.MinMAC;
                case RequiredType.MinDC: return Stat.MinDC;
                case RequiredType.MinMC: return Stat.MinMC;
                case RequiredType.MinSC: return Stat.MinSC;
                default: return null;
            }
        }
    }
}
