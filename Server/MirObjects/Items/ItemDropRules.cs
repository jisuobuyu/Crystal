namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may be thrown on the ground, and in what quantity. Pure: the item and the
    /// count in, one reason out.
    /// </summary>
    /// <remarks>
    /// Whether the ground has room is deliberately not here. That is the world drop — it builds an
    /// item object and searches the map for a free cell — and it stays on the player.
    /// </remarks>
    public static class ItemDropRules
    {
        public static ItemActionReason CheckDrop(UserItem item, ushort count)
        {
            if (item == null) return ItemActionReason.ItemNotFound;
            if (count < 1 || count > item.Count) return ItemActionReason.InvalidCount;

            // Sockets live on the stack, not on a count, so a partial drop would leave them nowhere.
            if (count < item.Count && item.Slots != null && item.Slots.Any(slot => slot != null)) return ItemActionReason.CannotSplit;

            if (item.Info.Bind.HasFlag(BindMode.DontDrop)) return ItemActionReason.BindRestricted;
            if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontDrop)) return ItemActionReason.RentalRestricted;

            return ItemActionReason.None;
        }
    }
}
