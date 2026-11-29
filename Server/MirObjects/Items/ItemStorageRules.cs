namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may move between the bag and the account stash. Pure: the two arrays, the two
    /// slots and a predicate for how much of the stash the player has unlocked, in; one reason out.
    /// </summary>
    /// <remarks>
    /// "Is the stash window open, and is the player standing at the right merchant" is not decided
    /// here — that needs the map and the open NPC page, so the player answers it before calling in.
    /// What is here is the part that can be asserted with arrays: the slots, the binding flags and
    /// whether the destination is free.
    /// </remarks>
    public static class ItemStorageRules
    {
        /// <summary>
        /// Can the item in <paramref name="inventory"/>[<paramref name="from"/>] go into the stash?
        /// </summary>
        /// <param name="isUsableSlot">
        /// The stash array is longer than the part the player has unlocked, so the index limit is
        /// not the array length. Pass the account's own check.
        /// </param>
        public static ItemActionReason CheckStore(UserItem[] inventory, int from, UserItem[] storage, int to, Func<int, bool> isUsableSlot)
        {
            if (inventory == null || from < 0 || from >= inventory.Length) return ItemActionReason.InvalidInventorySlot;
            if (storage == null || to < 0 || to >= storage.Length) return ItemActionReason.InvalidStorageSlot;
            if (isUsableSlot != null && !isUsableSlot(to)) return ItemActionReason.InvalidStorageSlot;

            var item = inventory[from];

            if (item == null) return ItemActionReason.ItemNotFound;
            if (item.Info.Bind.HasFlag(BindMode.DontStore)) return ItemActionReason.BindRestricted;
            if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore)) return ItemActionReason.RentalRestricted;
            if (storage[to] != null) return ItemActionReason.StorageSlotOccupied;

            return ItemActionReason.None;
        }

        /// <summary>
        /// Can the item at <paramref name="storage"/>[<paramref name="from"/>] come back out? The
        /// binding flags that blocked the store do not block the return.
        /// </summary>
        public static ItemActionReason CheckTakeBack(UserItem[] storage, int from, UserItem[] inventory, int to, Func<int, bool> isUsableSlot)
        {
            if (storage == null || from < 0 || from >= storage.Length) return ItemActionReason.InvalidStorageSlot;
            if (isUsableSlot != null && !isUsableSlot(from)) return ItemActionReason.InvalidStorageSlot;
            if (inventory == null || to < 0 || to >= inventory.Length) return ItemActionReason.InvalidInventorySlot;

            if (storage[from] == null) return ItemActionReason.ItemNotFound;
            if (inventory[to] != null) return ItemActionReason.StorageSlotOccupied;

            return ItemActionReason.None;
        }
    }
}
