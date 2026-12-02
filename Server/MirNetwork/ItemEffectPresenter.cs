using Server.MirDatabase;
using Server.MirObjects;
using Server.MirObjects.Items;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// The packet seam for item operations: the domain reports what happened and this is the only
    /// place that turns it into packets and hint text. Extracted from <c>MirConnection</c> so a test
    /// can hand it two players and assert who received what — which is the behaviour a two-sided
    /// flow can get wrong. It is also where the item echoes a tick or a death produces are named,
    /// because those flows have no caller to return to. See
    /// docs/adr/0002-item-operations-return-outcomes.md, docs/adr/0010-effect-recipient.md,
    /// docs/adr/0011-effects-without-a-caller.md and docs/adr/0016-a-bag-has-one-client.md.
    /// </summary>
    public static class ItemEffectPresenter
    {
        /// <summary>
        /// Sends every effect in <paramref name="result"/> to its recipient, which defaults to
        /// <paramref name="actor"/> — the player who asked for the operation.
        /// </summary>
        public static void Apply(PlayerObject actor, OperationResult result)
        {
            if (actor == null || result == null) return;

            foreach (var effect in result.Effects)
                Deliver(effect.Recipient ?? actor, effect);
        }

        /// <summary>
        /// Applies an effect the object model emitted itself, because the operation had no caller to
        /// return to. There is no actor to fall back on here, so an effect that names nobody is
        /// nobody's and is dropped. See docs/adr/0011-effects-without-a-caller.md.
        /// </summary>
        public static void Apply(ItemEffect effect)
        {
            if (effect?.Recipient == null) return;

            Deliver(effect.Recipient, effect);
        }

        /// <summary>
        /// The receipt for a use request: the client locked a potion cell and this unlocks it, then
        /// draws the item one shorter. It is an echo of the request rather than an effect, which is
        /// why it is a value — but the hero's use has an internal caller (auto-potion) that has no
        /// adapter to echo it for, so the object model asks for it here instead of naming the packet.
        /// </summary>
        public static Packet ItemUsed(ulong uniqueId, MirGridType grid, bool success)
        {
            return new S.UseItem { UniqueID = uniqueId, Grid = grid, Success = success };
        }

        /// <summary>
        /// The trust merchant's failure code for a reason. The numbers are a wire contract whose other
        /// half is the client's own switch, so they live here and not in the object model. Several
        /// reasons can share a code: the domain distinguishes rules the client has one sentence for.
        /// See docs/adr/0012-market-reasons.md.
        /// </summary>
        public static byte MarketCode(ItemActionReason reason)
        {
            switch (reason)
            {
                case ItemActionReason.MarketDead: return 0;
                case ItemActionReason.MarketNotAtMerchant: return 1;
                case ItemActionReason.MarketItemSold: return 2;
                case ItemActionReason.MarketItemExpired: return 3;
                case ItemActionReason.MarketItemGone: return 3;
                case ItemActionReason.MarketNotEnoughGold: return 4;
                case ItemActionReason.MarketNotEnoughCredit: return 4;
                case ItemActionReason.MarketNoRoom: return 5;
                case ItemActionReason.MarketOwnListing: return 6;
                case ItemActionReason.MarketOutOfRange: return 7;
                case ItemActionReason.MarketGoldOverflow: return 8;
                case ItemActionReason.MarketBidTooLow: return 9;
                case ItemActionReason.MarketNothingToTake: return 9;
                case ItemActionReason.MarketAuctionEnded: return 10;
                // The client's catch-all: "too far from the trust merchant", which is what the old
                // object model sent whenever it fell off the end of the search loop.
                default: return 7;
            }
        }

        /// <summary>
        /// The awakening NPC's failure code for a reason. Same contract as the market: the numbers are
        /// the client's, and they live here.
        /// </summary>
        public static int AwakeningCode(ItemActionReason reason)
        {
            switch (reason)
            {
                case ItemActionReason.AwakeningCannotAwaken: return -1;
                case ItemActionReason.AwakeningMaxLevel: return -2;
                case ItemActionReason.AwakeningLowGold: return -3;
                case ItemActionReason.AwakeningNoMaterials: return -4;
                default: return -1;
            }
        }

        private static void Deliver(PlayerObject told, ItemEffect effect)
        {
            switch (effect.Kind)
            {
                case ItemEffectKind.Split:
                    told.Enqueue(new S.SplitItem { Item = effect.Item, Grid = effect.Grid });
                    break;
                case ItemEffectKind.Repaired:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemRepaired), ChatType.Hint);
                    told.Enqueue(new S.ItemRepaired
                    {
                        UniqueID = effect.Item.UniqueID,
                        MaxDura = effect.Item.MaxDura,
                        CurrentDura = effect.Item.CurrentDura
                    });
                    break;
                case ItemEffectKind.Upgraded:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemUpgraded), ChatType.Hint);
                    told.Enqueue(new S.ItemUpgraded { Item = effect.Item });
                    break;
                case ItemEffectKind.SlotIncreased:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSocketsIncreased), ChatType.Hint);
                    told.Enqueue(new S.ItemSlotSizeChanged
                    {
                        UniqueID = effect.Item.UniqueID,
                        SlotSize = effect.Item.Slots.Length
                    });
                    break;
                case ItemEffectKind.TradeAccepted:
                    // The packet names the other side, which is why the effect carries a counterpart.
                    if (effect.Counterpart != null)
                        told.Enqueue(new S.TradeAccept { Name = effect.Counterpart.Info.Name });

                    break;
                case ItemEffectKind.TradeConfirmed:
                    told.Enqueue(new S.TradeConfirm());
                    break;
                case ItemEffectKind.TradeUnlocked:
                    told.Enqueue(new S.TradeCancel { Unlock = true });
                    break;
                case ItemEffectKind.TradeCancelled:
                    told.Enqueue(new S.TradeCancel { Unlock = false });
                    break;
                case ItemEffectKind.TradeItemReturned:
                    told.Enqueue(new S.RetrieveTradeItem { From = effect.From, To = effect.To, Success = true });
                    break;
                case ItemEffectKind.TradeWindowChanged:
                    told.Enqueue(new S.TradeItem { TradeItems = effect.Items });
                    break;
                case ItemEffectKind.TradeRequested:
                    // The player being asked is told the name of the one asking.
                    if (effect.Counterpart != null)
                        told.Enqueue(new S.TradeRequest { Name = effect.Counterpart.Info.Name });

                    break;
                case ItemEffectKind.ItemDeleted:
                    told.Enqueue(new S.DeleteItem { UniqueID = effect.Item.UniqueID, Count = (ushort)effect.Amount });
                    break;
                case ItemEffectKind.Gained:
                    told.Enqueue(new S.GainedItem { Item = effect.Item });
                    break;
                case ItemEffectKind.RentalCancelled:
                    told.Enqueue(new S.CancelItemRental());
                    break;
                case ItemEffectKind.RentalConfirmed:
                    told.Enqueue(new S.ConfirmItemRental());
                    break;
                case ItemEffectKind.RentalRequested:
                    if (effect.Counterpart != null)
                        told.Enqueue(new S.ItemRentalRequest { Name = effect.Counterpart.Info.Name, Renting = true });

                    break;
                case ItemEffectKind.RentalRequestSent:
                    if (effect.Counterpart != null)
                        told.Enqueue(new S.ItemRentalRequest { Name = effect.Counterpart.Info.Name, Renting = false });

                    break;
                case ItemEffectKind.RentalFeeOffered:
                    told.Enqueue(new S.ItemRentalFee { Amount = effect.Amount });
                    break;
                case ItemEffectKind.RentalPeriodOffered:
                    told.Enqueue(new S.ItemRentalPeriod { Days = effect.Amount });
                    break;
                case ItemEffectKind.RentalItemShown:
                    told.Enqueue(new S.UpdateRentalItem { LoanItem = effect.Item });
                    break;
                case ItemEffectKind.RentalFeeLocked:
                    told.Enqueue(new S.ItemRentalPartnerLock { GoldLocked = true });
                    break;
                case ItemEffectKind.RentalItemLocked:
                    told.Enqueue(new S.ItemRentalPartnerLock { ItemLocked = true });
                    break;
                case ItemEffectKind.RentalReadyToConfirm:
                    told.Enqueue(new S.CanConfirmItemRental());
                    break;
                case ItemEffectKind.RentalItemReturned:
                    told.Enqueue(new S.RetrieveRentalItem { From = effect.From, To = effect.To, Success = true });
                    break;
                case ItemEffectKind.RefineItemReturned:
                    told.Enqueue(new S.RetrieveRefineItem { From = effect.From, To = effect.To, Success = true });
                    break;
                case ItemEffectKind.RefineStarted:
                    told.Enqueue(new S.RefineItem { UniqueID = effect.Item.UniqueID });
                    break;
                case ItemEffectKind.RefineCollected:
                    told.Enqueue(new S.NPCCollectRefine { Success = true });
                    break;
                case ItemEffectKind.RefineCollectRefused:
                    // The client only hides the dialog with this packet; the flag is kept because the
                    // object model used to send it, not because anything reads it.
                    told.Enqueue(new S.NPCCollectRefine { Success = false });
                    break;
                case ItemEffectKind.RefineChecked:
                    told.Enqueue(new S.ItemUpgraded { Item = effect.Item });
                    break;
                case ItemEffectKind.RefineSmashed:
                    told.Enqueue(new S.RefineItem { UniqueID = effect.Item.UniqueID });
                    break;
                case ItemEffectKind.AutoPotItemSet:
                    told.Enqueue(new S.SetAutoPotItem { Grid = effect.Grid, ItemIndex = (int)effect.Amount });
                    break;
                case ItemEffectKind.HeroSpawnStateChanged:
                    told.Enqueue(new S.UpdateHeroSpawnState { State = (HeroSpawnState)effect.Amount });
                    break;
                case ItemEffectKind.HeroRosterRotated:
                    told.Enqueue(new S.ChangeHero { FromIndex = effect.To });
                    break;
                case ItemEffectKind.DurabilityChanged:
                    told.Enqueue(new S.DuraChanged { UniqueID = effect.Item.UniqueID, CurrentDura = effect.Item.CurrentDura });
                    break;
                case ItemEffectKind.DurabilityRestored:
                    told.Enqueue(new S.ItemRepaired
                    {
                        UniqueID = effect.Item.UniqueID,
                        MaxDura = effect.Item.MaxDura,
                        CurrentDura = effect.Item.CurrentDura
                    });
                    break;
                case ItemEffectKind.GoldSpent:
                    told.Enqueue(new S.LoseGold { Gold = effect.Amount });
                    break;
                case ItemEffectKind.CreditSpent:
                    told.Enqueue(new S.LoseCredit { Credit = effect.Amount });
                    break;
                case ItemEffectKind.CreditGained:
                    told.Enqueue(new S.GainedCredit { Credit = effect.Amount });
                    break;
                case ItemEffectKind.GoldGained:
                    told.Enqueue(new S.GainedGold { Gold = effect.Amount });
                    break;
                case ItemEffectKind.MarketMessage:
                    told.Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization(effect.TextKey, effect.FormatArgs) });
                    break;
                case ItemEffectKind.AwakeningBroke:
                    told.Enqueue(new S.Awakening { result = 0, removeID = (long)effect.Item.UniqueID });
                    break;
                case ItemEffectKind.Awakened:
                    told.Enqueue(new S.Awakening { result = 1, removeID = -1 });
                    break;
                case ItemEffectKind.Equipped:
                    told.Enqueue(new S.EquipItem
                    {
                        Grid = effect.Grid,
                        UniqueID = effect.Item.UniqueID,
                        To = effect.To,
                        Success = true
                    });
                    break;
                case ItemEffectKind.Refreshed:
                    told.Enqueue(new S.RefreshItem { Item = effect.Item });
                    break;
                case ItemEffectKind.Sealed:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSealedFor, Functions.PrintTimeSpanFromSeconds(effect.Minutes * 60)), ChatType.Hint);
                    told.Enqueue(new S.ItemSealChanged
                    {
                        UniqueID = effect.Item.UniqueID,
                        ExpiryDate = effect.Item.SealedInfo.ExpiryDate
                    });
                    break;
                case ItemEffectKind.Destroyed:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemHasBeenDestroyed), ChatType.Hint);
                    break;
                case ItemEffectKind.Hint:
                    told.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(effect.TextKey, effect.FormatArgs), ChatType.Hint);
                    break;
            }
        }
    }
}
