using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The state family — a buff arriving, leaving or pausing, channeling, the elemental orbs, a
    /// transform, the binding-shot marker, a defused delayed explosion, a magic's cooldown — used to be
    /// named in the object model. <c>StatePackets</c> names it now (docs/adr/0015); the body's own copy
    /// goes to <c>ClientPlayer</c>, which is the rule ADR-0016 gave a hero's owner.
    /// </summary>
    [Collection("Envir")]
    public class StatePacketsTests
    {
        /// <summary>
        /// A buff with the fields the packet copies, built without the constructor that looks its
        /// definition up in the running server.
        /// </summary>
        private static Buff ABuff(BuffType type = BuffType.Impact, bool visible = true)
        {
            var buff = (Buff)RuntimeHelpers.GetUninitializedObject(typeof(Buff));

            buff.Info = new BuffInfo { Type = type, Visible = visible, StackType = BuffStackType.ResetDuration };
            buff.ObjectID = 42;
            buff.ExpireTime = 12_000;
            buff.Stats = new Stats { [Stat.MaxDC] = 5 };
            buff.Values = new[] { 1, 2 };

            return buff;
        }

        [Fact]
        public void ABuffArrivesWithTheFiguresTheClientDraws()
        {
            var player = Headless.Player();
            var buff = ABuff();
            buff.Caster = player;

            var buff1 = Assert.IsType<S.AddBuff>(StatePackets.AddBuff(buff)).Buff;

            Assert.Equal(BuffType.Impact, buff1.Type);
            Assert.True(buff1.Visible);
            Assert.Equal(42u, buff1.ObjectID);
            Assert.Equal(12_000, buff1.ExpireTime);
            Assert.False(buff1.Infinite);
            Assert.Equal(player.Info.Name, buff1.Caster);
            Assert.Equal(5, buff1.Stats[Stat.MaxDC]);
            Assert.Equal(new[] { 1, 2 }, buff1.Values);
        }

        [Fact]
        public void ABuffLeavesAndCanPauseAndResume()
        {
            var removed = Assert.IsType<S.RemoveBuff>(StatePackets.RemoveBuff(BuffType.Fury, 7));
            Assert.Equal(BuffType.Fury, removed.Type);
            Assert.Equal(7u, removed.ObjectID);

            Assert.True(Assert.IsType<S.PauseBuff>(StatePackets.PauseBuff(BuffType.Fury, 7, true)).Paused);
            Assert.False(Assert.IsType<S.PauseBuff>(StatePackets.PauseBuff(BuffType.Fury, 7, false)).Paused);
        }

        /// <summary>
        /// The orbs travel twice from one site: the caster's own copy never says "casted", because its
        /// client already knows, while the copy the people around get does. Both carry the same figures.
        /// </summary>
        [Fact]
        public void TheTwoElementalCopiesDifferOnlyInTheCastFlag()
        {
            var own = Assert.IsType<S.SetElemental>(StatePackets.Elemental(9, true, false, 3, 2, 10));
            var seen = Assert.IsType<S.SetElemental>(StatePackets.Elemental(9, true, true, 3, 2, 10));

            Assert.False(own.Casted);
            Assert.True(seen.Casted);

            foreach (var packet in new[] { own, seen })
            {
                Assert.Equal(9u, packet.ObjectID);
                Assert.True(packet.Enabled);
                Assert.Equal(3u, packet.Value);
                Assert.Equal(2u, packet.ElementType);
                Assert.Equal(10u, packet.ExpLast);
            }
        }

        [Fact]
        public void TheChannelTheTransformAndTheShotCarryTheirFields()
        {
            var channel = Assert.IsType<S.SetConcentration>(StatePackets.Concentration(11, true, true));
            Assert.Equal(11u, channel.ObjectID);
            Assert.True(channel.Enabled);
            Assert.True(channel.Interrupted);

            var transform = Assert.IsType<S.TransformUpdate>(StatePackets.Transformation(12, 3));
            Assert.Equal(12u, transform.ObjectID);
            Assert.Equal(3, transform.TransformType);

            var shot = Assert.IsType<S.SetBindingShot>(StatePackets.BindingShot(13, true, 2_500));
            Assert.Equal(13u, shot.ObjectID);
            Assert.True(shot.Enabled);
            Assert.Equal(2_500, shot.Value);
        }

        [Fact]
        public void ADefusedExplosionAndAMagicDelayNameTheBody()
        {
            Assert.Equal(14u, Assert.IsType<S.RemoveDelayedExplosion>(StatePackets.DelayedExplosionRemoved(14)).ObjectID);

            var delay = Assert.IsType<S.MagicDelay>(StatePackets.MagicDelay(15, Spell.FireBall, 900));
            Assert.Equal(15u, delay.ObjectID);
            Assert.Equal(Spell.FireBall, delay.Spell);
            Assert.Equal(900, delay.Delay);
        }

        [Fact]
        public void APlayerHearsItsOwnChannel()
        {
            var player = Headless.Player();

            player.UpdateConcentration(false, true);

            var packet = Assert.Single(player.Packets.OfType<S.SetConcentration>());
            Assert.False(packet.Enabled);
            Assert.True(packet.Interrupted);
        }

        /// <summary>
        /// A hero has no connection, so its own copy goes to the owner's window instead of through
        /// <c>Enqueue</c> — which is why the hand-picked forwarding list could be deleted.
        /// </summary>
        [Fact]
        public void AHerosOwnCopyGoesToItsOwner()
        {
            var owner = Headless.Player(1, "Owner");
            var hero = (HeroObject)RuntimeHelpers.GetUninitializedObject(typeof(HeroObject));
            hero.Owner = owner;

            hero.UpdateConcentration(true, false);

            var packet = Assert.Single(owner.Packets.OfType<S.SetConcentration>());
            Assert.True(packet.Enabled);
            Assert.False(packet.Interrupted);
        }

        /// <summary>The poisons are a body's state, so they live with the buffs; own copy and observers' copy differ only in the object id.</summary>
        [Fact]
        public void ThePoisonIsToldToTheBodyAndToObservers()
        {
            Assert.Equal(PoisonType.Green, Assert.IsType<S.Poisoned>(StatePackets.Poisoned(PoisonType.Green)).Poison);

            var seen = Assert.IsType<S.ObjectPoisoned>(StatePackets.ObjectPoisoned(4, PoisonType.Red));
            Assert.Equal(4u, seen.ObjectID);
            Assert.Equal(PoisonType.Red, seen.Poison);
        }

        /// <summary>Trap rock is a flag the player's own client draws around them.</summary>
        [Fact]
        public void TrapRockIsAFlag()
        {
            Assert.True(Assert.IsType<S.InTrapRock>(StatePackets.InTrapRock(true)).Trapped);
            Assert.False(Assert.IsType<S.InTrapRock>(StatePackets.InTrapRock(false)).Trapped);
        }

    }
}
