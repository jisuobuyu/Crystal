using Server.Library.MirDatabase;
using Server.MirObjects;
using Server.MirDatabase;

namespace Server.MirEnvir
{
    /// <summary>
    /// The part of the world a map object needs to exist: the clock it reads, the random source it
    /// rolls against, and the id it is given at birth. Narrow on purpose — an object holding this
    /// can be built without a running server. See docs/adr/0005-map-object-context.md.
    /// </summary>
    public interface IWorldContext
    {
        long Time { get; }

        /// <summary>The same instant as <see cref="Time"/>, as a calendar date.</summary>
        DateTime Now { get; }

        RandomProvider Random { get; }
        uint NextObjectId();

        /// <summary>Monster definitions, for the AI that has to know what it is fighting.</summary>
        MonsterInfo GetMonsterInfo(int index);

        /// <inheritdoc cref="GetMonsterInfo(int)"/>
        MonsterInfo GetMonsterInfo(string name, bool strict = false);

        /// <summary>Online players, for the code that has to find one by name or id.</summary>
        PlayerObject GetPlayer(string name);

        /// <inheritdoc cref="GetPlayer(string)"/>
        PlayerObject GetPlayer(uint playerId);

        /// <summary>Item definitions, for anything that has to name or build an item.</summary>
        ItemInfo GetItemInfo(int index);

        /// <inheritdoc cref="GetItemInfo(int)"/>
        ItemInfo GetItemInfo(string name);

        /// <summary>Character records, for the code that has to look at another character's data.</summary>
        CharacterInfo GetCharacterInfo(string name);

        /// <inheritdoc cref="GetCharacterInfo(string)"/>
        CharacterInfo GetCharacterInfo(int index);

        /// <summary>Maps, by index or by file name.</summary>
        Map GetMap(int index);

        /// <inheritdoc cref="GetMap(int)"/>
        Map GetMap(string name, bool strict = true);

        /// <summary>A named map instance, which is how dungeons are addressed.</summary>
        Map GetMapByNameAndInstance(string name, int instanceValue = 0);

        /// <summary>
        /// Keeps the world's monster tally right. The object model adjusts it when a monster appears
        /// or dies; it must not be able to read or set the tally directly.
        /// </summary>
        void MonsterSpawned();

        /// <inheritdoc cref="MonsterSpawned"/>
        void MonsterDespawned();

        /// <summary>The conquest with this index, or null. Every caller looked it up the same way.</summary>
        ConquestObject ConquestByIndex(int index);

        /// <summary>How bright the world is right now.</summary>
        LightSetting Lights { get; }

        /// <summary>How many players are online, and who they are.</summary>
        int OnlinePlayerCount { get; }

        /// <inheritdoc cref="OnlinePlayerCount"/>
        System.Collections.Generic.IEnumerable<PlayerObject> OnlinePlayers { get; }

        /// <summary>Named timers, which NPC scripts use as their only clock.</summary>
        bool HasTimer(string key);

        /// <inheritdoc cref="HasTimer"/>
        Timer TimerAt(string key);

        /// <inheritdoc cref="HasTimer"/>
        void SetTimer(string key, Timer timer);

        /// <inheritdoc cref="HasTimer"/>
        void RemoveTimer(string key);

        /// <summary>A message to everyone online.</summary>
        void BroadcastToAll(Packet packet);

        /// <summary>How many live objects match, without handing out the object list.</summary>
        int CountMapObjects(Func<MapObject, bool> match);

        /// <summary>A guild by its index, or null.</summary>
        GuildObject GuildByIndex(int index);

        /// <summary>A guild by its name, or null.</summary>
        GuildObject GetGuild(string name);

        /// <summary>Guild territories, for the pages that read them.</summary>
        System.Collections.Generic.IEnumerable<GTMap> GuildTerritories { get; }

        /// <summary>Builds an item. Item construction is the world's job, not the caller's.</summary>
        UserItem CreateFreshItem(ItemInfo info);

        /// <inheritdoc cref="CreateFreshItem"/>
        UserItem CreateDropItem(ItemInfo info);

        /// <summary>Whether a dragon system is running at all.</summary>
        bool DragonActive { get; }

        /// <summary>The monster the dragon is currently linked to, or null.</summary>
        MapObject DragonLinkedMonster { get; }

        /// <summary>Feeds the dragon experience.</summary>
        void DragonGainExp(int amount);

        /// <summary>When the dragon de-levels; scripts push it forward, they do not read it.</summary>
        long DragonDeLevelTime { get; set; }

        /// <inheritdoc cref="DragonDeLevelTime"/>
        long DragonDeLevelDelay { get; }

        /// <summary>Whether the world has a monster script to call at all.</summary>
        bool HasMonsterScript { get; }

        /// <summary>Calls a monster script hook, e.g. <c>[@_DIE(12)]</c>.</summary>
        void CallMonsterScript(MonsterObject monster, string call);

        /// <summary>Guilds, counted and indexed rather than handed out as a list.</summary>
        int GuildCount { get; }

        /// <inheritdoc cref="GuildCount"/>
        GuildObject GuildAt(int index);

        /// <summary>Whether a guild with this index exists.</summary>
        bool GuildExists(int index);

        /// <summary>Records a war between two guilds.</summary>
        void AddGuildWar(GuildObject guild, GuildObject enemyGuild);

        /// <summary>Guild territories, counted and indexed.</summary>
        int GuildTerritoryCount { get; }

        /// <inheritdoc cref="GuildTerritoryCount"/>
        GTMap GuildTerritoryAt(int position);

        /// <summary>The territory with this index, or null.</summary>
        GTMap GuildTerritoryByIndex(int index);

        /// <summary>The auctions, last first, and the few operations the object model performs on them.</summary>
        AuctionInfo FirstAuction { get; }

        /// <inheritdoc cref="FirstAuction"/>
        void AddAuction(AuctionInfo auction);

        /// <inheritdoc cref="FirstAuction"/>
        void RemoveAuction(AuctionInfo auction);

        /// <inheritdoc cref="FirstAuction"/>
        bool HasAuction(AuctionInfo auction);

        /// <summary>The item definitions, as a read-only view.</summary>
        System.Collections.Generic.IReadOnlyList<ItemInfo> Items { get; }

        /// <summary>Adds a player to the online roster.</summary>
        void AddPlayer(PlayerObject player);

        /// <inheritdoc cref="OnlinePlayers"/>
        PlayerObject PlayerAt(int index);
    }
}
