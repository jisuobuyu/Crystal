using System.Drawing;
using Server.Library.MirDatabase;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Xunit;
using Timer = Server.MirEnvir.Timer;

namespace Crystal.Tests
{
    internal sealed class FakeWorldContext : IWorldContext
    {
        private uint _nextId;

        public FakeWorldContext(long time = 1_000, uint firstId = 41, int randomSeed = 1234)
        {
            Time = time;
            _nextId = firstId;
            Random = new RandomProvider(randomSeed);
        }

        public long Time { get; set; }
        public DateTime Now => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Time);
        public RandomProvider Random { get; }

        public uint NextObjectId() => ++_nextId;

        public MonsterInfo GetMonsterInfo(int index) => null;

        public MonsterInfo GetMonsterInfo(string name, bool strict = false) => null;

        public PlayerObject GetPlayer(string name) => null;

        public PlayerObject GetPlayer(uint playerId) => null;

        public ItemInfo GetItemInfo(int index) => null;

        public ItemInfo GetItemInfo(string name) => null;

        public CharacterInfo GetCharacterInfo(string name) => null;

        public CharacterInfo GetCharacterInfo(int index) => null;

        public Map GetMap(int index) => null;

        public Map GetMap(string name, bool strict = true) => null;

        public Map GetMapByNameAndInstance(string name, int instanceValue = 0) => null;

        public int MonsterSpawns { get; private set; }

        public int MonsterDespawns { get; private set; }

        public void MonsterSpawned() => MonsterSpawns++;

        public void MonsterDespawned() => MonsterDespawns++;

        public ConquestObject ConquestByIndex(int index) => null;

        public LightSetting Lights { get; set; }

        public int OnlinePlayerCount => 0;

        public System.Collections.Generic.IEnumerable<PlayerObject> OnlinePlayers => System.Array.Empty<PlayerObject>();

        public bool HasTimer(string key) => false;

        public Server.MirEnvir.Timer TimerAt(string key) => null;

        public void SetTimer(string key, Server.MirEnvir.Timer timer) { }

        public void RemoveTimer(string key) { }

        public void BroadcastToAll(Packet packet) { }

        public void BroadcastToAll(SpeechView view) { }

        public int CountMapObjects(Func<MapObject, bool> match) => 0;

        public GuildObject GuildByIndex(int index) => null;

        public GuildObject GetGuild(string name) => null;

        public System.Collections.Generic.IEnumerable<GTMap> GuildTerritories => System.Array.Empty<GTMap>();

        public UserItem CreateFreshItem(ItemInfo info) => null;

        public UserItem CreateDropItem(ItemInfo info) => null;

        public bool DragonActive => false;

        public MonsterObject DragonLinkedMonster => null;

        public void DragonGainExp(int amount) { }

        public long DragonDeLevelTime { get; set; }

        public long DragonDeLevelDelay => 0;

        public bool HasMonsterScript => false;

        public void CallMonsterScript(MonsterObject monster, string call) { }

        public int GuildCount => 0;

        public GuildObject GuildAt(int index) => null;

        public bool GuildExists(int index) => false;

        public void AddGuildWar(GuildObject guild, GuildObject enemyGuild) { }

        public int GuildTerritoryCount => 0;

        public GTMap GuildTerritoryAt(int position) => null;

        public GTMap GuildTerritoryByIndex(int index) => null;

        public AuctionInfo FirstAuction => null;

        public void AddAuction(AuctionInfo auction) { }

        public void RemoveAuction(AuctionInfo auction) { }

        public bool HasAuction(AuctionInfo auction) => false;

        public System.Collections.Generic.IReadOnlyList<ItemInfo> Items => System.Array.Empty<ItemInfo>();

        public void AddPlayer(PlayerObject player) { }

        public PlayerObject PlayerAt(int index) => null;

        public void RemovePlayer(PlayerObject player) { }

        public void RegisterSpawned(MapObject obj) { }

        public void UnregisterSpawned(MapObject obj) { }

        public void RegisterSpell(SpellObject spell) { }

        public void UnregisterSpell(SpellObject spell) { }

        public SpellObject OtherPortal(SpellObject portal) => null;

        public int CountPortals(MapObject caster) => 0;

        public void RegisterHero(HeroObject hero) { }

        public void UnregisterHero(HeroObject hero) { }

        public HeroObject FindHero(int heroIndex) => null;

        public void RegisterNPC(NPCObject npc) { }

        public NPCObject NPCByObjectId(uint objectID) => null;

        public System.Collections.Generic.IEnumerable<NPCObject> BigMapNPCs(Map map) => System.Array.Empty<NPCObject>();

