using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// The packet seam for views: a view is state the client draws, not an answer to a request, so
    /// there is no outcome to return and nothing to echo. The object model says when a view changed
    /// and hands over the data; this is the only place the packet that carries it is named. See
    /// docs/adr/0013-views-are-pushed.md, and <c>ItemEffectPresenter</c> for the outcome side.
    /// </summary>
    public static class ViewPresenter
    {
        /// <summary>The trust merchant's window, refreshed after a search or after a trade changed it.</summary>
        public static void Market(PlayerObject told, MarketView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCMarket
            {
                Listings = view.Listings,
                Pages = view.Pages,
                UserMode = view.UserMode
            });
        }

        /// <summary>One page of that window, which carries no page count of its own.</summary>
        public static void MarketPage(PlayerObject told, MarketPageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCMarketPage { Listings = view.Listings });
        }

        /// <summary>The storage window, every cell of it.</summary>
        public static void Storage(PlayerObject told, StorageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UserStorage { Storage = view.Storage });
        }

        /// <summary>
        /// How big the storage is. It goes out when a paid expansion expires as well as when one is
        /// bought, which is why it is a view rather than part of a purchase's outcome.
        /// </summary>
        public static void StorageSize(PlayerObject told, StorageSizeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ResizeStorage
            {
                Size = view.Size,
                HasExpandedStorage = view.HasExpandedStorage,
                ExpiryTime = view.ExpiryTime
            });
        }

        /// <summary>
        /// Both grids after a script moved something between them. The presenter copies into the
        /// packet's own arrays, which is what the script used to do before sending it.
        /// </summary>
        public static void UserSlots(PlayerObject told, UserSlotsView view)
        {
            if (told == null || view == null) return;

            var packet = new S.UserSlotsRefresh
            {
                Inventory = new UserItem[view.Inventory.Length],
                Equipment = new UserItem[view.Equipment.Length]
            };

            view.Inventory.CopyTo(packet.Inventory, 0);
            view.Equipment.CopyTo(packet.Equipment, 0);

            told.Enqueue(packet);
        }

        /// <summary>The bag got wider, which a bought expansion does and nothing else does.</summary>
        public static void InventorySize(PlayerObject told, InventorySizeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ResizeInventory { Size = view.Size });
        }

        /// <summary>The mailbox list.</summary>
        public static void Mail(PlayerObject told, MailView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ReceiveMail { Mail = view.Mail });
        }

        /// <summary>
        /// Somebody's fishing line. The object model calls this once per player who should see it —
        /// the rod's owner and everybody in range — because who sees it is its call, not this one's.
        /// </summary>
        public static void Fishing(PlayerObject told, FishingView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.FishingUpdate
            {
                ObjectID = view.ObjectID,
                Fishing = view.Fishing,
                ProgressPercent = view.ProgressPercent,
                ChancePercent = view.ChancePercent,
                FishingPoint = view.FishingPoint,
                FoundFish = view.FoundFish
            });
        }

        /// <summary>The lover line, which is also how each side learns the other is online.</summary>
        public static void Lover(PlayerObject told, LoverView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.LoverUpdate
            {
                Name = view.Name,
                Date = view.Date,
                MapName = view.MapName,
                MarriedDays = view.MarriedDays
            });
        }

        /// <summary>The mentor line, on the same window as the lover one.</summary>
        public static void Mentor(PlayerObject told, MentorView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MentorUpdate
            {
                Name = view.Name,
                Level = view.Level,
                Online = view.Online,
                MenteeEXP = view.MenteeEXP
            });
        }

        /// <summary>The group window's switch.</summary>
        public static void GroupEnabled(PlayerObject told, GroupEnabledView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SwitchGroup { AllowGroup = view.Allow });
        }

        /// <summary>The group window closing, which every member is told about separately.</summary>
        public static void GroupEnded(PlayerObject told, GroupEndedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.DeleteGroup());
        }

        public static void GroupMemberAdded(PlayerObject told, GroupMemberAddedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.AddMember { Name = view.Name });
        }

        public static void GroupMemberRemoved(PlayerObject told, GroupMemberRemovedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.DeleteMember { Name = view.Name });
        }

        public static void GroupInvitation(PlayerObject told, GroupInvitationView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GroupInvite { Name = view.Name });
        }

        public static void GroupMemberMap(PlayerObject told, GroupMemberMapView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GroupMembersMap { PlayerName = view.PlayerName, PlayerMap = view.PlayerMap });
        }

        public static void GroupMemberLocation(PlayerObject told, GroupMemberLocationView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SendMemberLocation { MemberName = view.MemberName, MemberLocation = view.MemberLocation });
        }

        /// <summary>
        /// Gold leaving or entering the guild's storage, drawn on every member's guild window. The
        /// guild decides which members those are; this is called once per member.
        /// </summary>
        public static void GuildStorageGold(PlayerObject told, GuildStorageGoldView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildStorageGoldChange
            {
                Type = view.Type,
                Name = view.Name,
                Amount = view.Amount
            });
        }

        /// <summary>An item moving in the guild's storage, drawn on every member's window.</summary>
        public static void GuildStorageItem(PlayerObject told, GuildStorageItemView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildStorageItemChange
            {
                Type = view.Type,
                User = view.User,
                Item = view.Item,
                To = view.To,
                From = view.From
            });
        }

        /// <summary>The storage grid itself, which only the member who opened it is sent.</summary>
        public static void GuildStorageList(PlayerObject told, GuildStorageListView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildStorageList { Items = view.Items });
        }

        public static void GuildInvitation(PlayerObject told, GuildInvitationView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildInvite { Name = view.Name });
        }

        public static void GuildBuffList(PlayerObject told, GuildBuffListView view)
        {
            if (told == null || view == null) return;

            // The packet's own fields start as empty lists, and a writer that meets a null list throws.
            // A view only fills one of the two, so the untouched one is kept as an empty list rather
            // than passed through as null.
            told.Enqueue(new S.GuildBuffList
            {
                Remove = view.Remove,
                ActiveBuffs = view.ActiveBuffs ?? new List<GuildBuff>(),
                GuildBuffs = view.GuildBuffs ?? new List<GuildBuffInfo>()
            });
        }

        public static void GuildNotice(PlayerObject told, GuildNoticeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildNoticeChange { update = view.Update, notice = view.Notice });
        }

        public static void GuildMemberChange(PlayerObject told, GuildMemberChangeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildMemberChange
            {
                Name = view.Name,
                Status = view.Status,
                RankIndex = view.RankIndex,
                Ranks = view.Ranks
            });
        }

        /// <summary>
        /// The guild's own status line. It is per member — the rank name and the options it grants
        /// differ by rank — so the guild sends it to one member at a time, not to the whole roster.
        /// </summary>
        public static void GuildStatus(PlayerObject told, GuildStatusView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildStatus
            {
                GuildName = view.GuildName,
                GuildRankName = view.GuildRankName,
                Level = view.Level,
                Experience = view.Experience,
                MaxExperience = view.MaxExperience,
                Gold = view.Gold,
                SparePoints = view.SparePoints,
                MemberCount = view.MemberCount,
                MaxMembers = view.MaxMembers,
                Voting = view.Voting,
                ItemCount = view.ItemCount,
                BuffCount = view.BuffCount,
                MyOptions = view.MyOptions,
                MyRankId = view.MyRankId
            });
        }

        /// <summary>The guild's experience bar moving; every member is told the same number.</summary>
        public static void GuildExpGain(PlayerObject told, GuildExpGainView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildExpGain { Amount = view.Amount });
        }

        public static void GuildTerritoryPage(PlayerObject told, GuildTerritoryPageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GuildTerritoryPage { Listings = view.Listings, length = view.Length });
        }

        public static void MarriageRequest(PlayerObject told, MarriageRequestView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MarriageRequest { Name = view.Name });
        }

        public static void DivorceRequest(PlayerObject told, DivorceRequestView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.DivorceRequest { Name = view.Name });
        }

        public static void OutputMessage(PlayerObject told, OutputMessageView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SendOutputMessage { Message = view.Message, Type = view.Type });
        }

        public static void QuestItemRemoved(PlayerObject told, QuestItemRemovedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.DeleteQuestItem { UniqueID = view.UniqueID, Count = view.Count });
        }

        public static void SharedQuest(PlayerObject told, SharedQuestView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ShareQuest { QuestIndex = view.QuestIndex, SharerName = view.SharerName });
        }

        public static void QuestUpdate(PlayerObject told, QuestUpdateView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ChangeQuest
            {
                Quest = view.Quest,
                QuestState = view.State,
                TrackQuest = view.TrackQuest
            });
        }

        public static void QuestLog(PlayerObject told, QuestLogView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.CompleteQuest { CompletedQuests = view.CompletedQuests });
        }

        public static void GameShopStock(PlayerObject told, GameShopStockView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GameShopStock { GIndex = view.GIndex, StockLevel = view.StockLevel });
        }

        public static void GameShopInfo(PlayerObject told, GameShopInfoView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GameShopInfo { Item = view.Item, StockLevel = view.StockLevel });
        }

        public static void SpellToggle(PlayerObject told, SpellToggleView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SpellToggle { ObjectID = view.ObjectID, Spell = view.Spell, CanUse = view.CanUse });
        }

        /// <summary>
        /// The same drawing, addressed to a connection rather than a player: an observer is a
        /// connection that is watching somebody else's screen, and it may have no player of its own.
        /// </summary>
        public static void SpellToggle(MirConnection observer, SpellToggleView view)
        {
            if (observer == null || view == null) return;

            observer.Enqueue(new S.SpellToggle { ObjectID = view.ObjectID, Spell = view.Spell, CanUse = view.CanUse });
        }

        /// <summary>One line in the chat window.</summary>
        public static void Speech(PlayerObject told, SpeechView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.Chat { Message = view.Message, Type = view.Type });
        }

        /// <summary>Speech drawn over an object's head.</summary>
        public static void ObjectSpeech(PlayerObject told, ObjectSpeechView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ObjectChat { ObjectID = view.ObjectID, Text = view.Text, Type = view.Type });
        }

        public static void ChatItem(PlayerObject told, ChatItemView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewChatItem { Item = view.Item });
        }

        public static void TimerSet(PlayerObject told, TimerSetView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SetTimer { Key = view.Key, Seconds = view.Seconds, Type = view.Type });
        }

        public static void TimerExpired(PlayerObject told, TimerExpiredView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ExpireTimer { Key = view.Key });
        }

        public static void Compass(PlayerObject told, CompassView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SetCompass { Location = view.Location });
        }

        public static void ExperienceGained(PlayerObject told, ExperienceGainedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GainExperience { Amount = view.Amount });
        }

        public static void LevelChanged(PlayerObject told, LevelChangedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.LevelChanged { Level = view.Level, Experience = view.Experience, MaxExperience = view.MaxExperience });
        }

        public static void MagicLeveled(PlayerObject told, MagicLeveledView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MagicLeveled { ObjectID = view.ObjectID, Spell = view.Spell, Level = view.Level, Experience = view.Experience });
        }

        public static void AllowObserve(PlayerObject told, AllowObserveView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.AllowObserve { Allow = view.Allow });
        }

        public static void MagicRemoved(PlayerObject told, MagicRemovedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.RemoveMagic { PlaceId = view.PlaceId });
        }

        public static void QuestItemGained(PlayerObject told, QuestItemGainedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GainedQuestItem { Item = view.Item });
        }

        public static void Door(PlayerObject told, DoorView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.Opendoor { DoorIndex = view.DoorIndex });
        }

        public static void MapChanged(PlayerObject told, MapChangedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MapChanged
            {
                MapIndex = view.MapIndex,
                FileName = view.FileName,
                Title = view.Title,
                Weather = view.Weather,
                MiniMap = view.MiniMap,
                BigMap = view.BigMap,
                Lights = view.Lights,
                Location = view.Location,
                Direction = view.Direction,
                MapDarkLight = view.MapDarkLight,
                Music = view.Music
            });
        }

        public static void StartGame(PlayerObject told, StartGameView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.StartGame { Result = view.Result, Resolution = view.Resolution });
        }

        public static void Notice(PlayerObject told, NoticeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UpdateNotice { Notice = view.Notice });
        }

        public static void TimeOfDay(PlayerObject told, TimeOfDayView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.TimeOfDay { Lights = view.Lights });
        }

        public static void AttackMode(PlayerObject told, AttackModeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ChangeAMode { Mode = view.Mode });
        }

        public static void PetMode(PlayerObject told, PetModeView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ChangePMode { Mode = view.Mode });
        }

        public static void DefaultNPC(PlayerObject told, DefaultNPCView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.DefaultNPC { ObjectID = view.ObjectID });
        }

        public static void Revived(PlayerObject told, RevivedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.Revived());
        }

        public static void UnlockHeroAutoPot(PlayerObject told, UnlockHeroAutoPotView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UnlockHeroAutoPot());
        }

        public static void QuestInfo(PlayerObject told, QuestInfoView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewQuestInfo { Info = view.Info });
        }

        public static void RecipeInfo(PlayerObject told, RecipeInfoView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewRecipeInfo { Info = view.Info });
        }

        public static void WorldMapSetup(PlayerObject told, WorldMapSetupView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.WorldMapSetupInfo { Setup = view.Setup, TeleportToNPCCost = view.TeleportToNPCCost });
        }

        public static void NewMapInfo(PlayerObject told, NewMapInfoView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewMapInfo { MapIndex = view.MapIndex, Info = view.Info });
        }

        /// <summary>Addressed to a connection, because an observer is watching somebody else's screen.</summary>
        public static void MapInformation(MirConnection c, MapInformationView view)
        {
            if (c == null || view == null) return;

            c.Enqueue(new S.MapInformation
            {
                MapIndex = view.MapIndex,
                FileName = view.FileName,
                Title = view.Title,
                MiniMap = view.MiniMap,
                Lights = view.Lights,
                BigMap = view.BigMap,
                WeatherParticles = view.WeatherParticles,
                Lightning = view.Lightning,
                Fire = view.Fire,
                MapDarkLight = view.MapDarkLight,
                Music = view.Music
            });
        }

        public static void NPCUpdate(PlayerObject told, NPCUpdateView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCUpdate { NPCID = view.NPCID });
        }

        public static void UserName(PlayerObject told, UserNameView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UserName { Id = view.Id, Name = view.Name });
        }

        public static void AwakeningMaterials(PlayerObject told, AwakeningMaterialsView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.AwakeningNeedMaterials { Materials = view.Materials, MaterialsCount = view.MaterialsCount });
        }

        public static void FriendList(PlayerObject told, FriendListView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.FriendUpdate { Friends = view.Friends });
        }

        public static void RentedItems(PlayerObject told, RentedItemsView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.GetRentedItems { RentedItems = view.RentedItems });
        }

        public static void HeroInfo(PlayerObject told, HeroInfoView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewHeroInfo { Info = view.Info, StorageIndex = view.StorageIndex });
        }

        /// <summary>
        /// A spawned hero, as its owner's window draws it. Both grids and the spell list are copied
        /// into the packet: its arrays are its own, and the hero's live ones must not become them.
        /// </summary>
        public static void HeroInformation(PlayerObject told, HeroInformationView view)
        {
            if (told == null || view == null) return;

            var packet = new S.HeroInformation
            {
                ObjectID = view.ObjectID,
                Name = view.Name ?? string.Empty,
                Class = view.Class,
                Gender = view.Gender,
                Level = view.Level,
                Hair = view.Hair,
                HP = view.HP,
                MP = view.MP,
                Experience = view.Experience,
                MaxExperience = view.MaxExperience,
                Inventory = new UserItem[view.Inventory.Length],
                Equipment = new UserItem[view.Equipment.Length],
                AutoPot = view.AutoPot,
                AutoHPPercent = view.AutoHPPercent,
                AutoMPPercent = view.AutoMPPercent,
                HPItemIndex = view.HPItemIndex,
                MPItemIndex = view.MPItemIndex
            };

            view.Inventory.CopyTo(packet.Inventory, 0);
            view.Equipment.CopyTo(packet.Equipment, 0);
            packet.Magics.AddRange(view.Magics);

            told.Enqueue(packet);
        }

        public static void NPCGoods(PlayerObject told, NPCGoodsView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NPCGoods
            {
                List = view.List,
                Rate = view.Rate,
                Type = view.Type,
                HideAddedStats = view.HideAddedStats
            });
        }

        public static void IntelligentCreatureRename(PlayerObject told, IntelligentCreatureRenameView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.IntelligentCreatureEnableRename());
        }

        /// <summary>Addressed to a connection: an observer's own player is not the one described.</summary>
        public static void UserInformation(MirConnection c, UserInformationView view)
        {
            if (c == null || view == null) return;

            c.Enqueue(new S.UserInformation
            {
                ObjectID = view.ObjectID,
                RealId = view.RealId,
                Name = view.Name,
                GuildName = view.GuildName,
                GuildRank = view.GuildRank,
                NameColour = view.NameColour,
                Class = view.Class,
                Gender = view.Gender,
                Level = view.Level,
                Location = view.Location,
                Direction = view.Direction,
                Hair = view.Hair,
                HP = view.HP,
                MP = view.MP,
                Experience = view.Experience,
                MaxExperience = view.MaxExperience,
                LevelEffects = view.LevelEffects,
                HasHero = view.HasHero,
                HeroBehaviour = view.HeroBehaviour,
                Inventory = view.Inventory,
                Equipment = view.Equipment,
                QuestInventory = view.QuestInventory,
                Gold = view.Gold,
                Credit = view.Credit,
                HasExpandedStorage = view.HasExpandedStorage,
                HasStoragePassword = view.HasStoragePassword,
                RequireStoragePassword = view.RequireStoragePassword,
                StoragePasswordLastSet = view.StoragePasswordLastSet,
                ExpandedStorageExpiryTime = view.ExpandedStorageExpiryTime,
                Magics = view.Magics,
                IntelligentCreatures = view.IntelligentCreatures,
                SummonedCreatureType = view.SummonedCreatureType,
                CreatureSummoned = view.CreatureSummoned,
                AllowObserve = view.AllowObserve,
                Observer = view.Observer
            });
        }

        public static void IntelligentCreatureList(PlayerObject told, IntelligentCreatureListView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.UpdateIntelligentCreatureList
            {
                CreatureSummoned = view.CreatureSummoned,
                SummonedCreatureType = view.SummonedCreatureType,
                PearlCount = view.PearlCount,
                CreatureList = view.CreatureList
            });
        }

        public static void ManageHeroes(PlayerObject told, ManageHeroesView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ManageHeroes
            {
                MaximumCount = view.MaximumCount,
                CurrentHero = view.CurrentHero,
                Heroes = view.Heroes
            });
        }

        public static void MentorRequest(PlayerObject told, MentorRequestView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.MentorRequest { Name = view.Name, Level = view.Level });
        }

        public static void SearchMapResult(PlayerObject told, SearchMapResultView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.SearchMapResult { MapIndex = view.MapIndex, NPCIndex = view.NPCIndex });
        }

        public static void Death(PlayerObject told, DeathView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.Death { Direction = view.Direction, Location = view.Location });
        }

        public static void ObjectHarvest(PlayerObject told, ObjectHarvestView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ObjectHarvest { ObjectID = view.ObjectID, Location = view.Location, Direction = view.Direction });
        }

        /// <summary>The pick swing's finish: the body is a skeleton now, which is its own drawing.</summary>
        public static void ObjectHarvested(PlayerObject told, ObjectHarvestedView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.ObjectHarvested { ObjectID = view.ObjectID, Location = view.Location, Direction = view.Direction });
        }

        public static void PetTurn(PlayerObject told, PetTurnView view)
        {
            if (told == null || view == null) return;

            // The zero is the wire this call has always sent: the packet has never carried an id here,
            // and the gap is recorded rather than fixed (docs/adr/0013, and 0008's rule for behaviour
            // changes with no test to hold them). The presenter spells the zero out instead of leaving
            // it as a default.
            told.Enqueue(ActionPackets.Turn(0, view.Direction, view.Location));
        }

        /// <summary>
        /// The hero-creation window's answer. The object model decides which outcome happened; the
        /// number the client switches on is chosen here, so that all eight live in one table instead
        /// of being spelled out at the seven places that can refuse or accept the request.
        /// </summary>
        public static void HeroCreation(PlayerObject told, HeroCreationView view)
        {
            if (told == null || view == null) return;

            told.Enqueue(new S.NewHero { Result = HeroCreationCode(view.Outcome) });
        }

        /// <summary>
        /// The client's <c>S.NewHero.Result</c> table. The gaps are the client's too: 7 to 9 are
        /// unused, and 10 is what success has always been.
        /// </summary>
        private static byte HeroCreationCode(HeroCreationOutcome outcome)
        {
            switch (outcome)
            {
                case HeroCreationOutcome.Disabled: return 0;
                case HeroCreationOutcome.NameNotAcceptable: return 1;
                case HeroCreationOutcome.GenderUnavailable: return 2;
                case HeroCreationOutcome.ClassUnavailable: return 3;
                case HeroCreationOutcome.LimitReached: return 4;
                case HeroCreationOutcome.NameTaken: return 5;
                case HeroCreationOutcome.NoBagSpace: return 6;
                case HeroCreationOutcome.Created: return 10;
                default: throw new System.ArgumentOutOfRangeException(nameof(outcome), outcome, "no wire code for this hero-creation outcome");
            }
        }
    }
}
