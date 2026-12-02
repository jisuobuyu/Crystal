using System.Collections.Generic;
using Server.MirDatabase;

namespace Server.MirObjects
{
    /// <summary>
    /// What one page of the trust merchant's window shows. It is a view, not an outcome: there is
    /// nothing to allow or refuse here, only state to publish, which is why it is not an
    /// <c>ItemEffect</c>. See docs/adr/0013-views-are-pushed.md.
    /// </summary>
    public sealed class MarketView
    {
        public List<ClientAuction> Listings { get; init; }

        /// <summary>How many pages the current search has in total, not how many this page holds.</summary>
        public int Pages { get; init; }

        /// <summary>Whose listings these are — the player's own or everybody's.</summary>
        public bool UserMode { get; init; }
    }

    /// <summary>
    /// A single page of that window, when the client turned a page. It carries no page count because
    /// the client already knows how many there are.
    /// </summary>
    public sealed class MarketPageView
    {
        public List<ClientAuction> Listings { get; init; }
    }

    /// <summary>
    /// The storage window: the whole grid, by reference, because the client draws every cell from it.
    /// The array must not be altered before it is drawn — the same rule the packet carried before.
    /// </summary>
    public sealed class StorageView
    {
        public UserItem[] Storage { get; init; }
    }

    /// <summary>
    /// The storage window's size, which changes on its own when a paid expansion runs out and again
    /// when one is bought.
    /// </summary>
    public sealed class StorageSizeView
    {
        public int Size { get; init; }
        public bool HasExpandedStorage { get; init; }
        public System.DateTime ExpiryTime { get; init; }
    }

    /// <summary>
    /// Both item grids at once, rewritten wholesale — an NPC script can move things between the bag
    /// and the equipment, and the client redraws every cell from the two arrays.
    /// </summary>
    public sealed class UserSlotsView
    {
        public UserItem[] Inventory { get; init; }
        public UserItem[] Equipment { get; init; }
    }

    /// <summary>The bag got wider. It has no expiry, so unlike the storage beside it this is one number.</summary>
    public sealed class InventorySizeView
    {
        public int Size { get; init; }
    }

    /// <summary>The mailbox list, as the client draws it.</summary>
    public sealed class MailView
    {
        public List<ClientMail> Mail { get; init; }
    }

    /// <summary>
    /// Somebody's fishing line: the rod's owner draws it, and so does everyone standing near them.
    /// That is why it is a view and not a packet built on the spot — the same drawing goes to a set
    /// of players the object model picks.
    /// </summary>
    public sealed class FishingView
    {
        public uint ObjectID { get; init; }
        public bool Fishing { get; init; }
        public int ProgressPercent { get; init; }
        public int ChancePercent { get; init; }
        public System.Drawing.Point FishingPoint { get; init; }
        public bool FoundFish { get; init; }
    }

    /// <summary>
    /// The lover line on the relationship window. The same four fields describe three different
    /// situations — nobody, somebody offline, somebody online and standing on a map — and the empty
    /// strings are how the client is told which one it is.
    /// </summary>
    public sealed class LoverView
    {
        public string Name { get; init; }
        public System.DateTime Date { get; init; }
        public string MapName { get; init; }
        public short MarriedDays { get; init; }
    }

    /// <summary>
    /// The mentor line on the same window, and it has the same shape of problem: one record says
    /// either "nobody", or somebody and whether they are online.
    /// </summary>
    public sealed class MentorView
    {
        public string Name { get; init; }
        public ushort Level { get; init; }
        public bool Online { get; init; }
        public long MenteeEXP { get; init; }
    }

    /// <summary>The group window's on/off switch.</summary>
    public sealed class GroupEnabledView
    {
        public bool Allow { get; init; }
    }

    /// <summary>
    /// The group is over: every member disappears from the window and it closes. It carries nothing,
    /// which is why it is the one view with no fields — the drawing is the absence of one.
    /// </summary>
    public sealed class GroupEndedView
    {
    }

    /// <summary>A member joined the group.</summary>
    public sealed class GroupMemberAddedView
    {
        public string Name { get; init; }
    }

    /// <summary>A member left the group.</summary>
    public sealed class GroupMemberRemovedView
    {
        public string Name { get; init; }
    }

