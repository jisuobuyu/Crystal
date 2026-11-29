using System.Reflection;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// These tests drive the process-wide <c>Envir.Main</c> (item ids, the shop list, the character
    /// list) and one of them flips <c>Packet.IsServer</c>, so they must not run beside anything else.
    /// </summary>
    [CollectionDefinition("Envir", DisableParallelization = true)]
    public class EnvirCollection
    {
    }

    /// <summary>
    /// A <see cref="PlayerObject"/> with no constructor run, so a flow can be driven without a
    /// database, a map or a socket. <c>Enqueue</c> and <c>ReceiveChat</c> record instead of sending,
    /// which is how a two-sided flow's routing is asserted.
    /// </summary>
    internal sealed class TestPlayer : PlayerObject
    {
        public List<Packet> Packets;
        public List<string> Chats;

        public override void Enqueue(Packet packet) => Packets.Add(packet);

        public override void ReceiveChat(string text, ChatType type) => Chats.Add(text);

        /// <summary>
        /// Skipped: the real one walks equipment, item sets, skills and class base stats, none of
        /// which an uninitialised object has. The rules under test never read the totals.
        /// </summary>
        public override void RefreshStats() { }

        public void AddForTest(UserItem item) => AddItem(item);
    }

    /// <summary>
    /// Builds the objects the headless flows need. Everything here exists because
    /// <c>GetUninitializedObject</c> skips the constructors that would have set these fields.
    /// </summary>
    internal static class Headless
    {
        private static readonly FieldInfo ContextField =
            typeof(MapObject).GetField("Context", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo ScriptContextField =
            typeof(NPCScript).GetField("_context", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// A player wired to the running server as its world context — which is what these cases
        /// want, since they drive the production handlers.
        /// </summary>
        public static TestPlayer Player()
        {
            var player = (TestPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestPlayer));

            player.Packets = new();
            player.Chats = new();
            player.Info = new CharacterInfo { Index = 1, Name = "Headless", Level = 50 };
            player.Account = new AccountInfo { Gold = 1000 };
            player.Info.AccountInfo = player.Account;
            player.Info.Mount = new MountInfo(player);
            player.Stats = new Stats { [Stat.BagWeight] = int.MaxValue };
            player.Report = new Reporting(player);

            // The trust merchant keeps its current page here; the skipped constructor would have made it.
            player.Search = new();

            ContextField.SetValue(player, Envir.Main);

            // A freshly created id must not collide with an id already sitting in a test grid, or the
            // result depends on which test ran first.
            Envir.Main.NextUserItemID = 10_000;

            return player;
        }

        /// <summary>A second player, distinct by index and name.</summary>
        public static TestPlayer Player(int index, string name)
        {
            var player = Player();
            player.Info.Index = index;
            player.Info.Name = name;

            return player;
        }

        /// <summary>An NPC script with its injected context, which its constructor would have set.</summary>
        public static NPCScript Script()
        {
            var script = (NPCScript)RuntimeHelpers.GetUninitializedObject(typeof(NPCScript));
            ScriptContextField.SetValue(script, Envir.Main);

            return script;
        }

        public static void AtNPC(TestPlayer player, string key)
        {
            var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
            npc.Info = new NPCInfo();

            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            map.Info = new MapInfo();
            map.NPCs = new List<NPCObject> { npc };

            // The skipped constructor would have made these; broadcasting walks the player list.
            map.Players = new List<PlayerObject>();

            player.CurrentMap = map;
            player.NPCObjectID = npc.ObjectID;
            player.NPCPage = new NPCPage(key);
        }

        /// <summary>
        /// Puts characters in the world's character list, which is where a lookup by married id
        /// goes. Dispose to take them out again: that list is process-wide too.
        /// </summary>
        public static IDisposable Known(params CharacterInfo[] characters)
        {
            foreach (var character in characters) Envir.Main.CharacterList.Add(character);

            return new CharacterRegistration(characters);
        }

        /// <summary>Two adjacent players facing each other, which trades and rentals require.</summary>
        public static void Facing(TestPlayer first, TestPlayer second)
        {
            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            map.Info = new MapInfo();

            first.CurrentMap = map;
            second.CurrentMap = map;

            first.Info.CurrentLocation = new(0, 0);
            second.Info.CurrentLocation = new(0, 1);

            first.Info.Direction = MirDirection.Down;
            second.Info.Direction = MirDirection.Up;
        }

        /// <summary>
        /// The same two players, but now on a map with cells under their feet and registered with the
        /// world, so a flow that looks its target up by name — asking somebody to trade does — can
        /// find one. Dispose to unregister: the player list is process-wide and these cases share it.
        /// </summary>
        public static IDisposable Arena(params TestPlayer[] players)
        {
            if (players.Length > 1) Facing(players[0], players[1]);

            var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));

            map.Info = new MapInfo();
            map.Width = 8;
            map.Height = 8;
            map.Cells = new Cell[8, 8];

            for (int x = 0; x < map.Width; x++)
                for (int y = 0; y < map.Height; y++)
                    map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };

            foreach (var player in players)
            {
                var at = player.Info.CurrentLocation;

                player.CurrentMap = map;

                map.Cells[at.X, at.Y].Objects.Add(player);
                Envir.Main.Players.Add(player);
            }

            return new WorldRegistration(players);
        }
    }

    /// <summary>Undoes <see cref="Headless.Arena"/>: the players leave the world again.</summary>
    internal sealed class WorldRegistration : IDisposable
    {
        private readonly PlayerObject[] _players;

        public WorldRegistration(PlayerObject[] players)
        {
            _players = players;
        }

        public void Dispose()
        {
            foreach (var player in _players) Envir.Main.Players.Remove(player);
        }
    }

    /// <summary>Undoes <see cref="Headless.Known"/>.</summary>
    internal sealed class CharacterRegistration : IDisposable
    {
        private readonly CharacterInfo[] _characters;

        public CharacterRegistration(CharacterInfo[] characters)
        {
            _characters = characters;
        }

        public void Dispose()
        {
            foreach (var character in _characters) Envir.Main.CharacterList.Remove(character);
        }
    }
}
