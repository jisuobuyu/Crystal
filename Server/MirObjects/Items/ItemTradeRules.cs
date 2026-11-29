namespace Server.MirObjects.Items
{
    /// <summary>
    /// Whether an item may move between the bag and the trade window. Pure: the two grids and the
    /// two slots in, a reason out. The rules used to live inside
    /// <c>PlayerObject.DepositTradeItem</c>/<c>RetrieveTradeItem</c>, where every refusal was a bare
    /// <c>Enqueue(packet); return;</c> and the reason never left the method.
    /// </summary>
    /// <remarks>
    /// The check order is the order the original code used, so a request that breaks two rules is
    /// still refused for the same one it was refused for before.
    /// </remarks>
    public static class ItemTradeRules
    {
        /// <summary>Can the item in <paramref name="inventory"/>[<paramref name="from"/>] be offered?</summary>
        public static ItemActionReason CheckDeposit(UserItem[] inventory, int from, UserItem[] trade, int to)
        {
            if (inventory == null || from < 0 || from >= inventory.Length) return ItemActionReason.InvalidInventorySlot;
            if (trade == null || to < 0 || to >= trade.Length) return ItemActionReason.InvalidTradeSlot;

            var item = inventory[from];

            if (item == null) return ItemActionReason.ItemNotFound;
            if (item.Info.Bind.HasFlag(BindMode.DontTrade)) return ItemActionReason.BindRestricted;
            if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontTrade)) return ItemActionReason.RentalRestricted;
            if (trade[to] != null) return ItemActionReason.TradeSlotOccupied;

            return ItemActionReason.None;
        }

        /// <summary>
        /// Can this much gold be added to what the player has already offered? The sum is checked in
        /// <c>ulong</c> before it is added to a <c>uint</c>, which is what the original code did so
        /// the addition could not wrap around to a small number.
        /// </summary>
        public static ItemActionReason CheckGoldDeposit(uint amount, uint alreadyOffered, uint owned, bool hasPartner)
        {
            if (!hasPartner) return ItemActionReason.NoTradePartner;
            if (amount < 1) return ItemActionReason.InvalidCount;
            if (owned < amount) return ItemActionReason.NotEnoughGold;
            if ((ulong)alreadyOffered + amount > uint.MaxValue) return ItemActionReason.TradeGoldOverflow;

            return ItemActionReason.None;
        }
        /// <summary>
        /// Can the item at <paramref name="trade"/>[<paramref name="from"/>] come back out? The
        /// binding flags that blocked the deposit do not block the return — it is the same player's
        /// item, going back where it came from.
        /// </summary>
        public static ItemActionReason CheckRetrieve(UserItem[] trade, int from, UserItem[] inventory, int to)
        {
            if (trade == null || from < 0 || from >= trade.Length) return ItemActionReason.InvalidTradeSlot;
            if (inventory == null || to < 0 || to >= inventory.Length) return ItemActionReason.InvalidInventorySlot;

            if (trade[from] == null) return ItemActionReason.ItemNotFound;
            if (inventory[to] != null) return ItemActionReason.TradeSlotOccupied;

            return ItemActionReason.None;
        }
    }
}