        public System.Collections.Generic.IReadOnlyList<MonsterInfo> MonsterInfos => System.Array.Empty<MonsterInfo>();

        public System.Collections.Generic.IReadOnlyList<ItemInfo> StartItems => System.Array.Empty<ItemInfo>();

        public ItemInfo GetRealItem(ItemInfo info, ushort level, MirClass mirClass) => null;

        public NPCInfo GetNPCInfo(int index) => null;

        public MapInfo GetMapInfo(int index) => null;

        public Map GetWorldMap(string name) => null;

        public NPCObject GetWorldMapNPC(string name) => null;

        public HeroInfo GetHeroInfo(int index) => null;

        public QuestInfo GetQuestInfo(int index) => null;

        public System.Collections.Generic.IReadOnlyList<QuestInfo> Quests => System.Array.Empty<QuestInfo>();

        public System.Collections.Generic.IReadOnlyList<RecipeInfo> Recipes => System.Array.Empty<RecipeInfo>();

        public uint DefaultNPCObjectID => 0;

        public int DefaultNPCScriptID => 0;

        public long ElapsedMilliseconds => 0;

        public Map GetMapByFileName(string fileName) => null;

        public int LoadVersion => 0;

        public int LoadCustomVersion => 0;

        public bool BindItem(UserItem item) => false;

        public UserItem CreateShopItem(ItemInfo info, ulong id) => null;

        public int NextScriptId() => 0;

        public void RegisterScript(int scriptId, NPCScript script) { }

        public void ClearCustomCommands() { }

        public void AddCustomCommand(string command) { }

        public NPCScript ScriptAt(int scriptId) => null;

        public NPCScript FindScript(uint loadedObjectID, string fileName) => null;

        public int AuctionCount => 0;

        public void MatchAuctions(Func<AuctionInfo, bool> match, System.Collections.Generic.List<AuctionInfo> results) { }

        public CharacterInfo GetArchivedCharacter(string name) => null;

        public void SaveArchivedCharacter(CharacterInfo character) { }

        public void AddCharacter(CharacterInfo character) { }

        public void RemoveCharacter(CharacterInfo character) { }

        public AccountInfo GetAccount(string accountID) => null;

        public AccountInfo GetAccountByCharacter(string name) => null;

        public bool AccountExists(string accountID) => false;

        public void MessageAccount(AccountInfo account, string message, ChatType type) { }

        public void MailCharacter(CharacterInfo character, UserItem item = null, uint gold = 0, int reason = 0, string customMessage = null) { }

        public uint NextMailId() => 0;

        public void RegisterHeroInfo(HeroInfo hero) { }

        public void RegisterGuildInfo(GuildInfo guild) { }

        public void RegisterGuild(GuildObject guild) { }

        public void DeleteGuild(GuildObject guild) { }

        public bool HasGuildWar(GuildObject guild, GuildObject enemyGuild) => false;

        public System.Collections.Generic.IReadOnlyList<DropInfo> AwakeningDrops => System.Array.Empty<DropInfo>();

        public System.Collections.Generic.IReadOnlyList<DropInfo> FishingDrops => System.Array.Empty<DropInfo>();

        public System.Collections.Generic.IReadOnlyList<DropInfo> StrongboxDrops => System.Array.Empty<DropInfo>();

        public System.Collections.Generic.IReadOnlyList<DropInfo> BlackstoneDrops => System.Array.Empty<DropInfo>();

        public void ReloadDrops() { }

        public void ReloadNPCs() { }

        public void ClearIpBlocks() { }

        public System.Collections.Generic.IReadOnlyList<string> CustomCommands => System.Array.Empty<string>();

        public System.Collections.Generic.IReadOnlyList<GameShopItem> GameShop => System.Array.Empty<GameShopItem>();

        public int GameshopPurchases(int gameShopIndex) => 0;

        public void SetGameshopPurchases(int gameShopIndex, int quantity) { }

        public void AddGameshopPurchases(int gameShopIndex, int quantity) { }

        public void UpdateRanking(CharacterInfo character) { }

        public void RemoveFromRanking(CharacterInfo character) { }

        public void PlayerCameOnline(PlayerObject player) { }

        public void PlayerWentOffline(PlayerObject player) { }

        public int DragonLevel => 0;

        public int DragonMaxLevel => 0;

        public bool HasStartPoints => false;

        public SafeZoneInfo RandomStartPoint() => null;

        public bool ReturnRentalItem(UserItem rentedItem, string ownerName, CharacterInfo rentingCharacter, bool removeNow = true) => false;

        public int RandomomRange(int count, int rate) => 0;