    /// <summary>Somebody is asking this player to join their group.</summary>
    public sealed class GroupInvitationView
    {
        public string Name { get; init; }
    }

    /// <summary>Which map a member is on, as the group window shows it next to their name.</summary>
    public sealed class GroupMemberMapView
    {
        public string PlayerName { get; init; }
        public string PlayerMap { get; init; }
    }

    /// <summary>Where a member is standing, for the members whose group shares locations.</summary>
    public sealed class GroupMemberLocationView
    {
        public string MemberName { get; init; }
        public System.Drawing.Point MemberLocation { get; init; }
    }

    /// <summary>
    /// Gold moving in or out of the guild's storage, or being taken by the guild rather than a member.
    /// The type is the client's own number for which of those happened, and there are four of them,
    /// so it travels as a number rather than as four view types.
    /// </summary>
    public sealed class GuildStorageGoldView
    {
        public byte Type { get; init; }

        /// <summary>Who moved it, when a member did; empty when the guild itself spent it.</summary>
        public string Name { get; init; } = string.Empty;

        public uint Amount { get; init; }
    }

    /// <summary>
    /// An item moving into, out of or inside the guild's storage. Like the gold one it carries the
    /// client's own type number, because the three moves share one drawing.
    /// </summary>
    public sealed class GuildStorageItemView
    {
        public byte Type { get; init; }
        public int User { get; init; }
        public GuildStorageItem Item { get; init; }
        public int To { get; init; }
        public int From { get; init; }
    }

    /// <summary>The whole guild storage grid, when a member opens it.</summary>
    public sealed class GuildStorageListView
    {
        public GuildStorageItem[] Items { get; init; }
    }

    /// <summary>Somebody is being asked to join a guild.</summary>
    public sealed class GuildInvitationView
    {
        public string Name { get; init; }
    }

    /// <summary>
    /// The guild's buff window. One packet carries either the active buffs or the catalogue of the
    /// ones that can be bought, never both, so the view carries both fields and the caller fills one.
    /// </summary>
    public sealed class GuildBuffListView
    {
        public byte Remove { get; init; }
        public List<GuildBuff> ActiveBuffs { get; init; }
        public List<GuildBuffInfo> GuildBuffs { get; init; }
    }

    /// <summary>
    /// The guild's own status line: name, level, experience, gold, and the member's rank with the
    /// options it grants. It is sent to one member at a time, because the last fields differ by rank.
    /// </summary>
    public sealed class GuildStatusView
    {
        public string GuildName { get; init; } = string.Empty;
        public string GuildRankName { get; init; } = string.Empty;
        public byte Level { get; init; }
        public long Experience { get; init; }
        public long MaxExperience { get; init; }
        public uint Gold { get; init; }
        public byte SparePoints { get; init; }
        public int MemberCount { get; init; }
        public int MaxMembers { get; init; }
        public bool Voting { get; init; }
        public byte ItemCount { get; init; }
        public byte BuffCount { get; init; }
        public GuildRankOptions MyOptions { get; init; }
        public int MyRankId { get; init; }
    }

    /// <summary>
    /// The guild's experience bar moving. One number, and every member is told the same one, which is
    /// why this is broadcast while the status line above is not.
    /// </summary>
    public sealed class GuildExpGainView
    {
        public uint Amount { get; init; }
    }

    /// <summary>The guild notice, as the window shows it.</summary>
    public sealed class GuildNoticeView
    {
        public int Update { get; init; }
        public List<string> Notice { get; init; }
    }

    /// <summary>A member's status line changing, and the rank table it is drawn against.</summary>
    public sealed class GuildMemberChangeView
    {
        public string Name { get; init; }
        public byte Status { get; init; }
        public byte RankIndex { get; init; }
        public List<GuildRank> Ranks { get; init; }
    }

    /// <summary>One page of the guild territory list.</summary>
    public sealed class GuildTerritoryPageView
    {
        public List<ClientGTMap> Listings { get; init; }
        public int Length { get; init; }
    }

    /// <summary>Somebody is asking this player to marry them, or to end it.</summary>
    public sealed class MarriageRequestView
    {
        public string Name { get; init; }
    }

    public sealed class DivorceRequestView
    {
        public string Name { get; init; }
    }

