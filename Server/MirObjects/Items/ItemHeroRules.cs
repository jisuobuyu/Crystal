namespace Server.MirObjects.Items
{
    /// <summary>
    /// Moving an item between the player's bag and the hero's bag. Pure: the two grids and the two
    /// slots in, one reason out. The hero has to exist and be alive to be asked at all, which needs
    /// the player, so that check stays there.
    /// </summary>
    public static class ItemHeroRules
    {
        /// <summary>Can the item in the hero's bag at <paramref name="from"/> come back to the player?</summary>
        public static ItemActionReason CheckTakeBack(UserItem[] heroBag, int from, UserItem[] bag, int to)
        {
            if (heroBag == null || from < 0 || from >= heroBag.Length) return ItemActionReason.SlotOutOfRange;
            if (bag == null || to < 0 || to >= bag.Length) return ItemActionReason.SlotOutOfRange;

            if (heroBag[from] == null) return ItemActionReason.ItemNotFound;
            if (bag[to] != null) return ItemActionReason.SlotOccupied;

            return ItemActionReason.None;
        }

        /// <summary>
        /// Can the item in the player's bag at <paramref name="from"/> go to the hero?
        /// </summary>
        /// <param name="carriedWeight">What the hero already carries, which the item is added to.</param>
        /// <param name="weightLimit">The hero's bag limit, read from its stats.</param>
        public static ItemActionReason CheckTransfer(UserItem[] bag, int from, UserItem[] heroBag, int to, int carriedWeight, int weightLimit)
        {
            if (bag == null || from < 0 || from >= bag.Length) return ItemActionReason.SlotOutOfRange;
            if (heroBag == null || to < 0 || to >= heroBag.Length) return ItemActionReason.SlotOutOfRange;

            var item = bag[from];

            if (item == null) return ItemActionReason.ItemNotFound;

            // Any binding at all keeps the item with the player; a hero may not carry rented gear.
            if (item.Info.Bind.HasFlag(BindMode.NoHero)) return ItemActionReason.BindRestricted;
            if (item.RentalInformation != null && item.RentalInformation.BindingFlags != BindMode.None) return ItemActionReason.RentalRestricted;

            if (item.Weight + carriedWeight > weightLimit) return ItemActionReason.TooHeavy;
            if (heroBag[to] != null) return ItemActionReason.SlotOccupied;

            return ItemActionReason.None;
        }
    }
}
