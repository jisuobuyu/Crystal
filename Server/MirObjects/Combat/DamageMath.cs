namespace Server.MirObjects.Combat
{
    /// <summary>
    /// The damage arithmetic that both Attacked implementations had copied inline. Extracted so
    /// the clamping, the miss test and the drain formula exist once and can be tested without a
    /// world. See docs/adr/0003-damage-arithmetic-as-a-pure-module.md.
    /// </summary>
    public static class DamageMath
    {
        /// <summary>
        /// Applies a multiplier (1.0 = unchanged; both rates default to 1F).
        /// </summary>
        /// <remarks>
        /// The multiply stays in single-precision float and is widened to decimal afterwards,
        /// because that is exactly what the original inline expression did — including the
        /// precision it loses on very large values. Doing the multiply in decimal would change
        /// results on extreme input, which is a separate, deliberate decision; a test pins the
        /// current behaviour so a future change has to be intentional.
        /// </remarks>
        public static int Scale(int value, float rate)
        {
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (decimal)(value * rate)));
        }

        /// <summary>Armour that is at least the incoming damage means nothing lands.</summary>
        public static bool IsMiss(int armour, int damage)
        {
            return armour >= damage;
        }

        /// <summary>Damage that actually lands once armour has absorbed its share.</summary>
        public static int AppliedDamage(int damage, int armour)
        {
            return damage - armour;
        }

        /// <summary>Health drained back to the attacker by life-steal, never negative.</summary>
        public static float HpDrainGain(int damage, int armour, int ratePercent)
        {
            return Math.Max(0, ((float)(damage - armour) / 100) * ratePercent);
        }

        /// <summary>
        /// The bonus a critical hit adds: <c>floor(damage * ((criticalDamage / weight) * 10))</c>,
        /// clamped at <see cref="int.MaxValue"/>. Both <c>Attacked</c> methods had this inline.
        /// </summary>
        public static int ApplyCritical(int damage, int criticalDamage, int criticalWeight)
        {
            var bonus = (int)Math.Floor(damage * (((double)criticalDamage / criticalWeight) * 10));

            return Math.Min(int.MaxValue, damage + bonus);
        }

        /// <summary>
        /// The Holy stat's bonus against the undead, added to a damage base. The addition stays in
        /// <c>int</c> and the clamp comes after it, exactly as the inline expression did — so an
        /// addition that overflows wraps before the clamp sees it. Preserved, not fixed; see
        /// docs/adr/0003-damage-arithmetic-as-a-pure-module.md.
        /// </summary>
        public static int AddHolyBonus(int damage, int holy)
        {
            return Math.Min(int.MaxValue, damage + holy);
        }

        /// <summary>
        /// How much of a shared buff's remaining time a hit takes off: sixty units per point of
        /// damage that got past the armour, clamped at <see cref="int.MaxValue"/>. This was
        /// <c>MapObject.ShortenShield</c>, used by the magic shield and the elemental barrier.
        /// </summary>
        public static int ShortenShield(long expireTime, int damage, int armour)
        {
            return (int)Math.Min(int.MaxValue, expireTime - ((damage - armour) * 60));
        }
    }
}