    /// <summary>
    /// A line in the client's scrolling output log — a quest bullet, a location visited. The type is
    /// the client's own, because the same packet carries messages that are not about quests.
    /// </summary>
    public sealed class OutputMessageView
    {
        public string Message { get; init; }
        public OutputMessageType Type { get; init; }
    }

    /// <summary>A quest item leaving the quest bag, whole or by a count.</summary>
    public sealed class QuestItemRemovedView
    {
        public ulong UniqueID { get; init; }
        public ushort Count { get; init; }
    }

    /// <summary>Somebody is sharing a quest with this player.</summary>
    public sealed class SharedQuestView
    {
        public int QuestIndex { get; init; }
        public string SharerName { get; init; }
    }

    /// <summary>A quest's progress changing, which is the line the quest log draws.</summary>
    public sealed class QuestUpdateView
    {
        public ClientQuestProgress Quest { get; init; }
        public QuestState State { get; init; }
        public bool TrackQuest { get; init; }
    }

    /// <summary>The list of quests this character has finished.</summary>
    public sealed class QuestLogView
    {
        public List<int> CompletedQuests { get; init; }
    }

    /// <summary>How many of a game shop product are left.</summary>
    public sealed class GameShopStockView
    {
        public int GIndex { get; init; }
        public int StockLevel { get; init; }
    }

    /// <summary>One game shop product and how many are left, as the shop window draws it.</summary>
    public sealed class GameShopInfoView
    {
        public GameShopItem Item { get; init; }
        public int StockLevel { get; init; }
    }

    /// <summary>A stance a warrior has switched on, which everybody nearby has to draw.</summary>
    public sealed class SpellToggleView
    {
        public uint ObjectID { get; init; }
        public Spell Spell { get; init; }
        public bool CanUse { get; init; }
    }

    /// <summary>
    /// A line of speech in the chat window. It is a view of what was said: the type is the client's
    /// own colour/channel, and there is nothing to allow or refuse.
    /// </summary>
    public sealed class SpeechView
    {
        public string Message { get; init; }
        public ChatType Type { get; init; }
    }

    /// <summary>Speech drawn over somebody's head rather than in the chat window.</summary>
    public sealed class ObjectSpeechView
    {
        public uint ObjectID { get; init; }
        public string Text { get; init; }
        public ChatType Type { get; init; }
    }

    /// <summary>An item pasted into a chat line, which the client draws as a link.</summary>
    public sealed class ChatItemView
    {
        public UserItem Item { get; init; }
    }

    /// <summary>A timer the client draws counting down.</summary>
    public sealed class TimerSetView
    {
        public string Key { get; init; }
        public int Seconds { get; init; }
        public byte Type { get; init; }
    }

    /// <summary>That timer running out.</summary>
    public sealed class TimerExpiredView
    {
        public string Key { get; init; }
    }

    /// <summary>A point the compass should point at.</summary>
    public sealed class CompassView
    {
        public System.Drawing.Point Location { get; init; }
    }

    /// <summary>Experience arriving, which the client shows as a number and a bar.</summary>
    public sealed class ExperienceGainedView
    {
        public uint Amount { get; init; }
    }

    /// <summary>The level line: the new level, the experience and what the next one needs.</summary>
    public sealed class LevelChangedView
    {
        public ushort Level { get; init; }
        public long Experience { get; init; }
        public long MaxExperience { get; init; }
    }

    /// <summary>A spell getting better, drawn over the caster.</summary>
    public sealed class MagicLeveledView
    {
        public uint ObjectID { get; init; }
        public Spell Spell { get; init; }
        public byte Level { get; init; }
        public ushort Experience { get; init; }
    }

    /// <summary>Whether other players may watch this one's screen.</summary>
    public sealed class AllowObserveView
    {
        public bool Allow { get; init; }
    }

    /// <summary>
    /// A spell leaving a book: the place it held, and whose book it was. A player's book is drawn in
    /// the player's own window; a hero's is drawn in its owner's.
    /// </summary>
    public sealed class MagicRemovedView
    {
        public int PlaceId { get; init; }
        public bool Hero { get; init; }
    }

    /// <summary>A quest item arriving, which goes into the quest bag rather than the inventory.</summary>
    public sealed class QuestItemGainedView
    {
        public UserItem Item { get; init; }
    }

