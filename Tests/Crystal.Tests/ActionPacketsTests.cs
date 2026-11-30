using System.Drawing;
using Server.MirNetwork;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// docs/adr/0015: the four packets an object uses to announce its own step, run, swing and shot are
    /// named by <see cref="ActionPackets"/> and nowhere else. The object model's helpers pass every
    /// field the rare attacker types vary, which is why the presenter takes them as options.
    /// </summary>
    public class ActionPacketsTests
    {
        [Fact]
        public void Walk_IsTheObjectAtItsOwnCell()
        {
            var mover = NewObject();
            mover.Direction = MirDirection.UpLeft;
            mover.CurrentLocation = new Point(12, 13);

            var packet = Assert.IsType<ServerPackets.ObjectWalk>(ActionPackets.Walk(mover));

            Assert.Equal(mover.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.UpLeft, packet.Direction);
            Assert.Equal(new Point(12, 13), packet.Location);
        }

        [Fact]
        public void Run_DrawsAtTheGivenDestination()
        {
            var runner = NewObject();
            runner.Direction = MirDirection.Up;
            runner.CurrentLocation = new Point(1, 2);

            var packet = Assert.IsType<ServerPackets.ObjectRun>(ActionPackets.Run(runner, MirDirection.Right, new Point(3, 4)));

            Assert.Equal(runner.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Right, packet.Direction);
            Assert.Equal(new Point(3, 4), packet.Location);
        }

        [Fact]
        public void Melee_CarriesTheAnimationAndTheRareOverrides()
        {
            var attacker = NewObject();
            attacker.Direction = MirDirection.Down;
            attacker.CurrentLocation = new Point(5, 5);

            var plain = Assert.IsType<ServerPackets.ObjectAttack>(ActionPackets.Melee(attacker));

            Assert.Equal(attacker.ObjectID, plain.ObjectID);
            Assert.Equal(MirDirection.Down, plain.Direction);
            Assert.Equal(new Point(5, 5), plain.Location);
            Assert.Equal(AttackAnimation.Attack1, plain.Animation);
            Assert.Equal(Spell.None, plain.Spell);
            Assert.Equal(0, plain.Level);

            var special = Assert.IsType<ServerPackets.ObjectAttack>(
                ActionPackets.Melee(attacker, AttackAnimation.Attack4, Spell.CrossHalfMoon, 3, MirDirection.Left, new Point(9, 9)));

            Assert.Equal(AttackAnimation.Attack4, special.Animation);
            Assert.Equal(Spell.CrossHalfMoon, special.Spell);
            Assert.Equal(3, special.Level);
            Assert.Equal(MirDirection.Left, special.Direction);
            Assert.Equal(new Point(9, 9), special.Location);
        }

        [Fact]
        public void Ranged_CarriesTheTargetAndTheRareOverrides()
        {
            var attacker = NewObject();
            attacker.Direction = MirDirection.Right;
            attacker.CurrentLocation = new Point(2, 2);

            var packet = Assert.IsType<ServerPackets.ObjectRangeAttack>(
                ActionPackets.Ranged(attacker, 77, RangeAttackAnimation.AttackRange3, Spell.PoisonShot, 2, new Point(8, 9)));

            Assert.Equal(attacker.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Right, packet.Direction);
            Assert.Equal(new Point(2, 2), packet.Location);
            Assert.Equal(77u, packet.TargetID);
            Assert.Equal(new Point(8, 9), packet.Target);
            Assert.Equal(RangeAttackAnimation.AttackRange3, packet.Animation);
            Assert.Equal(Spell.PoisonShot, packet.Spell);
            Assert.Equal(2, packet.Level);
        }

        [Fact]
        public void TurnAndPushed_CarryTheObjectAndFacing()
        {
            var ob = NewObject();
            ob.Direction = MirDirection.DownLeft;
            ob.CurrentLocation = new Point(6, 7);

            var turn = Assert.IsType<ServerPackets.ObjectTurn>(ActionPackets.Turn(ob));
            Assert.Equal(ob.ObjectID, turn.ObjectID);
            Assert.Equal(MirDirection.DownLeft, turn.Direction);
            Assert.Equal(new Point(6, 7), turn.Location);

            var pushed = Assert.IsType<ServerPackets.ObjectPushed>(ActionPackets.Pushed(ob));
            Assert.Equal(ob.ObjectID, pushed.ObjectID);
            Assert.Equal(new Point(6, 7), pushed.Location);
        }

        [Fact]
        public void HopAndDash_CarryTheDestinationAndDistance()
        {
            var ob = NewObject();
            ob.Direction = MirDirection.Left;
            ob.CurrentLocation = new Point(1, 1);

            var hop = Assert.IsType<ServerPackets.ObjectBackStep>(ActionPackets.BackStep(ob, new Point(2, 2), 3));
            Assert.Equal(new Point(2, 2), hop.Location);
            Assert.Equal(3, hop.Distance);
            Assert.Equal(ob.ObjectID, hop.ObjectID);

            var dash = Assert.IsType<ServerPackets.ObjectDash>(ActionPackets.Dash(ob, new Point(4, 4)));
            Assert.Equal(new Point(4, 4), dash.Location);

            var dashAttack = Assert.IsType<ServerPackets.ObjectDashAttack>(ActionPackets.DashAttack(ob, new Point(5, 5), 2));
            Assert.Equal(new Point(5, 5), dashAttack.Location);
            Assert.Equal(2, dashAttack.Distance);

            var failed = Assert.IsType<ServerPackets.ObjectDashFail>(ActionPackets.DashFail(ob));
            Assert.Equal(ob.CurrentLocation, failed.Location);
        }

        /// <summary>The player's own echoes have no object id: the client already knows which body it is.</summary>
        [Fact]
        public void ThePlayerEchoes_CarryDirectionAndCellOnly()
        {
            var cell = new Point(3, 3);

            Assert.Equal(MirDirection.Right, Assert.IsType<ServerPackets.UserDash>(ActionPackets.UserDash(MirDirection.Right, cell)).Direction);
            Assert.Equal(cell, Assert.IsType<ServerPackets.UserBackStep>(ActionPackets.UserBackStep(MirDirection.Right, cell)).Location);
            Assert.Equal(cell, Assert.IsType<ServerPackets.UserDashFail>(ActionPackets.UserDashFail(MirDirection.Right, cell)).Location);
            Assert.Equal(cell, Assert.IsType<ServerPackets.UserDashAttack>(ActionPackets.UserDashAttack(MirDirection.Right, cell)).Location);
        }

        private static TestMapObject NewObject() => new TestMapObject(new FakeWorldContext());
    }
}
