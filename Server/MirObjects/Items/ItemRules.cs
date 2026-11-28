namespace Server.MirObjects.Items
{
    /// <summary>
    /// Item-level merge rules: everything decidable from the two items and the grids they live in.
    /// Player-state rules (storage access, hero present) stay in PlayerObject, where they belong.
    /// </summary>
    public static class ItemMergeRules
    {
        public static ItemActionReason Check(UserItem from, UserItem to, MirGridType gridFrom, MirGridType gridTo)
        {
            if (from == null || to == null) return ItemActionReason.ItemNotFound;
            if (from.Info != to.Info) return ItemActionReason.NotSameItem;
            if (to.Count >= to.Info.StackSize) return ItemActionReason.StackFull;
            if (from.Count < 1) return ItemActionReason.InvalidCount;

            if (to.Info.Type != ItemType.Amulet && (gridFrom == MirGridType.Equipment || gridTo == MirGridType.Equipment))
            {
                return ItemActionReason.AmuletOnly;
            }

            if (to.Info.Type != ItemType.Bait && (gridFrom == MirGridType.Fishing || gridTo == MirGridType.Fishing))
            {
                return ItemActionReason.BaitOnly;
            }

            if (!from.CanStackWith(to)) return ItemActionReason.NotCompatible;

            if (gridTo == MirGridType.Storage && from.Info.Bind.HasFlag(BindMode.DontStore))
            {
                return ItemActionReason.BindRestricted;
            }

            if ((gridTo == MirGridType.HeroInventory || gridTo == MirGridType.HeroEquipment) &&
                from.Info.Bind.HasFlag(BindMode.NoHero))
            {
                return ItemActionReason.BindRestricted;
            }

            return ItemActionReason.None;
        }
    }

    public static class ItemSplitRules
    {
        public static ItemActionReason Check(UserItem item, ushort count, int freeSpace)
        {
            if (item == null) return ItemActionReason.ItemNotFound;
            if (count < 1 || count >= item.Count) return ItemActionReason.InvalidCount;
            if (freeSpace <= 0) return ItemActionReason.NoBagSpace;
            if (item.RentalInformation != null) return ItemActionReason.RentalRestricted;
            if (item.Slots != null && item.Slots.Any(slot => slot != null)) return ItemActionReason.CannotSplit;

            return ItemActionReason.None;
        }
    }
}