    /// <summary>A door opening, drawn by everybody in range.</summary>
    public sealed class DoorView
    {
        public byte DoorIndex { get; init; }
    }

    /// <summary>
    /// The whole screen after a map change: which map, what it looks like, and where you are on it.
    /// One view per map rather than eleven packet setters at each of the two places that send it.
    /// </summary>
    public sealed class MapChangedView
    {
        public int MapIndex { get; init; }
        public string FileName { get; init; }
        public string Title { get; init; }
        public WeatherSetting Weather { get; init; }
        public ushort MiniMap { get; init; }
        public ushort BigMap { get; init; }
        public LightSetting Lights { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
        public byte MapDarkLight { get; init; }
        public ushort Music { get; init; }
    }

    /// <summary>The joined-the-world answer, which also tells the client what resolution it may use.</summary>
    public sealed class StartGameView
    {
        public byte Result { get; init; }
        public int Resolution { get; init; }
    }

    /// <summary>A server notice the character has not seen yet.</summary>
    public sealed class NoticeView
    {
        public Notice Notice { get; init; }
    }

    /// <summary>The world clock's light level, which decides how dark the client draws everything.</summary>
    public sealed class TimeOfDayView
    {
        public LightSetting Lights { get; init; }
    }

    /// <summary>Which attack mode the client should have selected.</summary>
    public sealed class AttackModeView
    {
        public AttackMode Mode { get; init; }
    }

    /// <summary>Which pet mode the client should have selected.</summary>
    public sealed class PetModeView
    {
        public PetMode Mode { get; init; }
    }

    /// <summary>The NPC the client should treat as the default one behind its dialogs.</summary>
    public sealed class DefaultNPCView
    {
        public uint ObjectID { get; init; }
    }

    /// <summary>You came back from the dead; there is nothing to draw beyond the fact.</summary>
    public sealed class RevivedView
    {
    }

    /// <summary>The hero can now drink potions by itself; the client unlocks the panel's controls.</summary>
    public sealed class UnlockHeroAutoPotView
    {
    }

    /* ---- the Get* family: one view per panel the client asks for or is handed on login ---- */

    public sealed class QuestInfoView
    {
        public ClientQuestInfo Info { get; init; }
    }

    public sealed class RecipeInfoView
    {
        public ClientRecipeInfo Info { get; init; }
    }

    /// <summary>The world map screen: its layouts and what a teleport to an NPC costs.</summary>
    public sealed class WorldMapSetupView
    {
        public WorldMapSetup Setup { get; init; }
        public int TeleportToNPCCost { get; init; }
    }

    /// <summary>One map's entry in the client's map list.</summary>
    public sealed class NewMapInfoView
    {
        public int MapIndex { get; init; }
        public ClientMapInfo Info { get; init; }
    }

    /// <summary>
    /// The map the player is standing on, with its lighting and weather. It goes to a connection
    /// rather than a player because an observer may be watching somebody else's screen.
    /// </summary>
    public sealed class MapInformationView
    {
        public int MapIndex { get; init; }
        public string FileName { get; init; }
        public string Title { get; init; }
        public ushort MiniMap { get; init; }
        public LightSetting Lights { get; init; }
        public ushort BigMap { get; init; }
        public WeatherSetting WeatherParticles { get; init; }
        public bool Lightning { get; init; }
        public bool Fire { get; init; }
        public byte MapDarkLight { get; init; }
        public ushort Music { get; init; }
    }

    /// <summary>Which NPC the client should put behind its dialogs.</summary>
    public sealed class NPCUpdateView
    {
        public uint NPCID { get; init; }
    }

    /// <summary>A resolved character name, which the client shows in a chat link or hover.</summary>
    public sealed class UserNameView
    {
        public uint Id { get; init; }
        public string Name { get; init; }
    }

    /// <summary>What the awakening NPC still needs, as its materials dialog lists it.</summary>
    public sealed class AwakeningMaterialsView
    {
        public ItemInfo[] Materials { get; init; }
        public byte[] MaterialsCount { get; init; }
    }

    public sealed class FriendListView
    {
        public List<ClientFriend> Friends { get; init; }
    }

    public sealed class RentedItemsView
    {
        public List<ItemRentalInformation> RentedItems { get; init; }
    }