        public GuildBuffInfo FindGuildBuffInfo(int id) => null;

        public MonsterInfo GetMonsterInfo(int index, bool strict) => null;

        public MonsterInfo GetMonsterInfoByAI(int ai, int effect = -1) => null;

        public System.Collections.Generic.IEnumerable<MapObject> MapObjects(int mapIndex, ObjectType race) => System.Array.Empty<MapObject>();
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
        public override Packet GetInfo() => null;

        public Packet LastPacket { get; private set; }

        public int PacketCount { get; private set; }

        public override void Broadcast(Packet packet)
        {
            LastPacket = packet;
            PacketCount++;
        }

        public void Attack(AttackAnimation animation = AttackAnimation.Attack1) => BroadcastAttack(animation);

        public void RangeAttack(uint targetId = 0, RangeAttackAnimation animation = RangeAttackAnimation.AttackRange1) => BroadcastRangeAttack(targetId, animation);

        public void Walk() => BroadcastWalk();

        public void Run(MirDirection? direction = null, Point? location = null) => BroadcastRun(direction, location);

        public void Remove() => BroadcastRemove();

        public void Show() => BroadcastShow();

        public void Hide() => BroadcastHide();

        public void Died() => BroadcastDied();

        public void Turn() => BroadcastTurn();
    }

    /// <summary>
    /// The announcement helpers replaced hundreds of hand-built packets. A generated rewrite once left
    /// two of them calling themselves, which stacks over on the first step or swing, so these pin what
    /// each helper sends. See docs/adr/0007 and docs/adr/0015.
    /// </summary>
    public class AttackPacketShapeTests
    {
        [Fact]
        public void BroadcastAttack_SendsOnePacketCarryingTheObjectAndAnimation()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Up,
                CurrentLocation = new Point(11, 22),
            };

            mapObject.Attack(AttackAnimation.Attack4);

            var packet = Assert.IsType<ServerPackets.ObjectAttack>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Up, packet.Direction);
            Assert.Equal(new Point(11, 22), packet.Location);
            Assert.Equal(AttackAnimation.Attack4, packet.Animation);
        }

        [Fact]
        public void BroadcastRangeAttack_SendsOnePacketCarryingTheTargetAndAnimation()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Down,
                CurrentLocation = new Point(3, 4),
            };

            mapObject.RangeAttack(targetId: 77, animation: RangeAttackAnimation.AttackRange3);

            var packet = Assert.IsType<ServerPackets.ObjectRangeAttack>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Down, packet.Direction);
            Assert.Equal(new Point(3, 4), packet.Location);
            Assert.Equal(77u, packet.TargetID);
            Assert.Equal(RangeAttackAnimation.AttackRange3, packet.Animation);
        }

        [Fact]
        public void BroadcastWalk_SendsOneObjectWalk()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Left,
                CurrentLocation = new Point(5, 6),
            };

            mapObject.Walk();

            var packet = Assert.IsType<ServerPackets.ObjectWalk>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Left, packet.Direction);
            Assert.Equal(new Point(5, 6), packet.Location);
        }

        [Fact]
        public void BroadcastRun_SendsOneObjectRunAtTheDestination()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Up,
                CurrentLocation = new Point(1, 2),
            };

            mapObject.Run(MirDirection.Right, new Point(3, 4));

            var packet = Assert.IsType<ServerPackets.ObjectRun>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Right, packet.Direction);
            Assert.Equal(new Point(3, 4), packet.Location);
        }

        /// <summary>
        /// The names are only true if they name the actions the client plays: value N is the client's
        /// (N+1)th melee or ranged attack animation. Reordering either list would leave the names
        /// pointing at the wrong drawing, so the offsets are pinned here.
        /// </summary>
        [Fact]
        public void TheAnimationNamesFollowTheClientsAttackActionOrder()
        {
            Assert.Equal((int)((byte)MirAction.Attack2 - (byte)MirAction.Attack1), (int)AttackAnimation.Attack2);
            Assert.Equal((int)((byte)MirAction.Attack3 - (byte)MirAction.Attack1), (int)AttackAnimation.Attack3);
            Assert.Equal((int)((byte)MirAction.Attack4 - (byte)MirAction.Attack1), (int)AttackAnimation.Attack4);
            Assert.Equal((int)((byte)MirAction.Attack5 - (byte)MirAction.Attack1), (int)AttackAnimation.Attack5);

            Assert.Equal((int)((byte)MirAction.AttackRange2 - (byte)MirAction.AttackRange1), (int)RangeAttackAnimation.AttackRange2);
            Assert.Equal((int)((byte)MirAction.AttackRange3 - (byte)MirAction.AttackRange1), (int)RangeAttackAnimation.AttackRange3);
        }

        [Fact]
        public void BroadcastShowAndHide_NameThisObject()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            mapObject.Show();

            var shown = Assert.IsType<ServerPackets.ObjectShow>(mapObject.LastPacket);
            Assert.Equal(mapObject.ObjectID, shown.ObjectID);

            mapObject.Hide();

            var hidden = Assert.IsType<ServerPackets.ObjectHide>(mapObject.LastPacket);
            Assert.Equal(mapObject.ObjectID, hidden.ObjectID);
            Assert.Equal(2, mapObject.PacketCount);
        }

        [Fact]
        public void BroadcastRemove_SendsOneObjectRemove()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            mapObject.Remove();

            var packet = Assert.IsType<ServerPackets.ObjectRemove>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
        }

        [Fact]
        public void BroadcastDied_SendsOneObjectDiedAndMarksTamedObjects()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Left,
                CurrentLocation = new Point(5, 6),
            };

            mapObject.Died();

            var packet = Assert.IsType<ServerPackets.ObjectDied>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Left, packet.Direction);
            Assert.Equal(new Point(5, 6), packet.Location);
            Assert.Equal(0, packet.Type);
        }

        [Fact]
        public void BroadcastTurn_SendsOneObjectTurn()
        {
            var mapObject = new TestMapObject(new FakeWorldContext())
            {
                Direction = MirDirection.Right,
                CurrentLocation = new Point(7, 8),
            };

            mapObject.Turn();

            var packet = Assert.IsType<ServerPackets.ObjectTurn>(mapObject.LastPacket);

            Assert.Equal(1, mapObject.PacketCount);
            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(MirDirection.Right, packet.Direction);
            Assert.Equal(new Point(7, 8), packet.Location);
        }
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
        /// The NPC script evaluator used to reach the running server through a static shim. It now
        /// takes a context, so a segment can be built without one — which is what makes the script
        /// grammar testable at all.
        /// </summary>
        [Fact]
        public void NPCSegment_CanBeBuiltAgainstAFakeContext()
        {
            var context = new FakeWorldContext();

            var segment = new Server.MirObjects.NPCSegment(
                null,
                new System.Collections.Generic.List<string>(),
                new System.Collections.Generic.List<string>(),
                new System.Collections.Generic.List<string>(),
                new System.Collections.Generic.List<string>(),
                new System.Collections.Generic.List<string>(),
                context);

            Assert.NotNull(segment);
        }

        /// <summary>An object on nobody's side is nobody's ally.</summary>
        [Fact]
        public void IsFriendlyTarget_ByDefault_IsFalseForEitherAllyType()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            Assert.False(mapObject.IsFriendlyTarget((HumanObject)null));
            Assert.False(mapObject.IsFriendlyTarget((MonsterObject)null));
        }

        /// <summary>
        /// The health packet is a value the object produces, not something every caller assembles.
        /// A bare object has 1 of 1 health, so the percentage is 100.
        /// </summary>
        [Fact]
        public void ObjectHealthPacket_CarriesTheObjectsOwnHealth()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            var packet = Assert.IsType<ServerPackets.ObjectHealth>(mapObject.ObjectHealthPacket(7));

            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(100, packet.Percent);
            Assert.Equal(7, packet.Expire);
        }

        [Fact]
        public void ObjectEffectPacket_CarriesEffectAndTheOptionalFields()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            var plain = Assert.IsType<ServerPackets.ObjectEffect>(mapObject.ObjectEffectPacket(SpellEffect.Critical));

            Assert.Equal(mapObject.ObjectID, plain.ObjectID);
            Assert.Equal(SpellEffect.Critical, plain.Effect);
            Assert.Equal(0u, plain.EffectType);
            Assert.Equal(0u, plain.Time);
            Assert.Equal(0u, plain.DelayTime);

            var timed = Assert.IsType<ServerPackets.ObjectEffect>(mapObject.ObjectEffectPacket(SpellEffect.Stunned, 2, 1234, 500));

            Assert.Equal(2u, timed.EffectType);
            Assert.Equal(1234u, timed.Time);
            Assert.Equal(500u, timed.DelayTime);
        }

        [Fact]
        public void ObjectStruckPacket_CarriesTheAttackerID()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            var packet = Assert.IsType<ServerPackets.ObjectStruck>(mapObject.ObjectStruckPacket(77));

            Assert.Equal(mapObject.ObjectID, packet.ObjectID);
            Assert.Equal(77u, packet.AttackerID);

            Assert.Equal(0u, Assert.IsType<ServerPackets.ObjectStruck>(mapObject.ObjectStruckPacket(0)).AttackerID);
        }

        [Fact]
        public void ObjectMagicPacket_CarriesTargetCastAndLevel()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            var plain = Assert.IsType<ServerPackets.ObjectMagic>(mapObject.ObjectMagicPacket(Spell.FireBall));

            Assert.Equal(mapObject.ObjectID, plain.ObjectID);
            Assert.Equal(Spell.FireBall, plain.Spell);
            Assert.Equal(0u, plain.TargetID);
            Assert.False(plain.Cast);
            Assert.Equal(0, plain.Level);

            var aimed = Assert.IsType<ServerPackets.ObjectMagic>(mapObject.ObjectMagicPacket(Spell.Poisoning, mapObject, true, 3));

            Assert.Equal(mapObject.ObjectID, aimed.TargetID);
            Assert.Equal(mapObject.CurrentLocation, aimed.Target);
            Assert.True(aimed.Cast);
            Assert.Equal(3, aimed.Level);
        }

        /// <summary>Nothing that cannot be shoved moves.</summary>
        [Fact]
        public void Pushed_ByDefault_StaysPut()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            Assert.Equal(0, mapObject.Pushed(null, MirDirection.Up, 3));
        }

        /// <summary>
        /// The remaining defaults are inert: an object that cannot die, be poisoned, store a
        /// delayed action or hold a conversation is not disturbed by being told about one.
        /// </summary>
        [Fact]
        public void RemainingDefaults_AreInert()
        {
            var mapObject = new TestMapObject(new FakeWorldContext());

            mapObject.Die();
            mapObject.ApplyPoison(null);
            mapObject.Process(null);
            mapObject.ReceiveChat("hello", ChatType.System);
            mapObject.SendHealth(null);

            Assert.False(mapObject.Dead);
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
        /// These four can never be hit, die, be shoved or hold a conversation, so they must inherit
        /// the answers rather than restate them. If one of them grows its own override again, it is
        /// either a real behaviour change or a stub creeping back in — both worth a failing test.
        /// </summary>
        [Theory]
        [InlineData(typeof(ItemObject))]
        [InlineData(typeof(DecoObject))]
        [InlineData(typeof(NPCObject))]
        [InlineData(typeof(SpellObject))]
        public void UntouchableTypes_InheritTheirAnswers(Type type)
        {
            var inherited = InertDefaults().Select(Signature).ToHashSet();

            var declared = type
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Select(Signature)
                .Where(inherited.Contains)
                .ToList();

            Assert.Empty(declared);
        }

        /// <summary>
        /// The members these types should be inheriting. <c>Process()</c> (the per-tick work) is not
        /// one of them: an item really does tick itself out of existence. <c>AddBuff</c> is not
        /// either: the base implementation is real behaviour, not an inert default.
        /// </summary>
        private static IEnumerable<System.Reflection.MethodInfo> InertDefaults()
        {
            var names = new[] { "Attacked", "IsAttackTarget", "IsFriendlyTarget", "Struck", "Die", "Pushed", "SendHealth", "ReceiveChat", "ApplyPoison", "Process" };

            return typeof(MapObject)
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Where(method => names.Contains(method.Name))
                .Where(method => method.Name != "Process" || method.GetParameters().Length > 0);
        }

        private static string Signature(System.Reflection.MethodInfo method)
        {
            return method.Name + "(" + string.Join(",", method.GetParameters().Select(parameter => parameter.ParameterType.Name)) + ")";
        }

        /// <summary>
        /// The questions every map object must answer must be answerable without a subclass.
        /// Anything that cannot be hit, die, be pushed, be poisoned or hold a conversation has a
        /// sensible answer, so forcing every leaf to write one was only busywork. A concrete
        /// dispatcher such as <c>IsAttackTarget(MapObject)</c> is fine — it only has to have a body.
        /// </summary>
        [Theory]
        [InlineData(nameof(MapObject.Attacked))]
        [InlineData(nameof(MapObject.IsAttackTarget))]
        [InlineData(nameof(MapObject.IsFriendlyTarget))]
        [InlineData(nameof(MapObject.Struck))]
        [InlineData(nameof(MapObject.Die))]
        [InlineData(nameof(MapObject.Pushed))]
        [InlineData(nameof(MapObject.SendHealth))]
        [InlineData(nameof(MapObject.ReceiveChat))]
        [InlineData(nameof(MapObject.ApplyPoison))]
        [InlineData(nameof(MapObject.Process))]
        public void MapObject_AnswersWithoutASubclass(string member)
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
