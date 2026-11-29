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

            var requirements = ItemRequirementRules.CheckRequirements(info, wearer.Gender, wearer.Class, wearer.Level, wearer.Stats);

            if (requirements != ItemActionReason.None) return requirements;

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
    }
}
