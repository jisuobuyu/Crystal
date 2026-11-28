using System.Drawing;
using Server.MirEnvir;
using Server.MirObjects;
using Xunit;

namespace Crystal.Tests
{
    internal sealed class FakeWorldContext : IWorldContext
    {
        private uint _nextId;

        public FakeWorldContext(long time = 1_000, uint firstId = 41)
        {
            Time = time;
            _nextId = firstId;
        }

        public long Time { get; set; }
        public RandomProvider Random { get; } = new RandomProvider();

        public uint NextObjectId() => ++_nextId;
    }

    /// <summary>
    /// A map object with every abstract member stubbed, so the base class can be built outside the
    /// server. Its only purpose is to prove the context seam is real; extend it if other tests need
    /// a plain map object.
    /// </summary>
    internal sealed class TestMapObject : MapObject
    {
        public TestMapObject(IWorldContext context) : base(context)
        {
        }

        public long ObservedTime => Context.Time;

        public override ObjectType Race => ObjectType.None;
        public override string Name { get; set; } = "Test";
        public override int CurrentMapIndex { get; set; }
        public override Point CurrentLocation { get; set; }
        public override MirDirection Direction { get; set; }
        public override ushort Level { get; set; }
        public override int Health => 1;
        public override int MaxHealth => 1;

        public override void SetOperateTime() { }
        public override void Process(DelayedAction action) { }
        public override bool IsFriendlyTarget(HumanObject ally) => false;
        public override bool IsFriendlyTarget(MonsterObject ally) => false;
        public override void ReceiveChat(string text, ChatType type) { }
        public override Packet GetInfo() => null;
        public override void ApplyPoison(Poison p, MapObject Caster = null, bool NoResist = false, bool ignoreDefence = true) { }
        public override void Die() { }
        public override int Pushed(MapObject pusher, MirDirection dir, int distance) => 0;
        public override void SendHealth(HumanObject player) { }
    }

    /// <summary>
    /// Before this seam existed, a map object could only be born by reading the running server's
    /// static object-id counter, so nothing in the object model could be built in a test.
    /// </summary>
    public class WorldContextTests
    {
        [Fact]
        public void Construction_TakesItsIdFromTheInjectedContext()
        {
            var context = new FakeWorldContext(firstId: 41);

            var first = new TestMapObject(context);
            var second = new TestMapObject(context);

            Assert.Equal(42u, first.ObjectID);
            Assert.Equal(43u, second.ObjectID);
        }

        [Fact]
        public void TwoContexts_DoNotShareIds()
        {
            var first = new TestMapObject(new FakeWorldContext(firstId: 100));
            var second = new TestMapObject(new FakeWorldContext(firstId: 500));

            Assert.Equal(101u, first.ObjectID);
            Assert.Equal(501u, second.ObjectID);
        }

        [Fact]
        public void Object_ReadsTimeFromTheContextItWasGiven()
        {
            var context = new FakeWorldContext(time: 12_345);

            var mapObject = new TestMapObject(context);

            Assert.Equal(12_345, mapObject.ObservedTime);

            context.Time = 999;

            Assert.Equal(999, mapObject.ObservedTime);
        }

        /// <summary>
        /// Items, spells, decorations, NPCs and guards cannot be hit, so they inherit this default
        /// instead of each throwing from both overloads.
        /// </summary>
        [Fact]
        public void Attacked_ByDefault_TakesNoDamageFromEitherAttackerType()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            Assert.Equal(0, mapObject.Attacked((HumanObject)null, 500));
            Assert.Equal(0, mapObject.Attacked((MonsterObject)null, 500));
        }

        /// <summary>Nothing that inherits the default can be aimed at, so it says so.</summary>
        [Fact]
        public void IsAttackTarget_ByDefault_IsFalseForEitherAttackerType()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            Assert.False(mapObject.IsAttackTarget((HumanObject)null));
            Assert.False(mapObject.IsAttackTarget((MonsterObject)null));
        }

        /// <summary>Nothing that inherits the default can be hit, so nothing lands.</summary>
        [Fact]
        public void Struck_ByDefault_TakesNoDamage()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            Assert.Equal(0, mapObject.Struck(500));
        }

        /// <summary>
        /// The defaults must not swallow the real combat logic: the two types that can be hit and
        /// take damage still answer all three questions themselves.
        /// </summary>
        [Theory]
        [InlineData(typeof(HumanObject))]
        [InlineData(typeof(MonsterObject))]
        public void RealCombatTypes_KeepTheirOwnCombatAnswers(Type type)
        {
            var declared = type
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Select(method => method.Name)
                .ToList();

            Assert.Contains("Attacked", declared);
            Assert.Contains("IsAttackTarget", declared);
            Assert.Contains("Struck", declared);
        }

        /// <summary>
        /// These four can never be hit, so they must inherit the answers rather than restate them.
        /// If one of them grows its own override again, it is either a real behaviour change or a
        /// stub creeping back in — both worth a failing test.
        /// </summary>
        [Theory]
        [InlineData(typeof(ItemObject))]
        [InlineData(typeof(DecoObject))]
        [InlineData(typeof(NPCObject))]
        [InlineData(typeof(SpellObject))]
        public void UntouchableTypes_InheritTheirCombatAnswers(Type type)
        {
            var declared = type
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Select(method => method.Name)
                .ToList();

            Assert.DoesNotContain("Attacked", declared);
            Assert.DoesNotContain("IsAttackTarget", declared);
            Assert.DoesNotContain("Struck", declared);
        }

        /// <summary>
        /// The three combat questions must be answerable without a subclass. Anything that cannot
        /// be hit has a sensible answer, so forcing every leaf to write one was only busywork. A
        /// concrete dispatcher such as <c>IsAttackTarget(MapObject)</c> is fine — it only has to
        /// have a body.
        /// </summary>
        [Theory]
        [InlineData(nameof(MapObject.Attacked))]
        [InlineData(nameof(MapObject.IsAttackTarget))]
        [InlineData(nameof(MapObject.Struck))]
        public void MapObject_AnswersCombatQuestionsWithoutASubclass(string member)
        {
            var declared = typeof(MapObject)
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Where(method => method.Name == member)
                .ToList();

            Assert.NotEmpty(declared);
            Assert.All(declared, method => Assert.False(method.IsAbstract, member + " should have a default body"));
        }
    }
}