    /// <summary>One of the hero roster's entries, as the hero panel lists it.</summary>
    public sealed class HeroInfoView
    {
        public ClientHeroInformation Info { get; init; }
        public int StorageIndex { get; init; }
    }

    /// <summary>
    /// A spawned hero as its owner's window draws it: identity, the two bars, the experience bar, both
    /// item grids, the spell list and the auto-potion settings. It is a drawing of state rather than an
    /// answer, so it is a view (docs/adr/0013); the presenter copies the grids and the spell list into
    /// the packet, which is what the hero used to do before sending it.
    /// </summary>
    public sealed class HeroInformationView
    {
        public uint ObjectID { get; init; }
        public string Name { get; init; }
        public MirClass Class { get; init; }
        public MirGender Gender { get; init; }
        public ushort Level { get; init; }
        public byte Hair { get; init; }
        public int HP { get; init; }
        public int MP { get; init; }
        public long Experience { get; init; }
        public long MaxExperience { get; init; }
        public UserItem[] Inventory { get; init; }
        public UserItem[] Equipment { get; init; }
        public List<ClientMagic> Magics { get; init; } = new List<ClientMagic>();
        public bool AutoPot { get; init; }
        public byte AutoHPPercent { get; init; }
        public byte AutoMPPercent { get; init; }
        public int HPItemIndex { get; init; }
        public int MPItemIndex { get; init; }
    }

    /// <summary>A shop's stock, which the NPC dialog draws as a list with a price rate.</summary>
    public sealed class NPCGoodsView
    {
        public List<UserItem> List { get; init; }
        public float Rate { get; init; }
        public PanelType Type { get; init; }
        public bool HideAddedStats { get; init; }
    }

    /// <summary>The rename control on the intelligent-creature panel becoming usable.</summary>
    public sealed class IntelligentCreatureRenameView
    {
    }

    /// <summary>
    /// Everything the client needs to draw one player: who they are, what they wear and carry, and
    /// what a watcher may see. It is sent to a connection, because an observer's own player is not
    /// the one being described.
    /// </summary>
    public sealed class UserInformationView
    {
        public uint ObjectID { get; init; }
        public uint RealId { get; init; }
        public string Name { get; init; }
        public string GuildName { get; init; }
        public string GuildRank { get; init; }
        public System.Drawing.Color NameColour { get; init; }
        public MirClass Class { get; init; }
        public MirGender Gender { get; init; }
        public ushort Level { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
        public byte Hair { get; init; }
        public int HP { get; init; }
        public int MP { get; init; }
        public long Experience { get; init; }
        public long MaxExperience { get; init; }
        public LevelEffects LevelEffects { get; init; }
        public bool HasHero { get; init; }
        public HeroBehaviour HeroBehaviour { get; init; }
        public UserItem[] Inventory { get; init; }
        public UserItem[] Equipment { get; init; }
        public UserItem[] QuestInventory { get; init; }
        public uint Gold { get; init; }
        public uint Credit { get; init; }
        public bool HasExpandedStorage { get; init; }
        public bool HasStoragePassword { get; init; }
        public bool RequireStoragePassword { get; init; }
        public System.DateTime StoragePasswordLastSet { get; init; }
        public System.DateTime ExpandedStorageExpiryTime { get; init; }
        public List<ClientMagic> Magics { get; init; }
        public List<ClientIntelligentCreature> IntelligentCreatures { get; init; }
        public IntelligentCreatureType SummonedCreatureType { get; init; }
        public bool CreatureSummoned { get; init; }
        public bool AllowObserve { get; init; }
        public bool Observer { get; init; }
    }

    /// <summary>The intelligent-creature panel's list, with which one is out and how many pearls.</summary>
    public sealed class IntelligentCreatureListView
    {
        public bool CreatureSummoned { get; init; }
        public IntelligentCreatureType SummonedCreatureType { get; init; }
        public int PearlCount { get; init; }
        public List<ClientIntelligentCreature> CreatureList { get; init; }
    }

    /// <summary>The hero roster screen: how many heroes are allowed and who they are.</summary>
    public sealed class ManageHeroesView
    {
        public int MaximumCount { get; init; }
        public ClientHeroInformation CurrentHero { get; init; }
        public ClientHeroInformation[] Heroes { get; init; }
    }

