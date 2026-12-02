namespace Server.MirObjects.Items
{
    /// <summary>
    /// Why an item operation was refused. One member per rule the domain actually enforces,
    /// so a test can assert which rule said no. Never sent to the client; the wire protocol
    /// still carries only a success flag.
    /// </summary>
    public enum ItemActionReason
    {
        None = 0,

        SameItem,
        InvalidGrid,
        PlayerDead,

        StorageNotOpen,
        StorageOutOfRange,
        StorageNoAccess,
        InvalidStorageSlot,
        RentalRestricted,
        RentalLocked,
        RentalStillActive,
        RentalSlotOccupied,
        InvalidRentalSlot,
        NoRentalPartner,
        RentalGoldOverflow,
        NothingToLock,
        NotAtMarketNpc,
        InvalidMarketPanel,
        PriceOutOfRange,
        MailCooldown,
        MailTooLong,
        NoSuchRecipient,
        MailboxFull,
        InvalidParcel,
        NoMailStamp,
        MailRestricted,
        MailNotCollected,
        GoldOverflow,
        MarketDead,
        MarketNotAtMerchant,
        MarketItemSold,
        MarketItemExpired,
        MarketItemGone,
        MarketNotEnoughGold,
        MarketNotEnoughCredit,
        MarketNoRoom,
        MarketOwnListing,
        MarketOutOfRange,
        MarketGoldOverflow,
        MarketBidTooLow,
        MarketNothingToTake,
        MarketAuctionEnded,
        AwakeningCannotAwaken,
        AwakeningMaxLevel,
        AwakeningLowGold,
        AwakeningNoMaterials,
        AwakeningNotAtNpc,
        AwakeningInvalidType,
        RefinerRequired,
        InvalidRefineSlot,
        RefineNotAtNpc,
        AlreadyRefining,
        ItemCannotBeRefined,
        RefineBeforeCheck,
        NotRefining,
        RefineNotReady,
        RefineCheckNotAtNpc,
        NothingToCheck,

        NoHeroSpawned,
        AutoPotDisabled,
        BehaviourUnchanged,

        NotAtNpc,
        NpcNotFound,
        OutOfRange,
        CannotSellHere,
        RepairRestricted,
        CannotRepairHere,

        NoWeddingRingEquipped,
        RingIsNotUpgradable,
        NotARing,
        CannotEquipRing,

        NotInGuild,
        GuildStorageOutsideSafeZone,
        NoGuildStorageStorePermission,
        NoGuildStorageRetrievePermission,
        NoGuildStorageMovePermission,
        GuildStorageBusy,

        /// <summary>
        /// The use of an item was refused. The client is only told "no" for any of these, so the
        /// rules stay in the code that checks them rather than in twenty reason names.
        /// </summary>
        CannotUseItem,
        SealedRestricted,

        ItemNotFound,
        InvalidCount,
        ItemNotStackable,
        NotSameItem,
        StackFull,
        NotCompatible,
        BindRestricted,

        AmuletOnly,
        BaitOnly,
        FishingRodRequired,
        HeroRequired,

        NoBagSpace,
        SlotOccupied,
        DroppingNotAllowedOnMap,
        MapForbidsEscape,
        MapForbidsTownTeleport,
        MapForbidsRandomTeleport,
        MapForbidsPotions,
        NotDead,
        SpellAlreadyKnown,
        MountRequired,
        GuildRequired,
        GuildLeaderRequired,
        GuildSpellUnknown,
        GuildSpellAlreadyKnown,
        CreatureRequired,
        MatchingCreatureRequired,
        CreatureNotHungry,
        CreatureNotEmpty,
        NothingToRename,
        NoSpaceToDrop,
        CannotSplit,

        SlotOutOfRange,
        InvalidInventorySlot,
        InvalidTradeSlot,
        TradeSlotOccupied,
        StorageSlotOccupied,

        NoTradePartner,
        NoTradeInvitation,
        TradeDeclined,
        AlreadyTrading,
        PartnerAlreadyTrading,
        TradeNotConfirmed,
        TradeNotInReach,
        WaitingForPartner,
        PartnerCannotAcceptItems,
        PartnerCannotAcceptGold,
        TradeCooldown,
        TradeTargetNotFound,
        NotFacingTradeTarget,
        CannotTradeWithSelf,
        TargetHasTradeInvitation,
        TradeNotAllowed,
        FishingBusy,
        InvalidEquipmentSlot,
        TargetCursed,
        SoulBoundElsewhere,
        WeddingRingBound,
        NotEnoughGold,
        TradeGoldOverflow,

        NotAGem,
        TargetNotUpgradable,
        CannotRepair,
        DurabilityFull,
        SlotsFull,
        InvalidGemForItem,
        AlreadySealed,
        ResealTooSoon,
        SlotMismatch,
        GenderRestricted,
        ClassRestricted,
        LevelTooLow,
        LevelTooHigh,
        RequirementNotMet,
        TooHeavy,
        RidingMountRestricted,

        MaxAddedStats
    }

    public enum ItemEffectKind
    {
        Split,
        Repaired,
        Upgraded,
        SlotIncreased,
        Sealed,
        Destroyed,
        Refreshed,
        TradeAccepted,
        TradeConfirmed,
        TradeUnlocked,
        TradeWindowChanged,
        TradeRequested,
        TradeCancelled,
        TradeItemReturned,
        RentalCancelled,
        RentalConfirmed,
        RentalRequested,
        RentalRequestSent,
        RentalFeeOffered,
        RentalPeriodOffered,
        RentalItemShown,
        RentalFeeLocked,
        RentalItemLocked,
        RentalReadyToConfirm,
        RentalItemReturned,
        RefineItemReturned,
        RefineStarted,
        RefineCollected,
        RefineCollectRefused,
        RefineChecked,
        RefineSmashed,
        AutoPotItemSet,
        HeroSpawnStateChanged,
        HeroRosterRotated,
        DurabilityRestored,
        DurabilityChanged,
        Equipped,
        CreditSpent,
        CreditGained,
        GoldGained,
        GoldSpent,
        MarketMessage,
        AwakeningBroke,
        Awakened,
        ItemDeleted,
        Gained,
        Hint
    }

    /// <summary>
    /// What an operation did, in domain terms. The adapter turns these into packets and chat;
    /// the object model never names an outgoing packet type.
    /// </summary>
    public sealed class ItemEffect
    {
        public ItemEffectKind Kind { get; init; }
        public UserItem Item { get; init; }
        /// <summary>A whole grid, for the effects that report a window rather than one item.</summary>
        public UserItem[] Items { get; init; }
        /// <summary>The two slots a move crossed, for the effects that report where something went.</summary>
        public int From { get; init; }
        public int To { get; init; }
        /// <summary>
        /// The number an effect carries, when what changed is a single figure: gold offered for a
        /// rental, or the days it is offered for. The kind says which.
        /// </summary>
        public uint Amount { get; init; }
        public MirGridType Grid { get; init; }
        public ushort Minutes { get; init; }
        public ServerTextKeys TextKey { get; init; }
        public object[] FormatArgs { get; init; } = Array.Empty<object>();

        /// <summary>
        /// Who this effect is for. Null means the player who asked for the operation; a two-sided flow
        /// names the other player, because a trade or a rental tells both sides something. Captured by
        /// the domain before it mutates, so a torn-down session cannot misroute the packet. See
        /// docs/adr/0010-effect-recipient.md.
        /// </summary>
        public PlayerObject Recipient { get; init; }
        /// <summary>
        /// The other player in a two-sided flow, when a packet has to name somebody. The actor cannot
        /// always supply that name: a trade acceptance tells each side the name of the other one, and
        /// resolving it later from the fields of the actor reads state the mutator has already torn down.
        /// See the correction in docs/adr/0010-effect-recipient.md.
        /// </summary>
        public PlayerObject Counterpart { get; init; }

        public static ItemEffect Split(UserItem item, MirGridType grid) =>
            new ItemEffect { Kind = ItemEffectKind.Split, Item = item, Grid = grid };

        public static ItemEffect Repaired(UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.Repaired, Item = item };

        public static ItemEffect Upgraded(UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.Upgraded, Item = item };

        public static ItemEffect SlotIncreased(UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.SlotIncreased, Item = item };

        public static ItemEffect Sealed(UserItem item, ushort minutes) =>
            new ItemEffect { Kind = ItemEffectKind.Sealed, Item = item, Minutes = minutes };

        /// <summary>Re-sends the item as it now is — identified, or bound by being worn.</summary>
        public static ItemEffect Refreshed(UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.Refreshed, Item = item };

        /// <summary>
        /// The same resend, on the other player's screen: a ring whose binding was just cleared, or a
        /// weapon that was just cursed. The owner of that screen is the one who has to draw it again.
        /// </summary>
        public static ItemEffect RefreshedTo(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.Refreshed, Recipient = told, Item = item };

        public static ItemEffect Destroyed() =>
            new ItemEffect { Kind = ItemEffectKind.Destroyed };

        public static ItemEffect Hint(ServerTextKeys key, params object[] args) =>
            new ItemEffect { Kind = ItemEffectKind.Hint, TextKey = key, FormatArgs = args };

        /// <summary>The same hint, said to someone other than the player who asked.</summary>
        public static ItemEffect HintTo(PlayerObject recipient, ServerTextKeys key, params object[] args) =>
            new ItemEffect { Kind = ItemEffectKind.Hint, Recipient = recipient, TextKey = key, FormatArgs = args };

        /// <summary>The trade went through; both sides get the same confirmation.</summary>
        public static ItemEffect TradeConfirmed(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.TradeConfirmed, Recipient = told };

        /// <summary>The trade is off but the window stays open, so both sides are told to unlock.</summary>
        public static ItemEffect TradeUnlocked(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.TradeUnlocked, Recipient = told };

        /// <summary>Starts the trade for both sides, each told the name of the other.</summary>
        public static ItemEffect TradeAccepted(PlayerObject told, PlayerObject about) =>
            new ItemEffect { Kind = ItemEffectKind.TradeAccepted, Recipient = told, Counterpart = about };

        /// <summary>One player asks another to trade, and the one asked is told who is asking.</summary>
        public static ItemEffect TradeRequested(PlayerObject told, PlayerObject about) =>
            new ItemEffect { Kind = ItemEffectKind.TradeRequested, Recipient = told, Counterpart = about };

        /// <summary>
        /// One side changed its half of the table, so the other side is shown the whole grid again.
        /// The grid is passed by reference, the way the packet always has: of the five slots only
        /// the changed ones differ, and a copy per keystroke would cost more than it explains.
        /// </summary>
        public static ItemEffect TradeWindowChanged(PlayerObject told, UserItem[] items) =>
            new ItemEffect { Kind = ItemEffectKind.TradeWindowChanged, Recipient = told, Items = items };

        /// <summary>The trade is over for good — the window closes, unlike <see cref="TradeUnlocked"/>.</summary>
        public static ItemEffect TradeCancelled(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.TradeCancelled, Recipient = told };

        /// <summary>An item went back into the bag, and its owner is told which two slots were crossed.</summary>
        public static ItemEffect TradeItemReturned(PlayerObject told, int from, int to) =>
            new ItemEffect { Kind = ItemEffectKind.TradeItemReturned, Recipient = told, From = from, To = to };

        /// <summary>Take this item off the screen: it is no longer in the grid it was drawn in.</summary>
        public static ItemEffect ItemDeleted(PlayerObject told, UserItem item) =>
            ItemDeleted(told, item, item.Count);

        /// <summary>The same, with an explicit count — a stamp loses one from a stack, not the whole stack.</summary>
        public static ItemEffect ItemDeleted(PlayerObject told, UserItem item, ushort count) =>
            new ItemEffect { Kind = ItemEffectKind.ItemDeleted, Recipient = told, Item = item, Amount = count };

        /// <summary>
        /// An item arrived in the bag, so the client draws a cell it did not have before. The item is
        /// the copy the caller kept: the one being gained is about to be merged or stacked and its
        /// count changed, and the cell has to keep the figure it arrived with.
        /// </summary>
        public static ItemEffect Gained(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.Gained, Recipient = told, Item = item };

        /// <summary>
        /// One figure on the body: the item's current durability after wear or a repair that only
        /// restores a little. It is not <see cref="DurabilityRestored"/> because that one also sends
        /// the maximum and is the shop's answer; this is the tick's, and the client only moves the
        /// current figure.
        /// </summary>
        public static ItemEffect DurabilityChanged(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.DurabilityChanged, Recipient = told, Item = item };

        /// <summary>The rental is off; both sides close the window.</summary>
        public static ItemEffect RentalCancelled(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RentalCancelled, Recipient = told };

        /// <summary>The rental went through; both sides are told to close the window.</summary>
        public static ItemEffect RentalConfirmed(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RentalConfirmed, Recipient = told };

        /// <summary>Somebody wants to rent from this player, who is told the name of the one asking.</summary>
        public static ItemEffect RentalRequested(PlayerObject told, PlayerObject about) =>
            new ItemEffect { Kind = ItemEffectKind.RentalRequested, Recipient = told, Counterpart = about };

        /// <summary>The request went out; this side is told which player it went to.</summary>
        public static ItemEffect RentalRequestSent(PlayerObject told, PlayerObject about) =>
            new ItemEffect { Kind = ItemEffectKind.RentalRequestSent, Recipient = told, Counterpart = about };

        /// <summary>One side named the gold it will pay, or ask for; the other side is shown it.</summary>
        public static ItemEffect RentalFeeOffered(PlayerObject told, uint amount) =>
            new ItemEffect { Kind = ItemEffectKind.RentalFeeOffered, Recipient = told, Amount = amount };

        /// <summary>One side named how long the rental runs for; the other side is shown it.</summary>
        public static ItemEffect RentalPeriodOffered(PlayerObject told, uint days) =>
            new ItemEffect { Kind = ItemEffectKind.RentalPeriodOffered, Recipient = told, Amount = days };

        /// <summary>One side put an item up for rent, or took it back; the other side is shown the slot.</summary>
        public static ItemEffect RentalItemShown(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.RentalItemShown, Recipient = told, Item = item };

        /// <summary>The gold side of the deal is locked, which the other side is told.</summary>
        public static ItemEffect RentalFeeLocked(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RentalFeeLocked, Recipient = told };

        /// <summary>The item side of the deal is locked, which the other side is told.</summary>
        public static ItemEffect RentalItemLocked(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RentalItemLocked, Recipient = told };

        /// <summary>Both locks are in place, so this side may confirm.</summary>
        public static ItemEffect RentalReadyToConfirm(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RentalReadyToConfirm, Recipient = told };

        /// <summary>The attempt broke the item: it is gone, and the screen is told to drop that cell.</summary>
        public static ItemEffect AwakeningBroke(UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.AwakeningBroke, Item = item };

        /// <summary>The attempt improved the item; the answer is the same for every successful roll.</summary>
        public static ItemEffect Awakened(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.Awakened, Recipient = told };

        /// <summary>An item came back out of the rental slot, and its owner is told which two slots.</summary>
        public static ItemEffect RentalItemReturned(PlayerObject told, int from, int to) =>
            new ItemEffect { Kind = ItemEffectKind.RentalItemReturned, Recipient = told, From = from, To = to };

        /// <summary>An item came off the refining table into the bag, and its owner is told where.</summary>
        public static ItemEffect RefineItemReturned(PlayerObject told, int from, int to) =>
            new ItemEffect { Kind = ItemEffectKind.RefineItemReturned, Recipient = told, From = from, To = to };

        /// <summary>
        /// The item went onto the refining table, so the client takes it out of the bag. The
        /// operation reports it rather than letting the request be echoed: the same call folds the
        /// refining ingredients away, so what is on the table is not simply what was sent.
        /// </summary>
        public static ItemEffect RefineStarted(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.RefineStarted, Recipient = told, Item = item };

        /// <summary>
        /// The refining NPC answered its collect dialog, and the client closes it. Two kinds rather
        /// than a flag, the way AwakeningBroke and Awakened already split a one-bit outcome: the
        /// packet's field is all the effect carries, and naming it beats reading a number.
        /// </summary>
        public static ItemEffect RefineCollected(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RefineCollected, Recipient = told };

        /// <summary>The same answer when nothing was collected: the dialog closes all the same.</summary>
        public static ItemEffect RefineCollectRefused(PlayerObject told) =>
            new ItemEffect { Kind = ItemEffectKind.RefineCollectRefused, Recipient = told };

        /// <summary>
        /// The refiner's verdict on a finished job: the item's added stats changed. It is not the
        /// shared Upgraded effect, because the hint that one sends would be a second line on top of
        /// the one the object model already says for each stat.
        /// </summary>
        public static ItemEffect RefineChecked(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.RefineChecked, Recipient = told, Item = item };

        /// <summary>The verdict was nothing: the item is gone, so the client takes it out of the bag.</summary>
        public static ItemEffect RefineSmashed(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.RefineSmashed, Recipient = told, Item = item };

        /// <summary>
        /// Which item the hero's auto-potion drinks from. The stored index is not always the one the
        /// client asked for — an item that no longer exists is replaced by zero — so the operation
        /// reports what it stored instead of letting the request be echoed.
        /// </summary>
        public static ItemEffect AutoPotItemSet(PlayerObject told, MirGridType grid, int index) =>
            new ItemEffect { Kind = ItemEffectKind.AutoPotItemSet, Recipient = told, Grid = grid, Amount = (uint)index };

        /// <summary>
        /// The hero appeared, vanished, died or was sealed away. The state is carried as the number it
        /// is on the wire: it is a four-valued flag, and nothing else in this type holds one.
        /// </summary>
        public static ItemEffect HeroSpawnState(PlayerObject told, HeroSpawnState state) =>
            new ItemEffect { Kind = ItemEffectKind.HeroSpawnStateChanged, Recipient = told, Amount = (uint)state };

        /// <summary>
        /// The hero roster was rotated, and the client swaps that entry with the current one. The
        /// index is the request's, one lower — the client's own convention, not a slot.
        /// </summary>
        public static ItemEffect HeroRosterRotated(PlayerObject told, int fromIndex) =>
            new ItemEffect { Kind = ItemEffectKind.HeroRosterRotated, Recipient = told, To = fromIndex };

        /// <summary>
        /// The shop put an item's durability back, and the client redraws that figure. It builds the
        /// same packet as <see cref="Repaired"/> but without the hint that one sends: the object model
        /// said nothing here, and a new chat line is not something a packet move should add.
        /// </summary>
        public static ItemEffect DurabilityRestored(PlayerObject told, UserItem item) =>
            new ItemEffect { Kind = ItemEffectKind.DurabilityRestored, Recipient = told, Item = item };

        /// <summary>
        /// An item moved into an equipment slot and the client has to draw it there. The adapter
        /// cannot echo the request for this: the request names the item and nothing else, so the slot
        /// and the grid are the operation's to report. A successful equip, so the flag is always true.
        /// </summary>
        public static ItemEffect Equipped(PlayerObject told, UserItem item, MirGridType grid, int to) =>
            new ItemEffect { Kind = ItemEffectKind.Equipped, Recipient = told, Item = item, Grid = grid, To = to };

        /// <summary>
        /// Gold left the purse for a fee the request does not carry — a market listing, for instance.
        /// An echo built from the request could not know the amount, so the operation reports it.
        /// </summary>
        public static ItemEffect GoldSpent(PlayerObject told, uint amount) =>
            new ItemEffect { Kind = ItemEffectKind.GoldSpent, Recipient = told, Amount = amount };

        /// <summary>
        /// Credit left the purse, which the game shop spends instead of gold. It is the same shape as
        /// <see cref="GoldSpent"/> and a separate kind because the client draws it on another line.
        /// </summary>
        public static ItemEffect CreditSpent(PlayerObject told, uint amount) =>
            new ItemEffect { Kind = ItemEffectKind.CreditSpent, Recipient = told, Amount = amount };

        /// <summary>Credit arriving, drawn on the same line as credit spent.</summary>
        public static ItemEffect CreditGained(PlayerObject told, uint amount) =>
            new ItemEffect { Kind = ItemEffectKind.CreditGained, Recipient = told, Amount = amount };

        /// <summary>Gold arriving, drawn on the same line as gold spent.</summary>
        public static ItemEffect GoldGained(PlayerObject told, uint amount) =>
            new ItemEffect { Kind = ItemEffectKind.GoldGained, Recipient = told, Amount = amount };

        /// <summary>
        /// A trust merchant told this player something worth a message box, not a chat line. The text
        /// is a key and its numbers; the presenter is the one that knows how to say it.
        /// </summary>
        public static ItemEffect MarketMessage(PlayerObject told, ServerTextKeys key, params object[] args) =>
            new ItemEffect { Kind = ItemEffectKind.MarketMessage, Recipient = told, TextKey = key, FormatArgs = args };
    }

    public sealed class OperationResult
    {
        public bool Success { get; init; }
        public ItemActionReason Reason { get; init; }

        /// <summary>
        /// Whether the client should be told nothing at all. A few refusals historically returned
        /// before any packet was built; an echo for them would be new information.
        /// </summary>
        public bool Silent { get; init; }
        public IReadOnlyList<ItemEffect> Effects { get; init; } = Array.Empty<ItemEffect>();

        public static OperationResult Ok(params ItemEffect[] effects) =>
            new OperationResult { Success = true, Reason = ItemActionReason.None, Effects = effects ?? Array.Empty<ItemEffect>() };

        public static OperationResult Fail(ItemActionReason reason, params ItemEffect[] effects) =>
            new OperationResult { Success = false, Reason = reason, Effects = effects ?? Array.Empty<ItemEffect>() };

        /// <summary>A refusal the client is not told about, because it never used to be.</summary>
        public static OperationResult SilentFail(ItemActionReason reason) =>
            new OperationResult { Success = false, Reason = reason, Silent = true };
    }
}
