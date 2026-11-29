namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may come off and go into a bag or the stash. Pure: the destination grid, the
    /// slot, the item and three flags in; one reason out.
    /// </summary>
    public static class ItemUnequipRules
    {
        /// <summary>
        /// Can <paramref name="item"/> be put at <paramref name="to"/>?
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
            if (item.Cursed && !unlockCurse) return ItemActionReason.TargetCursed;
            if (item.WeddingRing != -1) return ItemActionReason.WeddingRingBound;
            if (stashing && (item.Info.Bind.HasFlag(BindMode.DontStore) ||
                             (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))))
            {
                return ItemActionReason.BindRestricted;
            }

            if (ridingMount && item.Info.Type != ItemType.Torch) return ItemActionReason.RidingMountRestricted;
            if (freeSpace <= 0) return ItemActionReason.NoBagSpace;
            if (destination[to] != null) return ItemActionReason.SlotOccupied;

            return ItemActionReason.None;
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