    /// <summary>An invitation to be somebody's mentor, which the invited player's window shows.</summary>
    public sealed class MentorRequestView
    {
        public string Name { get; init; }
        public ushort Level { get; init; }
    }

    /// <summary>The answer to a world-map search: which map, and the NPC if one was named.</summary>
    public sealed class SearchMapResultView
    {
        public int MapIndex { get; init; }
        public uint NPCIndex { get; init; }
    }

    /// <summary>You died; the client draws the corpse and the death screen.</summary>
    public sealed class DeathView
    {
        public MirDirection Direction { get; init; }
        public System.Drawing.Point Location { get; init; }
    }

    /// <summary>The swing of a pick, drawn by everybody nearby.</summary>
    public sealed class ObjectHarvestView
    {
        public uint ObjectID { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
    }

    /// <summary>
    /// The pick swing finished and the body became a skeleton. Same three fields as the swing itself,
    /// but a different drawing — which is why it is its own view rather than a flag on that one.
    /// </summary>
    public sealed class ObjectHarvestedView
    {
        public uint ObjectID { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
    }

    /// <summary>
    /// A pet turning on the spot — the nudge it makes when it cannot follow its master somewhere.
    /// The packet has always carried an object id; this view did not, so both call sites sent a
    /// zero and the client, which looks the id up, drew nothing. The id is part of the view now.
    /// </summary>
    public sealed class PetTurnView
    {
        public uint ObjectID { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
    }

    /// <summary>
    /// Every answer the hero-creation window can get, named. The client draws one message box per
    /// number, so the numbers are its vocabulary, not ours: <see cref="ViewPresenter"/> holds the
    /// table and this is what the object model is allowed to say.
    /// </summary>
    public enum HeroCreationOutcome
    {
        /// <summary>The server does not allow new heroes at all; the window closes.</summary>
        Disabled,

        /// <summary>The name fails the character-name rule, or a GM has reserved it.</summary>
        NameNotAcceptable,

        /// <summary>Somebody asked for a gender the client cannot offer.</summary>
        GenderUnavailable,

        /// <summary>Somebody asked for a class this server does not let heroes be.</summary>
        ClassUnavailable,

        /// <summary>The player already holds as many heroes as they are allowed.</summary>
        LimitReached,

        /// <summary>Another character already has this name.</summary>
        NameTaken,

        /// <summary>The hero seal has nowhere to go, so nothing is created.</summary>
        NoBagSpace,

        /// <summary>It worked, and the hero is either on the field or in the hero store.</summary>
        Created,
    }

    /// <summary>
    /// The heroic-creation window's answer. It is a view rather than an <c>ItemEffect</c> because
    /// only the client draws it: nothing in the world changes state as a result of it, and the two
    /// halves of the conversation it ends are in different places — the name and class checks live
    /// in the server-wide character list, the hero limit and the bag check live on the player.
    /// </summary>
    public sealed class HeroCreationView
    {
        public HeroCreationOutcome Outcome { get; init; }
    }

    /// <summary>
    /// How one humanoid looks to everybody else: the appearance half of the object model's public
    /// state, with the guild line and the anonymity rule already applied. A player, a hero and a
    /// minion that the client draws with the player packet all publish this same record.
    /// </summary>
    /// <remarks>
    /// Unlike every other record in this file, this one is not pushed by a presenter — it goes
    /// through <c>MapObject.GetInfo()</c>, which returns a <c>Packet</c> value that the caller sends
    /// where it likes (see docs/adr/0009-packets-as-values.md and 0014). So the record describes
    /// what may be published, and <c>ObjectInfoPackets</c> names the packet that carries it.
    /// </remarks>
    public sealed record PlayerInfoView
    {
        public uint ObjectID { get; init; }
        public string Name { get; init; }
        public string GuildName { get; init; }
        public string GuildRankName { get; init; }
        public System.Drawing.Color NameColour { get; init; }
        public MirClass Class { get; init; }
        public MirGender Gender { get; init; }
        public ushort Level { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
        public byte Hair { get; init; }
        public byte Light { get; init; }
        public short Weapon { get; init; }
        public short WeaponEffect { get; init; }
        public short Armour { get; init; }
        public PoisonType Poison { get; init; }
        public bool Dead { get; init; }
        public bool Hidden { get; init; }
        public SpellEffect Effect { get; init; }
        public byte WingEffect { get; init; }
        public short MountType { get; init; }
        public bool RidingMount { get; init; }
        public bool Fishing { get; init; }

        /// <summary>
        /// The wire's <c>Extra</c> flag: the client plays a summoning effect for this body. Only the
        /// humanoid minions set it; a real player is drawn without one.
        /// </summary>
        public bool Summoned { get; init; }

        public short TransformType { get; init; }
        public uint ElementOrbEffect { get; init; }
        public uint ElementOrbLvl { get; init; }
        public uint ElementOrbMax { get; init; }
        public LevelEffects LevelEffects { get; init; }
        public List<BuffType> Buffs { get; init; }
    }

