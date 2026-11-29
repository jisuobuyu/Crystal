namespace Server.MirObjects.Items
{
    /// <summary>
    /// The requirement checks an item makes on the person using it: gender, class, and a level or
    /// stat. Shared by wearing and using, because the two had their own copies and they drifted —
    /// the equip copy was missing the archer case, so an archer passed every class restriction.
    /// </summary>
    public static class ItemRequirementRules
    {
        public static ItemActionReason CheckRequirements(ItemInfo info, MirGender gender, MirClass mirClass, int level, Stats stats)
        {
            if (info == null) return ItemActionReason.ItemNotFound;

            if (gender == MirGender.Male && !info.RequiredGender.HasFlag(RequiredGender.Male)) return ItemActionReason.GenderRestricted;
            if (gender == MirGender.Female && !info.RequiredGender.HasFlag(RequiredGender.Female)) return ItemActionReason.GenderRestricted;

            if (!MeetsClass(info.RequiredClass, mirClass)) return ItemActionReason.ClassRestricted;

            switch (info.RequiredType)
            {
                case RequiredType.Level:
                    if (level < info.RequiredAmount) return ItemActionReason.LevelTooLow;
                    break;
                case RequiredType.MaxLevel:
                    if (level > info.RequiredAmount) return ItemActionReason.LevelTooHigh;
                    break;
                default:
                    if (stats != null && RequiredStat(info.RequiredType) is Stat stat && stats[stat] < info.RequiredAmount)
                    {
                        return ItemActionReason.RequirementNotMet;
                    }
                    break;
            }

            return ItemActionReason.None;
        }

        /// <summary>
        /// Whether the item's class flag includes this class. Every playable class is listed; a class
        /// the item says nothing about is refused, which is what the flag means.
        /// </summary>
        public static bool MeetsClass(RequiredClass required, MirClass mirClass)
        {
            switch (mirClass)
            {
                case MirClass.Warrior: return required.HasFlag(RequiredClass.Warrior);
                case MirClass.Wizard: return required.HasFlag(RequiredClass.Wizard);
                case MirClass.Taoist: return required.HasFlag(RequiredClass.Taoist);
                case MirClass.Assassin: return required.HasFlag(RequiredClass.Assassin);
                case MirClass.Archer: return required.HasFlag(RequiredClass.Archer);
                default: return true;
            }
        }

        /// <summary>The stat a non-level requirement reads, or <c>null</c> for the level pair.</summary>
        public static Stat? RequiredStat(RequiredType requiredType)
        {
            switch (requiredType)
            {
                case RequiredType.MaxAC: return Stat.MaxAC;
                case RequiredType.MaxMAC: return Stat.MaxMAC;
                case RequiredType.MaxDC: return Stat.MaxDC;
                case RequiredType.MaxMC: return Stat.MaxMC;
                case RequiredType.MaxSC: return Stat.MaxSC;
                case RequiredType.MinAC: return Stat.MinAC;
                case RequiredType.MinMAC: return Stat.MinMAC;
                case RequiredType.MinDC: return Stat.MinDC;
                case RequiredType.MinMC: return Stat.MinMC;
                case RequiredType.MinSC: return Stat.MinSC;
                default: return null;
            }
        }
    }
}
