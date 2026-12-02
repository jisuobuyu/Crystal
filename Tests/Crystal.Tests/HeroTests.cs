using System.Runtime.CompilerServices;
using ClientPackets;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Items;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The hero panel's three settings. The auto-potion figure and the behaviour are echoed straight
    /// off the request; the auto-potion item is not, because an item that no longer exists is
    /// replaced by zero on the way in.
    /// </summary>
    [Collection("Envir")]
    public class HeroTests
    {
        /// <summary>
        /// A player with a hero, built without the constructor that would build a whole character.
        /// Only the parts these three settings read are needed: the hero's info and the owner.
        /// </summary>
        private static TestPlayer WithHero(out HeroInfo heroInfo)
        {
            var player = Headless.Player(1, "Summoner");

            heroInfo = (HeroInfo)RuntimeHelpers.GetUninitializedObject(typeof(HeroInfo));
            heroInfo.AutoPot = true;

            player.Hero = (HeroObject)RuntimeHelpers.GetUninitializedObject(typeof(HeroObject));
            player.Hero.HInfo = heroInfo;
            player.Hero.Owner = player;

            return player;
        }

        /// <summary>A potion the client can name, so that naming it is not silently turned into zero.</summary>
        private static IDisposable Potion(out int index)
        {
            var info = new ItemInfo { Index = 7001, Name = "HeroPotion", Type = ItemType.Potion, Weight = 1 };
            Envir.Main.ItemInfoList.Add(info);
            index = info.Index;

            return new Registration(() => Envir.Main.ItemInfoList.Remove(info));
        }

        private sealed class Registration : IDisposable
        {
            private readonly Action _undo;

            public Registration(Action undo)
            {
                _undo = undo;
            }

            public void Dispose()
            {
                _undo();
            }
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult SetAutoPotValue(TestPlayer player, Stat stat, uint value)
        {
            var result = player.SetAutoPotValue(stat, value);

            if (!result.Silent)
                player.Enqueue(new S.SetAutoPotValue { Stat = stat, Value = value });

            return result;
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult SetAutoPotItem(TestPlayer player, MirGridType grid, int itemIndex)
        {
            var result = player.SetAutoPotItem(grid, itemIndex);
            ItemEffectPresenter.Apply(player, result);

            return result;
        }

        /// <summary>The connection's handler, minus the socket.</summary>
        private static OperationResult SetHeroBehaviour(TestPlayer player, HeroBehaviour behaviour)
        {
            var result = player.SetHeroBehaviour(behaviour);

            if (!result.Silent)
                player.Enqueue(new S.SetHeroBehaviour { Behaviour = behaviour });

            return result;
        }

        [Fact]
        public void SettingTheAutoPotionFigureStoresItAndEchoesTheRequest()
        {
            var player = WithHero(out var heroInfo);

            var result = SetAutoPotValue(player, Stat.HP, 50);

            Assert.True(result.Success);
            Assert.Equal(50, heroInfo.AutoHPPercent);

            var echo = Assert.Single(player.Packets.OfType<S.SetAutoPotValue>());

            Assert.Equal(Stat.HP, echo.Stat);
            Assert.Equal(50u, echo.Value);
        }

        [Fact]
        public void TheAutoPotionFigureIsClampedButTheEchoIsNot()
        {
            var player = WithHero(out var heroInfo);

            SetAutoPotValue(player, Stat.MP, 200);

            Assert.Equal(99, heroInfo.AutoMPPercent);

            // The client shows the figure it asked for; the server is the one that caps it.
            Assert.Equal(200u, Assert.Single(player.Packets.OfType<S.SetAutoPotValue>()).Value);
        }

        [Fact]
        public void SettingTheAutoPotionFigureWithoutAHeroIsNotAnswered()
        {
            var player = Headless.Player(1, "Summoner");

            var result = SetAutoPotValue(player, Stat.HP, 50);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoHeroSpawned, result.Reason);
            Assert.Empty(player.Packets.OfType<S.SetAutoPotValue>());
        }

        [Fact]
        public void SettingTheAutoPotionFigureWithAutoPotionOffIsNotAnswered()
        {
            var player = WithHero(out var heroInfo);
            heroInfo.AutoPot = false;

            var result = SetAutoPotValue(player, Stat.HP, 50);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.AutoPotDisabled, result.Reason);
        }

        [Fact]
        public void SettingTheAutoPotionItemStoresItAndEchoesIt()
        {
            var player = WithHero(out var heroInfo);

            using (Potion(out var index))
            {
                var result = SetAutoPotItem(player, MirGridType.HeroHPItem, index);

                Assert.True(result.Success);
                Assert.Equal(index, heroInfo.HPItemIndex);

                var echo = Assert.Single(player.Packets.OfType<S.SetAutoPotItem>());

                Assert.Equal(MirGridType.HeroHPItem, echo.Grid);
                Assert.Equal(index, echo.ItemIndex);
            }
        }

        /// <summary>
        /// An item the server does not know is dropped rather than stored, so the echo has to say
        /// zero — the request said otherwise.
        /// </summary>
        [Fact]
        public void NamingAnItemThatDoesNotExistClearsTheChoice()
        {
            var player = WithHero(out var heroInfo);

            var result = SetAutoPotItem(player, MirGridType.HeroMPItem, 424242);

            Assert.True(result.Success);
            Assert.Equal(0, heroInfo.MPItemIndex);
            Assert.Equal(0, Assert.Single(player.Packets.OfType<S.SetAutoPotItem>()).ItemIndex);
        }

        [Fact]
        public void SettingTheAutoPotionItemWithoutAHeroIsNotAnswered()
        {
            var player = Headless.Player(1, "Summoner");

            var result = SetAutoPotItem(player, MirGridType.HeroHPItem, 7001);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoHeroSpawned, result.Reason);
            Assert.Empty(player.Packets.OfType<S.SetAutoPotItem>());
        }

        [Fact]
        public void ChangingTheBehaviourStoresItAndTellsTheClient()
        {
            var player = WithHero(out _);

            var result = SetHeroBehaviour(player, HeroBehaviour.Follow);

            Assert.True(result.Success);
            Assert.Equal(HeroBehaviour.Follow, player.Info.HeroBehaviour);
            Assert.Equal(HeroBehaviour.Follow, Assert.Single(player.Packets.OfType<S.SetHeroBehaviour>()).Behaviour);
        }

        [Fact]
        public void ChangingTheBehaviourToTheSameOneIsNotAnswered()
        {
            var player = WithHero(out _);
            player.Info.HeroBehaviour = HeroBehaviour.Attack;

            var result = SetHeroBehaviour(player, HeroBehaviour.Attack);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.BehaviourUnchanged, result.Reason);
            Assert.Empty(player.Packets.OfType<S.SetHeroBehaviour>());
        }

        [Fact]
        public void ChangingTheBehaviourWithoutAHeroIsNotAnswered()
        {
            var player = Headless.Player(1, "Summoner");

            var result = SetHeroBehaviour(player, HeroBehaviour.Follow);

            Assert.False(result.Success);
            Assert.True(result.Silent);
            Assert.Equal(ItemActionReason.NoHeroSpawned, result.Reason);
            Assert.Equal(HeroBehaviour.Attack, player.Info.HeroBehaviour);
        }

        /// <summary>
        /// Rotating the roster tells the client which entry moved, then what happened to the hero on
        /// the map — here nothing, because the rotated-in hero was not spawned.
        /// </summary>
        [Fact]
        public void RotatingTheHeroRosterTellsTheClientWhichEntryMoved()
        {
            var player = Headless.Player(1, "Summoner");

            // The parameterless CharacterInfo constructor leaves the roster null; a real one is built
            // by the login that creates it.
            player.Info.Heroes = new HeroInfo[3];
            player.Info.Heroes[1] = (HeroInfo)RuntimeHelpers.GetUninitializedObject(typeof(HeroInfo));

            player.ChangeHero(1);

            Assert.Same(player.Info.Heroes[0], player.CurrentHero);

            var rotated = Assert.Single(player.Packets.OfType<S.ChangeHero>());
            Assert.Equal(0, rotated.FromIndex);

            var state = Assert.Single(player.Packets.OfType<S.UpdateHeroSpawnState>());
            Assert.Equal(HeroSpawnState.Unsummoned, state.State);
        }

        [Fact]
        public void RotatingToASlotThatDoesNotExistIsNotAnswered()
        {
            var player = Headless.Player(1, "Summoner");
            player.Info.Heroes = new HeroInfo[3];

            player.ChangeHero(player.Info.Heroes.Length);

            Assert.Empty(player.Packets.OfType<S.ChangeHero>());
            Assert.Empty(player.Packets.OfType<S.UpdateHeroSpawnState>());
        }

        /// <summary>
        /// Every answer the creation window can get, and the number the client switches on. The
        /// numbers live in one table in the presenter; this is what keeps the table honest.
        /// </summary>
        [Fact]
        public void EveryHeroCreationOutcomeReachesTheClientAsItsOwnCode()
        {
            (HeroCreationOutcome Outcome, byte Code)[] answers =
            {
                (HeroCreationOutcome.Disabled, 0),
                (HeroCreationOutcome.NameNotAcceptable, 1),
                (HeroCreationOutcome.GenderUnavailable, 2),
                (HeroCreationOutcome.ClassUnavailable, 3),
                (HeroCreationOutcome.LimitReached, 4),
                (HeroCreationOutcome.NameTaken, 5),
                (HeroCreationOutcome.NoBagSpace, 6),
                (HeroCreationOutcome.Created, 10),
            };

            var player = Headless.Player(1, "Summoner");

            foreach (var (outcome, code) in answers)
            {
                ViewPresenter.HeroCreation(player, new HeroCreationView { Outcome = outcome });

                Assert.Equal(code, Assert.Single(player.Packets.OfType<S.NewHero>()).Result);
                player.Packets.Clear();
            }
        }

        /// <summary>A request that passes every check the world can make, so that only the player's own can refuse it.</summary>
        private static NewHero Request(string name = "Sidekick")
        {
            return new NewHero { Name = name, Class = MirClass.Warrior, Gender = MirGender.Male };
        }

        /// <summary>
        /// A player whose hero roster works: the parameterless character constructor leaves it null, and
        /// a real one is built by the login that creates it.
        /// </summary>
        private static TestPlayer Summoner(int maximumHeroes = 4)
        {
            var player = Headless.Player(1, "Summoner");
            player.Info.MaximumHeroCount = maximumHeroes;
            player.Info.Heroes = new HeroInfo[maximumHeroes];

            return player;
        }

        /// <summary>Ask, then read the number the client would have switched on. Null means nothing was answered.</summary>
        private static byte? Answer(TestPlayer player, NewHero request)
        {
            player.NewHero(request);

            return player.Packets.OfType<S.NewHero>().LastOrDefault()?.Result;
        }

        [Fact]
        public void CreatingHeroesWhenTheServerDoesNotAllowItIsRefused()
        {
            var allow = Settings.AllowNewHero;
            Settings.AllowNewHero = false;

            try
            {
                Assert.Equal((byte?)0, Answer(Summoner(), Request()));
            }
            finally
            {
                Settings.AllowNewHero = allow;
            }
        }

        [Fact]
        public void AHeroNameTheServerWillNotAcceptIsRefused()
        {
            Assert.Equal((byte?)1, Answer(Summoner(), Request("!!")));
        }

        /// <summary>
        /// The per-class switches are sized when the settings file is read, and a test server never
        /// reads one, so it starts with an empty array. Here they are all on, as a default server has
        /// them.
        /// </summary>
        private static IDisposable ClassSwitches()
        {
            var saved = Settings.Hero_CanCreateClass;
            Settings.Hero_CanCreateClass = new[] { true, true, true, true, true };

            return new Registration(() => Settings.Hero_CanCreateClass = saved);
        }

        [Fact]
        public void AHeroNameAnotherCharacterAlreadyHasIsRefused()
        {
            var taken = new CharacterInfo { Index = 90, Name = "Sidekick" };
            Envir.Main.CharacterList.Add(taken);

            using (ClassSwitches())
            {
                try
                {
                    Assert.Equal((byte?)5, Answer(Summoner(), Request()));
                }
                finally
                {
                    Envir.Main.CharacterList.Remove(taken);
                }
            }
        }

        /// <summary>
        /// The roster is full, so nothing is created — the check that used to be four lines of packet
        /// construction in the middle of the flow.
        /// </summary>
        [Fact]
        public void ARequestForAnotherHeroWhenTheRosterIsFullIsRefused()
        {
            using (ClassSwitches())
            {
                Assert.Equal((byte?)4, Answer(Summoner(maximumHeroes: 0), Request()));
            }
        }

        /// <summary>
        /// A hero seal is in play and the bag has no room for it, so the hero is not created — the
        /// other refusal that used to be a bare number in the middle of the flow.
        /// </summary>
        [Fact]
        public void AHeroSealWithNowhereToGoIsRefused()
        {
            var seal = new ItemInfo { Index = 7100, Name = "HeroSeal", Type = ItemType.Potion, Weight = 1 };
            Envir.Main.ItemInfoList.Add(seal);

            var name = Settings.HeroSealItemName;
            Settings.HeroSealItemName = seal.Name;

            using (ClassSwitches())
            {
                try
                {
                    var player = Summoner();
                    player.Info.Inventory = new UserItem[0];

                    Assert.Equal((byte?)6, Answer(player, Request()));
                }
                finally
                {
                    Settings.HeroSealItemName = name;
                    Envir.Main.ItemInfoList.Remove(seal);
                }
            }
        }
        /// <summary>
        /// A hero's spell toggle is drawn in its owner's window, and the client has had a Hero branch
        /// for this packet as long as the packet has existed — but the hero's forwarding list never
        /// carried it, so it never arrived. The type names the owner now.
        /// </summary>
        [Fact]
        public void AHerosSpellToggleReachesItsOwner()
        {
            var player = WithHero(out _);

            ViewPresenter.SpellToggle(player.Hero.ClientPlayer, new SpellToggleView
            {
                ObjectID = player.Hero.ObjectID,
                Spell = Spell.FlamingSword,
                CanUse = true
            });

            var packet = Assert.Single(player.Packets.OfType<S.SpellToggle>());
            Assert.Equal(Spell.FlamingSword, packet.Spell);
            Assert.True(packet.CanUse);
        }
    }
}
