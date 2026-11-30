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

        /// <summary>
        /// A monster definition by name. Loose by default — case and spaces are forgiven, which is
        /// why the same call can match two spellings of one name.
        /// </summary>
        MonsterInfo GetMonsterInfo(string name, bool strict = false);

        /// <summary>
        /// A monster definition by index, resolved through its name — which is how duplicate names
        /// collapse. Distinct from <see cref="GetMonsterInfo(int)"/>, which matches the index directly.
        /// </summary>
        MonsterInfo GetMonsterInfo(int index, bool strict);

        /// <summary>A monster definition by AI type, optionally narrowed by effect.</summary>
        MonsterInfo GetMonsterInfoByAI(int ai, int effect = -1);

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

        /// <summary>
        /// A line of chat to everyone online, as a view. The recipient rule is the packet overload's —
        /// the same list, in the same order — because the presenter sends per player and only the
        /// world knows which players there are.
        /// </summary>
        void BroadcastToAll(SpeechView view);

        /// <summary>How many live objects match, without handing out the object list.</summary>
        int CountMapObjects(Func<MapObject, bool> match);

        /// <summary>The live objects of a race on one map.</summary>
        System.Collections.Generic.IEnumerable<MapObject> MapObjects(int mapIndex, ObjectType race);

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
        MonsterObject DragonLinkedMonster { get; }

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

        /// <summary>How many auctions are listed right now.</summary>
        int AuctionCount { get; }

        /// <summary>The auctions, last first, and the few operations the object model performs on them.</summary>
        AuctionInfo FirstAuction { get; }

        /// <inheritdoc cref="FirstAuction"/>
        void AddAuction(AuctionInfo auction);

        /// <inheritdoc cref="FirstAuction"/>
        void RemoveAuction(AuctionInfo auction);

        /// <inheritdoc cref="FirstAuction"/>
        bool HasAuction(AuctionInfo auction);

        /// <summary>
        /// Adds every auction the predicate accepts to the caller's list, newest first. The search
        /// walks the world's own list; it does not get handed one.
        /// </summary>
        void MatchAuctions(Func<AuctionInfo, bool> match, System.Collections.Generic.List<AuctionInfo> results);

        /// <summary>The item definitions, as a read-only view.</summary>
        System.Collections.Generic.IReadOnlyList<ItemInfo> Items { get; }

        /// <summary>Adds a player to the online roster.</summary>
        void AddPlayer(PlayerObject player);

        /// <inheritdoc cref="OnlinePlayers"/>
        PlayerObject PlayerAt(int index);

        /// <inheritdoc cref="AddPlayer"/>
        void RemovePlayer(PlayerObject player);

        // ---- Lifecycle: the world owns the lists, the object asks to be put in them ----

        /// <summary>
        /// Puts a spawned object into the update loop. Which thread it lands on is the world's
        /// decision, not the object's.
        /// </summary>
        void RegisterSpawned(MapObject obj);

        /// <inheritdoc cref="RegisterSpawned"/>
        void UnregisterSpawned(MapObject obj);

        /// <summary>Puts a live spell effect into the world's effect list.</summary>
        void RegisterSpell(SpellObject spell);

        /// <inheritdoc cref="RegisterSpell"/>
        void UnregisterSpell(SpellObject spell);

        /// <summary>
        /// The caster's other live portal, or null. Two callers asked this same question while
        /// walking the whole effect list; the answer belongs here.
        /// </summary>
        SpellObject OtherPortal(SpellObject portal);

        /// <summary>How many live portals this caster has up. A caster may have at most two.</summary>
        int CountPortals(MapObject caster);

        /// <summary>Puts a hero on the world's hero list.</summary>
        void RegisterHero(HeroObject hero);

        /// <summary>Takes a hero off the list; does nothing when it is not on it.</summary>
        void UnregisterHero(HeroObject hero);

        /// <summary>The live hero for a hero index, or null.</summary>
        HeroObject FindHero(int heroIndex);

        /// <summary>Puts a merchant on the world's merchant list.</summary>
        void RegisterNPC(NPCObject npc);

        /// <summary>The merchant with this object id, or null.</summary>
        NPCObject NPCByObjectId(uint objectID);

        /// <summary>The merchants on a map that appear on the big map, in icon order.</summary>
        System.Collections.Generic.IEnumerable<NPCObject> BigMapNPCs(Map map);

        // ---- Definitions the object model reads, without the lists that hold them ----

        /// <summary>Monster definitions, as a read-only view.</summary>
        System.Collections.Generic.IReadOnlyList<MonsterInfo> MonsterInfos { get; }

        /// <summary>The items every new character starts with.</summary>
        System.Collections.Generic.IReadOnlyList<ItemInfo> StartItems { get; }

        /// <summary>Resolves the concrete item a definition turns into for a given character.</summary>
        ItemInfo GetRealItem(ItemInfo info, ushort level, MirClass mirClass);

        /// <summary>Merchant definitions, by index.</summary>
        NPCInfo GetNPCInfo(int index);

        /// <summary>Map definitions, by index.</summary>
        MapInfo GetMapInfo(int index);

        /// <summary>The world map with this file name, or null.</summary>
        Map GetWorldMap(string name);

        /// <summary>The merchant called this on the world map, or null.</summary>
        NPCObject GetWorldMapNPC(string name);

        /// <summary>Hero records, by index.</summary>
        HeroInfo GetHeroInfo(int index);

        /// <summary>Quest definitions, by index.</summary>
        QuestInfo GetQuestInfo(int index);

        /// <summary>Every quest definition, as a read-only view.</summary>
        System.Collections.Generic.IReadOnlyList<QuestInfo> Quests { get; }

        /// <summary>Every crafting recipe, as a read-only view.</summary>
        System.Collections.Generic.IReadOnlyList<RecipeInfo> Recipes { get; }

        /// <summary>The object id the world's default (auto-player) merchant answers on.</summary>
        uint DefaultNPCObjectID { get; }

        /// <inheritdoc cref="DefaultNPCObjectID"/>
        int DefaultNPCScriptID { get; }

        /// <summary>Milliseconds the server has been up, for debug timing.</summary>
        long ElapsedMilliseconds { get; }

        /// <summary>The map whose file name is this, or null.</summary>
        Map GetMapByFileName(string fileName);

        /// <summary>How many times the world has loaded, and how many custom fields it carried.</summary>
        int LoadVersion { get; }

        /// <inheritdoc cref="LoadVersion"/>
        int LoadCustomVersion { get; }

        /// <summary>Fills in an item's definition from the item table.</summary>
        bool BindItem(UserItem item);

        /// <summary>Builds a shop's stock item, which carries its own id.</summary>
        UserItem CreateShopItem(ItemInfo info, ulong id);

        /// <summary>The next free script id.</summary>
        int NextScriptId();

        /// <summary>Puts a loaded script on the world's script table.</summary>
        void RegisterScript(int scriptId, NPCScript script);

        /// <summary>Forgets every chat command custom scripts registered.</summary>
        void ClearCustomCommands();

        /// <inheritdoc cref="ClearCustomCommands"/>
        void AddCustomCommand(string command);

        /// <summary>The script with this id.</summary>
        NPCScript ScriptAt(int scriptId);

        /// <summary>The script already loaded for this object and file, or null.</summary>
        NPCScript FindScript(uint loadedObjectID, string fileName);

        /// <summary>A random amount around <paramref name="count"/>, scaled by <paramref name="rate"/>.</summary>
        int RandomomRange(int count, int rate);

        /// <summary>The guild buff with this id, or null.</summary>
        GuildBuffInfo FindGuildBuffInfo(int id);

        /// <summary>Whether the world has anywhere to put a new character.</summary>
        bool HasStartPoints { get; }

        /// <summary>One of the world's start points, picked at random.</summary>
        SafeZoneInfo RandomStartPoint();

        /// <summary>Hands a rented item back to the character that owns it.</summary>
        bool ReturnRentalItem(UserItem rentedItem, string ownerName, CharacterInfo rentingCharacter, bool removeNow = true);

        // ---- Ranking: the object model reports what happened, the world keeps the tables ----

        /// <summary>Recomputes a character's place in the ranking tables.</summary>
        void UpdateRanking(CharacterInfo character);

        /// <summary>Takes a character out of the ranking tables.</summary>
        void RemoveFromRanking(CharacterInfo character);

        /// <summary>Keeps the online tally right as a player arrives.</summary>
        void PlayerCameOnline(PlayerObject player);

        /// <summary>Keeps the online tally right as a player leaves.</summary>
        void PlayerWentOffline(PlayerObject player);

        // ---- The dragon ----

        /// <inheritdoc cref="DragonActive"/>
        int DragonLevel { get; }

        /// <inheritdoc cref="DragonActive"/>
        int DragonMaxLevel { get; }

        // ---- Records the world keeps: characters, accounts, mail ----

        /// <summary>The archived copy of a character, or null.</summary>
        CharacterInfo GetArchivedCharacter(string name);

        /// <summary>Writes an archived copy of a character.</summary>
        void SaveArchivedCharacter(CharacterInfo character);

        /// <summary>Puts a character back on the world's character list.</summary>
        void AddCharacter(CharacterInfo character);

        /// <summary>Takes a character off the world's character list.</summary>
        void RemoveCharacter(CharacterInfo character);

        /// <inheritdoc cref="AddPlayer"/>
        AccountInfo GetAccount(string accountID);

        /// <summary>The account a character belongs to, or null.</summary>
        AccountInfo GetAccountByCharacter(string name);

        /// <summary>Whether an account with this id exists.</summary>
        bool AccountExists(string accountID);

        /// <summary>A message to every character on an account.</summary>
        void MessageAccount(AccountInfo account, string message, ChatType type);

        /// <summary>Posts an item, gold or both to a character's mailbox.</summary>
        void MailCharacter(CharacterInfo character, UserItem item = null, uint gold = 0, int reason = 0, string customMessage = null);

        /// <summary>The next free mailbox id.</summary>
        uint NextMailId();

        /// <summary>Gives a new hero record its index and puts it on the hero list.</summary>
        void RegisterHeroInfo(HeroInfo hero);

        /// <summary>Gives a new guild record its index and puts it on the guild list.</summary>
        void RegisterGuildInfo(GuildInfo guild);

        // ---- Guild lifecycle ----

        /// <summary>Puts a guild on the world's guild list.</summary>
        void RegisterGuild(GuildObject guild);

        /// <summary>Dissolves a guild and clears it off everything that referenced it.</summary>
        void DeleteGuild(GuildObject guild);

        /// <summary>Whether these two guilds are already at war, in either direction.</summary>
        bool HasGuildWar(GuildObject guild, GuildObject enemyGuild);

        // ---- Drop tables, custom commands, the game shop ----

        /// <summary>What Awakening drops.</summary>
        System.Collections.Generic.IReadOnlyList<DropInfo> AwakeningDrops { get; }

        /// <inheritdoc cref="AwakeningDrops"/>
        System.Collections.Generic.IReadOnlyList<DropInfo> FishingDrops { get; }

        /// <inheritdoc cref="AwakeningDrops"/>
        System.Collections.Generic.IReadOnlyList<DropInfo> StrongboxDrops { get; }

        /// <inheritdoc cref="AwakeningDrops"/>
        System.Collections.Generic.IReadOnlyList<DropInfo> BlackstoneDrops { get; }

        /// <summary>Re-reads every drop table from disk.</summary>
        void ReloadDrops();

        /// <summary>Re-reads every merchant script from disk.</summary>
        void ReloadNPCs();

        /// <summary>Forgets every blocked address.</summary>
        void ClearIpBlocks();

        /// <summary>The chat commands custom scripts have registered.</summary>
        System.Collections.Generic.IReadOnlyList<string> CustomCommands { get; }

        /// <summary>The game shop catalogue.</summary>
        System.Collections.Generic.IReadOnlyList<GameShopItem> GameShop { get; }

        /// <summary>How many of a catalogue entry this account has already bought.</summary>
        int GameshopPurchases(int gameShopIndex);

        /// <inheritdoc cref="GameshopPurchases"/>
        void SetGameshopPurchases(int gameShopIndex, int quantity);

        /// <inheritdoc cref="GameshopPurchases"/>
        void AddGameshopPurchases(int gameShopIndex, int quantity);
    }
}
