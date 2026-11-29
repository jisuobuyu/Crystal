namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may come off and go into a bag or the stash. Pure: the destination grid, the
    /// slot, the item and a few flags in; one reason out.
    /// </summary>
    /// <remarks>
    /// The checks are exposed separately as well as composed. <see cref="CheckRemove"/> composes them
    /// in the order taking equipment off uses; taking a gem out of a socket checks the same things in
    /// a different order, and when two rules are broken the first one wins — so the order is part of
    /// the behaviour, not an implementation detail.
    /// </remarks>
    public static class ItemUnequipRules
    {
        /// <summary>
        /// Can <paramref name="item"/> be put at <paramref name="to"/>? This is the equipment order:
        /// the item's own state, then whether it may be stashed, then whether it can be carried, then
        /// whether the slot is free.
        /// </summary>
        /// <param name="stashing">
        /// Whether the destination is the account stash. Only the stash refuses an item bound against
        /// storing; the bag it was taken off into does not care.
        /// </param>
        public static ItemActionReason CheckRemove(UserItem[] destination, int to, UserItem item, bool ridingMount, bool unlockCurse, bool stashing, int freeSpace)
        {
            if (destination == null) return ItemActionReason.InvalidGrid;
            if (to < 0 || to >= destination.Length) return ItemActionReason.SlotOutOfRange;

            if (item == null) return ItemActionReason.ItemNotFound;

            var state = CheckItemState(item, unlockCurse);
            if (state != ItemActionReason.None) return state;

            var stashed = CheckStashing(item, stashing);
            if (stashed != ItemActionReason.None) return stashed;

            var carry = CheckCanCarry(item, ridingMount, freeSpace);
            if (carry != ItemActionReason.None) return carry;

            return CheckSlotFree(destination, to);
        }

        /// <summary>Cursed items need the unlock, and a wedding ring never comes off.</summary>
        public static ItemActionReason CheckItemState(UserItem item, bool unlockCurse)
        {
            if (item == null) return ItemActionReason.ItemNotFound;
            if (item.Cursed && !unlockCurse) return ItemActionReason.TargetCursed;
            if (item.WeddingRing != -1) return ItemActionReason.WeddingRingBound;

            return ItemActionReason.None;
        }

        /// <summary>Whether the item may go into the stash at all.</summary>
        public static ItemActionReason CheckStashing(UserItem item, bool stashing)
        {
            if (item == null) return ItemActionReason.ItemNotFound;
            if (!stashing) return ItemActionReason.None;

            if (item.Info.Bind.HasFlag(BindMode.DontStore) ||
                (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore)))
            {
                return ItemActionReason.BindRestricted;
            }

            return ItemActionReason.None;
        }

        /// <summary>Mounted players may only hold a torch, and a full bag has nowhere to put anything.</summary>
        public static ItemActionReason CheckCanCarry(UserItem item, bool ridingMount, int freeSpace)
        {
            if (item == null) return ItemActionReason.ItemNotFound;
            if (ridingMount && item.Info.Type != ItemType.Torch) return ItemActionReason.RidingMountRestricted;
            if (freeSpace <= 0) return ItemActionReason.NoBagSpace;

            return ItemActionReason.None;
        }

        /// <summary>Whether that particular slot is free.</summary>
        public static ItemActionReason CheckSlotFree(UserItem[] destination, int to)
        {
            if (destination == null) return ItemActionReason.InvalidGrid;
            if (to < 0 || to >= destination.Length) return ItemActionReason.SlotOutOfRange;

            return destination[to] != null ? ItemActionReason.SlotOccupied : ItemActionReason.None;
        }

        /// <summary>
        /// Whether this refusal used to send the client nothing at all. The slot being out of range,
        /// the player being mounted and the bag having no room at all all returned before any packet
        /// was built; a single occupied slot did echo. Sending one now would tell the client something
        /// it was never told, so the distinction is carried rather than flattened.
        /// </summary>
        public static bool IsSilentRefusal(ItemActionReason reason)
        {
            return reason == ItemActionReason.SlotOutOfRange
                || reason == ItemActionReason.RidingMountRestricted
                || reason == ItemActionReason.NoBagSpace;
        }
    }
}
