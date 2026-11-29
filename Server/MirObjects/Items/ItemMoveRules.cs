namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may move between two slots of the same grid. Pure: the grid and the two slots
    /// in, one reason out, so the reorder rules can be asserted without a player.
    /// </summary>
    public static class ItemMoveRules
    {
        /// <summary>Can the item at <paramref name="from"/> swap with whatever sits at <paramref name="to"/>?</summary>
        public static ItemActionReason CheckMove(UserItem[] grid, int from, int to)
        {
            if (grid == null) return ItemActionReason.InvalidGrid;
            if (from < 0 || from >= grid.Length || to < 0 || to >= grid.Length) return ItemActionReason.SlotOutOfRange;
            if (grid[from] == null) return ItemActionReason.ItemNotFound;

            return ItemActionReason.None;
        }

        /// <summary>
        /// The same question for the stash, where the array is longer than the part the player has
        /// unlocked: a slot past the purchased grid is not a slot, even though it is inside the array.
        /// </summary>
        public static ItemActionReason CheckStorageMove(UserItem[] storage, int from, int to, Func<int, bool> isUsableSlot)
        {
            if (storage == null) return ItemActionReason.InvalidGrid;
            if (from < 0 || from >= storage.Length || to < 0 || to >= storage.Length) return ItemActionReason.InvalidStorageSlot;
            if (isUsableSlot != null && (!isUsableSlot(from) || !isUsableSlot(to))) return ItemActionReason.InvalidStorageSlot;
            if (storage[from] == null) return ItemActionReason.ItemNotFound;

            return ItemActionReason.None;
        }
    }
}
