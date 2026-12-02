using Server.MirObjects.Combat;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The damage arithmetic used to live inline, twice, in 130/116-line methods reachable only by
    /// standing up a world. These are the rules themselves, at their boundaries.
    /// </summary>
    public class DamageMathTests
    {
        [Theory]
        [InlineData(100, 1f, 100)]
        [InlineData(100, 0.5f, 50)]
        [InlineData(100, 2f, 200)]
        [InlineData(0, 5f, 0)]
        [InlineData(-20, 1f, -20)]
        public void Scale_AppliesTheMultiplier(int value, float rate, int expected)
        {
            Assert.Equal(expected, DamageMath.Scale(value, rate));
        }

        [Fact]
        public void Scale_ClampsAtTheIntBoundaries()
        {
            Assert.Equal(int.MaxValue, DamageMath.Scale(int.MaxValue, 2f));
            Assert.Equal(int.MinValue, DamageMath.Scale(int.MinValue, 2f));
        }

        [Fact]
        public void Scale_MatchesTheOriginalFloatThenDecimalExpression()
        {
            // Pinned deliberately: the multiply is float, so precision is lost on huge values.
            // Changing this to decimal arithmetic would change results and must be a decision.
            foreach (var value in new[] { 1, 999, 12345, 1_000_000, 123_456_789 })
            {
                var expected = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (decimal)(value * 1.5f)));

                Assert.Equal(expected, DamageMath.Scale(value, 1.5f));
            }
        }

        [Theory]
        [InlineData(10, 10, true)]
        [InlineData(11, 10, true)]
        [InlineData(9, 10, false)]
        [InlineData(0, 0, true)]
        public void IsMiss_ArmourAtLeastDamageMisses(int armour, int damage, bool expected)
        {
            Assert.Equal(expected, DamageMath.IsMiss(armour, damage));
        }

        [Theory]
        [InlineData(100, 30, 70)]
        [InlineData(30, 100, -70)]
        [InlineData(0, 0, 0)]
        public void AppliedDamage_IsDamageMinusArmour(int damage, int armour, int expected)
        {
            Assert.Equal(expected, DamageMath.AppliedDamage(damage, armour));
        }

        [Fact]
        public void HpDrainGain_IsNeverNegative()
        {
            Assert.Equal(0f, DamageMath.HpDrainGain(10, 50, 10));
            Assert.Equal(0f, DamageMath.HpDrainGain(50, 50, 10));
        }

        [Fact]
        public void HpDrainGain_ScalesWithTheLandedDamage()
        {
            // (100 - 40) / 100 * 10 = 6
            Assert.Equal(6f, DamageMath.HpDrainGain(100, 40, 10), 3);

            // (20 - 0) / 100 * 10 = 2
            Assert.Equal(2f, DamageMath.HpDrainGain(20, 0, 10), 3);

            // (75 - 25) / 100 * 25 = 12.5
            Assert.Equal(12.5f, DamageMath.HpDrainGain(75, 25, 25), 3);
        }

        /// <summary>
        /// The bonus is floor(damage * ((criticalDamage / weight) * 10)), which is what both
        /// Attacked methods did inline. 50 with a weight of 10 doubles-then-some: 100 * 50 = 5000.
        /// </summary>
        [Theory]
        [InlineData(100, 50, 10, 5100)]
        [InlineData(100, 0, 10, 100)]
        [InlineData(1, 1, 10, 2)]
        public void ApplyCritical_AddsTheWeightedBonus(int damage, int criticalDamage, int weight, int expected)
        {
            Assert.Equal(expected, DamageMath.ApplyCritical(damage, criticalDamage, weight));
        }

        /// <summary>
        /// The bonus is converted to int after the multiply, exactly as the inline expression did:
        /// a bonus beyond the int range overflows the cast instead of saturating, so the sum can end
        /// up negative (int.MaxValue + int.MinValue = -1). That is the behaviour being preserved,
        /// not fixed — see docs/adr/0003-damage-arithmetic-as-a-pure-module.md.
        /// </summary>
        [Fact]
        public void ApplyCritical_PreservesTheOriginalOverflow()
        {
            Assert.True(DamageMath.ApplyCritical(int.MaxValue, 100, 1) < 0);
        }

        /// <summary>
        /// The Holy bonus is added in int and clamped afterwards, exactly as the inline expression
        /// did — so an addition past the int range wraps before the clamp sees it. Preserved, not
        /// fixed; see docs/adr/0003-damage-arithmetic-as-a-pure-module.md.
        /// </summary>
        [Theory]
        [InlineData(100, 0, 100)]
        [InlineData(100, 5, 105)]
        [InlineData(0, 5, 5)]
        [InlineData(int.MaxValue - 1, 1, int.MaxValue)]
        public void AddHolyBonus_AddsAndClamps(int damage, int holy, int expected)
        {
            Assert.Equal(expected, DamageMath.AddHolyBonus(damage, holy));
        }

        [Fact]
        public void AddHolyBonus_PreservesTheOverflowThatHappensBeforeTheClamp()
        {
            Assert.True(DamageMath.AddHolyBonus(int.MaxValue, 1) < 0);
        }

        /// <summary>
        /// A shared shield loses sixty units of remaining time per point of damage that got past the
        /// armour. The figure is clamped to the int range because a buff's remaining time is an int.
        /// </summary>
        [Theory]
        [InlineData(10_000L, 10, 0, 9_400)]
        [InlineData(10_000L, 0, 0, 10_000)]
        [InlineData(0L, 100, 0, -6_000)]
        [InlineData(0L, 100, 100, 0)]
        public void ShortenShield_TakesSixtyPerPointThatGotPast(long expireTime, int damage, int armour, int expected)
        {
            Assert.Equal(expected, DamageMath.ShortenShield(expireTime, damage, armour));
        }

        [Fact]
        public void ShortenShield_ClampsAtTheIntBoundary()
        {
            Assert.Equal(int.MaxValue, DamageMath.ShortenShield(long.MaxValue, 0, 0));
        }
    }
}