    /// <summary>
    /// How one monster looks to everybody else. It is a record rather than a pushed view for the same
    /// reason as <see cref="PlayerInfoView"/>: <c>GetInfo()</c> returns it and the caller decides who
    /// hears it. A subclass that changes one field copies the record with <c>with</c> instead of
    /// casting the base packet back out and mutating it.
    /// </summary>
    public sealed record MonsterInfoView
    {
        public uint ObjectID { get; init; }
        public string Name { get; init; }
        public System.Drawing.Color NameColour { get; init; }
        public System.Drawing.Point Location { get; init; }
        public Monster Image { get; init; }
        public MirDirection Direction { get; init; }
        public byte Effect { get; init; }
        public byte AI { get; init; }
        public byte Light { get; init; }
        public bool Dead { get; init; }
        public bool Skeleton { get; init; }
        public PoisonType Poison { get; init; }
        public bool Hidden { get; init; }
        public long ShockTime { get; init; }
        public bool BindingShotCenter { get; init; }

        /// <summary>The wire's <c>Extra</c> flag: summoned, sitting, stoned or a trapped rock.</summary>
        public bool Extra { get; init; }

        /// <summary>A second, byte-sized flag that a few bosses use for their stage.</summary>
        public byte ExtraByte { get; init; }

        public uint MasterObjectId { get; init; }
        public MonsterType Rarity { get; init; }
        public List<BuffType> Buffs { get; init; }
    }

    /// <summary>
    /// One NPC on the map. The quest list is a projection of the NPC's script state — the ids of the
    /// quests it is willing to talk about right now.
    /// </summary>
    public sealed record NPCInfoView
    {
        public uint ObjectID { get; init; }
        public string Name { get; init; }
        public System.Drawing.Color NameColour { get; init; }
        public ushort Image { get; init; }
        public System.Drawing.Color Colour { get; init; }
        public System.Drawing.Point Location { get; init; }
        public MirDirection Direction { get; init; }
        public List<int> QuestIDs { get; init; }
    }

    /// <summary>
    /// One item lying on the ground. The name already carries the stack count, because that is what
    /// the client draws; the object decides it once rather than the seam formatting it.
    /// </summary>
    public sealed record GroundItemInfoView
    {
        public uint ObjectID { get; init; }
        public string Name { get; init; }
        public System.Drawing.Color NameColour { get; init; }
        public System.Drawing.Point Location { get; init; }
        public ushort Image { get; init; }
    }

    /// <summary>
    /// One pile of gold on the ground. It is a separate record from <see cref="GroundItemInfoView"/>
    /// because it is a separate packet, not a field on the item one.
    /// </summary>
    public sealed record GroundGoldInfoView
    {
        public uint ObjectID { get; init; }
        public uint Gold { get; init; }
        public System.Drawing.Point Location { get; init; }
    }

    /// <summary>
    /// One spell effect that occupies a map cell. Which location it carries is the object's decision —
    /// a ground-targeted spell is drawn where it was cast, a trap where it sits — so the record is
    /// already positioned.
    /// </summary>
    public sealed record SpellInfoView
    {
        public uint ObjectID { get; init; }
        public System.Drawing.Point Location { get; init; }
        public Spell Spell { get; init; }
        public MirDirection Direction { get; init; }

        /// <summary>The wire's single boolean parameter, which only the explosive trap uses.</summary>
        public bool Param { get; init; }
    }

    /// <summary>One piece of scenery that was added to the map.</summary>
    public sealed record DecoInfoView
    {
        public uint ObjectID { get; init; }
        public System.Drawing.Point Location { get; init; }
        public int Image { get; init; }
    }
}
