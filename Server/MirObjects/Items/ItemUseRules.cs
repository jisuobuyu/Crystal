namespace Server.MirObjects.Items
{
    /// <summary>
    /// Everything <see cref="ItemUseRules"/> needs to know about where the player is, what they are
    /// doing and what they already have. The caller fills it in; the rules read it.
    /// </summary>
    public sealed class ItemUseContext
    {
        public bool MapBlocksEscape { get; init; }
        public bool MapBlocksTownTeleport { get; init; }
        public bool MapBlocksRandomTeleport { get; init; }
        public bool MapBlocksPotions { get; init; }

        public bool Dead { get; init; }
        public bool RidingMount { get; init; }
        public bool HasMount { get; init; }
        public bool HasFishingRod { get; init; }

        /// <summary>Whether the player already knows the spell this book teaches.</summary>
        public bool KnowsSpell { get; init; }

        public bool InGuild { get; init; }
        public bool IsGuildLeader { get; init; }

        /// <summary>Whether the guild has a buff definition for the id this scroll carries.</summary>
        public bool GuildSpellDefinitionKnown { get; init; }

        /// <summary>Whether the guild already has that buff.</summary>
        public bool GuildHasSpell { get; init; }

        public int IntelligentCreatureCount { get; init; }
        public bool CreatureSummoned { get; init; }

        /// <summary>
        /// Fullness of the summoned creature the item applies to, or <c>null</c> when the summoned
        /// creature is not the one this item is for.
        /// </summary>
        public int? SummonedCreatureFullness { get; init; }
    }

    /// <summary>
    /// Whether an item may be used, beyond the gender/class/level requirements that live in
    /// <see cref="ItemRequirementRules"/>. These are the per-type and per-map rules: a recall scroll
    /// in a dungeon, a resurrection scroll while alive, a guild skill scroll for a non-leader, pet
    /// food with the wrong pet out.
    /// </summary>
    /// <remarks>
    /// The check order per item type is the order <c>CanUseItem</c> used, and the pet bowls are the
    /// one place that returns without reaching the mount check — they returned <c>true</c> from
    /// inside the switch, skipping it. That is preserved, because it is behaviour.
    /// </remarks>
    public static class ItemUseRules
    {
        public static ItemActionReason CheckUse(ItemInfo info, ItemUseContext context)
        {
            if (info == null) return ItemActionReason.ItemNotFound;

            // The bowls answered from inside the switch, so the mount check never ran for them.
            if (info.Type == ItemType.Pets && (info.Shape == 23 || info.Shape == 24)) return CheckCreatureBowl(info, context);

            var reason = CheckByType(info, context);

            if (reason != ItemActionReason.None) return reason;

            return CheckRiding(info, context.RidingMount);
        }

        private static ItemActionReason CheckByType(ItemInfo info, ItemUseContext context)
        {
            switch (info.Type)
            {
                case ItemType.Scroll:
                    return CheckScroll(info, context);

                case ItemType.Potion:
                    return context.MapBlocksPotions ? ItemActionReason.MapForbidsPotions : ItemActionReason.None;

                case ItemType.Book:
                    return context.KnowsSpell ? ItemActionReason.SpellAlreadyKnown : ItemActionReason.None;

                case ItemType.Saddle:
                case ItemType.Ribbon:
                case ItemType.Bells:
                case ItemType.Mask:
                case ItemType.Reins:
                    return context.HasMount ? ItemActionReason.None : ItemActionReason.MountRequired;

                case ItemType.Hook:
                case ItemType.Float:
                case ItemType.Bait:
                case ItemType.Finder:
                case ItemType.Reel:
                    return context.HasFishingRod ? ItemActionReason.None : ItemActionReason.FishingRodRequired;

                case ItemType.Pets:
                    return CheckCreatureItem(info, context);

                default:
                    return ItemActionReason.None;
            }
        }

        private static ItemActionReason CheckScroll(ItemInfo info, ItemUseContext context)
        {
            switch (info.Shape)
            {
                case 0:
                    return context.MapBlocksEscape ? ItemActionReason.MapForbidsEscape : ItemActionReason.None;
                case 1:
                    return context.MapBlocksTownTeleport ? ItemActionReason.MapForbidsTownTeleport : ItemActionReason.None;
                case 2:
                    return context.MapBlocksRandomTeleport ? ItemActionReason.MapForbidsRandomTeleport : ItemActionReason.None;
                case 6:
                    // A resurrection scroll only makes sense on a corpse.
                    return context.Dead ? ItemActionReason.None : ItemActionReason.NotDead;
                case 10:
                    if (!context.InGuild) return ItemActionReason.GuildRequired;
                    if (!context.IsGuildLeader) return ItemActionReason.GuildLeaderRequired;
                    if (!context.GuildSpellDefinitionKnown) return ItemActionReason.GuildSpellUnknown;
                    if (context.GuildHasSpell) return ItemActionReason.GuildSpellAlreadyKnown;
                    return ItemActionReason.None;
                default:
                    return ItemActionReason.None;
            }
        }

        /// <summary>The pet items other than the two bowls, which short-circuit and are handled above.</summary>
        private static ItemActionReason CheckCreatureItem(ItemInfo info, ItemUseContext context)
        {
            switch (info.Shape)
            {
                case 20:
                    return context.IntelligentCreatureCount == 0 ? ItemActionReason.NothingToRename : ItemActionReason.None;
                case 22:
                    return context.CreatureSummoned ? ItemActionReason.None : ItemActionReason.CreatureRequired;
                default:
                    return ItemActionReason.None;
            }
        }

        private static ItemActionReason CheckCreatureBowl(ItemInfo info, ItemUseContext context)
        {
            if (!context.CreatureSummoned) return ItemActionReason.CreatureRequired;
            if (context.SummonedCreatureFullness == null) return ItemActionReason.MatchingCreatureRequired;

            var fullness = context.SummonedCreatureFullness.Value;

            // Food is for a hungry creature; the vitalising pill is for a spent one.
            if (info.Shape == 23 && fullness > 9900) return ItemActionReason.CreatureNotHungry;
            if (info.Shape == 24 && fullness > 0) return ItemActionReason.CreatureNotEmpty;

            return ItemActionReason.None;
        }

        private static ItemActionReason CheckRiding(ItemInfo info, bool ridingMount)
        {
            if (!ridingMount) return ItemActionReason.None;

            // A mounted player may still read a scroll or drink a potion.
            if (info.Type == ItemType.Scroll || info.Type == ItemType.Potion) return ItemActionReason.None;

            return ItemActionReason.RidingMountRestricted;
        }
    }
}
