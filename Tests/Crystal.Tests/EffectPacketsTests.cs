using System.Drawing;
using Server.MirNetwork;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The effects drawn in the world: one on a body, one over a cell, a floating damage figure and a
    /// projectile. `EffectPackets` names them (docs/adr/0015), and the object model still decides who
    /// sees each one.
    /// </summary>
    [Collection("Envir")]
    public class EffectPacketsTests
    {
        [Fact]
        public void AnEffectOnABodyCarriesItsFourFigures()
        {
            var packet = Assert.IsType<S.ObjectEffect>(
                EffectPackets.ObjectEffect(5, SpellEffect.MagicShieldUp, 2, 300, 40));

            Assert.Equal(5u, packet.ObjectID);
            Assert.Equal(SpellEffect.MagicShieldUp, packet.Effect);
            Assert.Equal(2u, packet.EffectType);
            Assert.Equal(300u, packet.Time);
            Assert.Equal(40u, packet.DelayTime);
        }

        [Fact]
        public void AMapEffectIsACell()
        {
            var packet = Assert.IsType<S.MapEffect>(EffectPackets.MapEffect(new Point(7, 8), SpellEffect.Mine, 3));

            Assert.Equal(new Point(7, 8), packet.Location);
            Assert.Equal(SpellEffect.Mine, packet.Effect);
            Assert.Equal((byte)3, packet.Value);
        }

        [Fact]
        public void TheDamageFigureCarriesTheKindAndTheNumber()
        {
            var packet = Assert.IsType<S.DamageIndicator>(EffectPackets.DamageIndicator(9, DamageType.Critical, 120));

            Assert.Equal(9u, packet.ObjectID);
            Assert.Equal(DamageType.Critical, packet.Type);
            Assert.Equal(120, packet.Damage);
        }

        [Fact]
        public void AProjectileCrossesBetweenTwoBodies()
        {
            var packet = Assert.IsType<S.ObjectProjectile>(EffectPackets.ObjectProjectile(Spell.FireBall, 1, 2));

            Assert.Equal(Spell.FireBall, packet.Spell);
            Assert.Equal(1u, packet.Source);
            Assert.Equal(2u, packet.Destination);
        }
    }
}
