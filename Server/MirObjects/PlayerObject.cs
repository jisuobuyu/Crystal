using System.Drawing;
using C = ClientPackets;
using Server.MirDatabase;
using Server.MirObjects.Items;
using Server.MirEnvir;
using Server.MirNetwork;
using S = ServerPackets;
using System.Text.RegularExpressions;
using Timer = Server.MirEnvir.Timer;

namespace Server.MirObjects
{
    public class PlayerObject : HumanObject
    {
        private long NextTradeTime;
        private long NextGroupInviteTime;

        public int GM_AttackSpeedSynced = -1;

        /// <summary>GM panel movement bonus level (0 = original, 1..10 shortens the walk delay).</summary>
        public int GM_MoveSpeedLevel = 0;

        /// <summary>Stored overrides are looked up once per login.</summary>
        public bool GM_OverridesApplied;

        /// <summary>Last position before a GM teleport (for the panel's "return" action).</summary>
        public Map GM_LastMap;
        public Point GM_LastLocation;
        public bool GM_HasLast;


        public string GMPassword = Settings.GMPassword;
        public bool GMLogin, EnableGroupRecall, EnableGuildInvite, AllowMarriage, AllowLoverRecall, AllowMentor, HasMapShout, HasServerShout; //TODO - Remove        

        public long LastRecallTime, LastTeleportTime, LastProbeTime;
        public long NextMailTime;
        public long MenteeEXP;

        public bool WarZone = false;

        public int CurrentHeroIndex;
        private HeroInfo currentHero;
        public HeroInfo CurrentHero
        {
            get { return currentHero; }
            set
            {
                currentHero = value;

                if (currentHero != null)
                {
                    Info.CurrentHeroIndex = currentHero.Index;
                    for (int i = 0; i < Info.Heroes.Length; i++)
                    {
                        if (Info.Heroes[i].Index != currentHero.Index) continue;
                        CurrentHeroIndex = i;
                        break;
                    }
                }
                else
                {
                    Info.CurrentHeroIndex = 0;
                    CurrentHeroIndex = -1;
                }

            }
        }
        public HeroObject Hero;

        protected AccountInfo account;
        public virtual AccountInfo Account
        {
            get { return account; }
            set { account = value; }
        }

        public override bool CanMove
        {
            get
            {
                return base.CanMove && !Fishing;
            }
        }
        public override bool CanWalk
        {
            get
            {
                return base.CanMove && !Fishing;
            }
        }
        public override bool CanAttack
        {
            get
            {
                return base.CanAttack && !Fishing;
            }
        }
        protected override bool CanCast
        {
            get
            {
                return base.CanCast && !Fishing;
            }
        }

        public bool NewMail = false;

        public override int PKPoints
        {
            get { return Info.PKPoints; }
            set { Info.PKPoints = value; }
        }

        public int BindMapIndex
        {
            get { return Info.BindMapIndex; }
            set { Info.BindMapIndex = value; }
        }
        public Point BindLocation
        {
            get { return Info.BindLocation; }
            set { Info.BindLocation = value; }
        }

        public int FishingChance, FishingChanceCounter, FishingProgressMax, FishingProgress, FishingAutoReelChance = 0, FishingNibbleChance = 0;
        public bool Fishing, FishingAutocast, FishFound, FishFirstFound;

        public const long TurnDelay = 350, HarvestDelay = 350, FishingCastDelay = 750, FishingDelay = 200, MovementDelay = 2000;
        public long ChatTime, ShoutTime, FishingTime, FishingFoundTime, CreatureTimeLeftTicker, RestedTime, MovementTime;

        public byte ChatTick;

        public bool SendIntelligentCreatureUpdates = false;

        protected int _fishCounter, _restedCounter;

        public uint NPCObjectID;
        public int NPCScriptID;
        public NPCPage NPCPage;
        public Dictionary<NPCSegment, bool> NPCSuccess = new Dictionary<NPCSegment, bool>();
        public bool NPCDelayed;
        public List<string> NPCSpeech = new List<string>();
        public Dictionary<string, object> NPCData = new Dictionary<string, object>();

        private bool StorageUnlocked;

        public bool UserMatch;
        public string MatchName;
        public ItemType MatchType;
        public MarketPanelType MarketPanelType;
        public short MinShapes, MaxShapes;

        public int PageSent;
        public List<AuctionInfo> Search = new List<AuctionInfo>();

        public bool CanCreateGuild = false;

        public GuildObject PendingGuildInvite = null;
        public bool GuildNoticeChanged = true; //set to false first time client requests notice list, set to true each time someone in guild edits notice
        public bool GuildMembersChanged = true;//same as above but for members
        public bool GuildCanRequestItems = true;
        public bool RequestedGuildBuffInfo = false;

        public bool CanCreateHero = false;

        public bool AllowGroup
        {
            get { return Info.AllowGroup; }
            set { Info.AllowGroup = value; }
        }

        public bool AllowTrade
        {
            get { return Info.AllowTrade; }
            set { Info.AllowTrade = value; }
        }

        public bool AllowObserve
        {
            get { return Info.AllowObserve; }
            set { Info.AllowObserve = value; }
        }

        public PlayerObject MarriageProposal;
        public PlayerObject DivorceProposal;
        public PlayerObject MentorRequest;

        public PlayerObject GroupInvitation;
        public PlayerObject GroupOwner;
        public PlayerObject TradeInvitation;

        public PlayerObject TradePartner = null;
        public bool TradeLocked = false;
        public uint TradeGoldAmount = 0;

        public PlayerObject ItemRentalPartner = null;
        public UserItem ItemRentalDepositedItem = null;
        public uint ItemRentalFeeAmount = 0;
        public uint ItemRentalPeriodLength = 0;
        public bool ItemRentalFeeLocked = false;
        public bool ItemRentalItemLocked = false;

        private long LastRankUpdate;

        private Map LastValidMap;
        private Point LastValidLocation;

        public List<QuestProgressInfo> CurrentQuests
        {
            get { return Info.CurrentQuests; }
        }

        public List<int> CompletedQuests
        {
            get { return Info.CompletedQuests; }
        }

        public PlayerObject() { }

        public PlayerObject(CharacterInfo info, MirConnection connection) : base(info, connection) { }
        protected override void Load(CharacterInfo info, MirConnection connection)
        {
            if (info.Player != null)
            {
                throw new InvalidOperationException("Player.Info not Null.");
            }

            info.Player = this;
            info.Mount = new MountInfo(this);

            Connection = connection;
            Info = info;
            Account = Connection.Account;
            LastRankUpdate = Context.Time;

            Stats = new Stats();

            Report = new Reporting(this);

            if (Account.AdminAccount)
            {
                IsGM = true;
                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NowGM), Name));
            }

            if (Level == 0) NewCharacter();

            if (Info.GuildIndex != -1)
            {
                MyGuild = Context.GuildByIndex(Info.GuildIndex);
            }

            if (info.CurrentHeroIndex > 0)
                CurrentHero = Context.GetHeroInfo(info.CurrentHeroIndex);

            RefreshStats();

            if (HP == 0)
            {
                SetHP(Stats[Stat.HP]);
                SetMP(Stats[Stat.MP]);

                CurrentLocation = BindLocation;
                CurrentMapIndex = BindMapIndex;

                if (Info.PKPoints >= 200)
                {
                    Map temp = Context.GetMapByNameAndInstance(Settings.PKTownMapName, 1);
                    Point tempLocation = new Point(Settings.PKTownPositionX, Settings.PKTownPositionY);

                    if (temp != null && temp.ValidPoint(tempLocation))
                    {
                        CurrentMapIndex = temp.Info.Index;
                        CurrentLocation = tempLocation;
                    }
                }
            }

            Info.LastLoginDate = Context.Now;
        }

        public void StopGame(byte reason)
        {
            if (Node == null) return;

            if (CurrentMap != null && CurrentMap.ValidPoint(CurrentLocation))
            {
                CurrentMapIndex = CurrentMap.Info.Index;

                if (!CurrentMap.Info.RequiredGroup)
                {
                    LastValidMap = CurrentMap;
                    LastValidLocation = CurrentLocation;
                }
            }

            for (int i = Pets.Count - 1; i >= 0; i--)
            {
                MonsterObject pet = Pets[i];

                if (pet.Race == ObjectType.Creature)
                {
                    //dont save Creatures they will miss alot of AI-Info when they get spawned on login
                    UnSummonIntelligentCreature(((IntelligentCreatureObject)pet).PetType, false);

                    Pets.RemoveAt(i);
                    continue;
                }

                pet.Master = null;

                if (!pet.Dead)
                {
                    switch (Settings.PetSave)
                    {
                        case true when Settings.PetSave is true:

                            switch (Class)
                            {
                                case (MirClass.Assassin):

                                    if (Info.Name != Settings.AssassinCloneName)
                                    {
                                        Info.Pets.Add(new PetInfo(pet));
                                    }

                                    break;
                                default:

                                    Info.Pets.Add(new PetInfo(pet));

                                    break;
                            }

                            break;
                        case false when Settings.PetSave is false:

                            switch (Class)
                            {
                                case (MirClass.Wizard):

                                    if (pet.Name == Settings.CloneName)
                                    {
                                        Info.Pets.Add(new PetInfo(pet));
                                    }
                                    else
                                    {
                                        Info.Pets.Add(new PetInfo(pet)
                                        {
                                            TameTime = pet.TameTime - Context.Time
                                        });
                                    }

                                    break;

                                case (MirClass.Taoist):
                                    if (pet.Name == Settings.SkeletonName || pet.Name == Settings.AngelName || pet.Name == Settings.ShinsuName)
                                        Info.Pets.Add(new PetInfo(pet));

                                    break;
                            }

                            break;
                    }

                    Context.MonsterDespawned();
                    pet.CurrentMap.MonsterCount--;

                    pet.CurrentMap.RemoveObject(pet);
                    pet.Despawn();

                    Pets.RemoveAt(i);
                }
            }

            if (HeroSpawned)
                DespawnHero();

            for (int i = 0; i < Info.Magics.Count; i++)
            {
                var magic = Info.Magics[i];

                if (Context.Time < (magic.CastTime + magic.GetDelay()))
                {
                    magic.CastTime -= Context.Time;
                }
                else
                {
                    magic.CastTime = int.MinValue;
                }
            }

            for (int i = Buffs.Count - 1; i >= 0; i--)
            {
                var buff = Buffs[i];
                buff.Caster = null;
                buff.ObjectID = 0;

                if (buff.Properties.HasFlag(BuffProperty.RemoveOnExit))
                {
                    Buffs.RemoveAt(i);
                }
            }

            for (int i = 0; i < PoisonList.Count; i++)
            {
                var poison = PoisonList[i];
                poison.Owner = null;
            }

            if (MyGuild != null)
            {
                MyGuild.PlayerLogged(this, false);
            }

            Context.RemovePlayer(this);

            CurrentMap.RemoveObject(this);
            BroadcastRemove();

            Despawn();
            LeaveGroup();
            TradeCancel();
            CancelItemRental();
            RefineCancel();
            LogoutRelationship();
            LogoutMentor();

            string logReason = LogOutReason(reason);

            MessageQueue.Enqueue(logReason);

            Fishing = false;

            Info.LastIP = Connection.IPAddress;
            Info.LastLogoutDate = Context.Now;

            Report.Disconnected(logReason);
            Connection.WorldMapSetupSent = false;

            if (!IsGM)
            {
                Context.PlayerWentOffline(this);
            }

            CleanUp();
        }
        private string LogOutReason(byte reason)
        {
            switch (reason)
            {
                //0-10 are 'senddisconnect to client'
                case 0:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ServerClosed), Name);
                case 1:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DoubleLogin), Name);
                case 2:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatMsgTooLong), Name);
                case 3:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ServerCrashed), Name);
                case 4:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.KickedByAdmin), Name);
                case 5:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MaximunConnectionsReached), Name);
                case 6:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AccountBanded), Name);
                case 10:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WrongClientVersion), Name);
                case 20:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutMissingReason), Name);
                case 21:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLogoutReasonTimeoutMessage), Name);
                case 22:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLogoutClosedGameMessage), Name);
                case 23:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutSelectCharReasonMessage), Name);
                case 24:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutReasonObserve), Name);
                default:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutUnknownReason), Name);
            }
        }
        protected override void NewCharacter()
        {
            if (!Context.HasStartPoints) return;

            SetBind();

            base.NewCharacter();
        }
        public override void Process()
        {
            if (Connection == null || Node == null || Info == null) return;

            if (GroupInvitation != null && GroupInvitation.Node == null)
                GroupInvitation = null;

            base.Process();

            if (Settings.RestedPeriod > 0 && Context.Time > RestedTime)
            {
                _restedCounter = InSafeZone ? _restedCounter + 1 : _restedCounter;

                if (_restedCounter > 0)
                {
                    int count = _restedCounter / (Settings.RestedPeriod * 60);

                    GiveRestedBonus(count);
                }

                RestedTime = Context.Time + Settings.Second;
            }

            if (NewMail)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NewMail), ChatType.System);

                GetMail();
            }

            if (Account.HasExpandedStorage && Context.Now > Account.ExpandedStorageExpiryDate)
            {
                Account.HasExpandedStorage = false;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpired), ChatType.System);
                EmitView(new StorageSizeView
                {
                    Size = Account.Storage.Length,
                    HasExpandedStorage = Account.HasExpandedStorage,
                    ExpiryTime = Account.ExpandedStorageExpiryDate
                });
            }

            if (Fishing && Context.Time > FishingTime)
            {
                _fishCounter++;
                UpdateFish();
            }

            // [RG] Immediate enforcement
            if (!IsGM && Node != null && CurrentMap?.Info?.RequiredGroup == true)
            {
                int required = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;

                if (have < required)
                {
                    ForceLeaveGroupRequiredMap();
                }
            }
            RefreshCreaturesTimeLeft();
        }
        public override void Process(DelayedAction action)
        {
            if (action.FlaggedToRemove)
                return;

            switch (action.Type)
            {
                case DelayedType.Magic:
                    CompleteMagic(action.Params);
                    break;
                case DelayedType.Damage:
                    CompleteAttack(action.Params);
                    break;
                case DelayedType.MapMovement:
                    CompleteMapMovement(action.Params);
                    break;
                case DelayedType.Mine:
                    CompleteMine(action.Params);
                    break;
                case DelayedType.NPC:
                    CompleteNPC(action.Params);
                    break;
                case DelayedType.Poison:
                    CompletePoison(action.Params);
                    break;
                case DelayedType.DamageIndicator:
                    CompleteDamageIndicator(action.Params);
                    break;
                case DelayedType.Quest:
                    CompleteQuest(action.Params);
                    break;
                case DelayedType.SpellEffect:
                    CompleteSpellEffect(action.Params);
                    break;
            }
        }
        protected override void Moved()
        {
            base.Moved();
            CheckConquest();
            if (TradePartner != null)
                TradeCancel();

            if (ItemRentalPartner != null)
                CancelItemRental();
        }
        public override void Die()
        {
            if (TryRingRevival(ServerTextKeys.SecondChanceAtLife)) return;

            if (LastHitter != null && LastHitter.Race == ObjectType.Player)
            {
                PlayerObject hitter = (PlayerObject)LastHitter;

                if (AtWar(hitter) || WarZone)
                {
                    hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ProtectedByLaw), ChatType.System);
                }
                else if (Context.Time > BrownTime && PKPoints < 200)
                {
                    UserItem weapon = hitter.Info.Equipment[(byte)EquipmentSlot.Weapon];

                    hitter.PKPoints = Math.Min(int.MaxValue, LastHitter.PKPoints + 100);
                    hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MurderPlayer), Name), ChatType.System);
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MurderedByPlayer), LastHitter.Name), ChatType.System);

                    if (weapon != null && weapon.AddedStats[Stat.Luck] > (Settings.MaxLuck * -1) && Context.Random.Next(4) == 0)
                    {
                        weapon.AddedStats[Stat.Luck]--;
                        hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponHasBeenCursed), ChatType.System);
                        EmitEffects(ItemEffect.RefreshedTo(hitter, weapon));
                    }
                }
            }

            UnSummonIntelligentCreature(SummonedCreatureType);

            if (HeroSpawned)
                DespawnHero();

            for (int i = Pets.Count - 1; i >= 0; i--)
            {
                if (Pets[i].Dead) continue;
                Pets[i].Die();
            }

            RemoveBuff(BuffType.MagicShield);
            RemoveBuff(BuffType.ElementalBarrier);

            if (PKPoints > 200)
                RedDeathDrop(LastHitter);
            else if (!InSafeZone)
                DeathDrop(LastHitter);

            MarkDead();

            EmitView(new DeathView { Direction = Direction, Location = CurrentLocation });
            BroadcastView(new ObjectDiedView { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            ClearOnDeathEffects();

            CallDefaultNPC(DefaultNPCType.Die);

            Report.Died(CurrentMap.Info.FileName);
        }
        private void RedDeathDrop(MapObject killer)
        {
            if (killer == null || killer.Race != ObjectType.Player)
            {
                for (var i = 0; i < Info.Equipment.Length; i++)
                {
                    var item = Info.Equipment[i];

                    if (item == null)
                        continue;

                    if (item.Info.Bind.HasFlag(BindMode.DontDeathdrop))
                        continue;

                    // TODO: Check this.
                    if ((item.WeddingRing != -1) && (Info.Equipment[(int)EquipmentSlot.RingL].UniqueID == item.UniqueID))
                        continue;

                    if (item.SealedInfo != null && item.SealedInfo.ExpiryDate > Context.Now)
                        continue;

                    if (item.Info.Bind.HasFlag(BindMode.BreakOnDeath))
                    {
                        Info.Equipment[i] = null;
                        EmitEffects(ItemEffect.ItemDeleted(this, item));
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ShatteredOnDeath), item.FriendlyName), ChatType.System2);
                        Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
                    }

                    if (item.Count > 1)
                    {
                        var percent = Context.RandomomRange(10, 4);
                        var count = (ushort)Math.Ceiling(item.Count / 10F * percent);

                        if (count > item.Count)
                            throw new ArgumentOutOfRangeException();

                        var temp2 = Context.CreateFreshItem(item.Info);
                        temp2.Count = count;

                        if (!DropItem(temp2, Settings.DropRange, true))
                            continue;

                        if (count == item.Count)
                            Info.Equipment[i] = null;

                        EmitEffects(ItemEffect.ItemDeleted(this, item, count));
                        item.Count -= count;

                        Report.ItemChanged(item, count, 1, "RedDeathDrop");
                    }
                    else if (Context.Random.Next(10) == 0)
                    {
                        if (Context.ReturnRentalItem(item, item.RentalInformation?.OwnerName, Info))
                        {
                            Info.Equipment[i] = null;
                            EmitEffects(ItemEffect.ItemDeleted(this, item));

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerDeathItemReturn), item.Info.FriendlyName), ChatType.Hint);
                            Report.ItemMailed(item, 1, 1, "Death Dropped Rental Item");

                            continue;
                        }

                        if (!DropItem(item, Settings.DropRange, true))
                            continue;

                        if (item.Info.GlobalDropNotify)
                            foreach (var player in Context.OnlinePlayers)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerDroppedItem), Name, item.FriendlyName), ChatType.System2);
                            }

                        Info.Equipment[i] = null;
                        EmitEffects(ItemEffect.ItemDeleted(this, item));

                        Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
                    }
                }

            }

            for (var i = 0; i < Info.Inventory.Length; i++)
            {
                var item = Info.Inventory[i];

                if (item == null)
                    continue;

                if (item.Info.Bind.HasFlag(BindMode.DontDeathdrop))
                    continue;

                if (item.WeddingRing != -1)
                    continue;

                if (item.SealedInfo != null && item.SealedInfo.ExpiryDate > Context.Now)
                    continue;

                if (Context.ReturnRentalItem(item, item.RentalInformation?.OwnerName, Info))
                {
                    Info.Inventory[i] = null;
                    EmitEffects(ItemEffect.ItemDeleted(this, item));

                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemReturnedToOwnerOnDeath), item.Info.FriendlyName), ChatType.Hint);
                    Report.ItemMailed(item, 1, 1, "Death Dropped Rental Item");

                    continue;
                }

                if (!DropItem(item, Settings.DropRange, true))
                    continue;

                if (item.Info.GlobalDropNotify)
                    foreach (var player in Context.OnlinePlayers)
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerItemDropped), Name, item.FriendlyName), ChatType.System2);
                    }

                Info.Inventory[i] = null;
                EmitEffects(ItemEffect.ItemDeleted(this, item));

                Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
            }

            RefreshStats();
        }
        public override void WinExp(uint amount, uint targetLevel = 0)
        {
            if (CurrentMap?.Info?.NoExperience == true) return;

            int expPoint;
            uint originalAmount = amount;

            expPoint = ReduceExp(amount, targetLevel);
            expPoint = (int)(expPoint * Settings.ExpRate);

            //party
            float[] partyExpRate = { 1.0F, 1.3F, 1.4F, 1.5F, 1.6F, 1.7F, 1.8F, 1.9F, 2F, 2.1F, 2.2F };

            if (GroupMembers != null)
            {
                int sumLevel = 0;
                int nearCount = 0;
                for (int i = 0; i < GroupMembers.Count; i++)
                {
                    PlayerObject player = GroupMembers[i];

                    if (Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        sumLevel += player.Level;
                        nearCount++;
                    }
                }

                if (nearCount > partyExpRate.Length) nearCount = partyExpRate.Length;

                for (int i = 0; i < GroupMembers.Count; i++)
                {
                    PlayerObject player = GroupMembers[i];
                    if (player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) && !player.Dead)
                    {
                        player.GainExp((uint)((float)expPoint * partyExpRate[nearCount - 1] * (float)player.Level / (float)sumLevel));
                    }
                }
            }
            else
            {
                GainExp((uint)expPoint);
            }

            if (HeroSpawned && !Hero.Dead)
            {
                expPoint = Hero.ReduceExp(amount, targetLevel);
                expPoint = (int)(expPoint * Settings.ExpRate);
                Hero.GainExp((uint)expPoint);
            }
        }
        public override void GainExp(uint amount)
        {
            if (!CanGainExp) return;

            if (amount == 0) return;

            if (CurrentMap?.Info?.NoExperience == true) return;

            if (Info.Married != 0)
            {
                if (HasBuff(BuffType.Lover, out Buff buff))
                {
                    CharacterInfo lover = Context.GetCharacterInfo(Info.Married);
                    PlayerObject loverPlayer = Context.GetPlayer(lover.Name);
                    if (loverPlayer != null && loverPlayer.CurrentMap == CurrentMap && Functions.InRange(loverPlayer.CurrentLocation, CurrentLocation, Globals.DataRange) && !loverPlayer.Dead)
                    {
                        amount += (uint)Math.Max(0, (amount * Stats[Stat.LoverExpRatePercent]) / 100);
                    }
                }
            }

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                if (HasBuff(BuffType.Mentee, out _))
                {
                    CharacterInfo mentor = Context.GetCharacterInfo(Info.Mentor);
                    PlayerObject mentorPlayer = Context.GetPlayer(mentor.Name);
                    if (mentorPlayer != null && mentorPlayer.CurrentMap == CurrentMap && Functions.InRange(mentorPlayer.CurrentLocation, CurrentLocation, Globals.DataRange) && !mentorPlayer.Dead)
                    {
                        if (GroupMembers != null && GroupMembers.Contains(mentorPlayer))
                            amount += (uint)Math.Max(0, (amount * Stats[Stat.MentorExpRatePercent]) / 100);
                    }
                }
            }

            if (Stats[Stat.ExpRatePercent] > 0)
            {
                amount += (uint)Math.Max(0, (amount * Stats[Stat.ExpRatePercent]) / 100);
            }

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                MenteeEXP += (amount * Settings.MenteeExpBank) / 100;
            }

            Experience += amount;

            EmitView(new ExperienceGainedView { Amount = amount });

            for (int i = 0; i < Pets.Count; i++)
            {
                MonsterObject monster = Pets[i];
                if (monster.CurrentMap == CurrentMap && Functions.InRange(monster.CurrentLocation, CurrentLocation, Globals.DataRange) && !monster.Dead)
                    monster.PetExp(amount);
            }

            if (MyGuild != null && MyGuild.Name != Settings.NewbieGuild)
                MyGuild.GainExp(amount);

            if (Experience < MaxExperience) return;
            if (Level >= ushort.MaxValue) return;

            //Calculate increased levels
            var experience = Experience;

            while (experience >= MaxExperience)
            {
                Level++;
                experience -= MaxExperience;

                RefreshLevelStats();

                if (Level >= ushort.MaxValue) break;
            }

            Experience = experience;

            LevelUp();

            if (IsGM) return;
            if ((LastRankUpdate + 3600 * 1000) > Context.Time)
            {
                LastRankUpdate = Context.Time;
                Context.UpdateRanking(Info);
            }
        }
        public override void LevelUp()
        {
            CallDefaultNPC(DefaultNPCType.LevelUp);

            base.LevelUp();

            EmitView(new LevelChangedView { Level = Level, Experience = Experience, MaxExperience = MaxExperience });

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                CharacterInfo Mentor = Context.GetCharacterInfo(Info.Mentor);
                if ((Mentor != null) && ((Info.Level + Settings.MentorLevelGap) > Mentor.Level))
                    MentorBreak();
            }

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange))
                    CurrentMap.NPCs[i].CheckVisible(this);
            }
            Report.Levelled(Level);

            if (IsGM) return;
            Context.UpdateRanking(Info);
        }
        private void AddQuestItem(UserItem item)
        {
            if (item.Info.StackSize > 1) //Stackable
            {
                for (int i = 0; i < Info.QuestInventory.Length; i++)
                {
                    UserItem temp = Info.QuestInventory[i];
                    if (!item.CanStackWith(temp) || temp.Count >= temp.Info.StackSize) continue;

                    if (item.Count + temp.Count <= temp.Info.StackSize)
                    {
                        temp.Count += item.Count;
                        return;
                    }
                    item.Count -= (ushort)(temp.Info.StackSize - temp.Count);
                    temp.Count = temp.Info.StackSize;
                }
            }

            for (int i = 0; i < Info.QuestInventory.Length; i++)
            {
                if (Info.QuestInventory[i] != null) continue;
                Info.QuestInventory[i] = item;

                return;
            }
        }
        public void CheckQuestInfo(QuestInfo info)
        {
            if (Connection.SentQuestInfo.Contains(info)) return;
            EmitView(new QuestInfoView { Info = info.CreateClientQuestInfo(this) });
            Connection.SentQuestInfo.Add(info);
        }
        public void CheckRecipeInfo(RecipeInfo info)
        {
            if (Connection.SentRecipeInfo.Contains(info)) return;

            CheckItemInfo(info.Item.Info);

            foreach (var tool in info.Tools)
            {
                CheckItemInfo(tool.Info);
            }

            foreach (var ingredient in info.Ingredients)
            {
                CheckItemInfo(ingredient.Info);
            }

            EmitView(new RecipeInfoView { Info = info.CreateClientRecipeInfo() });
            Connection.SentRecipeInfo.Add(info);
        }
        public void CheckMapInfo(MapInfo mapInfo)
        {
            if (!Connection.WorldMapSetupSent)
            {
                EmitView(new WorldMapSetupView { Setup = Settings.WorldMapSetup, TeleportToNPCCost = Settings.TeleportToNPCCost });
                Connection.WorldMapSetupSent = true;
            }

            if (Connection.SentMapInfo.Contains(mapInfo)) return;

            var map = Context.GetMap(mapInfo.Index);
            if (map == null) return;

            var info = new ClientMapInfo()
            {
                Width = map.Width,
                Height = map.Height,
                BigMap = mapInfo.BigMap,
                Title = mapInfo.Title
            };

            foreach (MovementInfo mInfo in mapInfo.Movements.Where(x => x.ShowOnBigMap))
            {
                Map destMap = Context.GetMap(mInfo.MapIndex);
                if (destMap is null)
                    continue;
                var cmInfo = new ClientMovementInfo()
                {
                    Destination = mInfo.MapIndex,
                    Location = mInfo.Source,
                    Icon = mInfo.Icon
                };

                cmInfo.Title = destMap.Info.Title;

                info.Movements.Add(cmInfo);
            }

            foreach (NPCObject npc in Context.BigMapNPCs(map))
            {
                ClientNPCInfo clientInfo = npc.Info.ClientInformation;
                clientInfo.ObjectID = npc.ObjectID;
                info.NPCs.Add(clientInfo);
            }

            EmitView(new NewMapInfoView { MapIndex = mapInfo.Index, Info = info });
            Connection.SentMapInfo.Add(mapInfo);
        }
        private void SetBind()
        {
            SafeZoneInfo szi = Context.RandomStartPoint();

            BindMapIndex = szi.Info.Index;
            BindLocation = szi.Location;
        }
        protected override void SetBindSafeZone(SafeZoneInfo szi)
        {
            BindLocation = szi.Location;
            BindMapIndex = CurrentMapIndex;
        }
        public void StartGame()
        {
            Map temp = Context.GetMap(CurrentMapIndex);

            if (temp != null && temp.Info.NoReconnect)
            {
                Map temp1 = Context.GetMapByNameAndInstance(temp.Info.NoReconnectMap);
                if (temp1 != null)
                {
                    temp = temp1;
                    CurrentMapIndex = temp.Info.Index;
                    CurrentLocation = GetRandomPoint(40, 0, temp);
                }
            }

            if (temp == null || !temp.ValidPoint(CurrentLocation))
            {
                temp = Context.GetMap(BindMapIndex);

                if (temp == null || !temp.ValidPoint(BindLocation))
                {
                    SetBind();
                    temp = Context.GetMap(BindMapIndex);

                    if (temp == null || !temp.ValidPoint(BindLocation))
                    {
                        StartGameFailed();
                        return;
                    }
                }
                CurrentMapIndex = BindMapIndex;
                CurrentLocation = BindLocation;
            }
            CurrentMapIndex = temp.Info.Index;
            temp.AddObject(this);
            CurrentMap = temp;
            Context.AddPlayer(this);

            StartGameSuccess();

            if (!IsGM && CurrentMap?.Info?.RequiredGroup == true)
            {
                int required = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;

                if (have < required)
                {
                    ForceLeaveGroupRequiredMap();
                }
            }

            //Call Login NPC
            CallDefaultNPC(DefaultNPCType.Login);

            //Call Daily NPC
            if (Info.NewDay)
            {
                CallDefaultNPC(DefaultNPCType.Daily);
            }
        }
        private void StartGameSuccess()
        {
            Connection.Stage = GameStage.Game;

            EmitView(new StartGameView { Result = 4, Resolution = Settings.AllowedResolution });
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.Welcome), GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameName)), ChatType.Hint);

            if (Settings.TestServer)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameIsTestMode), ChatType.Hint);
                Chat("@GAMEMASTER");
            }

            for (int i = 0; i < Info.Magics.Count; i++)
            {
                var magic = Info.Magics[i];
                magic.CastTime += Context.Time;

                if (magic.CastTime + magic.GetDelay() < Context.Time)
                {
                    magic.CastTime = int.MinValue;
                }
            }

            if (Info.GuildIndex != -1)
            {
                if (MyGuild == null)
                {
                    Info.GuildIndex = -1;
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RemoveGuild), ChatType.System);
                }
                else
                {
                    MyGuildRank = MyGuild.FindRank(Info.Name);
                    if (MyGuildRank == null)
                    {
                        MyGuild = null;
                        Info.GuildIndex = -1;
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RemoveGuild), ChatType.System);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(Settings.Notice.Message) && Settings.Notice.LastUpdate > Info.LastLogoutDate)
            {
                EmitView(new NoticeView { Notice = Settings.Notice });
            }

            SetLevelEffects();

            GetItemInfo(Connection);
            GetMapInfo(Connection);
            GetUserInfo(Connection);

            Spawned();

            GetQuestInfo();
            GetRecipeInfo();

            GetCompletedQuests();

            GetMail();
            GetFriends();
            GetRelationship();

            if (Info.Mentor != 0 && Info.MentorDate.AddDays(Settings.MentorLength) < Context.Now)
            {
                MentorBreak();
            }
            else
            {
                GetMentor();
            }

            CheckConquest();

            GetGameShop();

            for (int i = 0; i < CurrentQuests.Count; i++)
            {
                var quest = CurrentQuests[i];
                quest.Init(this);
                SendUpdateQuest(quest, QuestState.Add);
            }

            SendBaseStats();
            GetObjectsPassive();
            EmitView(new TimeOfDayView { Lights = Context.Lights });
            EmitView(new AttackModeView { Mode = AMode });
            EmitView(new PetModeView { Mode = PMode });
            EmitView(new GroupEnabledView { Allow = AllowGroup });

            EmitView(new DefaultNPCView { ObjectID = Context.DefaultNPCObjectID });

            EmitView(new GuildBuffListView { GuildBuffs = Settings.Guild_BuffList });
            RequestedGuildBuffInfo = true;

            if (Info.Thrusting) EmitView(new SpellToggleView { ObjectID = ObjectID, Spell = Spell.Thrusting, CanUse = true });
            if (Info.HalfMoon) EmitView(new SpellToggleView { ObjectID = ObjectID, Spell = Spell.HalfMoon, CanUse = true });
            if (Info.CrossHalfMoon) EmitView(new SpellToggleView { ObjectID = ObjectID, Spell = Spell.CrossHalfMoon, CanUse = true });
            if (Info.DoubleSlash) EmitView(new SpellToggleView { ObjectID = ObjectID, Spell = Spell.DoubleSlash, CanUse = true });

            // --- Re-spawn saved pets ---
            for (int i = 0; i < Info.Pets.Count; i++)
            {
                MonsterObject monster;

                PetInfo info = Info.Pets[i];

                var monsterInfo = Context.GetMonsterInfo(info.MonsterIndex);
                if (monsterInfo == null) continue;

                monster = MonsterObject.GetMonster(monsterInfo);
                if (monster == null) continue;

                monster.PetLevel = info.Level;
                monster.MaxPetLevel = info.MaxPetLevel;
                monster.PetExperience = info.Experience;
                monster.Master = this;

                switch (Settings.PetSave)
                {
                    case true when Settings.PetSave is true:
                        if (monster.Info.Name == Settings.CloneName)
                        {
                            monster.ActionTime = Context.Time + 1000;
                            monster.RefreshNameColour(false);
                        }
                        break;

                    case false when Settings.PetSave is false:
                        switch (Class)
                        {
                            case (MirClass.Wizard):
                                if (monster.Info.Name == Settings.CloneName)
                                {
                                    monster.ActionTime = Context.Time + 1000;
                                    monster.RefreshNameColour(false);
                                }
                                else
                                {
                                    monster.TameTime = Context.Time + info.TameTime;
                                }
                                break;
                        }
                        break;
                }

                // [grimchamp] leave refresh here incase future code sets levels or stats in above switch
                monster.RefreshAll();

                Pets.Add(monster);

                if (!monster.Spawn(CurrentMap, Back))
                {
                    monster.Spawn(CurrentMap, CurrentLocation);
                }

                monster.SetHP(info.HP);
            }

            Info.Pets.Clear();

            // Restore buffs
            for (int i = 0; i < Buffs.Count; i++)
            {
                var buff = Buffs[i];
                buff.LastTime = Context.Time;
                buff.ObjectID = ObjectID;

                AddBuff(buff.Type, null, (int)buff.ExpireTime, buff.Stats, true, true, buff.Values);
            }

            // Restore poisons
            for (int i = 0; i < PoisonList.Count; i++)
            {
                var poison = PoisonList[i];
                poison.TickTime = Context.Time;
            }

            if (MyGuild != null)
            {
                MyGuild.PlayerLogged(this, true);
                if (MyGuild.BuffList.Count > 0)
                {
                    EmitView(new GuildBuffListView { ActiveBuffs = MyGuild.BuffList });
                }
            }

            if (HasHero && Info.HeroSpawned)
                SummonHero();

            // **** NEW: apply map entry rules on login (NoPets/NoGroup/NoHero + MapEnter + party UI) ****
            // This ensures pets unfreeze if the current map allows pets, disbands on NoGroup, and despawns hero on NoHero.
            ApplyMapEntryRules(true);

            if (InSafeZone && Info.LastLogoutDate > DateTime.MinValue)
            {
                double totalMinutes = (Context.Now - Info.LastLogoutDate).TotalMinutes;
                _restedCounter = (int)(totalMinutes * 60);
            }

            if (Info.Mail.Count > Settings.MailCapacity)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MailOverflowing), ChatType.System);
            }

            Report.Connected(Connection.IPAddress);

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasConnected), Info.Name));

            if (IsGM)
            {
                UpdateGMBuff();
            }
            else
            {
                LastRankUpdate = Context.Time;
                Context.UpdateRanking(Info);
                Context.PlayerCameOnline(this);
            }
        }

        private void StartGameFailed()
        {
            EmitView(new StartGameView { Result = 3 });
            CleanUp();
        }
        public void GiveRestedBonus(int count)
        {
            if (count > 0)
            {
                long existingTime = 0;

                if (HasBuff(BuffType.Rested, out Buff rested))
                {
                    existingTime = rested.ExpireTime;
                }

                int duration = (int)Math.Min(int.MaxValue, ((Settings.RestedBuffLength * Settings.Minute) * count) + existingTime);
                int maxDuration = (Settings.RestedBuffLength * Settings.Minute) * Settings.RestedMaxBonus;

                if (duration > maxDuration) duration = maxDuration;

                AddBuff(BuffType.Rested, this, duration, new Stats { [Stat.ExpRatePercent] = Settings.RestedExpBonus });

                _restedCounter = 0;
            }
        }
        public override void Revive(int hp, bool effect)
        {
            if (!Dead) return;

            base.Revive(hp, effect);

            GetObjects();

            Fishing = false;
            EmitView(BuildFishingView());
            GroupMemberMapNameChanged();
            GetPlayerLocation();
        }
        public void TownRevive()
        {
            if (!Dead) return;

            Map temp = Context.GetMap(BindMapIndex);
            Point bindLocation = BindLocation;

            if (Info.PKPoints >= 200)
            {
                temp = Context.GetMapByNameAndInstance(Settings.PKTownMapName, 1);
                bindLocation = new Point(Settings.PKTownPositionX, Settings.PKTownPositionY);

                if (temp == null)
                {
                    temp = Context.GetMap(BindMapIndex);
                    bindLocation = BindLocation;
                }
            }

            if (temp == null || !temp.ValidPoint(bindLocation)) return;

            Dead = false;
            SetHP(Stats[Stat.HP]);
            SetMP(Stats[Stat.MP]);
            RefreshStats();

            CurrentMap.RemoveObject(this);
            BroadcastRemove();

            CurrentMap = temp;
            CurrentLocation = bindLocation;

            CurrentMap.AddObject(this);

            EmitView(BuildMapChangedView());

            GetObjects();
            EmitView(new RevivedView());
            BroadcastView(new ObjectRevivedView { ObjectID = ObjectID, Effect = true });

            InSafeZone = true;
            Fishing = false;
            EmitView(BuildFishingView());
            GroupMemberMapNameChanged();
            GetPlayerLocation();
        }
        public override bool Teleport(Map temp, Point location, bool effects = true, byte effectnumber = 0)
        {
            if (temp == null) return false;

            Map oldMap = CurrentMap;
            Point oldLocation = CurrentLocation;
            bool mapChanged = temp != oldMap;

            // RequiredGroup PRE-GATE (deny before leaving source) ---
            if (temp.Info.RequiredGroup && !IsGM)
            {
                int required = Math.Max(2, temp.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;
                if (have < required)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MapGroupRequirement, required), ChatType.System);
                    return false;
                }
            }

            if (!base.Teleport(temp, location, effects)) return false;

            if (!temp.Info.RequiredGroup)
            {
                LastValidMap = temp;
                LastValidLocation = location;
            }

            if (TradePartner != null) TradeCancel();
            if (ItemRentalPartner != null) CancelItemRental();

            GetObjectsPassive();
            CheckConquest();

            Fishing = false;
            EmitView(BuildFishingView());

            if (mapChanged)
            {
                ApplyMapEntryRules(mapChanged);
            }

            GetPlayerLocation();


            if (MapHasGroupRequirement(CurrentMap) && !IsValidForGroupRequiredMap())
            {
                ForceLeaveGroupRequiredMap();
            }

            return true;
        }
        // Run after a successful map change (movement or teleport)
        private void ApplyMapEntryRules(bool mapChanged)
        {
            if (!mapChanged) return;

            // MapEnter NPC hook
            CallDefaultNPC(DefaultNPCType.MapEnter, CurrentMap.Info.FileName);

            // NoGroup: solo-only maps
            if (CurrentMap.Info.NoGroup && GroupMembers != null)
            {
                DisbandGroup(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupingDisabledOnMap));
            }

            // NoPets: freeze combat pets while allowing pickup creatures to keep working
            if (CurrentMap.Info.NoPets)
            {
                bool restrictedPetFound = false;

                foreach (var pet in Pets)
                {
                    if (!PetAffectedByNoPetRule(pet)) continue;

                    pet.Target = null;
                    pet.Frozen = true;
                    pet.PMode = PetMode.None;

                    // small visual nudge
                    pet.BroadcastView(new PetTurnView { Direction = pet.Direction, Location = pet.CurrentLocation });
                    restrictedPetFound = true;
                }

                if (restrictedPetFound)
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetsNotAllowedOnMap), ChatType.System);
            }

            else
            {
                foreach (var pet in Pets)
                {
                    if (!PetAffectedByNoPetRule(pet)) continue;

                    pet.Frozen = false;
                    pet.PMode = PetMode.Both;
                    pet.BroadcastInfo();
                }
            }

            // NoIntelligentCreatures: unsummon pickup pets
            if (CurrentMap.Info.NoIntelligentCreatures && CreatureSummoned && SummonedCreatureType != IntelligentCreatureType.None)
            {
                IntelligentCreatureType dismissedType = SummonedCreatureType;
                UnSummonIntelligentCreature(dismissedType);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IntelligentCreaturesNotAllowedOnMap), ChatType.System);
            }

            // NoHero: despawn on entry
            if (CurrentMap.Info.NoHero && Hero != null)
            {
                DespawnHero();
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroesNotAllowedOnMap), ChatType.System);

                if (Hero != null)
                    Context.UnregisterHero(Hero);
            }

            // Party UI refresh
            GroupMemberMapNameChanged();
        }

        private static bool PetAffectedByNoPetRule(MonsterObject pet)
        {
            return pet != null && !pet.Dead && !pet.IgnoresNoPetRestriction;
        }

        static readonly ServerPacketIds[] BroadcastObservePackets = new ServerPacketIds[]
        {
            ServerPacketIds.ObjectTurn,
            ServerPacketIds.ObjectWalk,
            ServerPacketIds.ObjectRun,
            ServerPacketIds.ObjectAttack,
            ServerPacketIds.ObjectRangeAttack,
            ServerPacketIds.ObjectMagic,
            ServerPacketIds.ObjectHarvest
        };

        public override void Broadcast(Packet p)
        {
            if (p == null || CurrentMap == null) return;

            base.Broadcast(p);

            if (Array.Exists(BroadcastObservePackets, x => x == (ServerPacketIds)p.Index))
            {
                foreach (MirConnection c in Connection.Observers)
                    c.Enqueue(p);
            }
        }

        public void AddObserver(MirConnection observer)
        {
            if (observer == Connection) return;

            Connection.AddObserver(observer);
            GetItemInfo(observer);
            GetMapInfo(observer);
            GetUserInfo(observer);
            GetObjectsPassive(observer);

            if (Info.Thrusting) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.Thrusting, CanUse = true });
            if (Info.HalfMoon) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.HalfMoon, CanUse = true });
            if (Info.CrossHalfMoon) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.CrossHalfMoon, CanUse = true });
            if (Info.DoubleSlash) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.DoubleSlash, CanUse = true });
            if (Slaying) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.Slaying, CanUse = true });
            if (FlamingSword) ViewPresenter.SpellToggle(observer, new SpellToggleView { ObjectID = ObjectID, Spell = Spell.FlamingSword, CanUse = true });

            if (observer.Player != null)
                observer.Player.StopGame(24);
        }

        protected virtual void GetItemInfo(MirConnection c)
        {
            UserItem item;
            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                item = Info.Inventory[i];
                if (item == null) continue;

                c.CheckItem(item);
            }

            for (int i = 0; i < Info.Equipment.Length; i++)
            {
                item = Info.Equipment[i];

                if (item == null) continue;

                c.CheckItem(item);
            }

            for (int i = 0; i < Info.QuestInventory.Length; i++)
            {
                item = Info.QuestInventory[i];

                if (item == null) continue;
                c.CheckItem(item);
            }
        }
        public void GetUserInfo(MirConnection c)//was private luke
        {
            string guildname = MyGuild != null ? MyGuild.Name : "";
            string guildrank = MyGuild != null ? MyGuildRank.Name : "";

            var magics = new List<ClientMagic>();
            for (int i = 0; i < Info.Magics.Count; i++)
                magics.Add(Info.Magics[i].CreateClientMagic());

            var inventory = new UserItem[Info.Inventory.Length];
            var equipment = new UserItem[Info.Equipment.Length];
            var questInventory = new UserItem[Info.QuestInventory.Length];
            Info.Inventory.CopyTo(inventory, 0);
            Info.Equipment.CopyTo(equipment, 0);
            Info.QuestInventory.CopyTo(questInventory, 0);

            var creatures = new List<ClientIntelligentCreature>();
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                creatures.Add(Info.IntelligentCreatures[i].CreateClientIntelligentCreature());

            ViewPresenter.UserInformation(c, new UserInformationView
            {
                ObjectID = ObjectID,
                RealId = (uint)Info.Index,
                Name = Name,
                GuildName = guildname,
                GuildRank = guildrank,
                NameColour = GetNameColour(this),
                Class = Class,
                Gender = Gender,
                Level = Level,
                Location = CurrentLocation,
                Direction = Direction,
                Hair = Hair,
                HP = HP,
                MP = MP,

                Experience = Experience,
                MaxExperience = MaxExperience,

                LevelEffects = LevelEffects,

                HasHero = HasHero,
                HeroBehaviour = Info.HeroBehaviour,

                Inventory = inventory,
                Equipment = equipment,
                QuestInventory = questInventory,
                Gold = Account.Gold,
                Credit = Account.Credit,
                HasExpandedStorage = Account.ExpandedStorageExpiryDate > Context.Now ? true : false,
                HasStoragePassword = Account.HasStoragePassword,
                RequireStoragePassword = Settings.RequireStoragePassword,
                StoragePasswordLastSet = Account.StoragePasswordLastSet,
                ExpandedStorageExpiryTime = Account.ExpandedStorageExpiryDate,
                AllowObserve = AllowObserve,
                Observer = c != Connection,

                Magics = magics,
                IntelligentCreatures = creatures,
                SummonedCreatureType = SummonedCreatureType,
                CreatureSummoned = CreatureSummoned
            });
        }
        private void GetMapInfo(MirConnection c)
        {
            ViewPresenter.MapInformation(c, new MapInformationView
            {
                MapIndex = CurrentMap.Info.Index,
                FileName = CurrentMap.Info.FileName,
                Title = CurrentMap.Info.Title,
                MiniMap = CurrentMap.Info.MiniMap,
                Lights = CurrentMap.Info.Light,
                BigMap = CurrentMap.Info.BigMap,
                WeatherParticles = CurrentMap.Info.WeatherParticles,
                Lightning = CurrentMap.Info.Lightning,
                Fire = CurrentMap.Info.Fire,
                MapDarkLight = CurrentMap.Info.MapDarkLight,
                Music = CurrentMap.Info.Music
            });
        }
        private void GetQuestInfo()
        {
            var quests = Context.Quests;

            for (int i = 0; i < quests.Count; i++)
            {
                CheckQuestInfo(quests[i]);
            }
        }
        private void GetRecipeInfo()
        {
            var recipes = Context.Recipes;

            for (int i = 0; i < recipes.Count; i++)
            {
                CheckRecipeInfo(recipes[i]);
            }
        }
        private void GetObjects()
        {
            for (int y = CurrentLocation.Y - Globals.DataRange; y <= CurrentLocation.Y + Globals.DataRange; y++)
            {
                if (y < 0) continue;
                if (y >= CurrentMap.Height) break;

                for (int x = CurrentLocation.X - Globals.DataRange; x <= CurrentLocation.X + Globals.DataRange; x++)
                {
                    if (x < 0) continue;
                    if (x >= CurrentMap.Width) break;
                    if (x < 0 || x >= CurrentMap.Width) continue;

                    Cell cell = CurrentMap.GetCell(x, y);

                    if (!cell.Valid || cell.Objects == null) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];

                        //if (ob.Race == ObjectType.Player && ob.Observer) continue;

                        ob.Add(this);
                    }
                }
            }
        }
        private void GetObjectsPassive(MirConnection c = null)
        {
            for (int y = CurrentLocation.Y - Globals.DataRange; y <= CurrentLocation.Y + Globals.DataRange; y++)
            {
                if (y < 0) continue;
                if (y >= CurrentMap.Height) break;

                for (int x = CurrentLocation.X - Globals.DataRange; x <= CurrentLocation.X + Globals.DataRange; x++)
                {
                    if (x < 0) continue;
                    if (x >= CurrentMap.Width) break;
                    if (x < 0 || x >= CurrentMap.Width) continue;

                    Cell cell = CurrentMap.GetCell(x, y);

                    if (!cell.Valid || cell.Objects == null) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];
                        if (ob == this) continue;

                        if (ob.Race == ObjectType.Player)
                        {
                            PlayerObject Player = (PlayerObject)ob;
                            Enqueue(Player.GetInfoEx(this), c);
                        }
                        else if (ob.Race == ObjectType.Spell)
                        {
                            SpellObject obSpell = (SpellObject)ob;

                            if ((obSpell.Spell != Spell.ExplosiveTrap) || (obSpell.Caster != null && IsFriendlyTarget(obSpell.Caster)))
                                Enqueue(ob.GetInfo(), c);
                        }
                        else if (ob.Race == ObjectType.Merchant)
                        {
                            NPCObject NPC = (NPCObject)ob;

                            NPC.CheckVisible(this);

                            if (NPC.VisibleLog[Info.Index] && NPC.Visible) Enqueue(ob.GetInfo(), c);
                        }
                        else
                        {
                            Enqueue(ob.GetInfo(), c);
                        }

                        if (ob.Race == ObjectType.Player || ob.Race == ObjectType.Monster || ob.Race == ObjectType.Hero)
                        {
                            ob.SendHealth(this);
                        }
                    }
                }
            }
        }
        public override void RefreshGuildBuffs()
        {
            if (MyGuild == null) return;
            if (MyGuild.BuffList.Count == 0) return;

            for (int i = 0; i < MyGuild.BuffList.Count; i++)
            {
                GuildBuff buff = MyGuild.BuffList[i];
                if ((buff.Info == null) || (!buff.Active)) continue;

                Stats.Add(buff.Info.Stats);
            }
        }

        public override void RefreshNameColour()
        {
            ApplyNameColour(GetNameColour(this));
        }

        public override Color GetNameColour(HumanObject human)
        {
            if (human == null) return NameColour;

            if (human is PlayerObject player)
            {
                if (player.PKPoints >= 200)
                    return Color.Red;

                if (Context.Time < player.BrownTime)
                    return Color.SaddleBrown;

                if (player.WarZone)
                {
                    if (player.MyGuild == null)
                        return Color.Green;

                    if (player.MyGuild == MyGuild)
                        return Color.Green;
                    else
                        return Color.Orange;
                }

                if (MyGuild != null)
                {
                    if (MyGuild.IsAtWar())
                    {
                        if (player.MyGuild != null)
                        {
                            if (player.MyGuild == MyGuild)
                                return Color.Blue;
                            if (MyGuild.IsEnemy(player.MyGuild))
                                return Color.Orange;
                        }
                    }
                }

                if (player.PKPoints >= 100)
                    return Color.Yellow;
            }

            return Color.White;
        }
        public void Chat(string message, List<ChatItem> linkedItems = null)
        {
            if (string.IsNullOrEmpty(message)) return;

            MessageQueue.EnqueueChat(string.Format("{0}: {1}", Name, message));

            if (GMLogin)
            {
                if (message == GMPassword)
                {
                    IsGM = true;
                    UpdateGMBuff();
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserIsNowGM), Name));
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouHaveBeenMadeGM), ChatType.System);
                    Context.RemoveFromRanking(Info);//remove gm chars from ranking to avoid causing bugs in rank list
                }
                else
                {
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AttemptedGmLogin), Name));
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LoginPasswordInvalid), ChatType.System);
                }
                GMLogin = false;
                return;
            }

            if (Info.ChatBanned)
            {
                if (Info.ChatBanExpiryDate > Context.Now)
                {
                    TimeSpan chatBanRemaining = Info.ChatBanExpiryDate - Context.Now;

                    if (chatBanRemaining.Days > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByDay), chatBanRemaining.Days, chatBanRemaining.Hours, chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else if (chatBanRemaining.Hours > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByHour), chatBanRemaining.Hours, chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else if (chatBanRemaining.Minutes > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByMinutes), chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeBySecond), chatBanRemaining.Seconds), ChatType.System);
                    return;
                }

                Info.ChatBanned = false;
            }
            else
            {
                if (ChatTime > Context.Time)
                {
                    if (ChatTick >= 5 & !IsGM)
                    {
                        Info.ChatBanned = true;
                        Info.ChatBanExpiryDate = Context.Now.AddMinutes(5);
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ChatBanDuration5Minutes), ChatType.System);
                        return;
                    }

                    ChatTick++;
                }
                else
                    ChatTick = 0;

                ChatTime = Context.Time + 2000;
            }

            string[] parts;

            message = message.Replace("$pos", Functions.PointToString(CurrentLocation));

            if (message.StartsWith("/"))
            {
                //Private Message
                message = message.Remove(0, 1);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                PlayerObject player = Context.GetPlayer(parts[0]);

                if (player == null)
                {
                    IntelligentCreatureObject creature = GetCreatureByName(parts[0]);
                    if (creature != null)
                    {
                        creature.ReceiveChat(message.Remove(0, parts[0].Length), ChatType.WhisperIn);
                        return;
                    }
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFind), parts[0]), ChatType.System);
                    return;
                }

                if (player.Info.Friends.Any(e => e.Info == Info && e.Blocked))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerNotAcceptingMessages), ChatType.System);
                    return;
                }

                if (Info.Friends.Any(e => e.Info == player.Info && e.Blocked))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMessageBlacklistedPlayer), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                ReceiveChat(string.Format("/{0}", message), ChatType.WhisperOut);
                player.ReceiveChat(string.Format("{0}=>{1}", Name, message.Remove(0, parts[0].Length)), ChatType.WhisperIn);
            }
            else if (message.StartsWith("!!"))
            {
                if (GroupMembers == null) return;
                //Group
                message = String.Format("{0}:{1}", Name, " " + message.Remove(0, 2));

                message = ProcessChatItems(message, GroupMembers, linkedItems);

                var groupSpeech = new ObjectSpeechView { ObjectID = ObjectID, Text = message, Type = ChatType.Group };

                for (int i = 0; i < GroupMembers.Count; i++)
                    GroupMembers[i].EmitView(groupSpeech);
            }
            else if (message.StartsWith("!~"))
            {
                if (MyGuild == null) return;

                //Guild
                message = message.Remove(0, 2);

                message = ProcessChatItems(message, MyGuild.GetOnlinePlayers(), linkedItems);

                MyGuild.SendMessage(String.Format("{0}: {1}", Name, message));

            }
            else if (message.StartsWith("!#"))
            {
                //Mentor Message
                message = message.Remove(0, 2);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                if (Info.Mentor == 0) return;

                CharacterInfo Mentor = Context.GetCharacterInfo(Info.Mentor);
                PlayerObject player = Context.GetPlayer(Mentor.Name);

                if (player == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetIsNotOnline), Mentor.Name), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Mentor);
                player.ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Mentor);
            }
            else if (message.StartsWith("!"))
            {
                //Shout
                if (Context.Time < ShoutTime)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotShoutForSeconds), Math.Ceiling((ShoutTime - Context.Time) / 1000D)), ChatType.System);
                    return;
                }
                if (Level < 8 && (!HasMapShout && !HasServerShout))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RequiredLevel8ForShout), ChatType.System);
                    return;
                }

                ShoutTime = Context.Time + 10000;
                message = String.Format("(!){0}:{1}", Name, message.Remove(0, 1));

                if (HasMapShout)
                {
                    message = ProcessChatItems(message, CurrentMap.Players, linkedItems);

                    var mapSpeech = new SpeechView { Message = message, Type = ChatType.Shout2 };
                    HasMapShout = false;

                    for (int i = 0; i < CurrentMap.Players.Count; i++)
                    {
                        CurrentMap.Players[i].EmitView(mapSpeech);
                    }
                    return;
                }
                else if (HasServerShout)
                {
                    message = ProcessChatItems(message, Context.OnlinePlayers.ToList(), linkedItems);

                    var serverSpeech = new SpeechView { Message = message, Type = ChatType.Shout3 };
                    HasServerShout = false;

                    for (int i = 0; i < Context.OnlinePlayerCount; i++)
                    {
                        Context.PlayerAt(i).EmitView(serverSpeech);
                    }
                    return;
                }
                else
                {
                    List<PlayerObject> playersInRange = new List<PlayerObject>();

                    for (int i = 0; i < CurrentMap.Players.Count; i++)
                    {
                        if (!Functions.InRange(CurrentLocation, CurrentMap.Players[i].CurrentLocation, Globals.DataRange * 2)) continue;

                        playersInRange.Add(CurrentMap.Players[i]);
                    }

                    message = ProcessChatItems(message, playersInRange, linkedItems);

                    var localSpeech = new SpeechView { Message = " " + message, Type = ChatType.Shout };

                    for (int i = 0; i < playersInRange.Count; i++)
                    {
                        playersInRange[i].EmitView(localSpeech);
                    }

                }

            }
            else if (message.StartsWith(":)"))
            {
                //Relationship Message
                message = message.Remove(0, 2);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                if (Info.Married == 0) return;

                CharacterInfo Lover = Context.GetCharacterInfo(Info.Married);
                PlayerObject player = Context.GetPlayer(Lover.Name);

                if (player == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetIsNotOnline), Lover.Name), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Relationship);
                player.ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Relationship);
            }
            else if (message.StartsWith("@!"))
            {
                if (!IsGM) return;

                message = String.Format("(*){0}:{1}", Name, message.Remove(0, 2));

                message = ProcessChatItems(message, Context.OnlinePlayers.ToList(), linkedItems);

                Context.BroadcastToAll(new SpeechView { Message = message, Type = ChatType.Announcement });
            }
            else if (message.StartsWith("@"))
            {

                //Command
                message = message.Remove(0, 1);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                PlayerObject player;
                CharacterInfo data;
                String hintstring;
                UserItem item;

                List<int> conquestAIs = new()
                {
                    72, // siege gate
                    73, // gate west
                    80, // archer
                    81, // gate 
                    82  // wall
                };

                switch (parts[0].ToUpper())
                {
                    case "LOGIN":
                        GMLogin = true;
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.EnterGmPassword), ChatType.Hint);
                        return;

                    case "KILL":
                        if (!IsGM) return;

                        if (parts.Length >= 2)
                        {
                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotFind, parts[1]), ChatType.System);
                                return;
                            }

                            if (!player.GMNeverDie)
                            {
                                player.Die();

                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, player.Name, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, player.Name, Name));
                            }
                        }
                        else
                        {
                            if (!CurrentMap.ValidPoint(Front)) return;

                            Cell cell = CurrentMap.GetCell(Front);

                            if (cell == null || cell.Objects == null) return;

                            for (int i = 0; i < cell.Objects.Count; i++)
                            {
                                MapObject ob = cell.Objects[i];

                                switch (ob.Race)
                                {
                                    case ObjectType.Player:
                                    case ObjectType.Monster:
                                        if (ob.Dead) continue;
                                        ob.EXPOwner = this;
                                        ob.ExpireTime = Context.Time + MonsterObject.EXPOwnerDelay;
                                        ob.Die();

                                        if (ob is PlayerObject killedPlayer)
                                        {
                                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, killedPlayer.Name, Name));
                                        }
                                        break;

                                    default:
                                        continue;
                                }
                            }
                        }
                        return;

                    case "CHANGEGENDER":
                        if (!IsGM && !Settings.TestServer) return;

                        data = parts.Length < 2 ? Info : Context.GetCharacterInfo(parts[1]);

                        if (data == null) return;

                        switch (data.Gender)
                        {
                            case MirGender.Male:
                                data.Gender = MirGender.Female;
                                break;
                            case MirGender.Female:
                                data.Gender = MirGender.Male;
                                break;
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedTo), data.Name, data.Gender), ChatType.System);
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedBy), data.Name, data.Gender, Name));

                        Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGenderChangedByGM), data.Player.Name, data.Gender.ToString(), Name));

                        if (data.Player != null)
                            data.Player.Connection.LogOut();

                        break;

                    case "LEVEL":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        ushort level;
                        ushort old;
                        if (parts.Length >= 3)
                        {
                            if (!IsGM) return;

                            if (ushort.TryParse(parts[2], out level))
                            {
                                if (level == 0) return;
                                player = Context.GetPlayer(parts[1]);
                                if (player == null) return;
                                old = player.Level;
                                player.Level = level;
                                player.LevelUp();

                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenLevelled), player.Name, old, player.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelChangedBy), player.Name, old, player.Level, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelledByGM), player.Name, old, player.Level, Name));

                                return;
                            }
                        }
                        else
                        {
                            if (parts[1] == "-1")
                            {
                                parts[1] = ushort.MaxValue.ToString();
                            }

                            if (ushort.TryParse(parts[1], out level))
                            {
                                if (level == 0) return;
                                old = Level;
                                Level = level;
                                LevelUp();

                                ReceiveChat(string.Format("{0} {1} -> {2}.", GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LevelUp), old, Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelChangedBy), Name, old, Level, Name));
                                return;
                            }
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotLevelPlayer), ChatType.System);
                        break;

                    case "LEVELHERO":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        if (parts.Length >= 3)
                        {
                            if (!IsGM) return;

                            if (ushort.TryParse(parts[2], out level))
                            {
                                if (level == 0) return;
                                player = Context.GetPlayer(parts[1]);
                                if (player == null) return;
                                HeroObject hero = player.GetHero();
                                if (hero == null) return;
                                old = hero.Level;
                                hero.Level = level;
                                hero.LevelUp();

                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelled), player.Name, old, hero.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelledBy), player.Name, old, hero.Level, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelledByGM), player.Name, old, hero.Level, Name));
                                return;
                            }
                        }
                        else
                        {
                            HeroObject hero = GetHero();
                            if (hero == null) return;

                            if (parts[1] == "-1")
                            {
                                parts[1] = ushort.MaxValue.ToString();
                            }

                            if (ushort.TryParse(parts[1], out level))
                            {
                                if (level == 0) return;
                                old = hero.Level;
                                hero.Level = level;
                                hero.LevelUp();

                                ReceiveChat(string.Format("{0} {1} -> {2}.", GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LevelUp), old, hero.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLeveledBy), Name, old, hero.Level, Name));
                                return;
                            }
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotLevelPlayer), ChatType.System);
                        break;

                    case "MAKE":
                        {
                            if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                            ItemInfo iInfo;
                            int itemIndex = 0;

                            if (Int32.TryParse(parts[1], out itemIndex))
                            {
                                iInfo = Context.GetItemInfo(itemIndex);
                            }
                            else
                            {
                                iInfo = Context.GetItemInfo(parts[1]);
                            }

                            if (iInfo == null) return;

                            ushort itemCount = 1;
                            if (parts.Length >= 3 && !ushort.TryParse(parts[2], out itemCount))
                                itemCount = 1;

                            var tempCount = itemCount;

                            while (itemCount > 0)
                            {
                                if (iInfo.StackSize >= itemCount)
                                {
                                    item = Context.CreateDropItem(iInfo);
                                    item.GMMade = true;
                                    item.Count = itemCount;

                                    if (CanGainItem(item)) GainItem(item);

                                    return;
                                }
                                item = Context.CreateDropItem(iInfo);
                                item.GMMade = true;
                                item.Count = iInfo.StackSize;
                                itemCount -= iInfo.StackSize;

                                if (!CanGainItem(item)) return;
                                GainItem(item);
                            }

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemHasBeenCreated), iInfo.FriendlyName, tempCount), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAttemptCreateItem), Name, iInfo.FriendlyName, tempCount));
                        }
                        break;
                    case "CLEARBUFFS":
                        foreach (var buff in Buffs)
                        {
                            buff.FlagForRemoval = true;
                            buff.ExpireTime = 0;
                        }
                        break;

                    case "CLEARBAG":
                        if (!IsGM && !Settings.TestServer) return;
                        player = this;

                        if (parts.Length >= 2)
                            player = Context.GetPlayer(parts[1]);

                        if (player == null) return;
                        for (int i = 0; i < player.Info.Inventory.Length; i++)
                        {
                            item = player.Info.Inventory[i];
                            if (item == null) continue;

                            // The item leaving is on the other player's screen, so the effect has to
                            // name them: EmitEffects sends to the effect's recipient, not to the
                            // object it was called on.
                            player.EmitEffects(ItemEffect.ItemDeleted(player, item));
                            player.Info.Inventory[i] = null;
                        }
                        player.RefreshStats();
                        break;

                    case "SUPERMAN":
                        if (!IsGM && !Settings.TestServer) return;

                        GMNeverDie = !GMNeverDie;

                        hintstring = GMNeverDie ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InvincibleMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;

                    case "GAMEMASTER":
                        if (!IsGM && !Settings.TestServer) return;

                        GMGameMaster = !GMGameMaster;

                        hintstring = GMGameMaster ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameMasterMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;

                    case "OBSERVER":
                        if (!IsGM) return;
                        Observer = !Observer;

                        hintstring = Observer ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ObserverMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;
                    case "ALLOWGUILD":
                        EnableGuildInvite = !EnableGuildInvite;
                        hintstring = EnableGuildInvite ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildInvitesEnabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildInvitesDisabled);
                        ReceiveChat(hintstring, ChatType.Hint);
                        break;
                    case "RECALL":
                        if (!IsGM) return;

                        if (parts.Length < 2) return;
                        player = Context.GetPlayer(parts[1]);

                        if (player == null) return;

                        player.Teleport(CurrentMap, Front);
                        break;
                    case "OBSERVE":
                        if (parts.Length < 2) return;
                        player = Context.GetPlayer(parts[1]);

                        if (player == null) return;
                        if ((!player.AllowObserve || !Settings.AllowObserve) && !IsGM) return;

                        player.AddObserver(Connection);
                        break;
                    case "ENABLEGROUPRECALL":
                        EnableGroupRecall = !EnableGroupRecall;
                        hintstring = EnableGroupRecall ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupRecallEnabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupRecallDisabled);
                        ReceiveChat(hintstring, ChatType.Hint);
                        break;

                    case "GROUPRECALL":
                        if (GroupMembers == null || GroupMembers[0] != this || Dead)
                            return;

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Context.Time < LastRecallTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallForSeconds), (LastRecallTime - Context.Time) / 1000), ChatType.System);
                            return;
                        }

                        if (ItemSets.Any(set => set.Set == ItemSet.Recall && set.SetComplete))
                        {
                            LastRecallTime = Context.Time + 180000;
                            for (var i = 1; i < GroupMembers.Count(); i++)
                            {
                                if (GroupMembers[i].EnableGroupRecall)
                                    GroupMembers[i].Teleport(CurrentMap, CurrentLocation);
                                else
                                    GroupMembers[i].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallAttemptWithoutPermission),
                                        ChatType.System);
                            }
                        }
                        break;
                    case "RECALLMEMBER":
                        if (GroupMembers == null || GroupMembers[0] != this)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                            return;
                        }

                        if (Dead)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWhenDead), ChatType.System);
                            return;
                        }

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Context.Time < LastRecallTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallSeconds), (LastRecallTime - Context.Time) / 1000), ChatType.System);
                            return;
                        }
                        if (ItemSets.Any(set => set.Set == ItemSet.Recall && set.SetComplete))
                        {
                            if (parts.Length < 2) return;
                            player = Context.GetPlayer(parts[1]);

                            if (player == null || !IsMember(player) || this == player)
                            {
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCouldNotFound), parts[1])), ChatType.System);
                                return;
                            }
                            if (!player.EnableGroupRecall)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallAttemptWithoutPermission), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BlockingGroupRecall), player.Name)), ChatType.System);
                                return;
                            }
                            LastRecallTime = Context.Time + 60000;

                            if (!player.Teleport(CurrentMap, Front))
                                player.Teleport(CurrentMap, CurrentLocation);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWithoutRecallset), ChatType.System);
                            return;
                        }
                        break;

                    case "RECALLLOVER":
                        if (Info.Married == 0)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreNotMarried), ChatType.System);
                            return;
                        }

                        if (Dead)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWhenDead), ChatType.System);
                            return;
                        }

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Info.Equipment[(int)EquipmentSlot.RingL] == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedWeddingRingForRecall), ChatType.System);
                            return;
                        }


                        if (Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing == Info.Married)
                        {
                            CharacterInfo Lover = Context.GetCharacterInfo(Info.Married);

                            if (Lover == null) return;

                            player = Context.GetPlayer(Lover.Name);

                            if (!Settings.WeddingRingRecall)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TeleportationViaWeddingRingDisabled), ChatType.System);
                                return;
                            }

                            if (player == null)
                            {
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (player.Dead)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallDeadPlayer), ChatType.System);
                                return;
                            }

                            if (player.Info.Equipment[(int)EquipmentSlot.RingL] == null)
                            {
                                player.ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedWeddingRingRecall), Lover.Name)), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWearingWeddingRing), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (player.Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing != player.Info.Married)
                            {
                                player.ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedWeddingRingForRecallOnLeft), Lover.Name)), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWearingWeddingRing), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (!player.AllowLoverRecall)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallWithoutPermission), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BlockingLoverRecall), player.Name)), ChatType.System);
                                return;
                            }

                            if ((Context.Time < LastRecallTime) && (Context.Time < player.LastRecallTime))
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallSeconds), (LastRecallTime - Context.Time) / 1000), ChatType.System);
                                return;
                            }

                            LastRecallTime = Context.Time + 60000;
                            player.LastRecallTime = Context.Time + 60000;

                            if (!player.Teleport(CurrentMap, Front))
                                player.Teleport(CurrentMap, CurrentLocation);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallLoverWithoutRing), ChatType.System);
                            return;
                        }
                        break;
                    case "TIME":
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TheTimeIs), Context.Now.ToString("hh:mm tt")), ChatType.System);
                        break;

                    case "ROLL":
                        int diceNum = Context.Random.Next(5) + 1;

                        if (GroupMembers == null) { return; }

                        for (int i = 0; i < GroupMembers.Count; i++)
                        {
                            PlayerObject playerSend = GroupMembers[i];
                            playerSend.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRolledNumber), Name, diceNum), ChatType.Group);
                        }
                        break;

                    case "MAP":
                        var mapName = CurrentMap.Info.FileName;
                        var mapTitle = CurrentMap.Info.Title;
                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreInMapId), mapTitle, mapName)), ChatType.System);
                        break;

                    case "BACKUPPLAYER":
                        {
                            if (!IsGM || parts.Length < 2) return;

                            var info = Context.GetCharacterInfo(parts[1]);

                            if (info == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            Context.SaveArchivedCharacter(info);

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenBackedUp), info.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBackedUpBy), info.Name, Name));
                        }
                        break;

                    case "ARCHIVEPLAYER":
                        {
                            if (!IsGM || parts.Length < 2) return;

                            data = Context.GetCharacterInfo(parts[1]);

                            if (data == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            if (data == Info)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotArchiveCurrentPlayer), ChatType.System);
                                return;
                            }

                            var account = Context.GetAccountByCharacter(parts[1]);

                            if (account == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFoundInAccount), parts[1]), ChatType.System);
                                return;
                            }

                            Context.SaveArchivedCharacter(data);

                            Context.RemoveCharacter(data);
                            account.Characters.Remove(data);

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenArchived), data.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerArchivedBy), data.Name, Name));
                        }
                        break;

                    case "LOADPLAYER":
                        {
                            if (!IsGM) return;

                            if (parts.Length < 2) return;

                            var bak = Context.GetArchivedCharacter(parts[1]);

                            if (bak == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCouldNotBeLoaded), parts[1]), ChatType.System);
                                return;
                            }

                            var info = Context.GetCharacterInfo(bak.Name);

                            if (info == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            if (info.Index != bak.Index)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotLoadPlayerIdMismatch), ChatType.System);
                                return;
                            }

                            info = bak;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenLoaded), info.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLoadedBy), info.Name, Name));
                        }
                        break;

                    case "RESTOREPLAYER":
                        {
                            if (!IsGM || parts.Length < 2) return;

                            AccountInfo account = null;

                            if (parts.Length > 2)
                            {
                                if (!Context.AccountExists(parts[2]))
                                {
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AccountNotFound), parts[2]), ChatType.System);
                                    return;
                                }

                                account = Context.GetAccount(parts[2]);

                                if (account.Characters.Count >= Globals.MaxCharacterCount)
                                {
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AccountHasCharacters), parts[2], Globals.MaxCharacterCount), ChatType.System);
                                    return;
                                }
                            }

                            data = Context.GetCharacterInfo(parts[1]);

                            if (data == null)
                            {
                                if (account != null)
                                {
                                    data = Context.GetArchivedCharacter(parts[1]);

                                    if (data == null)
                                    {
                                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoreFailFullFilename), parts[1]), ChatType.System);
                                        return;
                                    }

                                    data.AccountInfo = account;

                                    account.Characters.Add(data);
                                    Context.AddCharacter(data);

                                    data.Deleted = false;
                                    data.DeleteDate = DateTime.MinValue;

                                    data.LastLoginDate = Context.Now;
                                }
                                else
                                {
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                    return;
                                }
                            }
                            else
                            {
                                if (!data.Deleted) return;
                                data.Deleted = false;
                                data.DeleteDate = DateTime.MinValue;
                            }

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoredBy), data.Name, Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoredBy), data.Name, Name));
                        }
                        break;

                    case "MOVE":
                        if (!IsGM && !SpecialMode.HasFlag(SpecialItemMode.Teleport) && !Settings.TestServer) return;
                        if (!IsGM && CurrentMap.Info.NoPosition)
                        {
                            ReceiveChat((GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotPositionMoveOnMap)), ChatType.System);
                            return;
                        }
                        if (Context.Time < LastTeleportTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotTeleportSecondsLeft), (LastTeleportTime - Context.Time) / 1000), ChatType.System);
                            return;
                        }

                        int x, y;

                        if (parts.Length <= 2 || !int.TryParse(parts[1], out x) || !int.TryParse(parts[2], out y))
                        {
                            if (!IsGM)
                                LastTeleportTime = Context.Time + 10000;
                            TeleportRandom(200, 0);
                            return;
                        }
                        if (!IsGM)
                            LastTeleportTime = Context.Time + 10000;
                        Teleport(CurrentMap, new Point(x, y));
                        break;

                    case "MAPMOVE":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;
                        var instanceID = 1; x = 0; y = 0;

                        if (parts.Length == 3 || parts.Length == 5)
                            int.TryParse(parts[2], out instanceID);

                        if (instanceID < 1) instanceID = 1;

                        var map = Context.GetMapByNameAndInstance(parts[1], instanceID);
                        if (map == null)
                        {
                            ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MapCouldNotBeFound), parts[1], instanceID)), ChatType.System);
                            return;
                        }

                        if (parts.Length == 4 || parts.Length == 5)
                        {
                            int.TryParse(parts[parts.Length - 2], out x);
                            int.TryParse(parts[parts.Length - 1], out y);
                        }

                        switch (parts.Length)
                        {
                            case 2:
                                ReceiveChat(TeleportRandom(200, 0, map) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap1), map.Info.FileName)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap1), map.Info.FileName)), ChatType.System);
                                break;
                            case 3:
                                ReceiveChat(TeleportRandom(200, 0, map) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap2), map.Info.FileName, instanceID)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap2), map.Info.FileName, instanceID)), ChatType.System);
                                break;
                            case 4:
                                ReceiveChat(Teleport(map, new Point(x, y)) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap3), map.Info.FileName, x, y)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap3), map.Info.FileName, x, y)), ChatType.System);
                                break;
                            case 5:
                                ReceiveChat(Teleport(map, new Point(x, y)) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap4), map.Info.FileName, instanceID, x, y)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap4), map.Info.FileName, instanceID, x, y)), ChatType.System);
                                break;
                        }
                        break;

                    case "GOTO":
                        if (!IsGM) return;

                        if (parts.Length < 2) return;
                        player = Context.GetPlayer(parts[1]);

                        if (player == null) return;

                        Teleport(player.CurrentMap, player.CurrentLocation);
                        break;

                    case "MOB":
                        if (!IsGM && !Settings.TestServer) return;
                        if (parts.Length < 2)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotEnoughParamsSpawnMonster), ChatType.System);
                            return;
                        }

                        MonsterInfo mInfo = null;
                        int monsterIndex = 0;

                        if (Int32.TryParse(parts[1], out monsterIndex))
                        {
                            mInfo = Context.GetMonsterInfo(monsterIndex, false);
                        }
                        else
                        {
                            mInfo = Context.GetMonsterInfo(parts[1]);
                        }

                        if (mInfo == null)
                        {
                            ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterDoesNotExist), parts[1])), ChatType.System);
                            return;
                        }

                        if (conquestAIs.Contains(mInfo.AI))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSpawnConquestItem), mInfo.Name), ChatType.System);
                            return;
                        }

                        uint count = 1;
                        if (parts.Length >= 3 && IsGM)
                            if (!uint.TryParse(parts[2], out count)) count = 1;
                        int spread = 0;
                        if (parts.Length >= 4)
                            int.TryParse(parts[3], out spread);

                        for (int i = 0; i < count; i++)
                        {
                            MonsterObject monster = MonsterObject.GetMonster(mInfo);
                            if (monster == null)
                            {
                                return;
                            }

                            if (monster is IntelligentCreatureObject)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSpawnIntelligentCreature), ChatType.System);
                                return;
                            }

                            monster.GMMade = true;

                            if (spread == 0)
                                monster.Spawn(CurrentMap, Front);
                            else
                                for (int _ = 0; _ < 20; _++)
                                    if (monster.Spawn(CurrentMap, CurrentLocation.Add(Context.Random.Next(-spread, spread + 1), Context.Random.Next(-spread, spread + 1))))
                                        break;
                        }

                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterSpawned), mInfo.Name, count)), ChatType.System);
                        break;

                    case "RECALLMOB":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        MonsterInfo mInfo2 = null;
                        int monsterIndex2 = 0;

                        if (Int32.TryParse(parts[1], out monsterIndex2))
                        {
                            mInfo2 = Context.GetMonsterInfo(monsterIndex2, false);
                        }
                        else
                        {
                            mInfo2 = Context.GetMonsterInfo(parts[1]);
                        }

                        if (mInfo2 == null) return;

                        count = 1;
                        byte petlevel = 0;

                        if (parts.Length > 2)
                            if (!uint.TryParse(parts[2], out count) || count > 50) count = 1;

                        if (parts.Length > 3)
                            if (!byte.TryParse(parts[3], out petlevel) || petlevel > 7) petlevel = 0;

                        if (!IsGM && (Pets.Count(t => !t.Dead && t.Race != ObjectType.Creature) >= Globals.MaxPets)) return;

                        for (int i = 0; i < count; i++)
                        {
                            MonsterObject monster = MonsterObject.GetMonster(mInfo2);

                            if (monster == null) return;

                            if (conquestAIs.Contains(monster.Info.AI))
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSpawnConquestItem), monster.Name), ChatType.System);
                                return;
                            }
                            else if (monster is IntelligentCreatureObject)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSpawnIntelligentCreature), ChatType.System);
                                return;
                            }

                            monster.PetLevel = petlevel;
                            monster.Master = this;
                            monster.MaxPetLevel = 7;
                            monster.Direction = Direction;
                            monster.ActionTime = Context.Time + 1000;
                            monster.Spawn(CurrentMap, Front);
                            Pets.Add(monster);
                        }

                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PetHasBeenRecalled), mInfo2.Name, count)), ChatType.System);
                        break;

                    case "RELOADDROPS":
                        if (!IsGM) return;

                        Context.ReloadDrops();

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DropsReloaded), ChatType.Hint);
                        break;

                    case "RELOADNPCS":
                        if (!IsGM) return;

                        Context.ReloadNPCs();

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NpcScriptsReloaded), ChatType.Hint);
                        break;

                    case "CLEARIPBLOCKS":
                        if (!IsGM) return;

                        Context.ClearIpBlocks();
                        break;

                    case "GIVEGOLD":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!IsGM) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Account.Gold >= uint.MaxValue)
                            count = uint.MaxValue - player.Account.Gold;

                        player.GainGold(count);

                        string goldMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenGoldByGM), player.Name, count, Name);
                        MessageQueue.Enqueue(goldMsg);
                        Helpers.ChatSystem.SystemMessage(chatMessage: goldMsg);

                        break;

                    case "GIVEPEARLS":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!IsGM) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Info.PearlCount >= int.MaxValue)
                            count = (uint)(int.MaxValue - player.Info.PearlCount);

                        player.IntelligentCreatureGainPearls((int)count);

                        string pearlMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenPearlByGM), player.Name, count, Name);

                        MessageQueue.Enqueue(pearlMsg);
                        Helpers.ChatSystem.SystemMessage(chatMessage: pearlMsg);

                        break;
                    case "GIVECREDIT":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!IsGM) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Account.Credit >= uint.MaxValue)
                            count = uint.MaxValue - player.Account.Credit;

                        player.GainCredit(count);

                        string creditMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenCreditByGM), player.Name, count, Name);

                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenCredit), player.Name, count));
                        Helpers.ChatSystem.SystemMessage(chatMessage: creditMsg);

                        break;
                    case "GIVESKILL":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 3) return;

                        byte spellLevel = 0;

                        player = this;
                        Spell skill;

                        if (!Enum.TryParse(parts.Length > 3 ? parts[2] : parts[1], true, out skill) || !Enum.IsDefined(skill)) return;

                        if (skill == Spell.None) return;

                        spellLevel = byte.TryParse(parts.Length > 3 ? parts[3] : parts[2], out spellLevel) ? Math.Min((byte)3, spellLevel) : (byte)0;

                        if (parts.Length > 3)
                        {
                            if (!IsGM) return;

                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        var magic = new UserMagic(skill) { Level = spellLevel };

                        if (player.Info.Magics.Any(e => e.Spell == skill))
                        {
                            player.Info.Magics.FirstOrDefault(e => e.Spell == skill).Level = spellLevel;

                            EmitView(new MagicLeveledView { ObjectID = ObjectID, Spell = magic.Spell, Level = magic.Level, Experience = 0 });

                            string skillChangeMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellChangedByGM), player.Name, skill.ToString(), spellLevel, Name);

                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellChangedLevel), skill.ToString(), spellLevel), ChatType.Hint);
                            Helpers.ChatSystem.SystemMessage(chatMessage: skillChangeMsg);

                            return;
                        }
                        else
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LearnedSkillAtLevel), skill.ToString(), spellLevel), ChatType.Hint);

                            if (player != this)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasLearnedSkillAtLevel), player.Name, skill.ToString(), spellLevel), ChatType.Hint);
                            }

                            string skillLearnedMg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellLearntSetLevelByGM), player.Name, skill.ToString(), spellLevel, Name);
                            Helpers.ChatSystem.SystemMessage(chatMessage: skillLearnedMg);

                            player.Info.Magics.Add(magic);
                        }

                        player.SendMagicInfo(magic);
                        player.RefreshStats();
                        break;

                    case "FIND":
                        if (!IsGM && !SpecialMode.HasFlag(SpecialItemMode.Probe)) return;

                        if (Context.Time < LastProbeTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSearchSeconds), (LastProbeTime - Context.Time) / 1000), ChatType.System);
                            return;
                        }

                        if (parts.Length < 2) return;
                        player = Context.GetPlayer(parts[1]);

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }
                        if (player.CurrentMap == null) return;
                        if (!IsGM)
                            LastProbeTime = Context.Time + 180000;
                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLocationInfo), player.Name, player.CurrentMap.Info.Title, player.CurrentLocation.X, player.CurrentLocation.Y)), ChatType.System);
                        break;

                    case "LEAVEGUILD":
                        if (MyGuild == null) return;
                        if (MyGuildRank == null) return;
                        if (MyGuild.IsAtWar())
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotLeaveGuildAtWar), ChatType.System);
                            return;
                        }
                        if (MyGuild.Name == Settings.NewbieGuild && Settings.NewbieGuildBuffEnabled == true) RemoveBuff(BuffType.Newbie);
                        if (HasBuff(BuffType.Guild)) RemoveBuff(BuffType.Guild);
                        MyGuild.DeleteMember(this, Name);
                        break;

                    case "CREATEGUILD":

                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        player = parts.Length < 3 ? this : Context.GetPlayer(parts[1]);

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                            return;
                        }

                        if (player.MyGuild != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyInGuild), player.Name), ChatType.System);
                            return;
                        }

                        String gName = parts.Length < 3 ? parts[1] : parts[2];
                        if ((gName.Length < 3) || (gName.Length > 20))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNameRestrictedLength), ChatType.System);
                            return;
                        }

                        GuildObject guild = Context.GetGuild(gName);
                        if (guild != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildAlreadyExists), gName), ChatType.System);
                            return;
                        }

                        player.CanCreateGuild = true;
                        if (player.CreateGuild(gName))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SuccessfullyCreatedGuild), gName), ChatType.System);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FailedToCreateGuild), ChatType.System);
                        }

                        player.CanCreateGuild = false;
                        break;

                    case "ALLOWTRADE":
                        AllowTrade = !AllowTrade;

                        if (AllowTrade)
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AllowTradeNow), ChatType.System);
                        else
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoLongerAllowTrade), ChatType.System);
                        break;

                    case "TRIGGER":
                        if (!IsGM) return;
                        if (parts.Length < 2) return;

                        if (parts.Length >= 3)
                        {
                            player = Context.GetPlayer(parts[2]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[2]), ChatType.System);
                                return;
                            }

                            player.CallDefaultNPC(DefaultNPCType.Trigger, parts[1]);
                            return;
                        }

                        foreach (var pl in Context.OnlinePlayers)
                        {
                            pl.CallDefaultNPC(DefaultNPCType.Trigger, parts[1]);
                        }

                        break;

                    case "RIDE":
                        ToggleRide();

                        if (HasHero && HeroSpawned && Hero.RidingMount != RidingMount)
                            Hero.ToggleRide();

                        ChatTime = 0;
                        break;
                    case "SETFLAG":
                        if (!IsGM && !Settings.TestServer) return;

                        if (parts.Length < 2) return;

                        int tempInt = 0;

                        if (!int.TryParse(parts[1], out tempInt)) return;

                        if (tempInt > Info.Flags.Length - 1) return;

                        Info.Flags[tempInt] = !Info.Flags[tempInt];

                        for (int f = CurrentMap.NPCs.Count - 1; f >= 0; f--)
                        {
                            if (Functions.InRange(CurrentMap.NPCs[f].CurrentLocation, CurrentLocation, Globals.DataRange))
                                CurrentMap.NPCs[f].CheckVisible(this);
                        }

                        break;

                    case "LISTFLAGS":
                        if (!IsGM && !Settings.TestServer) return;

                        for (int i = 0; i < Info.Flags.Length; i++)
                        {
                            if (Info.Flags[i] == false) continue;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.Flag), i), ChatType.Hint);
                        }
                        break;

                    case "CLEARFLAGS":
                        if (!IsGM && !Settings.TestServer) return;

                        player = parts.Length > 1 && IsGM ? Context.GetPlayer(parts[1]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }

                        for (int i = 0; i < player.Info.Flags.Length; i++)
                        {
                            player.Info.Flags[i] = false;
                        }
                        break;
                    case "CLEARMOB":
                        if (!IsGM) return;

                        if (parts.Length > 1)
                        {
                            map = Context.GetMapByNameAndInstance(parts[1]);

                            if (map == null) return;

                        }
                        else
                        {
                            map = CurrentMap;
                        }

                        foreach (var cell in map.Cells)
                        {
                            if (cell == null || cell.Objects == null) continue;

                            int obCount = cell.Objects.Count();

                            for (int m = 0; m < obCount; m++)
                            {
                                MapObject ob = cell.Objects[m];

                                if (ob.Race != ObjectType.Monster) continue;
                                if (ob.Dead) continue;
                                ob.Die();
                            }
                        }

                        break;

                    case "CHANGECLASS": //@changeclass [Player] [Class]
                        if (!IsGM && !Settings.TestServer) return;

                        data = parts.Length <= 2 || !IsGM ? Info : Context.GetCharacterInfo(parts[1]);

                        if (data == null) return;

                        MirClass mirClass;

                        if (!Enum.TryParse(parts[parts.Length - 1], true, out mirClass) || data.Class == mirClass) return;

                        data.Class = mirClass;

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedTo), data.Name, data.Class), ChatType.System);
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedBy), data.Name, data.Class, Name));

                        Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ClassChangedByGM), data.Player.Name, data.Class.ToString(), Name));

                        if (data.Player != null)
                            data.Player.Connection.LogOut();
                        break;

                    case "DIE":
                        LastHitter = null;
                        Die();
                        break;
                    case "HAIR":
                        if (!IsGM && !Settings.TestServer) return;

                        if (parts.Length < 2)
                        {
                            Info.Hair = (byte)Context.Random.Next(0, 9);
                        }
                        else
                        {
                            byte tempByte = 0;

                            byte.TryParse(parts[1], out tempByte);

                            Info.Hair = tempByte;
                        }
                        break;

                    case "DECO":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        int.TryParse(parts[1], out tempInt);

                        DecoObject decoOb = new DecoObject
                        {
                            Image = tempInt,
                            CurrentMap = CurrentMap,
                            CurrentLocation = CurrentLocation,
                        };

                        CurrentMap.AddObject(decoOb);
                        decoOb.Spawned();

                        Enqueue(decoOb.GetInfo());

                        break;

                    case "ADJUSTPKPOINT":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                        if (parts.Length > 2)
                        {
                            if (!IsGM) return;

                            player = Context.GetPlayer(parts[1]);

                            if (player == null) return;


                            int.TryParse(parts[2], out tempInt);
                        }
                        else
                        {
                            player = this;
                            int.TryParse(parts[1], out tempInt);
                        }

                        player.PKPoints = tempInt;

                        break;

                    case "AWAKENING":
                        {
                            if ((!IsGM && !Settings.TestServer) || parts.Length < 3) return;

                            ItemType type;

                            if (!Enum.TryParse(parts[1], true, out type)) return;

                            AwakeType awakeType;

                            if (!Enum.TryParse(parts[2], true, out awakeType)) return;

                            foreach (UserItem temp in Info.Equipment)
                            {
                                if (temp == null) continue;

                                ItemInfo realItem = Context.GetRealItem(temp.Info, Info.Level, Info.Class);

                                if (realItem.Type == type)
                                {
                                    Awake awake = temp.Awake;
                                    bool[] isHit;
                                    int result = awake.UpgradeAwake(temp, awakeType, out isHit);
                                    switch (result)
                                    {
                                        case -1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ConditionError), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 0:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UpgradeFailed), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AwakeLevelValue), temp.FriendlyName, awake.GetAwakeLevel(), awake.GetAwakeValue(), awake.GetAwakeValue()), ChatType.System);
                                            EmitEffects(ItemEffect.RefreshedTo(this, temp));
                                            break;
                                        default:
                                            break;
                                    }
                                }
                            }
                        }
                        break;
                    case "REMOVEAWAKENING":
                        {
                            if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;

                            ItemType type;

                            if (!Enum.TryParse(parts[1], true, out type)) return;

                            foreach (UserItem temp in Info.Equipment)
                            {
                                if (temp == null) continue;

                                ItemInfo realItem = Context.GetRealItem(temp.Info, Info.Level, Info.Class);

                                if (realItem.Type == type)
                                {
                                    Awake awake = temp.Awake;
                                    int result = awake.RemoveAwake();
                                    switch (result)
                                    {
                                        case 0:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRemoveFailedLevel0), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRemoveSuccessLevel), temp.FriendlyName, temp.Awake.GetAwakeLevel()), ChatType.System);
                                            EmitEffects(ItemEffect.RefreshedTo(this, temp));
                                            break;
                                        default:
                                            break;
                                    }
                                }
                            }
                        }
                        break;

                    case "STARTWAR":
                        if (!IsGM) return;
                        if (parts.Length < 2) return;

                        GuildObject enemyGuild = Context.GetGuild(parts[1]);

                        if (MyGuild == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                        }

                        if (MyGuild.Ranks[0] != MyGuildRank)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouMustBeLeaderToStartWar), ChatType.System);
                            return;
                        }

                        if (enemyGuild == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindGuild), parts[1]), ChatType.System);
                            return;
                        }

                        if (MyGuild == enemyGuild)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarOwnGuild), ChatType.System);
                            return;
                        }

                        if (enemyGuild.Name == Settings.NewbieGuild)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarWithNewPlayersGuild), ChatType.System);
                            return;
                        }

                        if (MyGuild.WarringGuilds.Contains(enemyGuild))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyAtWarWithGuild), ChatType.System);
                            return;
                        }

                        if (MyGuild.GoToWar(enemyGuild))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouStartedWarWith), parts[1]), ChatType.System);
                            enemyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasStartedWar), MyGuild.Name), ChatType.System);
                        }
                        break;
                    case "ADDINVENTORY":
                        {
                            int openLevel = (int)((Info.Inventory.Length - 46) / 4);
                            uint openGold = (uint)(1000000 + openLevel * 1000000);
                            if (Account.Gold >= openGold)
                            {
                                Account.Gold -= openGold;
                                EmitEffects(ItemEffect.GoldSpent(this, openGold));
                                EmitView(new InventorySizeView { Size = Info.ResizeInventory() });
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InventoryIncreased), ChatType.System);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LowGold), ChatType.System);
                            }
                            ChatTime = 0;
                        }
                        break;

                    case "ADDSTORAGE":
                        {
                            TimeSpan addedTime = new TimeSpan(10, 0, 0, 0);
                            uint cost = 1000000;

                            if (Account.Gold >= cost)
                            {
                                var sz = Account.ExpandStorage();

                                Account.Gold -= cost;
                                Account.HasExpandedStorage = true;

                                if (Account.ExpandedStorageExpiryDate > Context.Now)
                                {
                                    Account.ExpandedStorageExpiryDate = Account.ExpandedStorageExpiryDate + addedTime;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpiresOn) + Account.ExpandedStorageExpiryDate.ToString(), ChatType.System);
                                }
                                else
                                {
                                    Account.ExpandedStorageExpiryDate = Context.Now + addedTime;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpiresOn) + Account.ExpandedStorageExpiryDate.ToString(), ChatType.System);
                                }

                                EmitEffects(ItemEffect.GoldSpent(this, cost));
                                EmitView(new StorageSizeView
                                {
                                    Size = sz,
                                    HasExpandedStorage = Account.HasExpandedStorage,
                                    ExpiryTime = Account.ExpandedStorageExpiryDate
                                });
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LowGold), ChatType.System);
                            }
                            ChatTime = 0;
                        }
                        break;

                    case "SUMMONHERO":
                        {
                            if (!HasHero) return;

                        if (!HeroSpawned)
                                SummonHero();
                        else if (Hero != null)
                        {
                            long remaining = Hero.LogTime - Context.Time;
                            if (remaining > 0)
                            {
                                int remainingSeconds = (int)Math.Ceiling(remaining / 1000D);
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroDesummonCountdown, remainingSeconds), ChatType.System);
                                return;
                            }

                            DespawnHero();
                            Info.HeroSpawned = false;
                        }
                        }
                        break;

                    case "ALLOWOBSERVE":
                        AllowObserve = !AllowObserve;
                        EmitView(new AllowObserveView { Allow = AllowObserve });
                        break;

                    case "INFO":
                        {
                            if (!IsGM && !Settings.TestServer) return;

                            MapObject ob = null;

                            if (parts.Length < 2)
                            {
                                Point target = Functions.PointMove(CurrentLocation, Direction, 1);
                                if (!CurrentMap.ValidPoint(target)) return;
                                Cell cell = CurrentMap.GetCell(target);

                                if (cell.Objects == null || cell.Objects.Count < 1) return;

                                ob = cell.Objects[0];
                            }
                            else
                            {
                                ob = Context.GetPlayer(parts[1]);
                            }

                            if (ob == null) return;

                            switch (ob.Race)
                            {
                                case ObjectType.Player:
                                    PlayerObject plOb = (PlayerObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerInfo), plOb.Name, plOb.Level, plOb.CurrentLocation.X, plOb.CurrentLocation.Y), ChatType.System2);
                                    break;
                                case ObjectType.Monster:
                                    MonsterObject monOb = (MonsterObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MonsterInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo1), monOb.Info.Index, monOb.Name), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo2), monOb.Level, monOb.CurrentLocation.X, monOb.CurrentLocation.Y, monOb.Direction), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo3), monOb.Info.Stats[Stat.HP], monOb.Stats[Stat.MinDC], monOb.Stats[Stat.MaxDC]), ChatType.System2);
                                    break;
                                case ObjectType.Merchant:
                                    NPCObject npcOb = (NPCObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NpcInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo1), npcOb.Info.Index, npcOb.Name), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo2), ob.CurrentLocation.X, ob.CurrentLocation.Y), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo3), npcOb.Info.FileName), ChatType.System2);
                                    break;
                            }
                        }
                        break;

                    case "CLEARQUESTS":
                        if (!IsGM && !Settings.TestServer) return;

                        player = parts.Length > 1 && IsGM ? Context.GetPlayer(parts[1]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }

                        for (int i = player.CurrentQuests.Count - 1; i >= 0; i--)
                        {
                            SendUpdateQuest(player.CurrentQuests[i], QuestState.Remove);
                        }

                        player.CompletedQuests.Clear();
                        player.GetCompletedQuests();

                        break;

                    case "SETQUEST":
                        if ((!IsGM && !Settings.TestServer) || parts.Length < 3) return;

                        player = parts.Length > 3 && IsGM ? Context.GetPlayer(parts[3]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[3]), ChatType.System);
                            return;
                        }

                        int.TryParse(parts[1], out int questID);
                        int.TryParse(parts[2], out int questState);

                        if (questID < 1) return;

                        var activeQuest = player.CurrentQuests.FirstOrDefault(e => e.Index == questID);

                        //remove from active list
                        if (activeQuest != null)
                        {
                            player.SendUpdateQuest(activeQuest, QuestState.Remove);
                        }

                        switch (questState)
                        {
                            case 0: //cancel
                                if (player.CompletedQuests.Contains(questID))
                                {
                                    player.CompletedQuests.Remove(questID);
                                }
                                break;
                            case 1: //complete
                                if (!player.CompletedQuests.Contains(questID))
                                {
                                    player.CompletedQuests.Add(questID);
                                }
                                break;
                        }

                        player.GetCompletedQuests();
                        break;

                    case "TOGGLETRANSFORM":
                        if (HasBuff(BuffType.Transform, out Buff transform))
                        {
                            if (transform.Paused)
                            {
                                UnpauseBuff(transform);
                            }
                            else
                            {
                                PauseBuff(transform);
                            }
                            RefreshStats();

                            hintstring = transform.Paused ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TransformDisabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TransformEnabled);
                            ReceiveChat(hintstring, ChatType.Hint);
                        }
                        break;

                    case "STARTCONQUEST":
                        {
                            if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;
                            int conquestID;

                            if (parts.Length < 1)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SyntaxStartConquest), ChatType.System);
                                return;
                            }

                            if (MyGuild == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedGuildToStartWar), ChatType.System);
                                return;
                            }

                            else if (!int.TryParse(parts[1], out conquestID)) return;

                            ConquestObject tempConq = Context.ConquestByIndex(conquestID);

                            if (tempConq != null)
                            {
                                tempConq.StartType = ConquestType.Forced;
                                tempConq.WarIsOn = !tempConq.WarIsOn;
                                tempConq.GuildInfo.AttackerID = MyGuild.Guildindex;
                            }
                            else return;
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), tempConq.Info.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), tempConq.Info.Name));

                            foreach (var pl in Context.OnlinePlayers)
                            {
                                if (tempConq.WarIsOn)
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), tempConq.Info.Name), ChatType.System);
                                }
                                else
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStopped), tempConq.Info.Name), ChatType.System);
                                }

                                pl.BroadcastInfo();
                            }
                        }
                        break;
                    case "RESETCONQUEST":
                        {
                            if ((!IsGM && !Settings.TestServer) || parts.Length < 2) return;
                            int conquestID;

                            if (parts.Length < 1)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SyntaxResetConquest), ChatType.System);
                                return;
                            }

                            if (MyGuild == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedGuildToStartWar), ChatType.System);
                                return;
                            }

                            else if (!int.TryParse(parts[1], out conquestID)) return;

                            ConquestObject resetConq = Context.ConquestByIndex(conquestID);

                            if (resetConq != null && !resetConq.WarIsOn)
                            {
                                resetConq.Reset();
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasBeenReset), resetConq.Info.Name), ChatType.System);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestNotFoundOrWarOn), ChatType.System);
                            }
                        }
                        break;
                    case "GATES":
                        if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessControlGates), ChatType.System);
                            return;
                        }

                        bool openClose = false;

                        if (parts.Length > 1)
                        {
                            string openclose = parts[1];

                            if (openclose.ToUpper() == "CLOSE")
                            {
                                openClose = true;
                            }
                            else if (openclose.ToUpper() == "OPEN")
                            {
                                openClose = false;
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustTypeGatesCommand), ChatType.System);
                                return;
                            }

                            for (int i = 0; i < MyGuild.Conquest.GateList.Count; i++)
                            {
                                if (MyGuild.Conquest.GateList[i].Gate != null && !MyGuild.Conquest.GateList[i].Gate.Dead)
                                {
                                    if (openClose)
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.CloseDoor();
                                    }
                                    else
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.OpenDoor();
                                    }
                                }
                            }
                        }
                        else
                        {
                            for (int i = 0; i < MyGuild.Conquest.GateList.Count; i++)
                            {
                                if (MyGuild.Conquest.GateList[i].Gate != null && !MyGuild.Conquest.GateList[i].Gate.Dead)
                                {
                                    if (!MyGuild.Conquest.GateList[i].Gate.Closed)
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.CloseDoor();
                                        openClose = true;
                                    }
                                    else
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.OpenDoor();
                                        openClose = false;
                                    }
                                }
                            }
                        }

                        if (openClose)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesClosed), MyGuild.Conquest.Info.Name), ChatType.System);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesOpenedAt), MyGuild.Conquest.Info.Name), ChatType.System);
                        }
                        break;

                    case "CHANGEFLAG":
                        if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessChangeFlags), ChatType.System);
                            return;
                        }

                        ushort flag = (ushort)Context.Random.Next(12);

                        if (parts.Length > 1)
                        {
                            ushort.TryParse(parts[1], out ushort temp);

                            if (temp <= 11) flag = temp;
                        }

                        MyGuild.Info.FlagImage = (ushort)(1000 + flag);

                        for (int i = 0; i < MyGuild.Conquest.FlagList.Count; i++)
                        {
                            MyGuild.Conquest.FlagList[i].UpdateImage();
                        }

                        break;
                    case "CHANGEFLAGCOLOUR":
                        {
                            if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessChangeFlags), ChatType.System);
                                return;
                            }

                            byte r1 = (byte)Context.Random.Next(255);
                            byte g1 = (byte)Context.Random.Next(255);
                            byte b1 = (byte)Context.Random.Next(255);

                            if (parts.Length > 3)
                            {
                                byte.TryParse(parts[1], out r1);
                                byte.TryParse(parts[2], out g1);
                                byte.TryParse(parts[3], out b1);
                            }

                            MyGuild.Info.FlagColour = Color.FromArgb(255, r1, g1, b1);

                            for (int i = 0; i < MyGuild.Conquest.FlagList.Count; i++)
                            {
                                MyGuild.Conquest.FlagList[i].UpdateColour();
                            }
                        }
                        break;
                    case "REVIVE":
                        if (!IsGM) return;

                        if (parts.Length < 2)
                        {
                            RefreshStats();
                            SetHP(Stats[Stat.HP]);
                            SetMP(Stats[Stat.MP]);
                            Revive(MaxHealth, true);
                        }
                        else
                        {
                            player = Context.GetPlayer(parts[1]);
                            if (player == null) return;

                            player.Revive(MaxHealth, true);

                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RevivedToFullHealthByGM), player.Name, Name));
                        }
                        break;
                    case "DELETESKILL":
                        if ((!IsGM) || parts.Length < 2) return;
                        Spell skill1;

                        if (!Enum.TryParse(parts.Length > 2 ? parts[2] : parts[1], true, out skill1)) return;

                        if (skill1 == Spell.None) return;

                        if (parts.Length > 2)
                        {
                            if (!IsGM) return;
                            player = Context.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }
                        else
                        {
                            player = this;
                        }

                        if (player == null) return;

                        var magics = new UserMagic(skill1);
                        bool removed = false;

                        for (var i = player.Info.Magics.Count - 1; i >= 0; i--)
                        {
                            if (player.Info.Magics[i].Spell != skill1) continue;

                            player.Info.Magics.RemoveAt(i);
                            player.EmitView(new MagicRemovedView { PlaceId = i });
                            removed = true;
                        }

                        if (removed)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DeletedSkillFromPlayer, skill1.ToString(), player.Name), ChatType.Hint);
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemRemovedFromYou, skill1), ChatType.Hint);

                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SkillRemovedByGM, player, skill1.ToString(), Name));
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableDeleteSkillNotFound), ChatType.Hint);
                        }

                        break;
                    case "SETTIMER":
                        if (parts.Length < 4) return;

                        string key = parts[1];

                        if (!int.TryParse(parts[2], out int seconds)) return;
                        if (!byte.TryParse(parts[3], out byte timerType)) return;

                        SetTimer(key, seconds, timerType);

                        break;
                    case "SETLIGHT":
                        if ((!IsGM) || parts.Length < 2) return;

                        if (!byte.TryParse(parts[1], out byte light)) return;

                        Light = light;

                        Enqueue(GetUpdateInfo());
                        Broadcast(GetUpdateInfo());
                        break;
                    default:
                        break;
                }

                foreach (string command in Context.CustomCommands)
                {
                    if (string.Compare(parts[0], command, true) != 0) continue;

                    CallDefaultNPC(DefaultNPCType.CustomCommand, parts[0]);
                }
            }
            else
            {
                message = String.Format("{0}:{1}", CurrentMap.Info.NoNames ? "?????" : Name, " " + message);

                message = ProcessChatItems(message, null, linkedItems);

                var speech = new ObjectSpeechView { ObjectID = ObjectID, Text = message, Type = ChatType.Normal };

                EmitView(speech);
                BroadcastView(speech);
            }
        }
        private string ProcessChatItems(string text, List<PlayerObject> recipients, List<ChatItem> chatItems)
        {
            if (chatItems == null)
            {
                return text;
            }

            foreach (var chatItem in chatItems)
            {
                Regex r = new Regex(chatItem.RegexInternalName, RegexOptions.IgnoreCase);

                text = r.Replace(text, chatItem.InternalName, 1);

                UserItem[] array;

                switch (chatItem.Grid)
                {
                    case MirGridType.Inventory:
                        array = Info.Inventory;
                        break;
                    case MirGridType.Storage:
                        if (!CanAccessStorage()) return text;
                        array = Info.AccountInfo.Storage;
                        break;
                    case MirGridType.HeroInventory:
                        if (!HasHero || !HeroSpawned)
                            return text;
                        array = CurrentHero.Inventory;
                        break;
                    default:
                        continue;
                }

                UserItem item = null;

                for (int i = 0; i < array.Length; i++)
                {
                    item = array[i];
                    if (item == null || item.UniqueID != chatItem.UniqueID) continue;
                    break;
                }

                if (item != null)
                {
                    if (recipients == null)
                    {
                        for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
                        {
                            PlayerObject player = CurrentMap.Players[i];
                            if (player == this) continue;

                            if (player == null || player.Info == null || player.Node == null) continue;

                            if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                            {
                                player.CheckItem(item);

                                if (!player.Connection.SentChatItem.Contains(item))
                                {
                                    player.EmitView(new ChatItemView { Item = item });
                                    player.Connection.SentChatItem.Add(item);
                                }
                            }
                        }
                    }
                    else
                    {
                        for (int i = 0; i < recipients.Count; i++)
                        {
                            PlayerObject player = recipients[i];
                            if (player == this) continue;

                            if (player == null || player.Info == null || player.Node == null) continue;

                            player.CheckItem(item);

                            if (!player.Connection.SentChatItem.Contains(item))
                            {
                                player.EmitView(new ChatItemView { Item = item });
                                player.Connection.SentChatItem.Add(item);
                            }
                        }
                    }

                    if (!Connection.SentChatItem.Contains(item))
                    {
                        EmitView(new ChatItemView { Item = item });
                        Connection.SentChatItem.Add(item);
                    }
                }
            }

            return text;
        }
        public void Turn(MirDirection dir)
        {
            _stepCounter = 0;

            if (CanMove)
            {
                ActionTime = Context.Time + GetDelayTime(TurnDelay);

                Direction = dir;
                if (CheckMovement(CurrentLocation)) return;

                SafeZoneInfo szi = CurrentMap.GetSafeZone(CurrentLocation);

                if (szi != null)
                {
                    BindLocation = szi.Location;
                    BindMapIndex = CurrentMapIndex;
                    InSafeZone = true;
                }
                else
                    InSafeZone = false;

                Cell cell = CurrentMap.GetCell(CurrentLocation);

                if (cell != null && cell.Objects != null)
                {
                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        if (cell.Objects[i].Race != ObjectType.Spell) continue;
                        SpellObject ob = (SpellObject)cell.Objects[i];

                        ob.ProcessSpell(this);

                    }
                }

                if (TradePartner != null)
                    TradeCancel();

                if (ItemRentalPartner != null)
                    CancelItemRental();

                BroadcastTurn();
            }

            EmitView(new UserLocationView { Direction = Direction, Location = CurrentLocation });
        }
        public void Harvest(MirDirection dir)
        {
            if (!CanMove)
            {
                EmitView(new UserLocationView { Direction = Direction, Location = CurrentLocation });
                return;
            }

            ActionTime = Context.Time + HarvestDelay;

            Direction = dir;

            EmitView(new UserLocationView { Direction = Direction, Location = CurrentLocation });
            BroadcastView(new ObjectHarvestView { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            Point front = Front;
            bool send = false;
            for (int d = 0; d <= 1; d++)
            {
                for (int y = front.Y - d; y <= front.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = front.X - d; x <= front.X + d; x += Math.Abs(y - front.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;
                        if (!CurrentMap.ValidPoint(x, y)) continue;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob.Race != ObjectType.Monster || !ob.Dead || ob.Harvested) continue;

                            if (ob.EXPOwner != null && ob.EXPOwner != this && !IsMember(ob))
                            {
                                send = true;
                                continue;
                            }

                            if (ob.Harvest(this)) return;
                        }
                    }
                }
            }

            if (send)
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoNearbyOwnedCarcasses), ChatType.System);
        }
        private void CompleteQuest(IList<object> data)
        {
            QuestProgressInfo quest = (QuestProgressInfo)data[0];
            QuestAction questAction = (QuestAction)data[1];
            bool ignoreIfComplete = (bool)data[2];

            if (quest == null) return;

            switch (questAction)
            {
                case QuestAction.TimeExpired:
                    {
                        if (ignoreIfComplete && quest.Completed)
                        {
                            return;
                        }

                        AbandonQuest(quest.Info.Index);
                    }
                    break;
            }
        }
        private void CompleteNPC(IList<object> data)
        {
            uint npcid = (uint)data[0];
            int scriptid = (int)data[1];
            string page = (string)data[2];

            if (data.Count == 5)
            {
                Map map = (Map)data[3];
                Point coords = (Point)data[4];

                Teleport(map, coords);
            }

            NPCDelayed = true;

            if (page.Length > 0)
            {
                var script = NPCScript.Get(Context, scriptid);
                script.Call(this, npcid, page.ToUpper());
            }
        }
        private UserItem GetBait(int count)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return null;

            UserItem bait = item.Slots[(int)FishingSlot.Bait];

            if (bait == null || bait.Count < count) return null;

            return bait;
        }
        private UserItem GetFishingItem(FishingSlot type)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return null;

            UserItem fishingItem = item.Slots[(int)type];

            if (fishingItem == null) return null;

            return fishingItem;
        }
        private void DeleteFishingItem(FishingSlot type)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return;

            UserItem slotItem = Info.Equipment[(int)EquipmentSlot.Weapon].Slots[(int)type];

            EmitEffects(ItemEffect.ItemDeleted(this, slotItem, 1));
            Info.Equipment[(int)EquipmentSlot.Weapon].Slots[(int)type] = null;

            Report.ItemChanged(slotItem, 1, 1);
        }
        private void DamagedFishingItem(FishingSlot type, int lossDura)
        {
            UserItem item = GetFishingItem(type);

            if (item != null)
            {
                if (item.CurrentDura <= 0)
                {

                    DeleteFishingItem(type);
                }
                else
                {
                    DamageItem(item, lossDura, true);
                }
            }
        }
        public override bool CheckMovement(Point location)
        {
            if (Context.Time < MovementTime) return false;

            //Script triggered coords
            for (int s = 0; s < CurrentMap.Info.ActiveCoords.Count; s++)
            {
                Point activeCoord = CurrentMap.Info.ActiveCoords[s];

                if (activeCoord != location) continue;

                CallDefaultNPC(DefaultNPCType.MapCoord, CurrentMap.Info.FileName, activeCoord.X, activeCoord.Y);
            }

            //Map movements
            for (int i = 0; i < CurrentMap.Info.Movements.Count; i++)
            {
                MovementInfo info = CurrentMap.Info.Movements[i];

                if (info.Source != location) continue;

                if (info.NeedHole)
                {
                    Cell cell = CurrentMap.GetCell(location);

                    if (cell.Objects == null ||
                        cell.Objects.Where(ob => ob.Race == ObjectType.Spell).All(ob => ((SpellObject)ob).Spell != Spell.DigOutZombie && ((SpellObject)ob).Spell != Spell.DigOutArmadillo))
                        continue;
                }

                if (info.ConquestIndex > 0)
                {
                    if (MyGuild == null || MyGuild.Conquest == null) continue;
                    if (MyGuild.Conquest.Info.Index != info.ConquestIndex) continue;
                }

                if (info.NeedMove) //use with ENTERMAP npc command
                {
                    NPCData["NPCMoveMap"] = Context.GetMap(info.MapIndex);
                    NPCData["NPCMoveCoord"] = info.Destination;
                    continue;
                }

                Map temp = Context.GetMap(info.MapIndex);

                if (temp == null || !temp.ValidPoint(info.Destination)) continue;

                CurrentMap.RemoveObject(this);
                BroadcastRemove();

                CompleteMapMovement(temp, info.Destination, CurrentMap, CurrentLocation);
                return true;
            }

            return false;
        }
        private void CompleteMapMovement(params object[] data)
        {
            if (this == null) return;

            Map temp = (Map)data[0];
            Point destination = (Point)data[1];
            Map checkmap = (Map)data[2];
            Point checklocation = (Point)data[3];

            if (CurrentMap != checkmap || CurrentLocation != checklocation) return;

            // --- RG pre-gate (deny before leaving source) ---
            if (temp.Info.RequiredGroup && !IsGM)
            {
                int required = Math.Max(2, temp.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;
                if (have < required)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustBeInGroupMembers, required), ChatType.System);
                    return; // stay on source
                }
            }

            // Remember last safe only when dest is non-RG
            if (!temp.Info.RequiredGroup)
            {
                LastValidMap = temp;
                LastValidLocation = destination;
            }

            bool mapChanged = temp != CurrentMap;

            // --- Detach from source AFTER gate (no broadcast here) ---
            if (checkmap != null && checkmap.ValidPoint(checklocation))
            {
                var srcCell = checkmap.GetCell(checklocation);
                if (srcCell != null && srcCell.Objects != null && srcCell.Objects.Contains(this))
                {
                    checkmap.RemoveObject(this);
                }
            }

            // Switch to destination
            CurrentMap = temp;
            CurrentLocation = destination;
            CurrentMapIndex = temp.Info.Index;

            CurrentMap.AddObject(this);

            MovementTime = Context.Time + MovementDelay;

            EmitView(BuildMapChangedView());

            if (RidingMount) RefreshMount();

            GetObjects();

            // Safe-zone / bind update
            SafeZoneInfo szi = CurrentMap.GetSafeZone(CurrentLocation);
            if (szi != null)
            {
                BindLocation = szi.Location;
                BindMapIndex = CurrentMapIndex;
                InSafeZone = true;
            }
            else InSafeZone = false;

            // Entry rules (includes NoPets)
            if (mapChanged)
            {
                ApplyMapEntryRules(mapChanged);
            }

            GetPlayerLocation();

            // --- RG immediate enforcement on landing ---
            if (MapHasGroupRequirement(CurrentMap) && !IsValidForGroupRequiredMap())
            {
                ForceLeaveGroupRequiredMap();
            }

            // Relationship & conquest hooks
            if (Info.Married != 0)
            {
                CharacterInfo lover = Context.GetCharacterInfo(Info.Married);
                PlayerObject ply = Context.GetPlayer(lover.Name);
                if (ply != null) ply.GetRelationship(false);
            }

            CheckConquest(true);
        }
        public bool TeleportEscape(int attempts)
        {
            Map temp = Context.GetMap(BindMapIndex);

            for (int i = 0; i < attempts; i++)
            {
                Point location = new Point(BindLocation.X + Context.Random.Next(-100, 100),
                                           BindLocation.Y + Context.Random.Next(-100, 100));

                if (Teleport(temp, location)) return true;
            }

            return false;
        }
        public override bool MagicTeleport(UserMagic magic)
        {
            Map temp = Context.GetMap(BindMapIndex);
            int mapSizeX = temp.Width / (magic.Level + 1);
            int mapSizeY = temp.Height / (magic.Level + 1);

            for (int i = 0; i < 200; i++)
            {
                Point location = new Point(BindLocation.X + Context.Random.Next(-mapSizeX, mapSizeX),
                                     BindLocation.Y + Context.Random.Next(-mapSizeY, mapSizeY));

                if (Teleport(temp, location)) return true;
            }

            return false;
        }

        public override bool IsAttackTarget(HumanObject attacker)
        {
            if (attacker == null || attacker.Node == null) return false;
            if (attacker.Race == ObjectType.Hero) attacker = ((HeroObject)attacker).Owner;
            if (Dead || InSafeZone || attacker.InSafeZone || attacker == this || GMGameMaster) return false;
            if (CurrentMap.Info.NoFight) return false;

            switch (attacker.AMode)
            {
                case AttackMode.All:
                    return true;
                case AttackMode.Group:
                    return GroupMembers == null || !GroupMembers.Contains(attacker);
                case AttackMode.Guild:
                    return MyGuild == null || MyGuild != attacker.MyGuild;
                case AttackMode.EnemyGuild:
                    return MyGuild != null && MyGuild.IsEnemy(attacker.MyGuild);
                case AttackMode.Peace:
                    return false;
                case AttackMode.RedBrown:
                    return PKPoints >= 200 || Context.Time < BrownTime;
            }

            return true;
        }
        public override bool IsAttackTarget(MonsterObject attacker)
        {
            if (attacker == null || attacker.Node == null) return false;
            if (Dead || attacker.Master == this || GMGameMaster) return false;
            if (attacker.Info.AI == 6 || attacker.Info.AI == 58 || attacker.Info.AI == 113) return PKPoints >= 200;
            if (attacker.Master == null) return true;
            if (InSafeZone || attacker.InSafeZone || attacker.Master.InSafeZone) return false;

            if (LastHitter != attacker.Master && attacker.Master.LastHitter != this)
            {
                bool target = false;

                for (int i = 0; i < attacker.Master.Pets.Count; i++)
                {
                    if (attacker.Master.Pets[i].Target != this) continue;

                    target = true;
                    break;
                }

                if (!target)
                    return false;
            }

            switch (attacker.Master.AMode)
            {
                case AttackMode.All:
                    return true;
                case AttackMode.Group:
                    return GroupMembers == null || !GroupMembers.Contains(attacker.Master);
                case AttackMode.Guild:
                    return true;
                case AttackMode.EnemyGuild:
                    return false;
                case AttackMode.Peace:
                    return false;
                case AttackMode.RedBrown:
                    return PKPoints >= 200 || Context.Time < BrownTime;
            }

            return true;
        }
        public override bool IsFriendlyTarget(HumanObject ally)
        {
            if (ally == this) return true;
            if (ally == Hero) return true;

            switch (ally.AMode)
            {
                case AttackMode.Group:
                    return GroupMembers != null && GroupMembers.Contains(ally);
                case AttackMode.RedBrown:
                    return PKPoints < 200 & Context.Time > BrownTime;
                case AttackMode.Guild:
                    return MyGuild != null && MyGuild == ally.MyGuild;
                case AttackMode.EnemyGuild:
                    return MyGuild != null && !MyGuild.IsEnemy(ally.MyGuild);
                case AttackMode.All:
                    return false;
            }
            return true;
        }
        public override bool IsFriendlyTarget(MonsterObject ally)
        {
            if (ally.Race != ObjectType.Monster) return false;
            if (ally.Master == null) return false;

            switch (ally.Master.Race)
            {
                case ObjectType.Player:
                    if (!ally.Master.IsFriendlyTarget(this)) return false;
                    break;
                case ObjectType.Monster:
                    return false;
            }

            return true;
        }
        protected override void UpdateLooks(short OldLooks_Weapon)
        {
            base.UpdateLooks(OldLooks_Weapon);

            if (Globals.FishingRodShapes.Contains(OldLooks_Weapon) != Globals.FishingRodShapes.Contains(Looks_Weapon))
            {
                EmitView(BuildFishingView());
            }
        }
        public override Packet GetInfo()
        {
            //should never use this but i leave it in for safety
            if (Observer) return null;

            return ObjectInfoPackets.Player(BuildInfoView());
        }

        /// <summary>
        /// What everybody else may know about this player. The guild line carries the conquest tag,
        /// and a map that hides names hides all three of them — those two rules are the reason this is
        /// more than a field-for-field copy. See docs/adr/0014-getinfo-stays-a-value.md.
        /// </summary>
        private PlayerInfoView BuildInfoView()
        {
            string gName = "";
            string conquest = "";
            if (MyGuild != null)
            {
                gName = MyGuild.Name;
                if (MyGuild.Conquest != null)
                {
                    conquest = "[" + MyGuild.Conquest.Info.Name + "]";
                    gName = gName + conquest;
                }

            }

            return new PlayerInfoView
            {
                ObjectID = ObjectID,
                Name = CurrentMap.Info.NoNames ? "?????" : Name,
                NameColour = NameColour,
                GuildName = CurrentMap.Info.NoNames ? "?????" : gName,
                GuildRankName = CurrentMap.Info.NoNames ? "?????" : MyGuildRank != null ? MyGuildRank.Name : "",
                Class = Class,
                Gender = Gender,
                Level = Level,
                Location = CurrentLocation,
                Direction = Direction,
                Hair = Hair,
                Weapon = Looks_Weapon,
                WeaponEffect = Looks_WeaponEffect,
                Armour = Looks_Armour,
                Light = Light,
                Poison = CurrentPoison,
                Dead = Dead,
                Hidden = Hidden,
                Effect = HasBuff(BuffType.MagicShield, out _) ? SpellEffect.MagicShieldUp : HasBuff(BuffType.ElementalBarrier, out _) ? SpellEffect.ElementalBarrierUp : SpellEffect.None,
                WingEffect = Looks_Wings,
                MountType = Mount.MountType,
                RidingMount = RidingMount,
                Fishing = Fishing,

                TransformType = TransformType,

                ElementOrbEffect = (uint)GetElementalOrbCount(),
                ElementOrbLvl = (uint)ElementsLevel,
                ElementOrbMax = (uint)Settings.OrbsExpList[Settings.OrbsExpList.Count - 1],

                Buffs = Buffs.Where(d => d.Info.Visible).Select(e => e.Type).ToList(),

                LevelEffects = LevelEffects,
            };
        }
        public OperationResult EquipSlotItem(MirGridType grid, ulong id, int to, MirGridType gridTo, ulong idTo)
        {
            UserItem item = null;

            switch (gridTo)
            {
                case MirGridType.Mount:
                    item = Info.Equipment[(int)EquipmentSlot.Mount];
                    break;
                case MirGridType.Fishing:
                    item = Info.Equipment[(int)EquipmentSlot.Weapon];
                    break;
                case MirGridType.Socket:
                    UserItem temp2;
                    for (int i = 0; i < Info.Equipment.Length; i++)
                    {
                        temp2 = Info.Equipment[i];
                        if (temp2 == null || temp2.UniqueID != idTo) continue;
                        item = temp2;
                        break;
                    }
                    for (int i = 0; i < Info.Inventory.Length; i++)
                    {
                        temp2 = Info.Inventory[i];
                        if (temp2 == null || temp2.UniqueID != idTo) continue;
                        item = temp2;
                        break;
                    }
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            if (item == null || item.Slots == null)
                return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (gridTo == MirGridType.Fishing && !item.Info.IsFishingRod)
                return OperationResult.Fail(ItemActionReason.NotCompatible);

            if (to < 0 || to >= item.Slots.Length)
                return OperationResult.Fail(ItemActionReason.InvalidEquipmentSlot);

            if (item.Slots[to] != null)
                return OperationResult.Fail(ItemActionReason.SlotOccupied);

            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                        return OperationResult.Fail(ItemActionReason.StorageNotOpen);

                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                        return OperationResult.Fail(ItemActionReason.StorageOutOfRange);

                    if (!CanAccessStorage())
                        return OperationResult.Fail(ItemActionReason.StorageNoAccess);

                    array = Account.Storage;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }


            int index = -1;
            UserItem temp = null;

            for (int i = 0; i < array.Length; i++)
            {
                temp = array[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (temp == null || index == -1)
                return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (grid == MirGridType.Storage && !Account.IsValidStorageIndex(index))
                return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

            ItemType requiredSlotType = gridTo switch
            {
                MirGridType.Mount => (MountSlot)to switch
                {
                    MountSlot.Reins => ItemType.Reins,
                    MountSlot.Bells => ItemType.Bells,
                    MountSlot.Saddle => ItemType.Saddle,
                    MountSlot.Ribbon => ItemType.Ribbon,
                    MountSlot.Mask => ItemType.Mask,
                    _ => ItemType.Nothing
                },
                MirGridType.Fishing => (FishingSlot)to switch
                {
                    FishingSlot.Hook => ItemType.Hook,
                    FishingSlot.Float => ItemType.Float,
                    FishingSlot.Bait => ItemType.Bait,
                    FishingSlot.Finder => ItemType.Finder,
                    FishingSlot.Reel => ItemType.Reel,
                    _ => ItemType.Nothing
                },
                _ => ItemType.Socket
            };

            if (requiredSlotType == ItemType.Nothing || temp.Info.Type != requiredSlotType ||
                temp == item || temp.RentalInformation != null ||
                (gridTo == MirGridType.Socket && (item.Info.IsFishingRod || item.Info.Type == ItemType.Mount ||
                 (byte)item.Info.Type < 1 || (byte)item.Info.Type > (byte)ItemType.Torch ||
                 item.Info.Bind.HasFlag(BindMode.DontUpgrade) ||
                 (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade)))))
                return OperationResult.Fail(ItemActionReason.NotCompatible);

            if ((item.Info.IsFishingRod || item.Info.Type == ItemType.Mount) && temp.Info.Type == ItemType.Socket)
                return OperationResult.Fail(ItemActionReason.NotCompatible);

            if (gridTo == MirGridType.Socket && temp.Info.Type != ItemType.Socket)
                return OperationResult.Fail(ItemActionReason.NotCompatible);

            if ((temp.SoulBoundId != -1) && (temp.SoulBoundId != Info.Index))
                return OperationResult.Fail(ItemActionReason.SoulBoundElsewhere);

            if (CanUseItem(temp))
            {
                if (temp.Info.NeedIdentify && !temp.Identified)
                {
                    temp.Identified = true;
                    EmitEffects(ItemEffect.RefreshedTo(this, temp));
                }

                switch (temp.Info.Type == ItemType.Socket ? temp.Info.Shape : 0)
                {
                    case 1:
                        if (item.Info.Type != ItemType.Weapon)
                            return OperationResult.Fail(ItemActionReason.NotCompatible);
                        break;
                    case 2:
                        if (item.Info.Type != ItemType.Armour)
                            return OperationResult.Fail(ItemActionReason.NotCompatible);
                        break;
                    case 3:
                        if (item.Info.Type != ItemType.Ring && item.Info.Type != ItemType.Bracelet && item.Info.Type != ItemType.Necklace)
                            return OperationResult.Fail(ItemActionReason.NotCompatible);
                        break;
                }

                item.Slots[to] = temp;
                array[index] = null;

                RefreshStats();

                Report.ItemMoved(temp, grid, gridTo, index, to);

                return OperationResult.Ok();
            }

            return OperationResult.Fail(ItemActionReason.NotCompatible);
        }
        public OperationResult RemoveItem(MirGridType grid, ulong id, int to)
        {
            UserItem[] toArray;
            UserItem[] fromArray;
            MirGridType fromGrid;

            switch (grid)
            {
                case MirGridType.Inventory:
                    toArray = Info.Inventory;
                    fromArray = Info.Equipment;
                    fromGrid = MirGridType.Equipment;
                    break;
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;

                    if (!Account.IsValidStorageIndex(to)) return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    toArray = Account.Storage;
                    fromArray = Info.Equipment;
                    fromGrid = MirGridType.Equipment;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    toArray = CurrentHero.Inventory;
                    fromArray = CurrentHero.Equipment;
                    fromGrid = MirGridType.HeroEquipment;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            UserItem temp = null;
            int index = -1;

            for (int i = 0; i < fromArray.Length; i++)
            {
                temp = fromArray[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            var reason = ItemUnequipRules.CheckRemove(toArray, to, temp, RidingMount, UnlockCurse, grid == MirGridType.Storage, FreeSpace(toArray));

            if (reason != ItemActionReason.None)
            {
                return ItemUnequipRules.IsSilentRefusal(reason)
                    ? OperationResult.SilentFail(reason)
                    : OperationResult.Fail(reason);
            }

            if (temp.Cursed) UnlockCurse = false;

            fromArray[index] = null;
            toArray[to] = temp;

            if (grid == MirGridType.HeroInventory)
            {
                Hero.RefreshStats();
                Hero.Broadcast(GetUpdateInfo());
            }
            else
            {
                RefreshStats();
                Broadcast(GetUpdateInfo());
            }

            Report.ItemMoved(temp, fromGrid, grid, index, to);

            return OperationResult.Ok();
        }
        public OperationResult RemoveSlotItem(MirGridType grid, ulong id, int to, MirGridType gridTo, ulong idFrom)
        {
            UserItem[] array;

            switch (gridTo)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;

                    if (!Account.IsValidStorageIndex(to)) return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    array = Account.Storage;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            // This one used to return before building a packet at all.
            if (to < 0 || to >= array.Length) return OperationResult.SilentFail(ItemActionReason.SlotOutOfRange);

            UserItem temp;

            switch (grid)
            {
                case MirGridType.Mount:
                    temp = Info.Equipment[(int)EquipmentSlot.Mount];
                    break;
                case MirGridType.Fishing:
                    temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                    break;
                case MirGridType.Socket:
                    temp = null;

                    for (int i = 0; i < Info.Equipment.Length; i++)
                    {
                        if (Info.Equipment[i] == null || Info.Equipment[i].UniqueID != idFrom) continue;
                        temp = Info.Equipment[i];
                        break;
                    }

                    for (int i = 0; i < Info.Inventory.Length; i++)
                    {
                        if (Info.Inventory[i] == null || Info.Inventory[i].UniqueID != idFrom) continue;
                        temp = Info.Inventory[i];
                        break;
                    }
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            if (temp == null || temp.Slots == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (grid == MirGridType.Fishing && !temp.Info.IsFishingRod) return OperationResult.Fail(ItemActionReason.FishingRodRequired);

            UserItem slotTemp = null;
            int index = -1;

            for (int i = 0; i < temp.Slots.Length; i++)
            {
                slotTemp = temp.Slots[i];
                if (slotTemp == null || slotTemp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (slotTemp == null || index == -1) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            // Same rules as taking equipment off, in the order this path checked them: a gem is
            // refused for being cursed or ring-bound, then for the mount or a full bag, then for the
            // stash binding, then for the slot. The equipment path puts the stash binding earlier.
            var reason = ItemUnequipRules.CheckItemState(slotTemp, UnlockCurse);

            if (reason == ItemActionReason.None) reason = ItemUnequipRules.CheckCanCarry(slotTemp, RidingMount, FreeSpace(array));
            if (reason == ItemActionReason.None) reason = ItemUnequipRules.CheckStashing(slotTemp, gridTo == MirGridType.Storage);
            if (reason == ItemActionReason.None) reason = ItemUnequipRules.CheckSlotFree(array, to);

            if (reason != ItemActionReason.None)
            {
                return ItemUnequipRules.IsSilentRefusal(reason)
                    ? OperationResult.SilentFail(reason)
                    : OperationResult.Fail(reason);
            }

            temp.Slots[index] = null;
            if (slotTemp.Cursed) UnlockCurse = false;

            array[to] = slotTemp;

            RefreshStats();
            Broadcast(GetUpdateInfo());

            Report.ItemMoved(temp, grid, gridTo, index, to);

            return OperationResult.Ok();
        }
        public OperationResult MoveItem(MirGridType grid, int from, int to)
        {
            UserItem[] array;
            ItemEffect[] window = Array.Empty<ItemEffect>();

            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;
                    array = Account.Storage;
                    break;
                case MirGridType.Trade:
                    array = Info.Trade;
                    window = TradeWindowUpdate();
                    break;
                case MirGridType.Refine:
                    array = Info.Refine;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    array = CurrentHero.Inventory;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            var reason = grid == MirGridType.Storage
                ? ItemMoveRules.CheckStorageMove(array, from, to, Account.IsValidStorageIndex)
                : ItemMoveRules.CheckMove(array, from, to);

            if (reason == ItemActionReason.ItemNotFound)
            {
                // The one refusal the player is told about. Every other one fails silently, as before.
                Report.ItemError(grid, grid, from, to);

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemMoveErrorReport), ChatType.System);
            }

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason, window);

            UserItem i = array[to];

            array[to] = array[from];
            Report.ItemMoved(array[to], grid, grid, from, to);

            array[from] = i;
            Report.ItemMoved(array[from], grid, grid, to, from);

            return OperationResult.Ok(window);
        }
        public OperationResult StoreItem(int from, int to)
        {
            var access = ResolveStorageAccess();

            if (!access.Success) return access;

            var reason = ItemStorageRules.CheckStore(Info.Inventory, from, Account.Storage, to, Account.IsValidStorageIndex);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem item = Info.Inventory[from];

            Account.Storage[to] = item;
            Info.Inventory[from] = null;
            RefreshBagWeight();

            Report.ItemMoved(item, MirGridType.Inventory, MirGridType.Storage, from, to);

            return OperationResult.Ok();
        }

        public OperationResult TakeBackItem(int from, int to)
        {
            var access = ResolveStorageAccess();

            if (!access.Success) return access;

            var reason = ItemStorageRules.CheckTakeBack(Account.Storage, from, Info.Inventory, to, Account.IsValidStorageIndex);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem item = Account.Storage[from];

            Info.Inventory[to] = item;
            Account.Storage[from] = null;

            Report.ItemMoved(item, MirGridType.Storage, MirGridType.Inventory, from, to);
            RefreshBagWeight();

            return OperationResult.Ok();
        }
        public OperationResult EquipItem(MirGridType grid, ulong id, int to)
        {
            if ((grid == MirGridType.Inventory || grid == MirGridType.Storage) && Fishing)
                return OperationResult.Fail(ItemActionReason.FishingBusy);

            UserItem[] toArray = null;
            MirGridType toGrid = MirGridType.Equipment;
            HumanObject actor = this;

            switch (grid)
            {
                case MirGridType.Inventory:
                case MirGridType.Storage:
                    toArray = Info.Equipment;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned || Hero.Dead) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    toArray = CurrentHero.Equipment;
                    toGrid = MirGridType.HeroEquipment;
                    actor = Hero;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            if (to < 0 || to >= toArray.Length) return OperationResult.Fail(ItemActionReason.InvalidEquipmentSlot);

            UserItem[] array;

            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;
                    array = Account.Storage;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    array = CurrentHero.Inventory;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            int index = -1;
            UserItem temp = null;

            for (int i = 0; i < array.Length; i++)
            {
                temp = array[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (temp == null || index == -1) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (toArray[to] != null && toArray[to].Cursed && !UnlockCurse)
                return OperationResult.Fail(ItemActionReason.TargetCursed);

            if (grid == MirGridType.Storage && !Account.IsValidStorageIndex(index))
                return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

            if (temp.SoulBoundId != -1 && temp.SoulBoundId != Info.Index)
                return OperationResult.Fail(ItemActionReason.SoulBoundElsewhere);

            if (toArray[to] != null && toArray[to].WeddingRing != -1)
                return OperationResult.Fail(ItemActionReason.WeddingRingBound);

            if (grid == MirGridType.Storage && toArray[to] != null &&
                (toArray[to].Info.Bind.HasFlag(BindMode.DontStore) ||
                 (toArray[to].RentalInformation != null && toArray[to].RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))))
                return OperationResult.Fail(ItemActionReason.BindRestricted);

            var refusal = actor.EquipRefusal(temp, to);

            if (refusal != ItemActionReason.None) return OperationResult.Fail(refusal);

            var effects = new List<ItemEffect>();

            if (temp.Info.NeedIdentify && !temp.Identified)
            {
                temp.Identified = true;
                effects.Add(ItemEffect.Refreshed(temp));
            }

            if (temp.Info.Bind.HasFlag(BindMode.BindOnEquip) && temp.SoulBoundId == -1)
            {
                temp.SoulBoundId = Info.Index;
                effects.Add(ItemEffect.Refreshed(temp));
            }

            if (toArray[to] != null && toArray[to].Cursed && UnlockCurse) UnlockCurse = false;

            array[index] = toArray[to];

            Report.ItemMoved(temp, toGrid, grid, to, index, "RemoveItem");

            toArray[to] = temp;

            Report.ItemMoved(temp, grid, toGrid, index, to);

            if (toGrid == MirGridType.HeroEquipment) Hero.RefreshStats();
            else RefreshStats();

            return OperationResult.Ok(effects.ToArray());
        }
        public OperationResult TakeBackHeroItem(int from, int to)
        {
            if (!HasHero || !HeroSpawned || Hero.Dead) return OperationResult.Fail(ItemActionReason.HeroRequired);

            var reason = ItemHeroRules.CheckTakeBack(CurrentHero.Inventory, from, Info.Inventory, to);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem temp = CurrentHero.Inventory[from];

            Info.Inventory[to] = temp;
            CurrentHero.Inventory[from] = null;

            Report.ItemMoved(temp, MirGridType.HeroInventory, MirGridType.Inventory, from, to);

            RefreshBagWeight();
            Hero.RefreshBagWeight();

            return OperationResult.Ok();
        }

        public OperationResult TransferHeroItem(int from, int to)
        {
            if (!HasHero || !HeroSpawned || Hero.Dead) return OperationResult.Fail(ItemActionReason.HeroRequired);

            var reason = ItemHeroRules.CheckTransfer(Info.Inventory, from, CurrentHero.Inventory, to,
                Hero.CurrentBagWeight, Hero.Stats[Stat.BagWeight]);

            if (reason == ItemActionReason.TooHeavy)
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TooHeavyToTransfer), ChatType.System);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem temp = Info.Inventory[from];

            CurrentHero.Inventory[to] = temp;
            Info.Inventory[from] = null;

            Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.HeroInventory, from, to);

            RefreshBagWeight();
            Hero.RefreshBagWeight();

            return OperationResult.Ok();
        }
        public OperationResult UseItem(ulong id)
        {

            UserItem item = null;
            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                item = Info.Inventory[i];
                if (item == null || item.UniqueID != id) continue;
                index = i;
                break;
            }

            if (item == null || index == -1 || !CanUseItem(item))
            {
                return OperationResult.Fail(ItemActionReason.CannotUseItem);
            }

            if (Dead && !(item.Info.Type == ItemType.Scroll && item.Info.Shape == 6))
            {
                return OperationResult.Fail(ItemActionReason.CannotUseItem);
            }

            switch (item.Info.Type)
            {
                case ItemType.Potion:
                    switch (item.Info.Shape)
                    {
                        case 0: //NormalPotion
                            PotHealthAmount = (ushort)Math.Min(ushort.MaxValue, PotHealthAmount + item.Info.Stats[Stat.HP]);
                            PotManaAmount = (ushort)Math.Min(ushort.MaxValue, PotManaAmount + item.Info.Stats[Stat.MP]);
                            break;
                        case 1: //SunPotion
                            ChangeHP(item.Info.Stats[Stat.HP]);
                            ChangeMP(item.Info.Stats[Stat.MP]);
                            break;
                        case 2: //MysteryWater
                            if (UnlockCurse)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanAlreadyUnequipCursedItem), ChatType.Hint);
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanNowUnequipCursedItem), ChatType.Hint);
                            UnlockCurse = true;
                            break;
                        case 3: //Buff
                            {
                                int time = item.Info.Durability;

                                if (item.GetTotal(Stat.MaxDC) > 0 || item.GetTotal(Stat.MinDC) > 0)
                                    AddBuff(BuffType.Impact, this, time * Settings.Minute, new Stats { [Stat.MaxDC] = item.GetTotal(Stat.MaxDC), [Stat.MinDC] = item.GetTotal(Stat.MinDC) });

                                if (item.GetTotal(Stat.MaxMC) > 0 || item.GetTotal(Stat.MinMC) > 0)
                                    AddBuff(BuffType.Magic, this, time * Settings.Minute, new Stats { [Stat.MaxMC] = item.GetTotal(Stat.MaxMC), [Stat.MinMC] = item.GetTotal(Stat.MinMC) });

                                if (item.GetTotal(Stat.MaxSC) > 0 || item.GetTotal(Stat.MinSC) > 0)
                                    AddBuff(BuffType.Taoist, this, time * Settings.Minute, new Stats { [Stat.MaxSC] = item.GetTotal(Stat.MaxSC), [Stat.MinSC] = item.GetTotal(Stat.MinSC) });

                                if (item.GetTotal(Stat.AttackSpeed) > 0)
                                    AddBuff(BuffType.Storm, this, time * Settings.Minute, new Stats { [Stat.AttackSpeed] = item.GetTotal(Stat.AttackSpeed) });

                                if (item.GetTotal(Stat.HP) > 0)
                                    AddBuff(BuffType.HealthAid, this, time * Settings.Minute, new Stats { [Stat.HP] = item.GetTotal(Stat.HP) });

                                if (item.GetTotal(Stat.MP) > 0)
                                    AddBuff(BuffType.ManaAid, this, time * Settings.Minute, new Stats { [Stat.MP] = item.GetTotal(Stat.MP) });

                                if (item.GetTotal(Stat.MaxAC) > 0 || item.GetTotal(Stat.MinAC) > 0)
                                    AddBuff(BuffType.Defence, this, time * Settings.Minute, new Stats { [Stat.MaxAC] = item.GetTotal(Stat.MaxAC), [Stat.MinAC] = item.GetTotal(Stat.MinAC) });

                                if (item.GetTotal(Stat.MaxMAC) > 0 || item.GetTotal(Stat.MinMAC) > 0)
                                    AddBuff(BuffType.MagicDefence, this, time * Settings.Minute, new Stats { [Stat.MaxMAC] = item.GetTotal(Stat.MaxMAC), [Stat.MinMAC] = item.GetTotal(Stat.MinMAC) });

                                if (item.GetTotal(Stat.BagWeight) > 0)
                                    AddBuff(BuffType.BagWeight, this, time * Settings.Minute, new Stats { [Stat.BagWeight] = item.GetTotal(Stat.BagWeight) });
                            }
                            break;
                        case 4: //Exp
                            {
                                int time = item.Info.Durability;
                                AddBuff(BuffType.Exp, this, Settings.Minute * time, new Stats { [Stat.ExpRatePercent] = item.GetTotal(Stat.Luck) });
                            }
                            break;
                        case 5: //Drop
                            {
                                int time = item.Info.Durability;
                                AddBuff(BuffType.Drop, this, Settings.Minute * time, new Stats { [Stat.ItemDropRatePercent] = item.GetTotal(Stat.Luck) });
                            }
                            break;
                    }
                    break;
                case ItemType.Scroll:
                    UserItem temp;
                    switch (item.Info.Shape)
                    {
                        case 0: //DE
                            if (!TeleportEscape(20))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            break;
                        case 1: //TT
                            if (!Teleport(Context.GetMap(BindMapIndex), BindLocation))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            break;
                        case 2: //RT
                            if (!TeleportRandom(200, item.Info.Durability))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            break;
                        case 3: //BenedictionOil
                            if (!TryLuckWeapon())
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            break;
                        case 4: //RepairOil
                            temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                            if (temp == null || temp.MaxDura == temp.CurrentDura)
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            if (temp.Info.Bind.HasFlag(BindMode.DontRepair))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - Math.Min(5000, temp.MaxDura - temp.CurrentDura) / 30);

                            temp.CurrentDura = (ushort)Math.Min(temp.MaxDura, temp.CurrentDura + 5000);
                            temp.DuraChanged = false;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponPartiallyRepaired), ChatType.Hint);
                            EmitEffects(ItemEffect.DurabilityRestored(this, temp));
                            break;
                        case 5: //WarGodOil
                            temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                            if (temp == null || temp.MaxDura == temp.CurrentDura)
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            if (temp.Info.Bind.HasFlag(BindMode.DontRepair) || (temp.Info.Bind.HasFlag(BindMode.NoSRepair)))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            temp.CurrentDura = temp.MaxDura;
                            temp.DuraChanged = false;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponCompletelyRepaired), ChatType.Hint);
                            EmitEffects(ItemEffect.DurabilityRestored(this, temp));
                            break;
                        case 6: //ResurrectionScroll
                            if (CurrentMap.Info.NoReincarnation)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseOnMap), ChatType.System);
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            if (Dead)
                            {
                                MP = Stats[Stat.MP];
                                Revive(MaxHealth, true);
                            }
                            break;
                        case 7: //CreditScroll
                            if (item.Info.Price > 0)
                            {
                                GainCredit(item.Info.Price);
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreditsAddedToAccount), item.Info.Price), ChatType.Hint);
                            }
                            break;
                        case 8: //MapShoutScroll
                            HasMapShout = true;
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FreeMapShout), ChatType.Hint);
                            break;
                        case 9://ServerShoutScroll
                            HasServerShout = true;
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FreeServerShout), ChatType.Hint);
                            break;
                        case 10://GuildSkillScroll
                            MyGuild.NewBuff(item.Info.Effect, false);
                            break;
                        case 11://HomeTeleport
                            if (MyGuild != null && MyGuild.Conquest != null && !MyGuild.Conquest.WarIsOn && MyGuild.Conquest.PalaceMap != null && !TeleportRandom(200, 0, MyGuild.Conquest.PalaceMap))
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            break;
                        case 12://LotteryTicket                                                                                    
                            if (Context.Random.Next(item.Info.Effect * 32) == 1) // 1st prize : 1,000,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FirstPrizeGoldReward), ChatType.Hint);
                                GainGold(1000000);
                            }
                            else if (Context.Random.Next(item.Info.Effect * 16) == 1)  // 2nd prize : 200,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonSecondPrizeGold), ChatType.Hint);
                                GainGold(200000);
                            }
                            else if (Context.Random.Next(item.Info.Effect * 8) == 1)  // 3rd prize : 100,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonThirdPrizeGold), ChatType.Hint);
                                GainGold(100000);
                            }
                            else if (Context.Random.Next(item.Info.Effect * 4) == 1) // 4th prize : 10,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonFourthPrizeGold), ChatType.Hint);
                                GainGold(10000);
                            }
                            else if (Context.Random.Next(item.Info.Effect * 2) == 1)  // 5th prize : 1,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonFifthPrizeGold), ChatType.Hint);
                                GainGold(1000);
                            }
                            else if (Context.Random.Next(item.Info.Effect) == 1)  // 6th prize 500
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonSixthPrizeGold), ChatType.Hint);
                                GainGold(500);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonNothing), ChatType.Hint);
                            }
                            break;
                        case 13://Hero unlock autopot
                            if (!HeroSpawned || Hero.AutoPot)
                            {
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            Hero.AutoPot = true;
EmitView(new UnlockHeroAutoPotView());
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroAutoPotUnlocked), ChatType.Hint);
                            break;
                        case 14: //Increase maximum hero count
                            if (Info.MaximumHeroCount >= Settings.MaximumHeroCount)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumHeroCountReached), ChatType.Hint);
                                return OperationResult.Fail(ItemActionReason.CannotUseItem);
                            }
                            Info.MaximumHeroCount++;
                            Array.Resize(ref Info.Heroes, Info.MaximumHeroCount);
                            break;
                        case 15: //Increase Hero Inventory
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustBeUsedOnHero), ChatType.Hint);
                            return OperationResult.Fail(ItemActionReason.CannotUseItem);
                    }
                    break;
                case ItemType.Book:
                    UserMagic magic = new UserMagic((Spell)item.Info.Shape);

                    if (magic.Info == null)
                    {
                        return OperationResult.Fail(ItemActionReason.CannotUseItem);
                    }

                    Info.Magics.Add(magic);
                    SendMagicInfo(magic);
                    RefreshStats();
                    break;
                case ItemType.Script:
                    CallDefaultNPC(DefaultNPCType.UseItem, item.Info.Shape);
                    break;
                case ItemType.Food:
                    temp = Info.Equipment[(int)EquipmentSlot.Mount];
                    if (temp == null || temp.MaxDura == temp.CurrentDura)
                    {
                        return OperationResult.Fail(ItemActionReason.CannotUseItem);
                    }

                    switch (item.Info.Shape)
                    {
                        case 0:
                            temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - Math.Min(1000, temp.MaxDura - (temp.CurrentDura / 30)));
                            break;
                        case 1:
                            break;
                    }

                    temp.CurrentDura = (ushort)Math.Min(temp.MaxDura, temp.CurrentDura + item.CurrentDura);
                    temp.DuraChanged = false;

                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MountFed), ChatType.Hint);
                    EmitEffects(ItemEffect.DurabilityRestored(this, temp));

                    RefreshStats();
                    break;
                case ItemType.Pets:
                    if (item.Info.Shape >= 20)
                    {
                        switch (item.Info.Shape)
                        {
                            case 20://Mirror
                                {
                                    EmitView(new IntelligentCreatureRenameView());
                                }
                                break;
                            case 21://BlackStone
                                {
                                    if (item.Count > 1) item.Count--;
                                    else Info.Inventory[index] = null;
                                    RefreshBagWeight();
                                    BlackstoneRewardItem();
                                    return OperationResult.Ok();
                                }
                            case 22://Nuts
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            pet.MaintainfoodTime = item.Info.Effect * Settings.Hour / 1000;
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 23://FairyMoss, FreshwaterClam, Mackerel, Cherry
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            if (pet.Fullness < 10000)
                                            {
                                                pet.IncreaseFullness(item.Info.Effect * 100);
                                            }
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 24://WonderPill
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            if (pet.Fullness == 0)
                                            {
                                                pet.IncreaseFullness(100);
                                            }
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 25://Strongbox
                                {
                                    byte boxtype = item.Info.Effect;
                                    if (item.Count > 1) item.Count--;
                                    else Info.Inventory[index] = null;
                                    RefreshBagWeight();
                                    StrongboxRewardItem(boxtype);
                                    return OperationResult.Ok();
                                }
                            case 26://Wonderdrug
                                {
                                    if (HasBuff(BuffType.WonderDrug, out _))
                                    {
                                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonderDrugActive), ChatType.System);
                                        return OperationResult.Fail(ItemActionReason.CannotUseItem);
                                    }

                                    var time = item.Info.Durability;

                                    AddBuff(BuffType.WonderDrug, this, time * Settings.Minute, new Stats(item.AddedStats));
                                }
                                break;
                            case 27://FortuneCookies
                                break;
                            case 28://Knapsack
                                {
                                    var time = item.Info.Durability;

                                    AddBuff(BuffType.Knapsack, this, time * Settings.Minute, new Stats { [Stat.BagWeight] = item.GetTotal(Stat.Luck) });
                                }
                                break;
                        }
                    }
                    else
                    {
                        int slotIndex = Info.IntelligentCreatures.Count;
                        UserIntelligentCreature petInfo = new UserIntelligentCreature((IntelligentCreatureType)item.Info.Shape, slotIndex, item.Info.Effect);
                        if (Info.CheckHasIntelligentCreature((IntelligentCreatureType)item.Info.Shape))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyHaveCreature), ChatType.Hint);
                            petInfo = null;
                        }

                        if (petInfo == null || slotIndex >= 10)
                        {
                            return OperationResult.Fail(ItemActionReason.CannotUseItem);
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ObtainedNewCreature), petInfo.CustomName), ChatType.Hint);

                        Info.IntelligentCreatures.Add(petInfo);
                        Enqueue(petInfo.GetInfo());
                    }
                    break;
                case ItemType.Transform: //Transforms
                    {
                        AddBuff(BuffType.Transform, this, (Settings.Second * item.Info.Durability), new Stats(), values: item.Info.Shape);
                    }
                    break;
                case ItemType.Deco:

                    DecoObject decoOb = new DecoObject
                    {
                        Image = item.Info.Shape,
                        CurrentMap = CurrentMap,
                        CurrentLocation = CurrentLocation,
                    };

                    CurrentMap.AddObject(decoOb);
                    decoOb.Spawned();

                    Enqueue(decoOb.GetInfo());

                    break;
                case ItemType.MonsterSpawn:

                    var monsterID = item.Info.Stats[Stat.HP];
                    var spawnAsPet = item.Info.Shape == 1;
                    var conquestOnly = item.Info.Shape == 2;

                    var monsterInfo = Context.GetMonsterInfo(monsterID);
                    if (monsterInfo == null) break;

                    MonsterObject monster = MonsterObject.GetMonster(monsterInfo);
                    if (monster == null) break;

                    if (spawnAsPet)
                    {
                        if (Pets.Count(t => !t.Dead && t.Race != ObjectType.Creature) >= Globals.MaxPets)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumPetsReached), ChatType.Hint);
                            return OperationResult.Fail(ItemActionReason.CannotUseItem);
                        }

                        monster.Master = this;
                        monster.PetLevel = 0;
                        monster.MaxPetLevel = 7;

                        Pets.Add(monster);
                    }

                    if (conquestOnly)
                    {
                        var con = CurrentMap.GetConquest(CurrentLocation);
                        if (con == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpawnOnlyDuringConquest), monsterInfo.GameName), ChatType.Hint);
                            return OperationResult.Fail(ItemActionReason.CannotUseItem);
                        }
                    }

                    monster.Direction = Direction;
                    monster.ActionTime = Context.Time + 5000;

                    if (!monster.Spawn(CurrentMap, Front))
                        monster.Spawn(CurrentMap, CurrentLocation);
                    break;
                case ItemType.SiegeAmmo:
                    //TODO;
                    break;
                case ItemType.SealedHero:
                    HeroInfo heroInfo = Context.GetHeroInfo(item.AddedStats[Stat.Hero]);
                    if (heroInfo == null || !AddHero(heroInfo))
                    {
                        return OperationResult.Fail(ItemActionReason.CannotUseItem);
                    }
                    break;
                default:
                    // Nothing was sent for an item type this switch does not know, and the item was
                    // left alone. Silent, to keep that.
                    return OperationResult.SilentFail(ItemActionReason.CannotUseItem);
            }

            if (item.Count > 1) item.Count--;
            else Info.Inventory[index] = null;
            RefreshBagWeight();

            Report.ItemChanged(item, 1, 1);

            return OperationResult.Ok();
        }
        public void HeroUseItem(ulong id)
        {
            if (!HasHero || !HeroSpawned)
                return;
            Hero.UseItem(id);
        }
        // The one place that answers "may this grid be read or written right now", used by every
        // item operation. Storage access used to be checked twice in MergeItem and again in SplitItem.
        private OperationResult ResolveStorageAccess()
        {
            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
            {
                return OperationResult.Fail(ItemActionReason.StorageNotOpen);
            }

            NPCObject ob = null;
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                ob = CurrentMap.NPCs[i];
                break;
            }

            if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
            {
                return OperationResult.Fail(ItemActionReason.StorageOutOfRange);
            }

            if (!CanAccessStorage())
            {
                return OperationResult.Fail(ItemActionReason.StorageNoAccess);
            }

            return OperationResult.Ok();
        }

        private OperationResult ResolveItemGrid(MirGridType grid, out UserItem[] array)
        {
            array = null;

            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    return OperationResult.Ok();
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;
                    array = Account.Storage;
                    return OperationResult.Ok();
                case MirGridType.Equipment:
                    array = Info.Equipment;
                    return OperationResult.Ok();
                case MirGridType.Fishing:
                    if (Info.Equipment[(int)EquipmentSlot.Weapon] == null || !Info.Equipment[(int)EquipmentSlot.Weapon].Info.IsFishingRod)
                    {
                        return OperationResult.Fail(ItemActionReason.FishingRodRequired);
                    }
                    array = Info.Equipment[(int)EquipmentSlot.Weapon].Slots;
                    return OperationResult.Ok();
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    array = CurrentHero.Inventory;
                    return OperationResult.Ok();
                case MirGridType.HeroEquipment:
                    if (!HasHero || !HeroSpawned) return OperationResult.Fail(ItemActionReason.HeroRequired);
                    array = CurrentHero.Equipment;
                    return OperationResult.Ok();
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }
        }

        public OperationResult SplitItem(MirGridType grid, ulong id, ushort count)
        {
            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    var access = ResolveStorageAccess();
                    if (!access.Success) return access;
                    array = Account.Storage;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            UserItem temp = null;

            var index = -1;
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != id) continue;
                index = i;
                temp = array[i];
                break;
            }

            var reason = ItemSplitRules.Check(temp, count, FreeSpace(array));
            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            if (grid == MirGridType.Storage)
            {
                var nindex = -1;
                for (int i = 0; i < array.Length; i++)
                {
                    if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                    nindex = i;
                    break;
                }

                if (!Account.IsValidStorageIndex(index) || !Account.IsValidStorageIndex(nindex))
                {
                    return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);
                }
            }

            temp.Count -= count;

            var originalItem = temp;

            temp = originalItem.Clone();
            temp.UniqueID = Context.CreateFreshItem(temp.Info).UniqueID;
            temp.Count = count;

            Report.ItemSplit(originalItem, temp, grid);

            var result = OperationResult.Ok(ItemEffect.Split(temp, grid));

            if (grid == MirGridType.Inventory && (temp.Info.Type == ItemType.Potion || temp.Info.Type == ItemType.Scroll || temp.Info.Type == ItemType.Amulet || (temp.Info.Type == ItemType.Script && temp.Info.Effect == 1)))
            {
                if (temp.Info.Type == ItemType.Potion || temp.Info.Type == ItemType.Scroll || (temp.Info.Type == ItemType.Script && temp.Info.Effect == 1))
                {
                    for (int i = PotionBeltMinimum; i < PotionBeltMaximum; i++)
                    {
                        if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                        array[i] = temp;
                        RefreshBagWeight();
                        return result;
                    }
                }
                else if (temp.Info.Type == ItemType.Amulet)
                {
                    for (int i = AmuletBeltMinimum; i < AmuletBeltMaximum; i++)
                    {
                        if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                        array[i] = temp;
                        RefreshBagWeight();
                        return result;
                    }
                }
            }

            for (int i = BeltSize; i < array.Length; i++)
            {
                if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                array[i] = temp;
                RefreshBagWeight();
                return result;
            }

            for (int i = 0; i < BeltSize; i++)
            {
                if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                array[i] = temp;
                RefreshBagWeight();
                return result;
            }

            return result;
        }
        public OperationResult MergeItem(MirGridType gridFrom, MirGridType gridTo, ulong fromID, ulong toID)
        {
            if (fromID == toID) return OperationResult.Fail(ItemActionReason.SameItem);

            var fromResolved = ResolveItemGrid(gridFrom, out var arrayFrom);
            if (!fromResolved.Success) return fromResolved;

            var toResolved = ResolveItemGrid(gridTo, out var arrayTo);
            if (!toResolved.Success) return toResolved;

            UserItem tempFrom = null;
            int index = -1;

            for (int i = 0; i < arrayFrom.Length; i++)
            {
                if (arrayFrom[i] == null || arrayFrom[i].UniqueID != fromID) continue;
                index = i;
                tempFrom = arrayFrom[i];
                break;
            }

            if (tempFrom == null || index == -1) return OperationResult.Fail(ItemActionReason.ItemNotFound);
            if (tempFrom.Info.StackSize == 1) return OperationResult.Fail(ItemActionReason.ItemNotStackable);

            if (gridFrom == MirGridType.Storage && !Account.IsValidStorageIndex(index))
            {
                return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);
            }

            UserItem tempTo = null;
            int toIndex = -1;

            for (int i = 0; i < arrayTo.Length; i++)
            {
                if (arrayTo[i] == null || arrayTo[i].UniqueID != toID) continue;
                toIndex = i;
                tempTo = arrayTo[i];
                break;
            }

            if (tempTo == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (gridTo == MirGridType.Storage && !Account.IsValidStorageIndex(toIndex))
            {
                return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);
            }

            var reason = ItemMergeRules.Check(tempFrom, tempTo, gridFrom, gridTo);
            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            if (tempFrom.Count <= tempTo.Info.StackSize - tempTo.Count)
            {
                tempTo.Count += tempFrom.Count;
                arrayFrom[index] = null;
            }
            else
            {
                tempFrom.Count -= (ushort)(tempTo.Info.StackSize - tempTo.Count);
                tempTo.Count = tempTo.Info.StackSize;
            }

            Report.ItemMerged(tempFrom, tempTo, index, toIndex, gridFrom, gridTo);

            TradeUnlock();

            RefreshStats();

            return OperationResult.Ok();
        }
        public OperationResult CombineItem(MirGridType grid, ulong fromID, ulong toID)
        {
            UserItem[] array = null;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        return OperationResult.Fail(ItemActionReason.HeroRequired);
                    }
                    array = CurrentHero.Inventory;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            if (array == null)
            {
                return OperationResult.Fail(ItemActionReason.InvalidGrid);
            }

            UserItem tempFrom = null;
            UserItem tempTo = null;
            int indexFrom = -1;
            int indexTo = -1;

            if (Dead)
            {
                return OperationResult.Fail(ItemActionReason.PlayerDead);
            }

            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != fromID) continue;
                indexFrom = i;
                tempFrom = array[i];
                break;
            }

            if (tempFrom == null || indexFrom == -1)
            {
                return OperationResult.Fail(ItemActionReason.ItemNotFound);
            }

            if (tempFrom.Count < 1)
            {
                return OperationResult.Fail(ItemActionReason.InvalidCount);
            }

            if (tempFrom.RentalInformation != null && tempFrom.RentalInformation.BindingFlags != BindMode.None)
            {
                return OperationResult.Fail(ItemActionReason.RentalRestricted);
            }

            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != toID) continue;
                indexTo = i;
                tempTo = array[i];
                break;
            }

            if (tempTo == null || indexTo == -1)
            {
                return OperationResult.Fail(ItemActionReason.ItemNotFound);
            }

            if ((byte)tempTo.Info.Type < 1 || (byte)tempTo.Info.Type > 11)
            {
                return OperationResult.Fail(ItemActionReason.TargetNotUpgradable);
            }

            bool canRepair = false, canUpgrade = false, canSlotUpgrade = false, canSeal = false;

            if (tempFrom.Info.Type != ItemType.Gem)
            {
                return OperationResult.Fail(ItemActionReason.NotAGem);
            }

            var effects = new List<ItemEffect>();

            switch (tempFrom.Info.Shape)
            {
                case 1: //BoneHammer
                case 2: //SewingSupplies
                case 5: //SpecialHammer
                case 6: //SpecialSewingSupplies

                    if (tempTo.Info.Bind.HasFlag(BindMode.DontRepair))
                    {
                        return OperationResult.Fail(ItemActionReason.BindRestricted);
                    }

                    switch (tempTo.Info.Type)
                    {
                        case ItemType.Weapon:
                        case ItemType.Necklace:
                        case ItemType.Ring:
                        case ItemType.Bracelet:
                            if (tempFrom.Info.Shape == 1 || tempFrom.Info.Shape == 5)
                                canRepair = true;
                            break;
                        case ItemType.Armour:
                        case ItemType.Helmet:
                        case ItemType.Boots:
                        case ItemType.Belt:
                            if (tempFrom.Info.Shape == 2 || tempFrom.Info.Shape == 6)
                                canRepair = true;
                            break;
                        default:
                            canRepair = false;
                            break;
                    }

                    if (canRepair != true)
                    {
                        return OperationResult.Fail(ItemActionReason.CannotRepair);
                    }

                    if (tempTo.CurrentDura == tempTo.MaxDura)
                    {
                        return OperationResult.Fail(ItemActionReason.DurabilityFull,
                            ItemEffect.Hint(ServerTextKeys.ItemNoRepairNeeded));
                    }
                    break;
                case 7: //slots
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.BindRestricted);
                    }
                    if (tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        return OperationResult.Fail(ItemActionReason.TargetNotUpgradable);
                    }
                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.RentalRestricted);
                    }
                    if (!ValidGemForItem(tempFrom, (byte)tempTo.Info.Type))
                    {
                        return OperationResult.Fail(ItemActionReason.InvalidGemForItem,
                            ItemEffect.Hint(ServerTextKeys.InvalidCombination));
                    }
                    if (tempTo.Info.RandomStats == null)
                    {
                        return OperationResult.Fail(ItemActionReason.SlotsFull,
                            ItemEffect.Hint(ServerTextKeys.ItemMaxSockets));
                    }
                    if (tempTo.Info.RandomStats.SlotMaxStat <= tempTo.Slots.Length)
                    {
                        return OperationResult.Fail(ItemActionReason.SlotsFull,
                            ItemEffect.Hint(ServerTextKeys.ItemMaxSockets));
                    }

                    canSlotUpgrade = true;
                    break;
                case 8: //Seal
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.BindRestricted);
                    }
                    if (tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        return OperationResult.Fail(ItemActionReason.TargetNotUpgradable);
                    }
                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.RentalRestricted);
                    }
                    if (tempTo.SealedInfo != null && tempTo.SealedInfo.ExpiryDate > Context.Now)
                    {
                        return OperationResult.Fail(ItemActionReason.AlreadySealed,
                            ItemEffect.Hint(ServerTextKeys.ItemAlreadySealed));
                    }
                    if (tempTo.SealedInfo != null && tempTo.SealedInfo.NextSealDate > Context.Now)
                    {
                        double remainingSeconds = (tempTo.SealedInfo.NextSealDate - Context.Now).TotalSeconds;

                        return OperationResult.Fail(ItemActionReason.ResealTooSoon,
                            ItemEffect.Hint(ServerTextKeys.ItemCannotBeResealedFor, Functions.PrintTimeSpanFromSeconds(remainingSeconds, false)));
                    }

                    canSeal = true;
                    break;
                case 3: //gems
                case 4: //orbs
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.BindRestricted);
                    }

                    if (tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        return OperationResult.Fail(ItemActionReason.TargetNotUpgradable);
                    }

                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        return OperationResult.Fail(ItemActionReason.RentalRestricted);
                    }

                    if ((tempTo.GemCount >= tempFrom.Info.Stats[Stat.CriticalDamage]) || (GetCurrentStatCount(tempFrom, tempTo) >= tempFrom.Info.Stats[Stat.HPDrainRatePercent]))
                    {
                        return OperationResult.Fail(ItemActionReason.MaxAddedStats,
                            ItemEffect.Hint(ServerTextKeys.ItemMaxAddedStats));
                    }

                    int successchance = tempFrom.Info.Stats[Stat.Reflect];

                    // Gem is only affected by the stat applied.
                    // Drop rate per gem won't work if gems add more than 1 stat, i.e. DC + 2 per gem.
                    if (Settings.GemStatIndependent)
                    {
                        Stat GemType = GetGemType(tempFrom);

                        switch (GemType)
                        {
                            case Stat.MaxAC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxAC];
                                break;

                            case Stat.MaxMAC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxMAC];
                                break;

                            case Stat.MaxDC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxDC];
                                break;

                            case Stat.MaxMC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxMC];
                                break;

                            case Stat.MaxSC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxSC];
                                break;

                            case Stat.AttackSpeed:
                                successchance *= (int)tempTo.AddedStats[Stat.AttackSpeed];
                                break;

                            case Stat.Accuracy:
                                successchance *= (int)tempTo.AddedStats[Stat.Accuracy];
                                break;

                            case Stat.Agility:
                                successchance *= (int)tempTo.AddedStats[Stat.Agility];
                                break;

                            case Stat.Freezing:
                                successchance *= (int)tempTo.AddedStats[Stat.Freezing];
                                break;

                            case Stat.PoisonAttack:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonAttack];
                                break;

                            case Stat.MagicResist:
                                successchance *= (int)tempTo.AddedStats[Stat.MagicResist];
                                break;

                            case Stat.PoisonResist:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonResist];
                                break;

                            // These attributes may not work as more than 1 stat is
                            // added per gem, i.e + 40 HP.

                            case Stat.HP:
                                successchance *= (int)tempTo.AddedStats[Stat.HP];
                                break;

                            case Stat.MP:
                                successchance *= (int)tempTo.AddedStats[Stat.MP];
                                break;

                            case Stat.HealthRecovery:
                                successchance *= (int)tempTo.AddedStats[Stat.HealthRecovery];
                                break;

                            // I don't know if this conflicts with benes.
                            case Stat.Luck:
                                successchance *= (int)tempTo.AddedStats[Stat.Luck];
                                break;

                            case Stat.Strong:
                                successchance *= (int)tempTo.AddedStats[Stat.Strong];
                                break;

                            case Stat.PoisonRecovery:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonRecovery];
                                break;


                            /*
                                 Currently not supported.
                                 Missing item definitions.

                                 case StatType.HP_Precent:
                                 case StatType.MP_Precent:
                                 case StatType.MP_Regen:
                                 case StatType.Holy:
                                 case StatType.Durability:


                            */
                            default:
                                successchance *= (int)tempTo.GemCount;
                                break;

                        }
                    }
                    // Gem is affected by the total added stats on the item.
                    else
                    {
                        successchance *= (int)tempTo.GemCount;
                    }

                    successchance = successchance >= tempFrom.Info.Stats[Stat.CriticalRate] ? 0 : (tempFrom.Info.Stats[Stat.CriticalRate] - successchance) + Stats[Stat.GemRatePercent];

                    //check if combine will succeed
                    bool succeeded = Context.Random.Next(100) < successchance;
                    canUpgrade = true;

                    byte itemType = (byte)tempTo.Info.Type;

                    if (!ValidGemForItem(tempFrom, itemType))
                    {
                        return OperationResult.Fail(ItemActionReason.InvalidGemForItem,
                            ItemEffect.Hint(ServerTextKeys.InvalidCombination));
                    }

                    if (tempFrom.GetTotal(Stat.MaxDC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxDC] += tempFrom.GetTotal(Stat.MaxDC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxMC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxMC] += tempFrom.GetTotal(Stat.MaxMC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxSC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxSC] += tempFrom.GetTotal(Stat.MaxSC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxAC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxAC] += tempFrom.GetTotal(Stat.MaxAC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxMAC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxMAC] += tempFrom.GetTotal(Stat.MaxMAC);
                    }

                    else if ((tempFrom.Info.Durability) > 0)
                    {
                        if (succeeded) tempTo.MaxDura = (ushort)Math.Min(ushort.MaxValue, tempTo.MaxDura + tempFrom.MaxDura);
                    }

                    else if (tempFrom.GetTotal(Stat.AttackSpeed) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.AttackSpeed] += tempFrom.GetTotal(Stat.AttackSpeed);
                    }

                    else if (tempFrom.GetTotal(Stat.Agility) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Agility] += tempFrom.GetTotal(Stat.Agility);
                    }

                    else if (tempFrom.GetTotal(Stat.Accuracy) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Accuracy] += tempFrom.GetTotal(Stat.Accuracy);
                    }

                    else if (tempFrom.GetTotal(Stat.PoisonAttack) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.PoisonAttack] += tempFrom.GetTotal(Stat.PoisonAttack);
                    }

                    else if (tempFrom.GetTotal(Stat.Freezing) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Freezing] += tempFrom.GetTotal(Stat.Freezing);
                    }

                    else if (tempFrom.GetTotal(Stat.MagicResist) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MagicResist] += tempFrom.GetTotal(Stat.MagicResist);
                    }

                    else if (tempFrom.GetTotal(Stat.PoisonResist) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.PoisonResist] += tempFrom.GetTotal(Stat.PoisonResist);
                    }
                    else if (tempFrom.GetTotal(Stat.Luck) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Luck] += tempFrom.GetTotal(Stat.Luck);
                    }
                    else
                    {
                        return OperationResult.Fail(ItemActionReason.NotCompatible,
                            ItemEffect.Hint(ServerTextKeys.CannotCombineItems));
                    }

                    if (!succeeded)
                    {
                        if ((tempFrom.Info.Shape == 3) && (Context.Random.Next(15) < 3))
                        {
                            //item destroyed
                            effects.Add(ItemEffect.Destroyed());
                            Report.ItemChanged(array[indexTo], 1, 1, "CombineItem (Item Destroyed)");

                            array[indexTo] = null;
                        }
                        else
                        {
                            //upgrade has no effect
                            effects.Add(ItemEffect.Hint(ServerTextKeys.UpgradeNoEffect));
                        }

                        canUpgrade = false;
                    }
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.NotCompatible);
            }


            switch (grid)
            {
                case MirGridType.Inventory:
                    RefreshBagWeight();
                    break;
                case MirGridType.HeroInventory:
                    Hero.RefreshBagWeight();
                    break;
            }

            if (canRepair && array[indexTo] != null)
            {
                switch (tempTo.Info.Shape)
                {
                    case 1:
                    case 2:
                        {
                            tempTo.MaxDura = (ushort)Math.Max(0, Math.Min(tempTo.MaxDura, tempTo.MaxDura - 100 * Context.Random.Next(10)));
                        }
                        break;
                    default:
                        break;
                }
                tempTo.CurrentDura = tempTo.MaxDura;
                tempTo.DuraChanged = false;

                effects.Add(ItemEffect.Repaired(tempTo));
            }

            if (canUpgrade && array[indexTo] != null)
            {
                tempTo.GemCount++;
                effects.Add(ItemEffect.Upgraded(tempTo));
            }

            if (canSlotUpgrade && array[indexTo] != null)
            {
                tempTo.SetSlotSize(tempTo.Slots.Length + 1);
                effects.Add(ItemEffect.SlotIncreased(tempTo));
            }

            if (canSeal && array[indexTo] != null)
            {
                var minutes = tempFrom.CurrentDura;
                tempTo.SealedInfo = new SealedInfo
                {
                    ExpiryDate = Context.Now.AddMinutes(minutes),
                    NextSealDate = Context.Now.AddMinutes(minutes).AddMinutes(Settings.ItemSealDelay)
                };

                effects.Add(ItemEffect.Sealed(tempTo, (ushort)minutes));
            }

            if (tempFrom.Count > 1) tempFrom.Count--;
            else array[indexFrom] = null;

            Report.ItemCombined(tempFrom, tempTo, indexFrom, indexTo, grid);

            //item merged ok
            TradeUnlock();

            return OperationResult.Ok(effects.ToArray());
        }
        private bool ValidGemForItem(UserItem Gem, byte itemtype)
        {
            switch (itemtype)
            {
                case 1: //weapon
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Paralize))
                        return true;
                    break;
                case 2: //Armour
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Teleport))
                        return true;
                    break;
                case 4: //Helmet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.ClearRing))
                        return true;
                    break;
                case 5: //necklace
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Protection))
                        return true;
                    break;
                case 6: //bracelet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Revival))
                        return true;
                    break;
                case 7: //ring
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Muscle))
                        return true;
                    break;
                case 8: //amulet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Flame))
                        return true;
                    break;
                case 9://belt
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Healing))
                        return true;
                    break;
                case 10: //boots
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Probe))
                        return true;
                    break;
                case 11: //stone
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Skill))
                        return true;
                    break;
                case 12:///torch
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.NoDuraLoss))
                        return true;
                    break;
            }
            return false;
        }
        //Gems granting multiple stat types are not compatiable with this method.
        private Stat GetGemType(UserItem gem)
        {
            if (gem.GetTotal(Stat.MaxDC) > 0)
                return Stat.MaxDC;

            else if (gem.GetTotal(Stat.MaxMC) > 0)
                return Stat.MaxMC;

            else if (gem.GetTotal(Stat.MaxSC) > 0)
                return Stat.MaxSC;

            else if (gem.GetTotal(Stat.MaxAC) > 0)
                return Stat.MaxAC;

            else if (gem.GetTotal(Stat.MaxMAC) > 0)
                return Stat.MaxMAC;

            else if (gem.GetTotal(Stat.AttackSpeed) > 0)
                return Stat.AttackSpeed;

            else if (gem.GetTotal(Stat.Agility) > 0)
                return Stat.Agility;

            else if (gem.GetTotal(Stat.Accuracy) > 0)
                return Stat.Accuracy;

            else if (gem.GetTotal(Stat.PoisonAttack) > 0)
                return Stat.PoisonAttack;

            else if (gem.GetTotal(Stat.Freezing) > 0)
                return Stat.Freezing;

            else if (gem.GetTotal(Stat.MagicResist) > 0)
                return Stat.MagicResist;

            else if (gem.GetTotal(Stat.PoisonResist) > 0)
                return Stat.PoisonResist;

            else if (gem.GetTotal(Stat.Luck) > 0)
                return Stat.Luck;

            else if (gem.GetTotal(Stat.PoisonRecovery) > 0)
                return Stat.PoisonRecovery;

            else if (gem.GetTotal(Stat.HP) > 0)
                return Stat.HP;

            else if (gem.GetTotal(Stat.MP) > 0)
                return Stat.MP;

            else if (gem.GetTotal(Stat.HealthRecovery) > 0)
                return Stat.HealthRecovery;

            // These may be incomplete. Item definitions may be missing?

            else if (gem.GetTotal(Stat.HPRatePercent) > 0)
                return Stat.HPRatePercent;

            else if (gem.GetTotal(Stat.MPRatePercent) > 0)
                return Stat.MPRatePercent;

            else if (gem.GetTotal(Stat.SpellRecovery) > 0)
                return Stat.SpellRecovery;

            else if (gem.GetTotal(Stat.Holy) > 0)
                return Stat.Holy;

            else if (gem.GetTotal(Stat.Strong) > 0)
                return Stat.Strong;

            else if (gem.GetTotal(Stat.HPDrainRatePercent) > 0)
                return Stat.HPDrainRatePercent;

            return Stat.Unknown;
        }

        public OperationResult DeleteItem(ulong id, ushort count)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.PlayerDead);

            UserItem item = null;
            int idx = -1;

            // Only delete from PLAYER inventory (no Hero inventory here)
            var array = Info.Inventory;

            // Find by UniqueID
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null) continue;
                if (array[i].UniqueID != id) continue;
                item = array[i];
                idx = i;
                break;
            }

            if (item == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (count == 0 || count > item.Count) count = item.Count;

            if (item.RentalInformation != null && item.RentalInformation.BindingFlags != BindMode.None)
                return OperationResult.Fail(ItemActionReason.RentalRestricted);

            // Adjust or remove
            if (count < item.Count)
                item.Count -= count;
            else
                array[idx] = null;

            Report?.ItemDeleted(item, count, "InventoryDelete");

            RefreshBagWeight();

            return OperationResult.Ok();
        }

        //Gems granting multiple stat types are not compatible with this method.        
        public OperationResult DropItem(ulong id, ushort count, bool isHeroItem)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.PlayerDead);

            if (CurrentMap.Info.NoThrowItem)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanNotDrop), ChatType.System);

                return OperationResult.Fail(ItemActionReason.DroppingNotAllowedOnMap);
            }

            UserItem temp = null;
            int index = -1;
            HeroObject currentHero = null;

            if (!isHeroItem)
            {
                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != id) continue;
                    index = i;
                    break;
                }
            }
            else
            {
                currentHero = Context.FindHero(Info.CurrentHeroIndex);

                if (currentHero == null) return OperationResult.Fail(ItemActionReason.HeroRequired);

                for (int i = 0; i < currentHero.Info.Inventory.Length; i++)
                {
                    temp = currentHero.Info.Inventory[i];
                    if (temp == null || temp.UniqueID != id) continue;
                    index = i;
                    break;
                }
            }

            var reason = ItemDropRules.CheckDrop(temp, count);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            if (temp.Count == count)
            {
                if (!temp.Info.Bind.HasFlag(BindMode.DestroyOnDrop) && !DropItem(temp))
                    return OperationResult.Fail(ItemActionReason.NoSpaceToDrop);

                if (isHeroItem) currentHero.Info.Inventory[index] = null;
                else Info.Inventory[index] = null;
            }
            else
            {
                UserItem temp2 = temp.Clone();
                temp2.UniqueID = Context.CreateFreshItem(temp.Info).UniqueID;
                temp2.Count = count;

                if (!temp.Info.Bind.HasFlag(BindMode.DestroyOnDrop) && !DropItem(temp2))
                    return OperationResult.Fail(ItemActionReason.NoSpaceToDrop);

                temp.Count -= count;
            }

            if (isHeroItem)
            {
                currentHero.RefreshBagWeight();
                currentHero.Report.ItemChangedHero(temp, count, 1);
            }
            else
            {
                RefreshBagWeight();
                Report.ItemChanged(temp, count, 1);
            }

            return OperationResult.Ok();
        }
        public void DropGold(uint gold)
        {
            if (Account.Gold < gold) return;

            ItemObject ob = new ItemObject(this, gold);

            if (!ob.Drop(5)) return;
            Account.Gold -= gold;
            EmitEffects(ItemEffect.GoldSpent(this, gold));
        }
        public void PickUp()
        {
            if (Dead)
            {
                //Send Fail
                return;
            }

            Cell cell = CurrentMap.GetCell(CurrentLocation);

            bool sendFail = false;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];

                if (ob.Race != ObjectType.Item) continue;

                if (ob.Owner != null && ob.Owner != this && !IsGroupMember(ob.Owner)) //Or Group member.
                {
                    sendFail = true;
                    continue;
                }
                ItemObject item = (ItemObject)ob;

                if (item.Item != null)
                {
                    if (!CanGainItem(item.Item)) continue;

                    if (item.Item.Info.ShowGroupPickup && IsGroupMember(this))
                        for (int j = 0; j < GroupMembers.Count; j++)
                            GroupMembers[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PickedUpItem), Name, item.Item.FriendlyName), ChatType.System);

                    GainItem(item.Item);

                    Report.ItemChanged(item.Item, item.Item.Count, 2);

                    CurrentMap.RemoveObject(ob);
                    ob.Despawn();

                    return;
                }

                if (!CanGainGold(item.Gold)) continue;

                GainGold(item.Gold);
                CurrentMap.RemoveObject(ob);
                ob.Despawn();
                return;
            }

            if (sendFail)
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotPickupNotOwner), ChatType.System);

        }
        public void RequestItemInfo(int itemIndex)
        {
            if (itemIndex <= 0 || Connection == null) return;

            var info = Context.GetItemInfo(itemIndex);
            if (info == null) return;

            Connection.CheckItemInfo(info);
        }

        public void RequestMonsterInfo(int monsterIndex)
        {
            if (monsterIndex <= 0 || Connection == null) return;

            var info = Context.GetMonsterInfo(monsterIndex);
            if (info == null) return;

            Connection.CheckMonsterInfo(info);
        }

        public void RequestNPCInfo(int npcIndex)
        {
            if (npcIndex <= 0 || Connection == null) return;

            var info = Context.GetNPCInfo(npcIndex);
            if (info == null) return;

            Connection.CheckNPCInfo(info);
        }

        public void RequestMapInfo(int mapIndex)
        {
            var info = Context.GetMapInfo(mapIndex);
            CheckMapInfo(info);
        }
        public void TeleportToNPC(uint objectID)
        {
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != objectID) continue;

                if (!ob.Info.CanTeleportTo) return;

                uint cost = (uint)Settings.TeleportToNPCCost;
                if (Account.Gold < cost) return;

                Point p = ob.Front;
                if (!CurrentMap.ValidPoint(p))
                {
                    for (int j = 0; j < 7; j++)
                    {
                        p = Functions.PointMove(CurrentLocation, Functions.ShiftDirection(ob.Direction, j), 1);
                        if (CurrentMap.ValidPoint(p)) break;
                    }
                }

                if (CurrentMap.ValidPoint(p))
                {
                    Account.Gold -= cost;
                    EmitEffects(ItemEffect.GoldSpent(this, cost));
                    Teleport(CurrentMap, p);
                }

                break;
            }
        }
        public void SearchMap(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length < 3) return;

            Map map = Context.GetWorldMap(text);
            if (map != null)
            {
                CheckMapInfo(map.Info);
                EmitView(new SearchMapResultView { MapIndex = map.Info.Index });
                return;
            }

            NPCObject npc = Context.GetWorldMapNPC(text);
            if (npc != null)
            {
                CheckMapInfo(npc.CurrentMap.Info);
                EmitView(new SearchMapResultView { MapIndex = npc.CurrentMap.Info.Index, NPCIndex = npc.ObjectID });
                return;
            }

            EmitView(new SearchMapResultView { MapIndex = -1 });
        }
        private bool IsGroupMember(MapObject player)
        {
            if (player.Race != ObjectType.Player) return false;
            return GroupMembers != null && GroupMembers.Contains(player);
        }
        public override bool CanGainGold(uint gold)
        {
            return (ulong)gold + Account.Gold <= uint.MaxValue;
        }
        public override void WinGold(uint gold)
        {
            if (GroupMembers == null)
            {
                GainGold(gold);
                return;
            }

            uint count = 0;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject player = GroupMembers[i];
                if (player.CurrentMap == CurrentMap && Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) && !player.Dead)
                    count++;
            }

            if (count == 0 || count > gold)
            {
                GainGold(gold);
                return;
            }
            gold = gold / count;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject player = GroupMembers[i];
                if (player.CurrentMap == CurrentMap && Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) && !player.Dead)
                    player.GainGold(gold);
            }
        }
        public void GainGold(uint gold)
        {
            if (gold == 0) return;

            if (((UInt64)Account.Gold + gold) > uint.MaxValue)
                gold = uint.MaxValue - Account.Gold;

            Account.Gold += gold;

            EmitEffects(ItemEffect.GoldGained(this, gold));
        }
        public void GainCredit(uint credit)
        {
            if (credit == 0) return;

            if (((UInt64)Account.Credit + credit) > uint.MaxValue)
                credit = uint.MaxValue - Account.Credit;

            Account.Credit += credit;

            EmitEffects(ItemEffect.CreditGained(this, credit));
        }
        public void GainItemMail(UserItem item, int reason)
        {
            Context.MailCharacter(Info, item: item, reason: reason);
        }
        public bool CanRemoveItem(MirGridType grid, UserItem item)
        {
            //Item  Stuck

            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (!CanAccessStorage()) return false;
                    array = Account.Storage;
                    break;
                case MirGridType.HeroInventory:
                    array = CurrentHero.Inventory;
                    break;
                default:
                    return false;
            }

            if (RidingMount && item.Info.Type != ItemType.Torch)
            {
                return false;
            }

            return FreeSpace(array) > 0;
        }
        public bool CheckQuestItem(UserItem uItem, ushort count)
        {
            foreach (var item in Info.QuestInventory.Where(item => item != null && item.Info == uItem.Info))
            {
                if (count > item.Count)
                {
                    count -= item.Count;
                    continue;
                }

                if (count > item.Count) continue;
                count = 0;
                break;
            }

            return count <= 0;
        }
        public bool CanGainQuestItem(UserItem item)
        {
            if (FreeSpace(Info.QuestInventory) > 0) return true;

            if (item.Info.StackSize > 1)
            {
                ushort count = item.Count;

                for (int i = 0; i < Info.QuestInventory.Length; i++)
                {
                    UserItem bagItem = Info.QuestInventory[i];

                    if (!item.CanStackWith(bagItem) || bagItem.Count >= bagItem.Info.StackSize) continue;

                    if (bagItem.Count + count <= bagItem.Info.StackSize) return true;

                    count -= (ushort)(bagItem.Info.StackSize - bagItem.Count);
                }
            }

            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCarryMoreQuestItems), ChatType.System);

            return false;
        }
        public void GainQuestItem(UserItem item)
        {
            CheckItem(item);

            UserItem clonedItem = item.Clone();

            EmitView(new QuestItemGainedView { Item = clonedItem });

            AddQuestItem(item);
        }
        public void TakeQuestItem(ItemInfo uItem, ushort count)
        {
            for (int o = 0; o < Info.QuestInventory.Length; o++)
            {
                UserItem item = Info.QuestInventory[o];
                if (item == null) continue;
                if (item.Info != uItem) continue;

                if (count > item.Count)
                {
                    EmitView(new QuestItemRemovedView { UniqueID = item.UniqueID, Count = item.Count });
                    Info.QuestInventory[o] = null;

                    count -= item.Count;
                    continue;
                }

                EmitView(new QuestItemRemovedView { UniqueID = item.UniqueID, Count = count });

                if (count == item.Count)
                    Info.QuestInventory[o] = null;
                else
                    item.Count -= count;
                break;
            }
        }

        public void RequestChatItem(ulong id)
        {
            //Enqueue(new S.ChatItemStats { ChatItemId = id, Stats = whatever });
        }

        public override void ReceiveChat(string text, ChatType type)
        {
            EmitView(new SpeechView { Message = text, Type = type });
        }
        public void ReceiveOutputMessage(string text, OutputMessageType type)
        {
            EmitView(new OutputMessageView { Message = text, Type = type });
        }
        public void Opendoor(byte Doorindex)
        {
            //todo: add check for sw doors
            if (CurrentMap.OpenDoor(Doorindex))
            {
                EmitView(new DoorView { DoorIndex = Doorindex });
                BroadcastView(new DoorView { DoorIndex = Doorindex });
            }
        }

        #region NPC

        public void CallDefaultNPC(DefaultNPCType type, params object[] value)
        {
            string key = string.Empty;

            switch (type)
            {
                case DefaultNPCType.Login:
                    key = "Login";
                    break;
                case DefaultNPCType.UseItem:
                    if (value.Length < 1) return;
                    key = string.Format("UseItem({0})", value[0]);
                    break;
                case DefaultNPCType.Trigger:
                    if (value.Length < 1) return;
                    key = string.Format("Trigger({0})", value[0]);
                    break;
                case DefaultNPCType.MapCoord:
                    if (value.Length < 3) return;
                    key = string.Format("MapCoord({0},{1},{2})", value[0], value[1], value[2]);
                    break;
                case DefaultNPCType.MapEnter:
                    if (value.Length < 1) return;
                    key = string.Format("MapEnter({0})", value[0]);
                    break;
                case DefaultNPCType.Die:
                    key = "Die";
                    break;
                case DefaultNPCType.LevelUp:
                    key = "LevelUp";
                    break;
                case DefaultNPCType.CustomCommand:
                    if (value.Length < 1) return;
                    key = string.Format("CustomCommand({0})", value[0]);
                    break;
                case DefaultNPCType.OnAcceptQuest:
                    if (value.Length < 1) return;
                    key = string.Format("OnAcceptQuest({0})", value[0]);
                    break;
                case DefaultNPCType.OnFinishQuest:
                    if (value.Length < 1) return;
                    key = string.Format("OnFinishQuest({0})", value[0]);
                    break;
                case DefaultNPCType.Daily:
                    key = "Daily";
                    Info.NewDay = false;
                    break;
                case DefaultNPCType.Client:
                    key = "Client";
                    break;
            }

            key = string.Format("[@_{0}]", key);

            DelayedAction action = new DelayedAction(DelayedType.NPC, Context.Time, Context.DefaultNPCObjectID, Context.DefaultNPCScriptID, key);
            ActionList.Add(action);

            EmitView(new NPCUpdateView { NPCID = Context.DefaultNPCObjectID });
        }

        public void CallDefaultNPC(string key)
        {
            if (NPCObjectID != Context.DefaultNPCObjectID) return;

            var script = NPCScript.Get(Context, NPCScriptID);
            script.Call(this, NPCObjectID, key.ToUpper());

            CallNPCNextPage();
        }

        public void CallNPC(uint objectID, string key)
        {
            if (Dead) return;

            key = key.ToUpper();

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != objectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                ob.CheckVisible(this);

                if (!ob.VisibleLog[Info.Index] || !ob.Visible) return;

                var scriptID = NPCScriptID;
                if (objectID != NPCObjectID || key == NPCScript.MainKey)
                {
                    scriptID = ob.ScriptID;
                }

                var script = NPCScript.Get(Context, scriptID);
                script.Call(this, objectID, key);

                break;
            }

            CallNPCNextPage();
        }
        private void CallNPCNextPage()
        {
            //process any new npc calls immediately
            for (int i = 0; i < ActionList.Count; i++)
            {
                if (ActionList[i].Type != DelayedType.NPC || ActionList[i].Time != -1) continue;
                var action = ActionList[i];

                ActionList.RemoveAt(i);

                CompleteNPC(action.Params);
            }
        }

        public void BuyItem(ulong index, ushort count, PanelType type)
        {
            if (Dead || count < 1) return;

            if (NPCPage == null ||
                !(String.Equals(NPCPage.Key, NPCScript.BuySellKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyBackKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyUsedKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.PearlBuyKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyNewKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuySellNewKey, StringComparison.CurrentCultureIgnoreCase))) return;

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                if (type == PanelType.Buy)
                {
                    NPCScript script = NPCScript.Get(Context, NPCScriptID);
                    script.Buy(this, index, count);
                }
            }
        }
        public void CraftItem(ulong index, ushort count, int[] slots)
        {
            if (Dead || count < 1) return;

            if (!IsAtNPC(NPCScript.CraftKey)) return;

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                NPCScript script = NPCScript.Get(Context, NPCScriptID);
                script.Craft(this, index, count, slots);
            }
        }


        public OperationResult SellItem(ulong uniqueID, ushort count)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.PlayerDead);

            if (count == 0) return OperationResult.Fail(ItemActionReason.InvalidCount);

            if (NPCPage == null || !(String.Equals(NPCPage.Key, NPCScript.BuySellKey, StringComparison.CurrentCultureIgnoreCase) || String.Equals(NPCPage.Key, NPCScript.SellKey, StringComparison.CurrentCultureIgnoreCase)))
                return OperationResult.Fail(ItemActionReason.NotAtNpc);

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;

                // The one refusal that was never sent: out of reach returned before the answer was
                // built, so the client's cell stayed locked rather than being told no.
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    return OperationResult.SilentFail(ItemActionReason.OutOfRange);

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1) return OperationResult.Fail(ItemActionReason.ItemNotFound);

                if (count > temp.Count) return OperationResult.Fail(ItemActionReason.InvalidCount);

                // Sockets live on the stack, not on a count, so a partial sale would leave them
                // undefined. The same reason the split operation uses.
                if (count < temp.Count && temp.Slots.Any(slot => slot != null))
                    return OperationResult.Fail(ItemActionReason.CannotSplit);

                if (temp.Info.Bind.HasFlag(BindMode.DontSell))
                    return OperationResult.Fail(ItemActionReason.BindRestricted);

                if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontSell))
                    return OperationResult.Fail(ItemActionReason.RentalRestricted);

                NPCScript script = NPCScript.Get(Context, NPCScriptID);

                if (script.Types.Count != 0 && !script.Types.Contains(temp.Info.Type))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSellItemHere), ChatType.System);
                    return OperationResult.Fail(ItemActionReason.CannotSellHere);
                }

                if (temp.Info.StackSize > 1 && count != temp.Count)
                {
                    UserItem item = temp.Clone();
                    item.UniqueID = Context.CreateFreshItem(temp.Info).UniqueID;
                    item.Count = count;

                    if (!CanGainGold(item.Price() / 2))
                        return OperationResult.Fail(ItemActionReason.GoldOverflow);

                    temp.Count -= count;
                    temp = item;
                }
                else
                {
                    if (!CanGainGold(temp.Price() / 2))
                        return OperationResult.Fail(ItemActionReason.GoldOverflow);
                    Info.Inventory[index] = null;
                }

                script.Sell(this, temp);

                if (Settings.GoodsOn)
                {
                    var callingNPC = Context.NPCByObjectId(NPCObjectID);

                    if (callingNPC != null)
                    {
                        if (!callingNPC.BuyBack.ContainsKey(Name)) callingNPC.BuyBack[Name] = new List<UserItem>();

                        if (Settings.GoodsBuyBackMaxStored > 0 && callingNPC.BuyBack[Name].Count >= Settings.GoodsBuyBackMaxStored)
                            callingNPC.BuyBack[Name].RemoveAt(0);

                        temp.BuybackExpiryDate = Context.Now;
                        callingNPC.BuyBack[Name].Add(temp);
                    }
                }

                GainGold(temp.Price() / 2);
                RefreshBagWeight();

                return OperationResult.Ok();
            }

            return OperationResult.Fail(ItemActionReason.NpcNotFound);
        }
        public OperationResult RepairItem(ulong uniqueID, bool special = false)
        {
            if (Dead) return OperationResult.SilentFail(ItemActionReason.PlayerDead);

            if (NPCPage == null || (!String.Equals(NPCPage.Key, NPCScript.RepairKey, StringComparison.CurrentCultureIgnoreCase) && !special) || (!String.Equals(NPCPage.Key, NPCScript.SRepairKey, StringComparison.CurrentCultureIgnoreCase) && special))
                return OperationResult.SilentFail(ItemActionReason.NotAtNpc);

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;

                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    return OperationResult.SilentFail(ItemActionReason.OutOfRange);

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1) return OperationResult.SilentFail(ItemActionReason.ItemNotFound);

                if ((temp.Info.Bind.HasFlag(BindMode.DontRepair)) || (temp.Info.Bind.HasFlag(BindMode.NoSRepair) && special))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRepairItem), ChatType.System);
                    return OperationResult.Fail(ItemActionReason.RepairRestricted);
                }

                NPCScript script = NPCScript.Get(Context, NPCScriptID);

                if (script.Types.Count != 0 && !script.Types.Contains(temp.Info.Type))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRepairItemHere), ChatType.System);
                    return OperationResult.Fail(ItemActionReason.CannotRepairHere);
                }

                uint cost;
                uint baseCost;
                if (!special)
                {
                    cost = (uint)(temp.RepairPrice() * script.PriceRate(this));
                    baseCost = (uint)(temp.RepairPrice() * script.PriceRate(this, true));
                }
                else
                {
                    cost = (uint)(temp.RepairPrice() * 3 * script.PriceRate(this));
                    baseCost = (uint)(temp.RepairPrice() * 3 * script.PriceRate(this, true));
                }

                if (cost > Account.Gold) return OperationResult.SilentFail(ItemActionReason.NotEnoughGold);

                Account.Gold -= cost;
                if (ob.Conq != null) ob.Conq.GuildInfo.GoldStorage += (cost - baseCost);

                if (!special) temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - (temp.MaxDura - temp.CurrentDura) / 30);

                temp.CurrentDura = temp.MaxDura;
                temp.DuraChanged = false;

                return OperationResult.Ok(
                    ItemEffect.GoldSpent(this, cost),
                    ItemEffect.DurabilityRestored(this, temp));
            }

            return OperationResult.SilentFail(ItemActionReason.NpcNotFound);
        }
        public void SendStorage()
        {
            if (Settings.RequireStoragePassword && Account != null && Account.HasStoragePassword && !StorageUnlocked)
            {
                Connection.StorageSent = false;
                return;
            }

            if (Connection.StorageSent) return;
            Connection.StorageSent = true;

            for (int i = 0; i < Account.Storage.Length; i++)
            {
                UserItem item = Account.Storage[i];
                if (item == null) continue;
                //CheckItemInfo(item.Info);
                CheckItem(item);
            }

            EmitView(new StorageView { Storage = Account.Storage });
        }

        public void ResetStorageUnlock()
        {
            StorageUnlocked = false;
        }

        public void SetStorageUnlocked(bool unlocked)
        {
            StorageUnlocked = unlocked;
        }

        public bool TryUnlockStorage(string password)
        {
            if (Account == null) return false;
            if (!Account.HasStoragePassword)
            {
                StorageUnlocked = true;
                return true;
            }

            if (!Account.ValidateStoragePassword(password)) return false;

            StorageUnlocked = true;
            return true;
        }

        private bool CanAccessStorage()
        {
            if (!Settings.RequireStoragePassword) return true;

            return Account == null || !Account.HasStoragePassword || StorageUnlocked;
        }

        private bool IsAtNPC(string pageKey)
        {
            return !Dead && NPCPage != null &&
                String.Equals(NPCPage.Key, pageKey, StringComparison.CurrentCultureIgnoreCase) &&
                CurrentMap != null && CurrentMap.NPCs.Any(npc => npc.ObjectID == NPCObjectID &&
                    Functions.InRange(npc.CurrentLocation, CurrentLocation, Globals.DataRange));
        }

        #endregion

        #region Consignment
        public OperationResult ConsignItem(ulong uniqueID, uint price, MarketPanelType panelType)
        {
            if (!IsAtNPC(NPCScript.MarketKey)) return OperationResult.Fail(ItemActionReason.NotAtMarketNpc);

            uint cost;
            MarketItemType type;

            switch (panelType)
            {
                case MarketPanelType.Consign:
                    if (price < Globals.MinConsignment || price > Globals.MaxConsignment)
                        return OperationResult.Fail(ItemActionReason.PriceOutOfRange);

                    if (Account.Gold < Globals.ConsignmentCost)
                        return OperationResult.Fail(ItemActionReason.NotEnoughGold);

                    cost = Globals.ConsignmentCost;
                    type = MarketItemType.Consign;
                    break;
                case MarketPanelType.Auction:
                    if (price < Globals.MinStartingBid || price > Globals.MaxStartingBid)
                        return OperationResult.Fail(ItemActionReason.PriceOutOfRange);

                    if (Account.Gold < Globals.AuctionCost)
                        return OperationResult.Fail(ItemActionReason.NotEnoughGold);

                    cost = Globals.AuctionCost;
                    type = MarketItemType.Auction;
                    break;
                default:
                    return OperationResult.Fail(ItemActionReason.InvalidMarketPanel);
            }

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;

                //The market page said this player was at the NPC; if it moved, say nothing, as before
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    return OperationResult.SilentFail(ItemActionReason.NotAtMarketNpc);

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1) return OperationResult.Fail(ItemActionReason.ItemNotFound);

                if (temp.Info.Bind.HasFlag(BindMode.DontSell) || temp.Info.Bind.HasFlag(BindMode.DontTrade) ||
                    (temp.RentalInformation != null &&
                     (temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontSell) ||
                      temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontTrade))))
                    return OperationResult.Fail(ItemActionReason.BindRestricted);

                //TODO Check Max Consignment.

                AuctionInfo auction = new AuctionInfo(Info, temp, price, type);

                Account.Auctions.AddLast(auction);
                Context.AddAuction(auction);

                Info.Inventory[index] = null;

                Account.Gold -= cost;

                RefreshBagWeight();

                return OperationResult.Ok(ItemEffect.GoldSpent(this, cost));
            }

            //No market NPC on this map
            return OperationResult.Fail(ItemActionReason.NotAtMarketNpc);
        }

        private bool Match(AuctionInfo info)
        {
            return (UserMatch || !info.Expired && !info.Sold)
                && (!UserMatch || ((MarketPanelType == MarketPanelType.Auction && info.ItemType == MarketItemType.Auction) || (MarketPanelType != MarketPanelType.Auction && info.ItemType == MarketItemType.Consign)))
                && ((MatchType == ItemType.Nothing || info.Item.Info.Type == MatchType)
                && (info.Item.Info.Shape >= MinShapes && info.Item.Info.Shape <= MaxShapes)
                && (string.IsNullOrWhiteSpace(MatchName) || info.Item.Info.Name.Replace(" ", "").IndexOf(MatchName, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public void MarketPage(int page)
        {
            if (Dead || Context.Time < SearchTime) return;

            if (MarketPanelType != MarketPanelType.GameShop)
            {
                bool failed = true;

                if (NPCPage == null || (!String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase)) || page <= PageSent) return;

                SearchTime = Context.Time + Globals.SearchDelay;

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;
                    if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;
                    failed = false;
                }

                if (failed)
                {
                    return;
                }
            }

            List<AuctionInfo> listings = new List<AuctionInfo>();
            List<ClientAuction> clientListings = new List<ClientAuction>();

            for (int i = 0; i < 10; i++)
            {
                if (i + page * 10 >= Search.Count) break;
                listings.Add(Search[i + page * 10]);
            }

            foreach (var listing in listings)
            {
                clientListings.Add(listing.CreateClientAuction(UserMatch));
            }

            for (int i = 0; i < listings.Count; i++)
            {
                CheckItem(listings[i].Item);
            }

            PageSent = page;

            EmitView(new MarketPageView { Listings = clientListings });
        }

        public void GetMarket(string name, ItemType type)
        {
            Search.Clear();
            MatchName = name.Replace(" ", "");
            MatchType = type;
            PageSent = 0;

            long start = Context.ElapsedMilliseconds;

            if (MarketPanelType == MarketPanelType.GameShop)
            {

            }
            else
            {
                if (UserMatch)
                {
                    for (var node = Account.Auctions.First; node != null; node = node.Next)
                    {
                        if (Match(node.Value)) Search.Add(node.Value);
                    }
                }
                else
                {
                    Context.MatchAuctions(Match, Search);
                }
            }

            List<AuctionInfo> listings = new List<AuctionInfo>();
            List<ClientAuction> clientListings = new List<ClientAuction>();

            for (int i = 0; i < 10; i++)
            {
                if (i >= Search.Count) break;
                listings.Add(Search[i]);
            }

            foreach (var listing in listings)
            {
                clientListings.Add(listing.CreateClientAuction(UserMatch));
            }

            for (int i = 0; i < listings.Count; i++)
                CheckItem(listings[i].Item);

            EmitView(new MarketView
            {
                Listings = clientListings,
                Pages = (Search.Count - 1) / 10 + 1,
                UserMode = UserMatch
            });

            MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MsToMatchItems), Context.ElapsedMilliseconds - start, MarketPanelType == MarketPanelType.GameShop ? Context.GameShop.Count : (UserMatch ? Account.Auctions.Count : Context.AuctionCount)));
        }

        public void MarketSearch(string match, ItemType type)
        {
            if (Dead || Context.Time < SearchTime) return;

            SearchTime = Context.Time + Globals.SearchDelay;

            if (MarketPanelType == MarketPanelType.GameShop)
            {
                GetMarket(match, type);
            }
            else
            {
                if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase)) return;

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;

                    if (!Functions.InRange(CurrentLocation, ob.CurrentLocation, Globals.DataRange)) return;

                    GetMarket(match, type);
                }
            }
        }

        public OperationResult MarketBuy(ulong auctionID, uint bidPrice = 0)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.MarketDead);

            if (MarketPanelType == MarketPanelType.GameShop)
            {
                foreach (AuctionInfo auction in Search)
                {
                    if (auction.AuctionID != auctionID) continue;
                    if (auction.ItemType != MarketItemType.GameShop) continue;

                    if (auction.Price > Account.Credit) return OperationResult.Fail(ItemActionReason.MarketNotEnoughCredit);
                    if (!CanGainItem(auction.Item)) return OperationResult.Fail(ItemActionReason.MarketNoRoom);

                    UserItem item = Context.CreateFreshItem(auction.Item.Info);

                    Account.Credit -= auction.Price;
                    GainItem(item);

                    MarketSearch(MatchName, MatchType);

                    return OperationResult.Ok(ItemEffect.MarketMessage(this, ServerTextKeys.BoughtItemForCredit, auction.Item.FriendlyName, auction.Price));
                }
            }
            else
            {
                if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
                    return OperationResult.Fail(ItemActionReason.MarketNotAtMerchant);

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;

                    //The page said this player was at the merchant; if it moved, say nothing, as before
                    if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                        return OperationResult.SilentFail(ItemActionReason.MarketOutOfRange);

                    foreach (AuctionInfo auction in Search)
                    {
                        if (auction.AuctionID != auctionID) continue;
                        if (auction.ItemType != MarketItemType.Consign && auction.ItemType != MarketItemType.Auction) continue;

                        if (auction.Sold) return OperationResult.Fail(ItemActionReason.MarketItemSold);
                        if (auction.Expired) return OperationResult.Fail(ItemActionReason.MarketItemExpired);
                        if (!Context.HasAuction(auction)) return OperationResult.Fail(ItemActionReason.MarketItemGone);
                        if (!CanGainItem(auction.Item)) return OperationResult.Fail(ItemActionReason.MarketNoRoom);
                        if (Account.Auctions.Contains(auction)) return OperationResult.Fail(ItemActionReason.MarketOwnListing);

                        if (auction.Price > Account.Gold || bidPrice > Account.Gold)
                            return OperationResult.Fail(ItemActionReason.MarketNotEnoughGold);

                        if (auction.ItemType == MarketItemType.Consign)
                        {
                            auction.Sold = true;

                            Account.Gold -= auction.Price;

                            GainItem(auction.Item);

                            Context.MessageAccount(auction.SellerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SoldItemForGold), auction.Item.FriendlyName, auction.Price), ChatType.Hint);

                            MarketSearch(MatchName, MatchType);

                            return OperationResult.Ok(
                                ItemEffect.GoldSpent(this, auction.Price),
                                ItemEffect.MarketMessage(this, ServerTextKeys.BoughtItemForGold, auction.Item.FriendlyName, auction.Price));
                        }
                        else
                        {
                            if (bidPrice < auction.Price || bidPrice <= auction.CurrentBid)
                                return OperationResult.Fail(ItemActionReason.MarketBidTooLow);

                            if (auction.CurrentBuyerInfo != null)
                            {
                                string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.OutbidRefundGold), auction.Item.FriendlyName, auction.CurrentBid);

                                Context.MailCharacter(auction.CurrentBuyerInfo, gold: auction.CurrentBid, customMessage: message);
                            }

                            auction.CurrentBid = bidPrice;
                            auction.CurrentBuyerIndex = Info.Index;
                            auction.CurrentBuyerInfo = Info;

                            Account.Gold -= bidPrice;

                            Context.MessageAccount(auction.SellerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SomeoneBidGoldForItem), auction.Item.FriendlyName, auction.CurrentBid), ChatType.Hint);

                            MarketSearch(MatchName, MatchType);

                            return OperationResult.Ok(
                                ItemEffect.GoldSpent(this, bidPrice),
                                ItemEffect.MarketMessage(this, ServerTextKeys.YouBidGoldForItem, auction.Item.FriendlyName, auction.CurrentBid));
                        }
                    }
                }
            }

            return OperationResult.Fail(ItemActionReason.MarketOutOfRange);
        }

        public OperationResult MarketSellNow(ulong auctionID)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.MarketDead);

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
                return OperationResult.Fail(ItemActionReason.MarketNotAtMerchant);

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;

                //The page said this player was at the merchant; if it moved, say nothing, as before
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    return OperationResult.SilentFail(ItemActionReason.MarketOutOfRange);

                foreach (AuctionInfo auction in Account.Auctions)
                {
                    if (auction.AuctionID != auctionID) continue;

                    //Only an auction can be ended early; a consignment says nothing, as before
                    if (auction.ItemType != MarketItemType.Auction)
                        return OperationResult.SilentFail(ItemActionReason.MarketNothingToTake);

                    if (auction.CurrentBid <= auction.Price || auction.CurrentBuyerInfo == null)
                        return OperationResult.Fail(ItemActionReason.MarketBidTooLow);

                    if (auction.Sold && auction.Expired)
                    {
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionSoldAndExpired), Account.AccountID));
                        return OperationResult.SilentFail(ItemActionReason.MarketNothingToTake);
                    }

                    if (auction.Expired || auction.Sold || Context.Now >= auction.ConsignmentDate.AddDays(Globals.ConsignmentLength))
                        return OperationResult.Fail(ItemActionReason.MarketAuctionEnded);

                    uint cost = auction.CurrentBid;

                    uint gold = (uint)Math.Max(0, cost - cost * Globals.Commission);

                    if (!CanGainGold(auction.CurrentBid))
                        return OperationResult.Fail(ItemActionReason.MarketGoldOverflow);

                    auction.Sold = true;

                    string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouWonItemForGold), auction.Item.FriendlyName, auction.CurrentBid);

                    Context.MailCharacter(auction.CurrentBuyerInfo, item: auction.Item, customMessage: message);
                    Context.MessageAccount(auction.CurrentBuyerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouBoughtItemForGold), auction.Item.FriendlyName, auction.CurrentBid), ChatType.Hint);

                    Account.Auctions.Remove(auction);
                    Context.RemoveAuction(auction);
                    GainGold(gold);

                    MarketSearch(MatchName, MatchType);

                    return OperationResult.Ok(ItemEffect.MarketMessage(this, ServerTextKeys.YouSoldItemGoldEarningsCommission, auction.Item.FriendlyName, cost, gold, cost - gold));
                }
            }

            return OperationResult.Fail(ItemActionReason.MarketOutOfRange);
        }

        /// <summary>
        /// One listing of a collection request. <see cref="OperationResult.Success"/> means it was
        /// taken; a silent failure means the listing did not apply to this mode and the caller should
        /// look at the next one; any other failure is the reason to report.
        /// </summary>
        private OperationResult TakeAuction(MarketCollectionMode mode, AuctionInfo auction)
        {
            if (auction.Sold && auction.Expired)
            {
                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionSoldExpired), Account.AccountID));
                return OperationResult.SilentFail(ItemActionReason.MarketNothingToTake);
            }

            if (mode == MarketCollectionMode.Any || (mode == MarketCollectionMode.Expired && auction.Expired))
            {
                if (!auction.Sold || auction.Expired)
                {
                    if (!CanGainItem(auction.Item))
                        return OperationResult.Fail(ItemActionReason.MarketNoRoom);

                    if (auction.CurrentBuyerInfo != null)
                    {
                        string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionOutbidRefund), auction.Item.FriendlyName, auction.CurrentBid);

                        Context.MailCharacter(auction.CurrentBuyerInfo, gold: auction.CurrentBid, customMessage: message);
                    }

                    GainItem(auction.Item);

                    return OperationResult.Ok();
                }
            }

            if (mode == MarketCollectionMode.Any || (mode == MarketCollectionMode.Sold && auction.Sold))
            {
                uint cost = auction.ItemType == MarketItemType.Consign ? auction.Price : auction.CurrentBid;

                if (!CanGainGold(cost))
                    return OperationResult.Fail(ItemActionReason.MarketGoldOverflow);

                uint gold = (uint)Math.Max(0, cost - cost * Globals.Commission);

                GainGold(gold);

                return OperationResult.Ok(ItemEffect.MarketMessage(this, ServerTextKeys.SoldItemEarningsCommission, auction.Item.FriendlyName, cost, gold, cost - gold));
            }

            return OperationResult.SilentFail(ItemActionReason.MarketNothingToTake);
        }

        public OperationResult MarketGetBack(MarketCollectionMode mode, ulong auctionID)
        {
            if (Dead) return OperationResult.Fail(ItemActionReason.MarketDead);

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
                return OperationResult.Fail(ItemActionReason.MarketNotAtMerchant);

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;

                //The page said this player was at the merchant; if it moved, say nothing, as before
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    return OperationResult.SilentFail(ItemActionReason.MarketOutOfRange);

                if (mode == MarketCollectionMode.Any)
                {
                    AuctionInfo single = null;

                    foreach (var listing in Account.Auctions)
                    {
                        if (listing.AuctionID != auctionID) continue;

                        single = listing;
                        break;
                    }

                    if (single != null)
                    {
                        var taken = TakeAuction(mode, single);

                        if (!taken.Success) return taken;

                        Account.Auctions.Remove(single);
                        Context.RemoveAuction(single);
                        MarketSearch(MatchName, MatchType);

                        return taken;
                    }
                }
                else
                {
                    var effects = new List<ItemEffect>();
                    ItemActionReason refusal = ItemActionReason.None;
                    int count = 0;

                    var node = Account.Auctions.First;
                    while (node != null)
                    {
                        var next = node.Next;

                        var auction = node.Value;
                        if (auction != null)
                        {
                            var taken = TakeAuction(mode, auction);

                            if (taken.Success)
                            {
                                effects.AddRange(taken.Effects);

                                Account.Auctions.Remove(node);
                                Context.RemoveAuction(auction);
                                count++;
                            }
                            else if (!taken.Silent && refusal == ItemActionReason.None)
                            {
                                //Only the first refusal is reported: one answer per request
                                refusal = taken.Reason;
                            }
                        }

                        node = next;
                    }

                    if (count > 0)
                    {
                        MarketSearch(MatchName, MatchType);

                        return OperationResult.Ok(effects.ToArray());
                    }

                    if (refusal != ItemActionReason.None) return OperationResult.Fail(refusal);
                }

                return OperationResult.Fail(ItemActionReason.MarketOutOfRange);
            }

            return OperationResult.Fail(ItemActionReason.MarketOutOfRange);
        }

        public void RequestUserName(uint id)
        {
            CharacterInfo Character = Context.GetCharacterInfo((int)id);
            if (Character != null)
                EmitView(new UserNameView { Id = (uint)Character.Index, Name = Character.Name });
        }

        #endregion

        #region Awakening

        public OperationResult Awakening(ulong UniqueID, AwakeType type)
        {
            if (!IsAtNPC(NPCScript.AwakeningKey))
                return OperationResult.SilentFail(ItemActionReason.AwakeningNotAtNpc);

            if (type <= AwakeType.None || type > AwakeType.HPMP || (int)type > Awake.AwakeMaterials.Count)
                return OperationResult.SilentFail(ItemActionReason.AwakeningInvalidType);

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item == null || item.UniqueID != UniqueID) continue;

                Awake awake = item.Awake;

                if (item.Info.Bind.HasFlag(BindMode.DontUpgrade))
                    return OperationResult.Fail(ItemActionReason.AwakeningCannotAwaken);

                if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    return OperationResult.Fail(ItemActionReason.AwakeningCannotAwaken);

                if (!item.Info.CanAwakening)
                    return OperationResult.Fail(ItemActionReason.AwakeningCannotAwaken);

                if (awake.IsMaxLevel())
                    return OperationResult.Fail(ItemActionReason.AwakeningMaxLevel);

                if (Info.AccountInfo.Gold < item.AwakeningPrice())
                    return OperationResult.Fail(ItemActionReason.AwakeningLowGold);

                var materials = TakeAwakeningMaterials(item, type);

                if (!materials.Success) return materials;

                uint price = item.AwakeningPrice();

                Info.AccountInfo.Gold -= price;

                var effects = new List<ItemEffect>(materials.Effects) { ItemEffect.GoldSpent(this, price) };

                bool[] isHit;

                switch (awake.UpgradeAwake(item, type, out isHit))
                {
                    case -1:
                        //The check inside the upgrade disagreed with the one above; it still charged.
                        return OperationResult.Fail(ItemActionReason.AwakeningCannotAwaken, effects.ToArray());
                    case 0:
                        AwakeningEffect(false, isHit);
                        Info.Inventory[i] = null;

                        effects.Add(ItemEffect.AwakeningBroke(item));

                        return OperationResult.Ok(effects.ToArray());
                    case 1:
                        AwakeningEffect(true, isHit);

                        effects.Add(ItemEffect.Refreshed(item));
                        effects.Add(ItemEffect.Awakened(this));

                        return OperationResult.Ok(effects.ToArray());
                    default:
                        return OperationResult.Ok(effects.ToArray());
                }
            }

            return OperationResult.SilentFail(ItemActionReason.ItemNotFound);
        }

        public OperationResult DowngradeAwakening(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.DowngradeKey))
                return OperationResult.SilentFail(ItemActionReason.AwakeningNotAtNpc);

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item == null || item.UniqueID != UniqueID) continue;

                if (item.RentalInformation != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDowngradeBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                    return OperationResult.SilentFail(ItemActionReason.RentalRestricted);
                }

                if (Info.AccountInfo.Gold < item.DowngradePrice())
                    return OperationResult.SilentFail(ItemActionReason.NotEnoughGold);

                uint price = item.DowngradePrice();

                Info.AccountInfo.Gold -= price;

                var effects = new List<ItemEffect> { ItemEffect.GoldSpent(this, price) };

                Awake awake = item.Awake;

                switch (awake.RemoveAwake())
                {
                    case 0:
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RemoveFailedLevel0), item.FriendlyName), ChatType.System);
                        break;
                    case 1:
                        ushort maxDura = (Context.Random.Next(20) == 0) ? (ushort)Math.Max(1000, item.MaxDura - 1000) : item.MaxDura;
                        if (maxDura < 1000) maxDura = 1000;

                        Info.Inventory[i].CurrentDura = (Info.Inventory[i].CurrentDura >= maxDura) ? maxDura : Info.Inventory[i].CurrentDura;
                        Info.Inventory[i].MaxDura = maxDura;
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RemoveSuccessLevel), item.FriendlyName, item.Awake.GetAwakeLevel()), ChatType.System);

                        effects.Add(ItemEffect.Refreshed(item));
                        break;
                    default:
                        break;
                }

                return OperationResult.Ok(effects.ToArray());
            }

            return OperationResult.SilentFail(ItemActionReason.ItemNotFound);
        }

        public OperationResult DisassembleItem(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.DisassembleKey))
                return OperationResult.SilentFail(ItemActionReason.AwakeningNotAtNpc);

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];

                if (item == null || item.UniqueID != UniqueID)
                    continue;

                if (item.Info.Bind.HasFlag(BindMode.UnableToDisassemble))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDisassemble), item.FriendlyName), ChatType.System);
                    return OperationResult.SilentFail(ItemActionReason.BindRestricted);
                }

                if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToDisassemble))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDisassembleBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                    return OperationResult.SilentFail(ItemActionReason.RentalRestricted);
                }

                if (Info.AccountInfo.Gold < item.DisassemblePrice())
                    return OperationResult.SilentFail(ItemActionReason.NotEnoughGold);

                List<ItemInfo> dropList = new List<ItemInfo>();
                foreach (DropInfo drop in Context.AwakeningDrops)
                {
                    if (drop.Item.Grade == item.Info.Grade - 1 ||
                        drop.Item.Grade == item.Info.Grade + 1)
                    {
                        if (Context.Random.Next((drop.Chance <= 0) ? 1 : drop.Chance) == 0)
                        {
                            dropList.Add(drop.Item);
                        }
                    }

                    if (drop.Item.Grade == item.Info.Grade)
                    {
                        dropList.Add(drop.Item);
                    }
                }

                if (dropList.Count == 0) continue;

                UserItem gainItem = Context.CreateDropItem(dropList[Context.Random.Next(dropList.Count)]);
                if (gainItem == null) continue;
                gainItem.Count = (ushort)Context.Random.Next(Math.Min(ushort.MaxValue, (int)((((byte)item.Info.Grade * item.Info.RequiredAmount) / 10) + item.Quality())));
                if (gainItem.Count < 1) gainItem.Count = 1;

                if (!CanGainItem(gainItem)) return OperationResult.SilentFail(ItemActionReason.NoBagSpace);

                uint price = item.DisassemblePrice();

                Info.AccountInfo.Gold -= price;

                var effects = new List<ItemEffect>
                {
                    ItemEffect.GoldSpent(this, price),
                    ItemEffect.ItemDeleted(this, item)
                };

                Info.Inventory[i] = null;
                GainItem(gainItem);

                return OperationResult.Ok(effects.ToArray());
            }

            return OperationResult.SilentFail(ItemActionReason.ItemNotFound);
        }

        public OperationResult ResetAddedItem(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.ResetKey))
                return OperationResult.SilentFail(ItemActionReason.AwakeningNotAtNpc);

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item == null || item.UniqueID != UniqueID) continue;

                if (item.RentalInformation != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToResetBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                    return OperationResult.SilentFail(ItemActionReason.RentalRestricted);
                }

                if (Info.AccountInfo.Gold < item.ResetPrice())
                    return OperationResult.SilentFail(ItemActionReason.NotEnoughGold);

                uint price = item.ResetPrice();

                Info.AccountInfo.Gold -= price;

                UserItem newItem = new UserItem(item.Info);

                ushort maxDura = (Context.Random.Next(20) == 0) ? (ushort)Math.Max(1000, item.MaxDura - 1000) : item.MaxDura;
                if (maxDura < 1000) maxDura = 1000;

                newItem.UniqueID = item.UniqueID;
                newItem.ItemIndex = item.ItemIndex;
                newItem.CurrentDura = (item.CurrentDura >= maxDura) ? maxDura : item.CurrentDura;
                newItem.MaxDura = maxDura;
                newItem.Count = item.Count;
                newItem.Slots = item.Slots;
                newItem.Awake = item.Awake;
                newItem.ExpireInfo = item.ExpireInfo;
                newItem.SealedInfo = item.SealedInfo;
                newItem.SoulBoundId = item.SoulBoundId;
                newItem.WeddingRing = item.WeddingRing;
                newItem.Identified = item.Identified;
                newItem.Cursed = item.Cursed;

                Info.Inventory[i] = newItem;

                return OperationResult.Ok(
                    ItemEffect.GoldSpent(this, price),
                    ItemEffect.Refreshed(newItem));
            }

            return OperationResult.SilentFail(ItemActionReason.ItemNotFound);
        }

        public void AwakeningNeedMaterials(ulong UniqueID, AwakeType type)
        {
            if (type <= AwakeType.None || type > AwakeType.HPMP) return;

            if (Awake.AwakeMaterials.Count < (int)type)
            {
                return;
            }

            foreach (UserItem item in Info.Inventory)
            {
                if (item != null)
                {
                    if (item.UniqueID == UniqueID)
                    {
                        Awake awake = item.Awake;

                        byte[] materialCount = new byte[2];
                        int idx = 0;

                        if (Awake.AwakeMaterialRate.Length < (int)item.Info.Grade)
                        {
                            continue;
                        }

                        foreach (List<byte> material in Awake.AwakeMaterials[(int)type - 1])
                        {
                            byte materialRate = (byte)(Awake.AwakeMaterialRate[(int)item.Info.Grade - 1] * (float)awake.GetAwakeLevel());
                            materialCount[idx] = material[(int)item.Info.Grade - 1];
                            materialCount[idx] += materialRate;
                            idx++;
                        }

                        ItemInfo[] materials = new ItemInfo[2];

                        foreach (ItemInfo info in Context.Items)
                        {
                            if (item.Info.Grade == info.Grade &&
                                info.Type == ItemType.Awakening)
                            {
                                if (info.Shape == (short)type - 1)
                                {
                                    materials[0] = info;
                                }
                                else if (info.Shape == 100)
                                {
                                    materials[1] = info;
                                }
                            }
                        }

                        EmitView(new AwakeningMaterialsView { Materials = materials, MaterialsCount = materialCount });
                        break;
                    }
                }
            }
        }

        public void AwakeningEffect(bool isSuccess, bool[] isHit)
        {
            for (int i = 0; i < 5; i++)
            {
                Enqueue(ObjectEffectPacket(isHit[i] ? SpellEffect.AwakeningHit : SpellEffect.AwakeningMiss, 0, 0, (uint)(i * 500)));
                Broadcast(ObjectEffectPacket(isHit[i] ? SpellEffect.AwakeningHit : SpellEffect.AwakeningMiss, 0, 0, (uint)(i * 500)));
            }

            Enqueue(ObjectEffectPacket(isSuccess ? SpellEffect.AwakeningSuccess : SpellEffect.AwakeningFail, 0, 0, 2500));
            Broadcast(ObjectEffectPacket(isSuccess ? SpellEffect.AwakeningSuccess : SpellEffect.AwakeningFail, 0, 0, 2500));
        }

        /// <summary>
        /// Takes the materials an awakening needs out of the bag. Returns what left the screen, or a
        /// refusal naming the shortfall — nothing is taken in that case.
        /// </summary>
        private OperationResult TakeAwakeningMaterials(UserItem item, AwakeType type)
        {
            if (type <= AwakeType.None || type > AwakeType.HPMP || (int)type > Awake.AwakeMaterials.Count ||
                (int)item.Info.Grade < 1 || (int)item.Info.Grade > Awake.AwakeMaterialRate.Length)
                return OperationResult.Fail(ItemActionReason.AwakeningNoMaterials);

            Awake awake = item.Awake;

            byte[] materialCount = new byte[2];

            int idx = 0;
            foreach (List<byte> material in Awake.AwakeMaterials[(int)type - 1])
            {
                byte materialRate = (byte)(Awake.AwakeMaterialRate[(int)item.Info.Grade - 1] * (float)awake.GetAwakeLevel());
                materialCount[idx] = material[(int)item.Info.Grade - 1];
                materialCount[idx] += materialRate;
                idx++;
            }

            byte[] currentCount = new byte[2] { 0, 0 };

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem materialItem = Info.Inventory[i];
                if (materialItem != null)
                {
                    if (materialItem.Info.Grade == item.Info.Grade &&
                        materialItem.Info.Type == ItemType.Awakening)
                    {
                        if (materialItem.Info.Shape == ((int)type - 1) &&
                            materialCount[0] - currentCount[0] != 0)
                        {
                            if (materialItem.Count <= materialCount[0] - currentCount[0])
                            {
                                currentCount[0] += (byte)materialItem.Count;
                            }
                            else if (materialItem.Count > materialCount[0] - currentCount[0])
                            {
                                currentCount[0] = (byte)(materialCount[0] - currentCount[0]);
                            }
                        }
                        else if (materialItem.Info.Shape == 100 &&
                            materialCount[1] - currentCount[1] != 0)
                        {
                            if (materialItem.Count <= materialCount[1] - currentCount[1])
                            {
                                currentCount[1] += (byte)materialItem.Count;
                            }
                            else if (materialItem.Count > materialCount[1] - currentCount[1])
                            {
                                currentCount[1] = (byte)(materialCount[1] - currentCount[1]);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < materialCount.Length; i++)
            {
                if (materialCount[i] != currentCount[i])
                    return OperationResult.Fail(ItemActionReason.AwakeningNoMaterials);
            }

            var effects = new List<ItemEffect>();

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] != null)
                {
                    if (Info.Inventory[i].Info.Grade == item.Info.Grade &&
                        Info.Inventory[i].Info.Type == ItemType.Awakening)
                    {
                        if (Info.Inventory[i].Info.Shape == ((int)type - 1) &&
                            currentCount[0] > 0)
                        {
                            if (Info.Inventory[i].Count <= currentCount[0])
                            {
                                effects.Add(ItemEffect.ItemDeleted(this, Info.Inventory[i], Info.Inventory[i].Count));

                                currentCount[0] -= (byte)Info.Inventory[i].Count;
                                Info.Inventory[i] = null;
                            }
                            else if (Info.Inventory[i].Count > currentCount[0])
                            {
                                effects.Add(ItemEffect.ItemDeleted(this, Info.Inventory[i], currentCount[0]));

                                Info.Inventory[i].Count -= currentCount[0];
                                currentCount[0] = 0;
                            }
                        }
                        else if (Info.Inventory[i].Info.Shape == 100 &&
                            currentCount[1] > 0)
                        {
                            if (Info.Inventory[i].Count <= currentCount[1])
                            {
                                effects.Add(ItemEffect.ItemDeleted(this, Info.Inventory[i], Info.Inventory[i].Count));

                                currentCount[1] -= (byte)Info.Inventory[i].Count;
                                Info.Inventory[i] = null;
                            }
                            else if (Info.Inventory[i].Count > currentCount[1])
                            {
                                effects.Add(ItemEffect.ItemDeleted(this, Info.Inventory[i], currentCount[1]));

                                Info.Inventory[i].Count -= currentCount[1];
                                currentCount[1] = 0;
                            }
                        }
                    }
                }
            }

            return OperationResult.Ok(effects.ToArray());
        }

        #endregion

        #region Groups

        public void SwitchGroup(bool allow)
        {
            EmitView(new GroupEnabledView { Allow = allow });

            if (AllowGroup == allow) return;
            AllowGroup = allow;

            // If we just disabled grouping and we’re in a party, leave immediately
            if (!AllowGroup && GroupMembers != null)
                LeaveGroup();
        }

        public void LeaveGroup()
        {
            if (GroupMembers == null) return;

            // Take a snapshot BEFORE modifying
            var oldGroup = GroupMembers.ToList();

            // Remove self from the group list held by remaining members
            GroupMembers.Remove(this);

            // Notify remaining members
            if (GroupMembers.Count > 1)
            {
                var left = new GroupMemberRemovedView { Name = Name };
                for (int i = 0; i < GroupMembers.Count; i++)
                    GroupMembers[i]?.EmitView(left);
            }
            else if (GroupMembers.Count == 1)
            {
                // Last member loses the group UI
                GroupMembers[0].EmitView(new GroupEndedView());
                GroupMembers[0].GroupMembers = null;
            }

            // Clear self
            GroupMembers = null;
            EmitView(new GroupEndedView());

            // --- Immediate RG enforcement ---
            // Self first
            if (!IsGM && CurrentMap?.Info?.RequiredGroup == true)
                CheckGroupValidityOnMap(); // immediate (no grace)

            // Then all other members that were in the party
            for (int i = 0; i < oldGroup.Count; i++)
            {
                var m = oldGroup[i];
                if (m == null || m == this || m.IsGM) continue;

                if (m.CurrentMap?.Info?.RequiredGroup == true)
                    m.CheckGroupValidityOnMap(); // immediate (no grace)
            }
        }

        public void AddMember(string name)
        {
            if (Context.Time < NextGroupInviteTime) return;
            NextGroupInviteTime = Context.Time + Settings.GroupInviteDelay;

            if (GroupMembers != null && GroupMembers[0] != this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                return;
            }

            if (GroupMembers != null && GroupMembers.Count >= Globals.MaxGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouGroupMaxMembers), ChatType.System);
                return;
            }

            // New: leader cannot invite on NoGroup maps
            if (CurrentMap != null && CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotInviteOnSoloMaps), ChatType.System);
                return;
            }

            PlayerObject player = Context.GetPlayer(name);

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotBeFound), name), ChatType.System);
                return;
            }
            if (player == this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotGroupSelf), ChatType.System);
                return;
            }

            if (!player.AllowGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotAllowGroup), name), ChatType.System);
                return;
            }

            if (player.GroupMembers != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyInAnotherGroup), name), ChatType.System);
                return;
            }

            if (player.GroupInvitation != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyReceivingInviteFromOtherPlayer), name), ChatType.System);
                return;
            }

            if (player.CurrentMap != null && player.CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapTargetCannotAccept, player.Name), ChatType.System);
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapCannotAccept), ChatType.System);
                return;
            }

            SwitchGroup(true);
            player.EmitView(new GroupInvitationView { Name = Name });
            player.GroupInvitation = this;
        }

        public void DelMember(string name)
        {
            if (GroupMembers == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGroup), ChatType.System);
                return;
            }
            if (GroupMembers[0] != this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                return;
            }

            PlayerObject player = null;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                if (string.Compare(GroupMembers[i].Name, name, StringComparison.OrdinalIgnoreCase) != 0) continue;
                player = GroupMembers[i];
                break;
            }

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInYourGroup), name), ChatType.System);
                return;
            }

            player.EmitView(new GroupEndedView());
            player.LeaveGroup(); // will enforce RG for self & others
        }

        public void GroupInvite(bool accept)
        {
            if (GroupInvitation == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInvitedToGroup), ChatType.System);
                return;
            }

            if (!accept)
            {
                GroupInvitation.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DeclinedGroupInvite), Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupMembers != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotJoinGroup), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.GroupMembers != null && GroupInvitation.GroupMembers[0] != GroupInvitation)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NoLongerGroupLeader), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.GroupMembers != null && GroupInvitation.GroupMembers.Count >= Globals.MaxGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GroupMaxMembers), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }
            if (!GroupInvitation.AllowGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInAllowGroup), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }
            if (GroupInvitation.Node == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNoLongerOnline), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.CurrentMap != null && GroupInvitation.CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapTargetCannotAccept, GroupInvitation.Name), ChatType.System);
                GroupInvitation.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapCannotAccept), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.GroupMembers == null)
            {
                GroupInvitation.GroupMembers = new List<PlayerObject> { GroupInvitation };
                GroupInvitation.EmitView(new GroupMemberAddedView { Name = GroupInvitation.Name });
                GroupInvitation.EmitView(new GroupMemberMapView { PlayerName = GroupInvitation.Name, PlayerMap = GroupInvitation.CurrentMap.Info.Title });
                GroupInvitation.EmitView(new GroupMemberLocationView { MemberName = GroupInvitation.Name, MemberLocation = GroupInvitation.CurrentLocation });
            }

            var joined = new GroupMemberAddedView { Name = Name };
            GroupMembers = GroupInvitation.GroupMembers;
            GroupInvitation = null;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject member = GroupMembers[i];

                member.EmitView(joined);
                EmitView(new GroupMemberAddedView { Name = member.Name });

                if (CurrentMap == member.CurrentMap && Functions.InRange(CurrentLocation, member.CurrentLocation, Globals.DataRange))
                {
                    byte time = Math.Min(byte.MaxValue, (byte)Math.Max(5, (RevTime - Context.Time) / 1000));

                    member.Enqueue(ObjectHealthPacket(time));
                    Enqueue(member.ObjectHealthPacket(time));

                    if (Hero != null)
                        member.Enqueue(Hero.ObjectHealthPacket(time));

                    if (member.Hero != null)
                        Enqueue(member.Hero.ObjectHealthPacket(time));

                    for (int j = 0; j < member.Pets.Count; j++)
                    {
                        MonsterObject pet = member.Pets[j];
                        Enqueue(pet.ObjectHealthPacket(time));
                    }
                }
            }

            GroupMembers.Add(this);

            for (int j = 0; j < Pets.Count; j++)
                Pets[j].BroadcastHealthChange();

            EmitView(joined);
            GroupMemberMapNameChanged();
            GetPlayerLocation();

            // --- Immediate RG sanity after join (both sides) ---
            for (int k = 0; k < GroupMembers.Count; k++)
            {
                var member = GroupMembers[k];
                if (member == null || member.IsGM) continue;
                if (member.CurrentMap?.Info?.RequiredGroup == true)
                    member.CheckGroupValidityOnMap(); // immediate; will return if still under-size on RG
            }
        }

        public void GroupMemberMapNameChanged()
        {
            if (GroupMembers == null) return;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject member = GroupMembers[i];
                member.EmitView(new GroupMemberMapView { PlayerName = Name, PlayerMap = CurrentMap.Info.Title });
                EmitView(new GroupMemberMapView { PlayerName = member.Name, PlayerMap = member.CurrentMap.Info.Title });
            }
            EmitView(new GroupMemberMapView { PlayerName = Name, PlayerMap = CurrentMap.Info.Title });
        }

        private void DisbandGroup(string reason = null)
        {
            var group = GroupMembers;
            if (group == null || group.Count == 0) return;

            // Snapshot so we can enforce after clearing
            var snapshot = group.ToList();

            // Break links first
            foreach (var member in snapshot)
            {
                if (member == null) continue;
                member.GroupMembers = null;
            }

            // Notify clients
            foreach (var member in snapshot)
            {
                if (member == null) continue;
                member.EmitView(new GroupEndedView());
                if (!string.IsNullOrEmpty(reason))
                    member.ReceiveChat(reason, ChatType.System);
            }

            // --- Immediate RG enforcement for all affected players on RG maps ---
            for (int i = 0; i < snapshot.Count; i++)
            {
                var m = snapshot[i];
                if (m == null || m.IsGM) continue;

                if (m.CurrentMap?.Info?.RequiredGroup == true)
                    m.CheckGroupValidityOnMap(); // immediate (no grace)
            }
        }
        private static bool MapHasGroupRequirement(Map map)
        {
            if (map?.Info == null) return false;
            // treat as restricted only if at least 2 are required
            return map.Info.RequiredGroup && map.Info.RequiredGroupSize >= 2;
        }

        private bool IsValidForGroupRequiredMap()
        {
            var info = CurrentMap?.Info;
            if (info == null) return true;
            if (!(info.RequiredGroup && info.RequiredGroupSize > 1)) return true;

            int requiredSize = Math.Max(2, info.RequiredGroupSize);
            int have = GroupMembers?.Count ?? 0;
            return have >= requiredSize;
        }

        private void ForceLeaveGroupRequiredMap()
        {
            if (IsGM || Node == null) return;

            Map targetMap = LastValidMap ?? Context.GetMap(BindMapIndex);
            Point targetLocation = LastValidLocation != Point.Empty ? LastValidLocation : BindLocation;

            // Fallbacks to ensure non-RG and valid point
            if (targetMap == null || targetMap.Info == null || targetMap.Info.RequiredGroup)
            {
                SetBind(); // ensures a sane, non-RG bind for your server
                targetMap = Context.GetMap(BindMapIndex);
                targetLocation = BindLocation;
            }
            if (targetMap == null || !targetMap.ValidPoint(targetLocation))
                targetLocation = new Point(targetMap.Width / 2, targetMap.Height / 2);

            Teleport(targetMap, targetLocation);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNoLongerMeetGroupRequirementsForMap), ChatType.System);
        }

        public void CheckGroupValidityOnMap()
        {
            if (IsGM) return;
            if (Node == null || CurrentMap == null) return;

            if (!CurrentMap.Info.RequiredGroup) return;

            int requiredSize = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
            int have = GroupMembers?.Count ?? 0;

            if (have < requiredSize)
                ForceLeaveGroupRequiredMap();
        }

        #endregion

        #region Heroes
        public void NewHero(C.NewHero p)
        {
            if (!Server.MirEnvir.Envir.Main.CanCreateHero(p, IsGM, out HeroCreationOutcome refused))
            {
                EmitView(new HeroCreationView { Outcome = refused });
                return;
            }

            int heroCount = Info.Heroes.Count(x => x != null);
            if (heroCount >= Info.MaximumHeroCount)
            {
                EmitView(new HeroCreationView { Outcome = HeroCreationOutcome.LimitReached });
                return;
            }

            bool passedItemCheck = true;
            ItemInfo itemInfo = Context.GetItemInfo(Settings.HeroSealItemName);
            if (itemInfo != null && FreeSpace(Info.Inventory) == 0)
                passedItemCheck = false;

            if (!passedItemCheck)
            {
                EmitView(new HeroCreationView { Outcome = HeroCreationOutcome.NoBagSpace });
                return;
            }

            var info = new HeroInfo(p);
            Context.RegisterHeroInfo(info);

            if (itemInfo != null)
            {
                UserItem item = Context.CreateFreshItem(itemInfo);
                item.AddedStats[Stat.Hero] = info.Index;
                GainItem(item);
            }
            else
                AddHero(info);

            EmitView(new HeroCreationView { Outcome = HeroCreationOutcome.Created });
        }
        public override void RefreshMaxExperience()
        {
            MaxExperience = Level < Settings.ExperienceList.Count ? Settings.ExperienceList[Level - 1] : 0;
        }
        public HeroObject GetHero()
        {
            if (HasHero && HeroSpawned)
                return Hero;

            return null;
        }

        public OperationResult SetAutoPotValue(Stat stat, uint value)
        {
            if (!HeroSpawned) return OperationResult.SilentFail(ItemActionReason.NoHeroSpawned);

            if (!Hero.AutoPot) return OperationResult.SilentFail(ItemActionReason.AutoPotDisabled);

            if (stat == Stat.HP)
                Hero.AutoHPPercent = (byte)Math.Min(99, value);
            else
                Hero.AutoMPPercent = (byte)Math.Min(99, value);

            // The echo carries the figure that was asked for, not the clamped one, so the adapter can
            // build it from the request. See docs/adr/0002-item-operations-return-outcomes.md.
            return OperationResult.Ok();
        }

        public OperationResult SetAutoPotItem(MirGridType grid, int itemIndex)
        {
            if (!HeroSpawned) return OperationResult.SilentFail(ItemActionReason.NoHeroSpawned);

            if (!Hero.AutoPot) return OperationResult.SilentFail(ItemActionReason.AutoPotDisabled);

            if (Context.GetItemInfo(itemIndex) == null)
                itemIndex = 0;

            if (grid == MirGridType.HeroHPItem)
                Hero.HPItemIndex = itemIndex;
            else
                Hero.MPItemIndex = itemIndex;

            return OperationResult.Ok(ItemEffect.AutoPotItemSet(this, grid, itemIndex));
        }

        public OperationResult SetHeroBehaviour(HeroBehaviour behaviour)
        {
            if (!HeroSpawned) return OperationResult.SilentFail(ItemActionReason.NoHeroSpawned);

            if (Info.HeroBehaviour == behaviour) return OperationResult.SilentFail(ItemActionReason.BehaviourUnchanged);

            Info.HeroBehaviour = behaviour;

            Hero.Target = null;
            Hero.SearchTime = 0;

            return OperationResult.Ok();
        }

        /// <summary>
        /// Rotates the hero roster. It returns nothing because it has no answer to give: the refusal
        /// never spoke, and what the client needs is three position-dependent state updates that have
        /// to interleave with the despawn and the summon they bracket. Returning them would send them
        /// after the summon, so this is one of the paths ADR-0011 describes even though it has a caller.
        /// </summary>
        public void ChangeHero(int index)
        {
            if (Info.Heroes.Length <= index) return;
            bool respawn = Info.HeroSpawned;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.None));
            }

            HeroInfo temp = Info.Heroes[index];
            Info.Heroes[index] = Info.Heroes[0];
            Info.Heroes[0] = temp;
            CurrentHero = Info.Heroes[0];

            EmitEffects(ItemEffect.HeroRosterRotated(this, index - 1));

            if (Info.Heroes[0] == null || !respawn)
            {
                EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.Unsummoned));
                return;
            }

            SummonHero();
        }
        #endregion

        #region Guilds

        public bool CreateGuild(string guildName)
        {
            if ((MyGuild != null) || (Info.GuildIndex != -1)) return false;
            if (Context.GetGuild(guildName) != null) return false;

            if (Info.Level < Settings.Guild_RequiredLevel)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LevelNotEnoughCreateGuild), Settings.Guild_RequiredLevel), ChatType.System);
                return false;
            }

            if (!Info.AccountInfo.AdminAccount && String.Equals(guildName, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCreateNewbieGuild), ChatType.System);
                return false;
            }

            if (!Info.AccountInfo.AdminAccount)
            {
                //check if we have the required items
                for (int i = 0; i < Settings.Guild_CreationCostList.Count; i++)
                {
                    GuildItemVolume Required = Settings.Guild_CreationCostList[i];
                    if (Required.Item == null)
                    {
                        if (Info.AccountInfo.Gold < Required.Amount)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.InsufficientGoldCreateGuild), Required.Amount), ChatType.System);
                            return false;
                        }
                    }
                    else
                    {
                        ushort count = (ushort)Math.Min(Required.Amount, ushort.MaxValue);

                        foreach (var item in Info.Inventory.Where(item => item != null && item.Info == Required.Item))
                        {
                            if ((Required.Item.Type == ItemType.Ore) && (item.CurrentDura / 1000 > Required.Amount))
                            {
                                count = 0;
                                break;
                            }
                            if (item.Count > count)
                                count = 0;
                            else
                                count = (ushort)(count - item.Count);
                            if (count == 0) break;
                        }
                        if (count != 0)
                        {
                            if (Required.Amount == 1)
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RequiredToCreateGuild), Required.Item.FriendlyName), ChatType.System);
                            else
                            {
                                if (Required.Item.Type == ItemType.Ore)
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemPurityRequiredForGuildCreation), Required.Item.FriendlyName, Required.Amount / 1000), ChatType.System);
                                else
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.InsufficientNeedCreateGuild), Required.Item.FriendlyName, Required.Amount), ChatType.System);
                            }
                            return false;
                        }
                    }
                }

                //take the required items
                for (int i = 0; i < Settings.Guild_CreationCostList.Count; i++)
                {
                    GuildItemVolume Required = Settings.Guild_CreationCostList[i];
                    if (Required.Item == null)
                    {
                        if (Info.AccountInfo.Gold >= Required.Amount)
                        {
                            Info.AccountInfo.Gold -= Required.Amount;
                            EmitEffects(ItemEffect.GoldSpent(this, Required.Amount));
                        }
                    }
                    else
                    {
                        ushort count = (ushort)Math.Min(Required.Amount, ushort.MaxValue);

                        for (int o = 0; o < Info.Inventory.Length; o++)
                        {
                            UserItem item = Info.Inventory[o];
                            if (item == null) continue;
                            if (item.Info != Required.Item) continue;

                            if ((Required.Item.Type == ItemType.Ore) && (item.CurrentDura / 1000 > Required.Amount))
                            {
                                EmitEffects(ItemEffect.ItemDeleted(this, item));
                                Info.Inventory[o] = null;
                                break;
                            }
                            if (count > item.Count)
                            {
                                EmitEffects(ItemEffect.ItemDeleted(this, item));
                                Info.Inventory[o] = null;
                                count -= item.Count;
                                continue;
                            }

                            EmitEffects(ItemEffect.ItemDeleted(this, item, (ushort)count));
                            if (count == item.Count)
                                Info.Inventory[o] = null;
                            else
                                item.Count -= (ushort)count;
                            break;
                        }
                    }
                }
                RefreshStats();
            }

            //make the guild
            var guildInfo = new GuildInfo(this, guildName);
            Context.RegisterGuildInfo(guildInfo);

            GuildObject guild = new GuildObject(guildInfo, Context);
            Info.GuildIndex = guildInfo.GuildIndex;

            MyGuild = guild;
            MyGuildRank = guild.FindRank(Name);
            GuildMembersChanged = true;
            GuildNoticeChanged = true;
            GuildCanRequestItems = true;

            //tell us we now have a guild
            BroadcastInfo();
            MyGuild.SendGuildStatus(this);

            return true;
        }

        public void EditGuildMember(string Name, string RankName, byte RankIndex, byte ChangeType)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                return;
            }
            switch (ChangeType)
            {
                case 0: //add member
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanRecruit))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedRecruitMembers), ChatType.System);
                        return;
                    }

                    if (Name == "") return;

                    PlayerObject player = Context.GetPlayer(Name);
                    if (player == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), Name), ChatType.System);
                        return;
                    }
                    if ((player.MyGuild != null) || (player.MyGuildRank != null) || (player.Info.GuildIndex != -1))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyInGuild), Name), ChatType.System);
                        return;
                    }
                    if (!player.EnableGuildInvite)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DisablingGuildInvites), Name), ChatType.System);
                        return;
                    }
                    if (player.PendingGuildInvite != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildInvitePending), Name), ChatType.System);
                        return;
                    }

                    if (MyGuild.IsAtWar())
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecruitDuringWar), ChatType.System);
                        return;
                    }

                    player.EmitView(new GuildInvitationView { Name = MyGuild.Name });
                    player.PendingGuildInvite = MyGuild;
                    break;
                case 1: //delete member
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanKick))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRemoveMembers), ChatType.System);
                        return;
                    }
                    if (Name == "") return;

                    if (!MyGuild.DeleteMember(this, Name))
                    {
                        return;
                    }
                    break;
                case 2: //promote member (and it'll auto create a new rank at bottom if the index > total ranks!)
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeOtherRank), ChatType.System);
                        return;
                    }
                    if (Name == "") return;
                    MyGuild.ChangeRank(this, Name, RankIndex, RankName);
                    break;
                case 3: //change rank name
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    if ((RankName == "") || (RankName.Length < 3))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RankNameTooShort), ChatType.System);
                        return;
                    }
                    if (RankName.Contains("\\") || RankName.Length > 20)
                    {
                        return;
                    }
                    if (!MyGuild.ChangeRankName(this, RankName, RankIndex))
                        return;
                    break;
                case 4: //new rank
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    if (MyGuild.Ranks.Count > 254)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreRankSlotsAvailable), ChatType.System);
                        return;
                    }
                    MyGuild.NewRank(this);
                    break;
                case 5: //change rank setting
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    int temp;

                    if (!int.TryParse(RankName, out temp))
                    {
                        return;
                    }
                    MyGuild.ChangeRankOption(this, RankIndex, temp, Name);
                    break;
            }
        }
        public void EditGuildNotice(List<string> notice)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                return;
            }
            if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeNotice))
            {

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNoticeChangeNotAllowed), ChatType.System);
                return;
            }
            if (notice.Count > 200)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNoticeMaxLines), ChatType.System);
                return;
            }
            MyGuild.NewNotice(notice);
        }
        public void GuildInvite(bool accept)
        {
            if (PendingGuildInvite == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNotInvited), ChatType.System);
                return;
            }
            if (!accept)
            {
                PendingGuildInvite = null;
                return;
            }
            if (!PendingGuildInvite.HasRoom())
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildInviteFull), PendingGuildInvite.Name), ChatType.System);
                return;
            }
            PendingGuildInvite.NewMember(this);
            Info.GuildIndex = PendingGuildInvite.Guildindex;
            MyGuild = PendingGuildInvite;
            MyGuildRank = PendingGuildInvite.FindRank(Name);
            GuildMembersChanged = true;
            GuildNoticeChanged = true;
            //tell us we now have a guild
            BroadcastInfo();
            MyGuild.SendGuildStatus(this);
            PendingGuildInvite = null;
            EnableGuildInvite = false;
            GuildCanRequestItems = true;
            //refresh guildbuffs
            RefreshStats();
            if (MyGuild.BuffList.Count > 0)
                EmitView(new GuildBuffListView { ActiveBuffs = MyGuild.BuffList });
        }
        public void RequestGuildInfo(byte Type)
        {
            if (MyGuild == null) return;
            if (MyGuildRank == null) return;
            switch (Type)
            {
                case 0://notice
                    if (GuildNoticeChanged)
                        EmitView(new GuildNoticeView { Notice = MyGuild.Info.Notice });
                    GuildNoticeChanged = false;
                    break;
                case 1://memberlist
                    if (GuildMembersChanged)
                        EmitView(new GuildMemberChangeView { Status = 255, Ranks = MyGuild.Ranks });
                    break;
            }
        }
        public void GuildNameReturn(string Name)
        {
            if (Name == "") CanCreateGuild = false;
            if (!CanCreateGuild) return;
            if ((Name.Length < 3) || (Name.Length > 20))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNameTooLong), ChatType.System);
                CanCreateGuild = false;
                return;
            }
            if (Name.Contains('\\'))
            {
                CanCreateGuild = false;
                return;
            }
            if (MyGuild != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyInGuild), ChatType.System);
                CanCreateGuild = false;
                return;
            }
            GuildObject guild = Context.GetGuild(Name);
            if (guild != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildAlreadyExists), Name), ChatType.System);
                CanCreateGuild = false;
                return;
            }

            CreateGuild(Name);
            CanCreateGuild = false;
        }
        public void GuildStorageGoldChange(byte type, uint amount)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotPartOfGuild), ChatType.System);
                return;
            }

            if (!InSafeZone)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseGuildStorageOutsideSafezones), ChatType.System);
                return;
            }

            if (type == 0)//donate
            {
                if (Account.Gold < amount)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientGold), ChatType.System);
                    return;
                }

                if ((MyGuild.Gold + (ulong)amount) > uint.MaxValue)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildGoldLimitReached), ChatType.System);
                    return;
                }

                Account.Gold -= amount;
                MyGuild.Gold += amount;
                EmitEffects(ItemEffect.GoldSpent(this, amount));
                MyGuild.SendView(new GuildStorageGoldView { Type = 0, Name = Info.Name, Amount = amount });
                MyGuild.NeedSave = true;
            }
            else
            {
                if (MyGuild.Gold < amount)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientGold), ChatType.System);
                    return;
                }

                if (!CanGainGold(amount))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GoldLimitReached), ChatType.System);
                    return;
                }

                if (MyGuildRank.Index != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientRank), ChatType.System);
                    return;
                }

                MyGuild.Gold -= amount;
                GainGold(amount);
                MyGuild.SendView(new GuildStorageGoldView { Type = 1, Name = Info.Name, Amount = amount });
                MyGuild.NeedSave = true;
            }
        }
        public OperationResult GuildStorageItemChange(byte type, int from, int to)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotPartOfGuild), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NotInGuild);
            }

            if (!InSafeZone && type != 3)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildStorageOutsideSafezone), ChatType.System);
                return OperationResult.Fail(ItemActionReason.GuildStorageOutsideSafeZone);
            }

            switch (type)
            {
                case 0://store
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanStoreItem))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoPermissionGuildStorage), ChatType.System);
                        return OperationResult.Fail(ItemActionReason.NoGuildStorageStorePermission);
                    }
                    if (from < 0 || from >= Info.Inventory.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (to < 0 || to >= MyGuild.StoredItems.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (Info.Inventory[from] == null)
                        return OperationResult.Fail(ItemActionReason.ItemNotFound);

                    if (Info.Inventory[from].Info.Bind.HasFlag(BindMode.DontStore))
                        return OperationResult.Fail(ItemActionReason.BindRestricted);

                    if (Info.Inventory[from].RentalInformation != null && Info.Inventory[from].RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))
                        return OperationResult.Fail(ItemActionReason.RentalRestricted);

                    if (MyGuild.StoredItems[to] != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TargetSlotNotEmpty), ChatType.System);
                        return OperationResult.Fail(ItemActionReason.StorageSlotOccupied);
                    }
                    MyGuild.StoredItems[to] = new GuildStorageItem() { Item = Info.Inventory[from], UserId = Info.Index };
                    Info.Inventory[from] = null;
                    RefreshBagWeight();
                    MyGuild.SendItemInfo(MyGuild.StoredItems[to].Item);
                    MyGuild.SendView(new GuildStorageItemView { Type = 0, User = Info.Index, Item = MyGuild.StoredItems[to], To = to, From = from });
                    MyGuild.NeedSave = true;
                    break;
                case 1://retrieve
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanRetrieveItem))
                    {
                        // Historically this one said its piece in chat and never answered the request.
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoPermissionGuildStorageRetrieve), ChatType.System);
                        return OperationResult.SilentFail(ItemActionReason.NoGuildStorageRetrievePermission);
                    }
                    if (from < 0 || from >= MyGuild.StoredItems.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (to < 0 || to >= Info.Inventory.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (Info.Inventory[to] != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TargetSlotNotEmpty), ChatType.System);
                        return OperationResult.Fail(ItemActionReason.StorageSlotOccupied);
                    }
                    if (MyGuild.StoredItems[from] == null)
                        return OperationResult.Fail(ItemActionReason.ItemNotFound);

                    if (MyGuild.StoredItems[from].Item.Info.Bind.HasFlag(BindMode.DontStore))
                        return OperationResult.Fail(ItemActionReason.BindRestricted);

                    Info.Inventory[to] = MyGuild.StoredItems[from].Item;
                    MyGuild.StoredItems[from] = null;
                    MyGuild.SendView(new GuildStorageItemView { Type = 1, User = Info.Index, To = to, From = from });
                    RefreshBagWeight();
                    MyGuild.NeedSave = true;
                    break;
                case 2: // Move Item
                    GuildStorageItem q = null;
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanStoreItem))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGuildStorageMovePermission), ChatType.System);
                        return OperationResult.Fail(ItemActionReason.NoGuildStorageMovePermission);
                    }
                    if (from < 0 || from >= MyGuild.StoredItems.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (to < 0 || to >= MyGuild.StoredItems.Length)
                        return OperationResult.Fail(ItemActionReason.InvalidStorageSlot);

                    if (MyGuild.StoredItems[from] == null)
                        return OperationResult.Fail(ItemActionReason.ItemNotFound);

                    if (MyGuild.StoredItems[from].Item.Info.Bind.HasFlag(BindMode.DontStore))
                        return OperationResult.Fail(ItemActionReason.BindRestricted);

                    if (MyGuild.StoredItems[to] != null)
                    {
                        q = MyGuild.StoredItems[to];
                    }
                    MyGuild.StoredItems[to] = MyGuild.StoredItems[from];
                    if (q != null) MyGuild.StoredItems[from] = q;
                    else MyGuild.StoredItems[from] = null;

                    MyGuild.SendItemInfo(MyGuild.StoredItems[to].Item);

                    if (MyGuild.StoredItems[from] != null) MyGuild.SendItemInfo(MyGuild.StoredItems[from].Item);

                    MyGuild.SendView(new GuildStorageItemView { Type = 2, User = Info.Index, Item = MyGuild.StoredItems[to], To = to, From = from });
                    MyGuild.NeedSave = true;
                    break;
                case 3://request list
                    if (!GuildCanRequestItems) return OperationResult.SilentFail(ItemActionReason.GuildStorageBusy);

                    GuildCanRequestItems = false;
                    for (int i = 0; i < MyGuild.StoredItems.Length; i++)
                    {
                        if (MyGuild.StoredItems[i] == null) continue;
                        UserItem item = MyGuild.StoredItems[i].Item;
                        if (item == null) continue;
                        //CheckItemInfo(item.Info);
                        CheckItem(item);
                    }
                    EmitView(new GuildStorageListView { Items = MyGuild.StoredItems });
                    break;
            }

            return OperationResult.Ok();
        }
        public void GuildWarReturn(string Name)
        {
            if (MyGuild == null || MyGuildRank != MyGuild.Ranks[0]) return;

            GuildObject enemyGuild = Context.GetGuild(Name);

            if (enemyGuild == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildNotFound), Name), ChatType.System);
                return;
            }

            if (MyGuild == enemyGuild)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarOwnGuild), ChatType.System);
                return;
            }

            if (enemyGuild.Name == Settings.NewbieGuild)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarNewPlayersGuild), ChatType.System);
                return;
            }

            if (MyGuild.WarringGuilds.Contains(enemyGuild))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyAtWarWithGuild), ChatType.System);
                return;
            }

            if (MyGuild.Gold < Settings.Guild_WarCost)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBankFundsInsufficient), ChatType.System);
                return;
            }

            if (MyGuild.GoToWar(enemyGuild))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouStartedWarWith), Name), ChatType.System);
                enemyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasStartedWar), MyGuild.Name), ChatType.System);

                MyGuild.Gold -= Settings.Guild_WarCost;
                MyGuild.SendView(new GuildStorageGoldView { Type = 2, Name = Info.Name, Amount = Settings.Guild_WarCost });
            }
        }

        public override bool AtWar(HumanObject attacker)
        {
            if (CurrentMap.Info.Fight) return true;

            if (MyGuild == null) return false;

            if (attacker is PlayerObject playerAttacker)
            {
                if (attacker == null || playerAttacker.MyGuild == null) return false;

                if (!MyGuild.WarringGuilds.Contains(playerAttacker.MyGuild)) return false;
            }

            return true;
        }
        protected override void CleanUp()
        {
            base.CleanUp();
            Account = null;
        }

        public void GuildBuffUpdate(byte type, int id)
        {
            if (MyGuild == null) return;
            if (MyGuildRank == null) return;
            if (id < 0) return;
            switch (type)
            {
                case 0://request info list
                    if (RequestedGuildBuffInfo) return;
                    EmitView(new GuildBuffListView { GuildBuffs = Settings.Guild_BuffList });
                    break;
                case 1://buy the buff
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanActivateBuff))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoCorrectGuildRank), ChatType.System);
                        return;
                    }
                    GuildBuffInfo BuffInfo = Context.FindGuildBuffInfo(id);
                    if (BuffInfo == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffNotExist), ChatType.System);
                        return;
                    }
                    if (MyGuild.GetBuff(id) != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffAlreadyObtained), ChatType.System);
                        return;
                    }
                    if (MyGuild.Info.Level < BuffInfo.LevelRequirement)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildLevelRequirementNotMet, BuffInfo.LevelRequirement), ChatType.System);
                        return;
                    }
                    if (MyGuild.Info.SparePoints < BuffInfo.PointsRequirement)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildSparePointsInsufficient, BuffInfo.PointsRequirement), ChatType.System);
                        return;
                    }
                    uint activationCost = 0;
                    bool requiresGold = BuffInfo.TimeLimit > 0 && BuffInfo.ActivationCost > 0;
                    if (requiresGold)
                    {
                        activationCost = (uint)BuffInfo.ActivationCost;
                        if (MyGuild.Gold < activationCost)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBankFundsInsufficient), ChatType.System);
                            return;
                        }
                    }
                    if (MyGuild.NewBuff(id))
                    {
                        bool hasPointCost = BuffInfo.PointsRequirement > 0;
                        if (requiresGold && hasPointCost)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessPointsGold, Name, BuffInfo.Name, BuffInfo.PointsRequirement, activationCost));
                        }
                        else if (requiresGold)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessGold, Name, BuffInfo.Name, activationCost));
                        }
                        else if (hasPointCost)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessPoints, Name, BuffInfo.Name, BuffInfo.PointsRequirement));
                        }
                        else
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessFree, Name, BuffInfo.Name));
                        }
                    }
                    break;
                case 2://activate the buff
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanActivateBuff))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IncorrectGuildRank), ChatType.System);
                        return;
                    }
                    GuildBuff Buff = MyGuild.GetBuff(id);
                    if (Buff == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffNotObtained), ChatType.System);
                        return;
                    }
                    if ((MyGuild.Gold < Buff.Info.ActivationCost) || (Buff.Active)) return;
                    MyGuild.ActivateBuff(id);
                    break;
            }
        }

        public void GetGuildTerritories(int page)
        {
            if (Dead) return;

            List<ClientGTMap> tempList = new List<ClientGTMap>();

            if (page < 0) return;

            var max = Math.Min(Context.GuildTerritoryCount, (page + 1) * 7);
            for (int i = page * 7; i < max; i++)
            {
                tempList.Add(Context.GuildTerritoryAt(i).ToClientGTMap());
            }

            EmitView(new GuildTerritoryPageView { Listings = tempList, Length = Context.GuildTerritoryCount });
        }

        public void PurchaseGuildTerritory(string owner)
        {
            var gt = Context.GuildTerritories.FirstOrDefault(x => x.Owner == owner);

            if (gt == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.OwnerGuildNotFound), ChatType.System);
                return;
            }

            if (gt.Price == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritoryNoLongerForSale), ChatType.System);
                return;
            }

            if (MyGuild == null || MyGuildRank.Index != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildLeaderToPurchaseTerritory), ChatType.System);
                return;
            }

            if (gt.Owner == MyGuild.Name)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyOwnTerritory), ChatType.System);
                return;
            }

            if (MyGuild.HasGT)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyOwnATerritory), ChatType.System);
                return;
            }

            if (MyGuild.Gold < gt.Price)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientFunds), ChatType.System);
                return;
            }

            MyGuild.Gold -= (uint)gt.Price;
            MyGuild.SendView(new GuildStorageGoldView { Type = 2, Amount = (uint)gt.Price });
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildTerritoryPurchaseProcess24Hrs), ChatType.System);

            GuildObject guild = Context.GetGuild(gt.Owner);
            if (guild != null)
            {
                guild.Gold += (uint)gt.Price;
                guild.SendView(new GuildStorageGoldView { Type = 3, Amount = (uint)gt.Price });
                guild.EndGT();
                guild.SendView(new SpeechView
                {
                    Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritorySold),
                    Type = ChatType.System
                });
            }

            MyGuild.GTIndex = gt.Index;
            MyGuild.GTRent = DateTime.Now.AddDays(Settings.GTDays + 1);
            MyGuild.GTBegin = DateTime.Now.AddDays(1);
            MyGuild.GTKey = Context.Random.Next(100, int.MaxValue - 100);
            MyGuild.GTPrice = 0;
            gt.Owner = MyGuild.Name;
            gt.Leader = MyGuild.Ranks[0].Members[0].Name;
            if (MyGuild.Ranks[0].Members.Count > 1)
                gt.Leader = MyGuild.Ranks[0].Members[1].Name;
            gt.Price = 0;
            gt.Key = MyGuild.GTKey;
            gt.Days = (Context.Now - MyGuild.GTRent).Days;
            gt.Begin = (MyGuild.GTBegin - Context.Now).Seconds;
        }
        #endregion

        #region Trading

        public OperationResult DepositTradeItem(int from, int to)
        {
            var reason = ItemTradeRules.CheckDeposit(Info.Inventory, from, Info.Trade, to);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem item = Info.Inventory[from];

            Info.Trade[to] = item;
            Info.Inventory[from] = null;

            RefreshBagWeight();
            var window = TradeWindowUpdate();

            Report.ItemMoved(item, MirGridType.Inventory, MirGridType.Trade, from, to);

            return OperationResult.Ok(window);
        }

        public OperationResult RetrieveTradeItem(int from, int to)
        {
            var reason = ItemTradeRules.CheckRetrieve(Info.Trade, from, Info.Inventory, to);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            UserItem item = Info.Trade[from];

            Info.Inventory[to] = item;
            Info.Trade[from] = null;

            RefreshBagWeight();
            var window = TradeWindowUpdate();

            Report.ItemMoved(item, MirGridType.Trade, MirGridType.Inventory, from, to);

            return OperationResult.Ok(window);
        }



        public OperationResult TradeRequest()
        {
            if (Context.Time < NextTradeTime) return OperationResult.SilentFail(ItemActionReason.TradeCooldown);

            NextTradeTime = Context.Time + Settings.TradeDelay;

            if (TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyTrading), ChatType.System);

                return OperationResult.Fail(ItemActionReason.AlreadyTrading);
            }

            Point target = Functions.PointMove(CurrentLocation, Direction, 1);

            //Off the map, or onto a wall: the original said nothing at all here
            if (!CurrentMap.ValidPoint(target)) return OperationResult.SilentFail(ItemActionReason.TradeTargetNotFound);

            Cell cell = CurrentMap.GetCell(target);

            if (cell.Objects == null || cell.Objects.Count == 0) return NotFacingTradeTarget();

            PlayerObject player = null;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Context.GetPlayer(ob.Name);
            }

            if (player == null) return NotFacingTradeTarget();

            if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation)) return NotFacingTradeTarget();

            if (player == this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotTradeWithSelf), ChatType.System);

                return OperationResult.Fail(ItemActionReason.CannotTradeWithSelf);
            }

            if (player.Dead || Dead)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotTradeWhenDead), ChatType.System);

                return OperationResult.Fail(ItemActionReason.PlayerDead);
            }

            if (player.TradeInvitation != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyHasTradeInvitation), player.Info.Name), ChatType.System);

                return OperationResult.Fail(ItemActionReason.TargetHasTradeInvitation);
            }

            if (!player.AllowTrade)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotAllowingTrade), player.Info.Name), ChatType.System);

                return OperationResult.Fail(ItemActionReason.TradeNotAllowed);
            }

            if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotInTradeRange), player.Info.Name), ChatType.System);

                return OperationResult.Fail(ItemActionReason.TradeNotInReach);
            }

            if (player.TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyTrading), player.Info.Name), ChatType.System);

                return OperationResult.Fail(ItemActionReason.PartnerAlreadyTrading);
            }

            player.TradeInvitation = this;

            return OperationResult.Ok(ItemEffect.TradeRequested(player, this));
        }

        /// <summary>Four different reasons to look somewhere else, one message for all of them.</summary>
        private OperationResult NotFacingTradeTarget()
        {
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceToTrade), ChatType.System);

            return OperationResult.Fail(ItemActionReason.NotFacingTradeTarget);
        }
        public OperationResult TradeReply(bool accept)
        {
            if (TradeInvitation == null || TradeInvitation.Info == null)
            {
                TradeInvitation = null;

                return OperationResult.Fail(ItemActionReason.NoTradeInvitation);
            }

            var invited = TradeInvitation;

            if (!accept)
            {
                invited.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRefusedTrade), Info.Name), ChatType.System);
                TradeInvitation = null;

                return OperationResult.Fail(ItemActionReason.TradeDeclined);
            }

            if (TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyTrading), ChatType.System);
                TradeInvitation = null;

                return OperationResult.Fail(ItemActionReason.AlreadyTrading);
            }

            if (invited.TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyTrading), invited.Info.Name), ChatType.System);
                TradeInvitation = null;

                return OperationResult.Fail(ItemActionReason.PartnerAlreadyTrading);
            }

            TradePartner = invited;
            invited.TradePartner = this;
            TradeInvitation = null;

            // Both sides are told, each with the name of the other.
            return OperationResult.Ok(
                ItemEffect.TradeAccepted(this, invited),
                ItemEffect.TradeAccepted(invited, this));
        }
        public OperationResult TradeGold(uint amount)
        {
            TradeUnlock();

            var reason = ItemTradeRules.CheckGoldDeposit(amount, TradeGoldAmount, Account?.Gold ?? 0, TradePartner != null);

            if (reason != ItemActionReason.None) return OperationResult.Fail(reason);

            TradeGoldAmount += amount;
            Account.Gold -= amount;

            return OperationResult.Ok();
        }
        /// <summary>
        /// My half of the table changed, so the other side has to be shown the whole grid again.
        /// Returns what that side must be told, and nothing when there is nobody to tell: this is a
        /// consequence of an operation that already succeeded, not an outcome that can be refused.
        /// </summary>
        private ItemEffect[] TradeWindowUpdate()
        {
            TradeUnlock();

            if (TradePartner == null) return Array.Empty<ItemEffect>();

            for (int i = 0; i < Info.Trade.Length; i++)
            {
                UserItem u = Info.Trade[i];
                if (u == null) continue;

                //The other client may not know this item type yet
                TradePartner.CheckItem(u);
            }

            return new[] { ItemEffect.TradeWindowChanged(TradePartner, Info.Trade) };
        }

        /// <summary>
        /// Applies effects that have no caller to return to. The lifecycle paths — logging out,
        /// moving, teleporting, dying — are handed nothing back by their callers, so they say what
        /// happened themselves. The presenter is still the only place an outgoing packet is named.
        /// See docs/adr/0011-effects-without-a-caller.md.
        /// </summary>
        protected void EmitEffects(params ItemEffect[] effects)
        {
            if (effects == null) return;

            foreach (var effect in effects) ItemEffectPresenter.Apply(effect);
        }

        /// <summary>
        /// Publishes a view — state the client draws, with no outcome to report. The object model says
        /// when it changed and what it now holds; the presenter is still the only place the packet is
        /// named. See docs/adr/0013-views-are-pushed.md.
        /// </summary>
        protected void EmitView(MarketView view)
        {
            ViewPresenter.Market(this, view);
        }

        protected void EmitView(MarketPageView view)
        {
            ViewPresenter.MarketPage(this, view);
        }

        protected void EmitView(StorageView view)
        {
            ViewPresenter.Storage(this, view);
        }

        protected void EmitView(StorageSizeView view)
        {
            ViewPresenter.StorageSize(this, view);
        }

        protected void EmitView(MailView view)
        {
            ViewPresenter.Mail(this, view);
        }

        protected void EmitView(LoverView view)
        {
            ViewPresenter.Lover(this, view);
        }

        protected void EmitView(MentorView view)
        {
            ViewPresenter.Mentor(this, view);
        }

        protected void EmitView(FishingView view)
        {
            ViewPresenter.Fishing(this, view);
        }

        protected void EmitView(GroupEnabledView view)
        {
            ViewPresenter.GroupEnabled(this, view);
        }

        protected void EmitView(GroupEndedView view)
        {
            ViewPresenter.GroupEnded(this, view);
        }

        protected void EmitView(GroupMemberAddedView view)
        {
            ViewPresenter.GroupMemberAdded(this, view);
        }

        protected void EmitView(GroupMemberRemovedView view)
        {
            ViewPresenter.GroupMemberRemoved(this, view);
        }

        protected void EmitView(GroupInvitationView view)
        {
            ViewPresenter.GroupInvitation(this, view);
        }

        protected void EmitView(GroupMemberMapView view)
        {
            ViewPresenter.GroupMemberMap(this, view);
        }

        protected void EmitView(GroupMemberLocationView view)
        {
            ViewPresenter.GroupMemberLocation(this, view);
        }

        protected void EmitView(GuildStorageListView view)
        {
            ViewPresenter.GuildStorageList(this, view);
        }

        protected void EmitView(GuildInvitationView view)
        {
            ViewPresenter.GuildInvitation(this, view);
        }

        protected void EmitView(GuildBuffListView view)
        {
            ViewPresenter.GuildBuffList(this, view);
        }

        protected void EmitView(GuildNoticeView view)
        {
            ViewPresenter.GuildNotice(this, view);
        }

        protected void EmitView(GuildMemberChangeView view)
        {
            ViewPresenter.GuildMemberChange(this, view);
        }

        protected void EmitView(GuildTerritoryPageView view)
        {
            ViewPresenter.GuildTerritoryPage(this, view);
        }

        protected void EmitView(MarriageRequestView view)
        {
            ViewPresenter.MarriageRequest(this, view);
        }

        protected void EmitView(DivorceRequestView view)
        {
            ViewPresenter.DivorceRequest(this, view);
        }

        protected void EmitView(OutputMessageView view)
        {
            ViewPresenter.OutputMessage(this, view);
        }

        protected void EmitView(QuestItemRemovedView view)
        {
            ViewPresenter.QuestItemRemoved(this, view);
        }

        protected void EmitView(SharedQuestView view)
        {
            ViewPresenter.SharedQuest(this, view);
        }

        protected void EmitView(QuestUpdateView view)
        {
            ViewPresenter.QuestUpdate(this, view);
        }

        protected void EmitView(QuestLogView view)
        {
            ViewPresenter.QuestLog(this, view);
        }

        protected void EmitView(GameShopStockView view)
        {
            ViewPresenter.GameShopStock(this, view);
        }

        protected void EmitView(GameShopInfoView view)
        {
            ViewPresenter.GameShopInfo(this, view);
        }

        protected void EmitView(SpellToggleView view)
        {
            ViewPresenter.SpellToggle(this, view);
        }

        protected void EmitView(SpeechView view)
        {
            ViewPresenter.Speech(this, view);
        }

        protected void EmitView(ObjectSpeechView view)
        {
            ViewPresenter.ObjectSpeech(this, view);
        }

        protected void EmitView(ChatItemView view)
        {
            ViewPresenter.ChatItem(this, view);
        }

        protected void EmitView(UserLocationView view)
        {
            ViewPresenter.UserLocation(this, view);
        }

        protected void EmitView(TimerSetView view)
        {
            ViewPresenter.TimerSet(this, view);
        }

        protected void EmitView(TimerExpiredView view)
        {
            ViewPresenter.TimerExpired(this, view);
        }

        protected void EmitView(CompassView view)
        {
            ViewPresenter.Compass(this, view);
        }

        protected void EmitView(ExperienceGainedView view)
        {
            ViewPresenter.ExperienceGained(this, view);
        }

        protected void EmitView(LevelChangedView view)
        {
            ViewPresenter.LevelChanged(this, view);
        }

        protected void EmitView(MagicLeveledView view)
        {
            ViewPresenter.MagicLeveled(this, view);
        }

        protected void EmitView(AllowObserveView view)
        {
            ViewPresenter.AllowObserve(this, view);
        }

        protected void EmitView(MagicRemovedView view)
        {
            ViewPresenter.MagicRemoved(this, view);
        }

        protected void EmitView(QuestItemGainedView view)
        {
            ViewPresenter.QuestItemGained(this, view);
        }

        protected void EmitView(DoorView view)
        {
            ViewPresenter.Door(this, view);
        }

        protected void EmitView(MapChangedView view)
        {
            ViewPresenter.MapChanged(this, view);
        }

        protected void EmitView(StartGameView view)
        {
            ViewPresenter.StartGame(this, view);
        }

        protected void EmitView(NoticeView view)
        {
            ViewPresenter.Notice(this, view);
        }

        protected void EmitView(TimeOfDayView view)
        {
            ViewPresenter.TimeOfDay(this, view);
        }

        protected void EmitView(AttackModeView view)
        {
            ViewPresenter.AttackMode(this, view);
        }

        protected void EmitView(PetModeView view)
        {
            ViewPresenter.PetMode(this, view);
        }

        protected void EmitView(DefaultNPCView view)
        {
            ViewPresenter.DefaultNPC(this, view);
        }

        protected void EmitView(RevivedView view)
        {
            ViewPresenter.Revived(this, view);
        }

        protected void EmitView(UnlockHeroAutoPotView view)
        {
            ViewPresenter.UnlockHeroAutoPot(this, view);
        }

        protected void EmitView(QuestInfoView view) => ViewPresenter.QuestInfo(this, view);

        protected void EmitView(RecipeInfoView view) => ViewPresenter.RecipeInfo(this, view);

        protected void EmitView(WorldMapSetupView view) => ViewPresenter.WorldMapSetup(this, view);

        protected void EmitView(NewMapInfoView view) => ViewPresenter.NewMapInfo(this, view);

        protected void EmitView(NPCUpdateView view) => ViewPresenter.NPCUpdate(this, view);

        protected void EmitView(UserNameView view) => ViewPresenter.UserName(this, view);

        protected void EmitView(AwakeningMaterialsView view) => ViewPresenter.AwakeningMaterials(this, view);

        protected void EmitView(FriendListView view) => ViewPresenter.FriendList(this, view);

        protected void EmitView(RentedItemsView view) => ViewPresenter.RentedItems(this, view);

        protected void EmitView(HeroInfoView view) => ViewPresenter.HeroInfo(this, view);

        protected void EmitView(NPCGoodsView view) => ViewPresenter.NPCGoods(this, view);

        protected void EmitView(IntelligentCreatureRenameView view) => ViewPresenter.IntelligentCreatureRename(this, view);

        protected void EmitView(IntelligentCreatureListView view) => ViewPresenter.IntelligentCreatureList(this, view);

        protected void EmitView(ManageHeroesView view) => ViewPresenter.ManageHeroes(this, view);

        protected void EmitView(MentorRequestView view) => ViewPresenter.MentorRequest(this, view);

        protected void EmitView(SearchMapResultView view) => ViewPresenter.SearchMapResult(this, view);

        protected void EmitView(DeathView view) => ViewPresenter.Death(this, view);
        protected void EmitView(HeroCreationView view) => ViewPresenter.HeroCreation(this, view);
        protected void EmitView(InventorySizeView view) => ViewPresenter.InventorySize(this, view);

        /// <summary>
        /// The screen after a map change. Two places sent the same eleven fields, so the list lives
        /// here once. See docs/adr/0013-views-are-pushed.md.
        /// </summary>
        MapChangedView BuildMapChangedView()
        {
            return new MapChangedView
            {
                MapIndex = CurrentMap.Info.Index,
                FileName = CurrentMap.Info.FileName,
                Title = CurrentMap.Info.Title,
                Weather = CurrentMap.Info.WeatherParticles,
                MiniMap = CurrentMap.Info.MiniMap,
                BigMap = CurrentMap.Info.BigMap,
                Lights = CurrentMap.Info.Light,
                Location = CurrentLocation,
                Direction = Direction,
                MapDarkLight = CurrentMap.Info.MapDarkLight,
                Music = CurrentMap.Info.Music
            };
        }

        public void TradeUnlock()
        {
            TradeLocked = false;

            if (TradePartner != null)
            {
                TradePartner.TradeLocked = false;
            }
        }

        public OperationResult TradeConfirm(bool confirm)
        {
            if (!confirm)
            {
                TradeLocked = false;

                return OperationResult.Fail(ItemActionReason.TradeNotConfirmed);
            }

            if (TradePartner == null)
            {
                TradeCancel();

                return OperationResult.Fail(ItemActionReason.NoTradePartner);
            }

            if (!Functions.InRange(TradePartner.CurrentLocation, CurrentLocation, Globals.DataRange) || TradePartner.CurrentMap != CurrentMap ||
                !Functions.FacingEachOther(Direction, CurrentLocation, TradePartner.Direction, TradePartner.CurrentLocation))
            {
                TradeCancel();

                return OperationResult.Fail(ItemActionReason.TradeNotInReach);
            }

            TradeLocked = true;

            if (!TradePartner.TradeLocked)
            {
                TradePartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerWaitingConfirmTrade), Info.Name), ChatType.System);

                return OperationResult.Fail(ItemActionReason.WaitingForPartner);
            }

            PlayerObject[] TradePair = new PlayerObject[2] { TradePartner, this };

            for (int p = 0; p < 2; p++)
            {
                int o = p == 0 ? 1 : 0;

                if (!TradePair[o].CanGainItems(TradePair[p].Info.Trade))
                {
                    TradePair[p].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TradingPartnerCannotAcceptAllItems), ChatType.System);
                    TradePair[o].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableAcceptAllItems), ChatType.System);

                    TradeUnlock();

                    return OperationResult.Fail(ItemActionReason.PartnerCannotAcceptItems,
                        ItemEffect.TradeUnlocked(TradePair[0]),
                        ItemEffect.TradeUnlocked(TradePair[1]));
                }

                if (!TradePair[o].CanGainGold(TradePair[p].TradeGoldAmount))
                {
                    TradePair[p].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PartnerCannotAcceptMoreGold), ChatType.System);
                    TradePair[o].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableAcceptMoreGold), ChatType.System);

                    TradeUnlock();

                    return OperationResult.Fail(ItemActionReason.PartnerCannotAcceptGold,
                        ItemEffect.TradeUnlocked(TradePair[0]),
                        ItemEffect.TradeUnlocked(TradePair[1]));
                }
            }

            for (int p = 0; p < 2; p++)
            {
                int o = p == 0 ? 1 : 0;

                for (int i = 0; i < TradePair[p].Info.Trade.Length; i++)
                {
                    UserItem u = TradePair[p].Info.Trade[i];

                    if (u == null) continue;

                    TradePair[o].GainItem(u);
                    TradePair[p].Info.Trade[i] = null;

                    Report.ItemMoved(u, MirGridType.Trade, MirGridType.Inventory, i, -99, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TradeFromTo), TradePair[p].Name, TradePair[o].Name));
                }

                if (TradePair[p].TradeGoldAmount > 0)
                {
                    Report.GoldChanged(TradePair[p].TradeGoldAmount, true, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TradeFromTo), TradePair[p].Name, TradePair[o].Name));

                    TradePair[o].GainGold(TradePair[p].TradeGoldAmount);
                    TradePair[p].TradeGoldAmount = 0;
                }

                TradePair[p].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TradeSuccessful), ChatType.System);

                TradePair[p].TradeLocked = false;
                TradePair[p].TradePartner = null;
            }

            return OperationResult.Ok(
                ItemEffect.TradeConfirmed(TradePair[0]),
                ItemEffect.TradeConfirmed(TradePair[1]));
        }
        public void TradeCancel()
        {
            TradeUnlock();

            if (TradePartner == null)
            {
                return;
            }

            PlayerObject[] TradePair = new PlayerObject[2] { TradePartner, this };

            for (int p = 0; p < 2; p++)
            {
                if (TradePair[p] != null)
                {
                    for (int t = 0; t < TradePair[p].Info.Trade.Length; t++)
                    {
                        UserItem temp = TradePair[p].Info.Trade[t];

                        if (temp == null) continue;

                        if (FreeSpace(TradePair[p].Info.Inventory) < 1)
                        {
                            TradePair[p].GainItemMail(temp, 1);
                            Report.ItemMailed(temp, temp.Count, 1);

                            EmitEffects(ItemEffect.ItemDeleted(TradePair[p], temp));
                            TradePair[p].Info.Trade[t] = null;
                            continue;
                        }

                        for (int i = 0; i < TradePair[p].Info.Inventory.Length; i++)
                        {
                            if (TradePair[p].Info.Inventory[i] != null) continue;

                            //Put item back in inventory
                            if (TradePair[p].CanGainItem(temp))
                            {
                                var returned = TradePair[p].RetrieveTradeItem(t, i);

                                // Not a client request, so there is no echo for the adapter to build
                                // from: the two slots are known right here, and without them the owner
                                // never learns where the item went.
                                if (returned.Success)
                                    EmitEffects(ItemEffect.TradeItemReturned(TradePair[p], t, i));
                            }
                            else //Send item to mailbox if it can no longer be stored
                            {
                                TradePair[p].GainItemMail(temp, 1);
                                Report.ItemMailed(temp, temp.Count, 1);

                                EmitEffects(ItemEffect.ItemDeleted(TradePair[p], temp));
                            }

                            TradePair[p].Info.Trade[t] = null;

                            break;
                        }
                    }

                    //Put back deposited gold
                    if (TradePair[p].TradeGoldAmount > 0)
                    {
                        Report.GoldChanged(TradePair[p].TradeGoldAmount, false);

                        TradePair[p].GainGold(TradePair[p].TradeGoldAmount);
                        TradePair[p].TradeGoldAmount = 0;
                    }

                    TradePair[p].TradeLocked = false;
                    TradePair[p].TradePartner = null;

                    EmitEffects(ItemEffect.TradeCancelled(TradePair[p]));
                }
            }
        }

        #endregion        

        #region Fishing

        public void FishingCast(bool cast, bool cancel = false)
        {
            UserItem rod = Info.Equipment[(int)EquipmentSlot.Weapon];

            byte flexibilityStat = 0;
            sbyte successStat = 0;
            byte nibbleMin = 0, nibbleMax = 0;
            byte failedAddSuccessMin = 0, failedAddSuccessMax = 0;
            FishingProgressMax = Settings.FishingAttempts;//30;

            if (rod == null || !rod.Info.IsFishingRod || rod.CurrentDura == 0)
            {
                Fishing = false;
                return;
            }

            Point fishingPoint = Functions.PointMove(CurrentLocation, Direction, 3);

            if (fishingPoint.X < 0 || fishingPoint.Y < 0 || CurrentMap.Width < fishingPoint.X || CurrentMap.Height < fishingPoint.Y)
            {
                Fishing = false;
                return;
            }

            Cell fishingCell = CurrentMap.Cells[fishingPoint.X, fishingPoint.Y];

            if (fishingCell.FishingAttribute < 0)
            {
                Fishing = false;
                return;
            }

            flexibilityStat = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, flexibilityStat + rod.Info.Stats[Stat.CriticalRate])));
            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + rod.Info.Stats[Stat.MaxAC])));

            if (cast)
            {
                DamageItem(rod, 1, true);
            }

            UserItem hook = rod.Slots[(int)FishingSlot.Hook];

            if (hook == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedHook), ChatType.System);
                return;
            }
            else
            {
                DamagedFishingItem(FishingSlot.Hook, 1);
            }

            foreach (UserItem temp in rod.Slots)
            {
                if (temp == null) continue;

                ItemInfo realItem = Context.GetRealItem(temp.Info, Info.Level, Info.Class);

                switch (realItem.Type)
                {
                    case ItemType.Hook:
                        {
                            flexibilityStat = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, flexibilityStat + temp.AddedStats[Stat.CriticalRate] + realItem.Stats[Stat.CriticalRate])));
                        }
                        break;
                    case ItemType.Float:
                        {
                            nibbleMin = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, nibbleMin + realItem.Stats[Stat.MinAC])));
                            nibbleMax = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, nibbleMax + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Bait:
                        {
                            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Finder:
                        {
                            failedAddSuccessMin = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, failedAddSuccessMin + realItem.Stats[Stat.MinAC])));
                            failedAddSuccessMax = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, failedAddSuccessMax + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Reel:
                        {
                            FishingAutoReelChance = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, FishingAutoReelChance + realItem.Stats[Stat.MaxMAC])));
                            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    default:
                        break;
                }
            }

            FishingNibbleChance = 5 + Context.Random.Next(nibbleMin, nibbleMax);

            if (cast) FishingChance = Settings.FishingSuccessStart + (int)successStat + (FishingChanceCounter != 0 ? Context.Random.Next(failedAddSuccessMin, failedAddSuccessMax) : 0) + (FishingChanceCounter * Settings.FishingSuccessMultiplier); //10 //10
            if (FishingChanceCounter != 0) DamagedFishingItem(FishingSlot.Finder, 1);
            FishingChance += Stats[Stat.FishRatePercent];

            FishingChance = Math.Min(100, Math.Max(0, FishingChance));
            FishingNibbleChance = Math.Min(100, Math.Max(0, FishingNibbleChance));
            FishingAutoReelChance = Math.Min(100, Math.Max(0, FishingAutoReelChance));

            FishingTime = Context.Time + FishingCastDelay + Settings.FishingDelay;

            if (cast)
            {
                if (Fishing) return;

                _fishCounter = 0;
                FishFound = false;

                UserItem item = GetBait(1);

                if (item == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedBait), ChatType.System);
                    return;
                }

                ConsumeItem(item, 1);
                Fishing = true;
            }
            else
            {
                if (!Fishing)
                {
                    EmitView(BuildFishingView());
                    return;
                }

                Fishing = false;

                if (FishingProgress > 99)
                {
                    FishingChanceCounter++;
                }

                if (FishFound)
                {
                    int getChance = FishingChance + Context.Random.Next(10, 24) + (FishingProgress > 50 ? flexibilityStat / 2 : 0);
                    getChance = Math.Min(100, Math.Max(0, getChance));

                    if (Context.Random.Next(0, 100) <= getChance)
                    {
                        FishingChanceCounter = 0;

                        UserItem dropItem = null;
                        UserItem reel = rod.Slots[(int)FishingSlot.Reel];

                        foreach (DropInfo drop in Context.FishingDrops.Where(x => x.Type == fishingCell.FishingAttribute))
                        {
                            var reward = drop.AttemptDrop(EXPOwner?.Stats[Stat.ItemDropRatePercent] ?? 0, EXPOwner?.Stats[Stat.GoldDropRatePercent] ?? 0);

                            if (reward != null)
                            {
                                foreach (var dropitems in reward.Items)
                                {
                                    dropItem = Context.CreateDropItem(drop.Item);
                                    break;
                                }
                            }
                        }

                        if (dropItem == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FishGotAway), ChatType.System);
                        }
                        else if (FreeSpace(Info.Inventory) < 1)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBagSpace), ChatType.System);
                            cancel = true;
                        }
                        else
                        {
                            GainItem(dropItem);
                            Report.ItemChanged(dropItem, dropItem.Count, 2);
                        }

                        if (Context.Random.Next(100 - Settings.FishingMobSpawnChance) == 0)
                        {
                            MonsterObject mob = MonsterObject.GetMonster(Context.GetMonsterInfo(Settings.FishingMonster));

                            if (mob == null) return;

                            mob.Spawn(CurrentMap, Back);
                        }

                        DamagedFishingItem(FishingSlot.Reel, 1);

                        if (!FishingAutocast || (FishingAutocast && reel.CurrentDura == 0))
                        {
                            cancel = true;
                        }
                    }
                    else
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FishGotAway), ChatType.System);
                    }
                }

                FishFound = false;
                FishFirstFound = false;
            }

            var fishingLine = BuildFishingView();

            EmitView(fishingLine);
            BroadcastView(fishingLine);

            if (FishingAutocast && !cast && !cancel)
            {
                FishingTime = Context.Time + (FishingCastDelay * 2);
                FishingFoundTime = Context.Time;
                FishingAutoReelChance = 0;
                FishingNibbleChance = 0;
                FishFirstFound = false;

                FishingCast(true);
            }
        }
        public void FishingChangeAutocast(bool autoCast)
        {
            UserItem rod = Info.Equipment[(int)EquipmentSlot.Weapon];

            if (rod == null || !rod.Info.IsFishingRod) return;

            UserItem reel = rod.Slots[(int)FishingSlot.Reel];

            if (reel == null)
            {
                FishingAutocast = false;
                return;
            }

            FishingAutocast = autoCast;
        }
        public void UpdateFish()
        {
            if (FishFound != true && FishFirstFound != true)
            {
                FishFound = Context.Random.Next(0, 100) <= FishingNibbleChance;
                FishingFoundTime = FishFound ? Context.Time + 3000 : Context.Time;

                if (FishFound)
                {
                    FishFirstFound = true;
                    DamagedFishingItem(FishingSlot.Float, 1);
                }
            }
            else
            {
                if (FishingAutoReelChance != 0 && Context.Random.Next(0, 100) <= FishingAutoReelChance)
                {
                    FishingCast(false);
                }
            }

            if (FishingFoundTime < Context.Time)
                FishFound = false;

            FishingTime = Context.Time + FishingDelay;

            EmitView(BuildFishingView());

            if (FishingProgress > 100)
            {
                FishingCast(false);
            }
        }
        /// <summary>
        /// The fishing line as it stands now. It also rolls the progress figure forward, which is why
        /// it is a builder rather than a property read.
        /// </summary>
        FishingView BuildFishingView()
        {
            FishingProgress = _fishCounter > 0 ? (int)(((decimal)_fishCounter / FishingProgressMax) * 100) : 0;

            return new FishingView
            {
                ObjectID = ObjectID,
                Fishing = Fishing,
                ProgressPercent = FishingProgress,
                ChancePercent = FishingChance,
                FishingPoint = Functions.PointMove(CurrentLocation, Direction, 3),
                FoundFish = FishFound
            };
        }

        #endregion

        #region Quests

        public void AcceptQuest(int index)
        {
            bool canAccept = true;

            if (CurrentQuests.Exists(e => e.Index == index)) return; //e.Info.NpcIndex == npcIndex && 

            QuestInfo info = Context.GetQuestInfo(index);
            if (info == null || Dead) return;

            NPCObject npc = null;

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (CurrentMap.NPCs[i].ObjectID != info.NpcIndex) continue;

                if (!Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange)) break;
                npc = CurrentMap.NPCs[i];
                break;
            }
            if (npc == null || !npc.VisibleLog.TryGetValue(Info.Index, out bool visible) || !visible || !npc.Visible) return;

            if (!info.CanAccept(this))
            {
                canAccept = false;
            }

            if (CurrentQuests.Count >= Globals.MaxConcurrentQuests)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumQuestsTaken), ChatType.System);
                return;
            }

            if (CompletedQuests.Contains(index))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.QuestAlreadyCompleted), ChatType.System);
                return;
            }

            //check previous chained quests have been completed
            QuestInfo tempInfo = info;
            while (tempInfo != null && tempInfo.RequiredQuest != 0)
            {
                if (!CompletedQuests.Contains(tempInfo.RequiredQuest))
                {
                    canAccept = false;
                    break;
                }

                tempInfo = Context.GetQuestInfo(tempInfo.RequiredQuest);
            }

            if (!canAccept)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotAcceptQuest), ChatType.System);
                return;
            }

            if (info.CarryItems.Count > 0)
            {
                foreach (QuestItemTask carryItem in info.CarryItems)
                {
                    ushort count = carryItem.Count;

                    while (count > 0)
                    {
                        UserItem item = Context.CreateFreshItem(carryItem.Item);

                        if (item.Info.StackSize > count)
                        {
                            item.Count = count;
                            count = 0;
                        }
                        else
                        {
                            count -= item.Info.StackSize;
                            item.Count = item.Info.StackSize;
                        }

                        if (!CanGainQuestItem(item))
                        {
                            RecalculateQuestBag();
                            return;
                        }

                        GainQuestItem(item);

                        Report.ItemChanged(item, item.Count, 2);
                    }
                }
            }

            QuestProgressInfo quest = new QuestProgressInfo(index);

            quest.Init(this);

            SendUpdateQuest(quest, QuestState.Add, true);

            CallDefaultNPC(DefaultNPCType.OnAcceptQuest, index);
        }

        public void FinishQuest(int questIndex, int selectedItemIndex = -1)
        {
            QuestProgressInfo quest = CurrentQuests.FirstOrDefault(e => e.Info.Index == questIndex);

            if (quest == null || !quest.Completed) return;

            NPCObject npc = null;

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (CurrentMap.NPCs[i].ObjectID != quest.Info.FinishNpcIndex) continue;

                if (!Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange)) break;
                npc = CurrentMap.NPCs[i];
                break;
            }
            if (npc == null || !npc.VisibleLog.TryGetValue(Info.Index, out bool visible) || !visible || !npc.Visible) return;

            List<UserItem> rewardItems = new List<UserItem>();

            foreach (var reward in quest.Info.FixedRewards)
            {
                ushort count = reward.Count;

                UserItem rewardItem;

                while (count > 0)
                {
                    rewardItem = Context.CreateFreshItem(reward.Item);
                    if (reward.Item.StackSize >= count)
                    {
                        rewardItem.Count = count;
                        count = 0;
                    }
                    else
                    {
                        rewardItem.Count = reward.Item.StackSize;
                        count -= reward.Item.StackSize;
                    }

                    rewardItems.Add(rewardItem);
                }
            }

            if (selectedItemIndex >= 0)
            {
                for (int i = 0; i < quest.Info.SelectRewards.Count; i++)
                {
                    if (selectedItemIndex != i) continue;

                    ushort count = quest.Info.SelectRewards[i].Count;
                    UserItem rewardItem;

                    while (count > 0)
                    {
                        rewardItem = Context.CreateFreshItem(quest.Info.SelectRewards[i].Item);
                        if (quest.Info.SelectRewards[i].Item.StackSize >= count)
                        {
                            rewardItem.Count = count;
                            count = 0;
                        }
                        else
                        {
                            rewardItem.Count = quest.Info.SelectRewards[i].Item.StackSize;
                            count -= quest.Info.SelectRewards[i].Item.StackSize;
                        }

                        rewardItems.Add(rewardItem);
                    }
                }
            }

            if (!CanGainItems(rewardItems.ToArray()))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotHandInQuestBagFull), ChatType.System);
                return;
            }

            if (quest.Info.Type != QuestType.Repeatable)
            {
                Info.CompletedQuests.Add(quest.Index);
                GetCompletedQuests();
            }

            SendUpdateQuest(quest, QuestState.Remove);

            if (quest.Info.CarryItems.Count > 0)
            {
                foreach (QuestItemTask carryItem in quest.Info.CarryItems)
                {
                    TakeQuestItem(carryItem.Item, carryItem.Count);
                }
            }

            foreach (QuestItemTask iTask in quest.Info.ItemTasks)
            {
                TakeQuestItem(iTask.Item, iTask.Count);
            }

            foreach (UserItem item in rewardItems)
            {
                GainItem(item);
            }

            RecalculateQuestBag();

            GainGold((uint)(quest.Info.GoldReward * Settings.DropRate));
            GainExp((uint)(quest.Info.ExpReward * Settings.ExpRate));
            GainCredit(quest.Info.CreditReward);

            CallDefaultNPC(DefaultNPCType.OnFinishQuest, questIndex);
        }
        public void AbandonQuest(int questIndex)
        {
            QuestProgressInfo quest = CurrentQuests.FirstOrDefault(e => e.Info.Index == questIndex);

            if (quest == null) return;

            SendUpdateQuest(quest, QuestState.Remove);

            RecalculateQuestBag();
        }
        public void ShareQuest(int questIndex)
        {
            bool shared = false;

            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead && player != this))
                {
                    player.EmitView(new SharedQuestView { QuestIndex = questIndex, SharerName = Name });
                    shared = true;
                }
            }

            if (!shared)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.QuestNotShared), ChatType.System);
            }
        }

        public void CheckGroupQuestKill(MonsterInfo mInfo)
        {
            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead))
                {
                    player.CheckNeedQuestKill(mInfo);
                }
            }
            else
                CheckNeedQuestKill(mInfo);
        }
        public override bool CheckGroupQuestItem(UserItem item, bool gainItem = true)
        {
            bool itemCollected = false;

            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player != null && player.Node != null && player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead))
                {
                    if (player.CheckNeedQuestItem(item, gainItem))
                    {
                        itemCollected = true;
                        player.Report.ItemChanged(item, item.Count, 2, "CheckGroupQuestItem (WinQuestItem)");
                    }
                }
            }
            else
            {
                if (CheckNeedQuestItem(item, gainItem))
                {
                    itemCollected = true;
                    Report.ItemChanged(item, item.Count, 2, "CheckGroupQuestItem (WinQuestItem)");
                }
            }

            return itemCollected;
        }

        public bool CheckNeedQuestItem(UserItem item, bool gainItem = true)
        {
            foreach (QuestProgressInfo quest in CurrentQuests.
                Where(e => e.ItemTaskCount.Count > 0).
                Where(e => e.NeedItem(item.Info)).
                Where(e => CanGainQuestItem(item)))
            {
                if (gainItem)
                {
                    GainQuestItem(item);
                    quest.ProcessItem(Info.QuestInventory);

                    EmitView(new OutputMessageView { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouFound), item.FriendlyName), Type = OutputMessageType.Quest });

                    SendUpdateQuest(quest, QuestState.Update);

                    Report.ItemChanged(item, item.Count, 2, "CheckNeedQuestItem (WinQuestItem)");
                }
                return true;
            }

            return false;
        }
        public bool CheckNeedQuestFlag(int flagNumber)
        {
            foreach (QuestProgressInfo quest in CurrentQuests.
                Where(e => e.FlagTaskSet.Count > 0).
                Where(e => e.NeedFlag(flagNumber)))
            {
                quest.ProcessFlag(Info.Flags);

                //Enqueue(new S.SendOutputMessage { Message = string.Format("Location visited."), Type = OutputMessageType.Quest });

                SendUpdateQuest(quest, QuestState.Update);
                return true;
            }

            return false;
        }
        public void CheckNeedQuestKill(MonsterInfo mInfo)
        {
            foreach (QuestProgressInfo quest in CurrentQuests.
                    Where(e => e.KillTaskCount.Count > 0).
                    Where(quest => quest.NeedKill(mInfo)))
            {
                quest.ProcessKill(mInfo);

                EmitView(new OutputMessageView { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouKilled), mInfo.GameName), Type = OutputMessageType.Quest });

                SendUpdateQuest(quest, QuestState.Update);
            }
        }

        public void RecalculateQuestBag()
        {
            for (int i = Info.QuestInventory.Length - 1; i >= 0; i--)
            {
                UserItem itm = Info.QuestInventory[i];

                if (itm == null) continue;

                bool itemRequired = false;
                bool isCarryItem = false;

                foreach (QuestProgressInfo quest in CurrentQuests)
                {
                    foreach (QuestItemTask carryItem in quest.Info.CarryItems)
                    {
                        if (carryItem.Item == itm.Info)
                        {
                            isCarryItem = true;
                            break;
                        }
                    }

                    foreach (QuestItemTask task in quest.Info.ItemTasks)
                    {
                        if (task.Item == itm.Info)
                        {
                            itemRequired = true;
                            break;
                        }
                    }
                }

                if (!itemRequired && !isCarryItem)
                {
                    Info.QuestInventory[i] = null;
                    EmitView(new QuestItemRemovedView { UniqueID = itm.UniqueID, Count = itm.Count });
                }
            }
        }

        public void SendUpdateQuest(QuestProgressInfo quest, QuestState state, bool trackQuest = false)
        {
            quest.CheckCompleted();

            switch (state)
            {
                case QuestState.Add:
                    if (!CurrentQuests.Contains(quest))
                    {
                        CurrentQuests.Add(quest);
                    }
                    quest.SetTimer();
                    break;
                case QuestState.Remove:
                    if (CurrentQuests.Contains(quest))
                    {
                        CurrentQuests.Remove(quest);
                    }
                    quest.RemoveTimer();
                    break;
            }

            EmitView(new QuestUpdateView
            {
                Quest = quest.CreateClientQuestProgress(),
                State = state,
                TrackQuest = trackQuest
            });
        }

        public void GetCompletedQuests()
        {
            EmitView(new QuestLogView { CompletedQuests = CompletedQuests });
        }

        #endregion

        #region Mail

        public void SendMail(string name, string message)
        {
            if (Context.Time < NextMailTime)
            {
                //not even an error: users shouldnt be sending mails so fast only bots do.
                return;
            }

            NextMailTime = Context.Time + 10000;

            if (message.Length > 500)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TextExceedsMailLimit), ChatType.System);
                return;
            }

            CharacterInfo player = Context.GetCharacterInfo(name);

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindPlayer), name), ChatType.System);
                return;
            }

            if (player.Mail.Count > 50)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecipientsMailboxFull), ChatType.System);
                return;
            }

            if (player.Friends.Any(e => e.Info == Info && e.Blocked))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerNotAcceptingMail), ChatType.System);
                return;
            }

            if (Info.Friends.Any(e => e.Info == player && e.Blocked))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMailPlayerOnBlacklist), ChatType.System);
                return;
            }

            //sent from player
            MailInfo mail = new MailInfo(player.Index, true)
            {
                Sender = Info.Name,
                Message = message,
                Gold = 0
            };

            mail.Send();
        }

        public OperationResult SendMail(string name, string message, uint gold, ulong[] items, bool stamped)
        {
            if (Context.Time < NextMailTime)
            {
                //not even an error: users shouldnt be sending mails so fast only bots do.
                return OperationResult.SilentFail(ItemActionReason.MailCooldown);
            }

            NextMailTime = Context.Time + 10000;

            if (message.Length > 500)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TextExceedsMailSizeLimit), ChatType.System);
                return OperationResult.SilentFail(ItemActionReason.MailTooLong);
            }

            CharacterInfo player = Context.GetCharacterInfo(name);

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindPlayer), name), ChatType.System);
                return OperationResult.SilentFail(ItemActionReason.NoSuchRecipient);
            }

            if (player.Mail.Count > 50)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecipientsMailboxFull), ChatType.System);
                return OperationResult.SilentFail(ItemActionReason.MailboxFull);
            }

            if (items == null || items.Length != 5)
            {
                return OperationResult.Fail(ItemActionReason.InvalidParcel);
            }

            int stampIndex = -1;
            if (stamped)
            {
                stampIndex = Array.FindIndex(Info.Inventory, item => item != null &&
                    item.Info.Type == ItemType.Nothing && item.Info.Shape == 1 && item.Count > 0 &&
                    !items.Contains(item.UniqueID));
                if (stampIndex < 0)
                {
                    return OperationResult.Fail(ItemActionReason.NoMailStamp);
                }
            }

            // Validate the entire parcel before consuming its stamp, items, or gold.
            List<UserItem> giftItems = new List<UserItem>();
            List<int> giftSlots = new List<int>();
            for (int j = 0; j < items.Length; j++)
            {
                if (items[j] == 0) continue;
                if ((!stamped && j > 0) || giftItems.Any(item => item.UniqueID == items[j]))
                {
                    return OperationResult.Fail(ItemActionReason.InvalidParcel);
                }

                int slot = Array.FindIndex(Info.Inventory, item => item != null && item.UniqueID == items[j]);
                if (slot < 0)
                {
                    return OperationResult.Fail(ItemActionReason.ItemNotFound);
                }
                UserItem item = Info.Inventory[slot];
                if (item.Info.Bind.HasFlag(BindMode.DontTrade) || item.Info.Bind.HasFlag(BindMode.NoMail) ||
                    (item.RentalInformation != null &&
                     (item.RentalInformation.BindingFlags.HasFlag(BindMode.DontTrade) ||
                      item.RentalInformation.BindingFlags.HasFlag(BindMode.NoMail))))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotBeMailed), item.FriendlyName), ChatType.System);
                    return OperationResult.Fail(ItemActionReason.MailRestricted);
                }
                giftItems.Add(item);
                giftSlots.Add(slot);
            }

            ulong requiredGold = (ulong)gold + GetMailCost(items, gold, stamped);
            if (requiredGold > Account.Gold)
            {
                return OperationResult.Fail(ItemActionReason.NotEnoughGold);
            }
            uint totalGold = (uint)requiredGold;

            var effects = new List<ItemEffect>();

            if (stampIndex >= 0)
            {
                UserItem stamp = Info.Inventory[stampIndex];
                if (stamp.Count > 1) stamp.Count--;
                else Info.Inventory[stampIndex] = null;
                effects.Add(ItemEffect.ItemDeleted(this, stamp, 1));
            }
            foreach (int slot in giftSlots)
            {
                UserItem item = Info.Inventory[slot];
                Info.Inventory[slot] = null;
                effects.Add(ItemEffect.ItemDeleted(this, item, item.Count));
            }

            if (totalGold > 0)
            {
                Account.Gold -= totalGold;
                effects.Add(ItemEffect.GoldSpent(this, totalGold));
            }

            //Create parcel
            MailInfo mail = new MailInfo(player.Index, true)
            {
                MailID = Context.NextMailId(),
                Sender = Info.Name,
                Message = message,
                Gold = gold,
                Items = giftItems
            };

            mail.Send();

            RefreshBagWeight();

            return OperationResult.Ok(effects.ToArray());
        }

        public void ReadMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            mail.DateOpened = Context.Now;

            GetMail();
        }

        public OperationResult CollectMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return OperationResult.SilentFail(ItemActionReason.ItemNotFound);

            if (!mail.Collected)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MailCollectFromPostOffice), ChatType.System);
                return OperationResult.SilentFail(ItemActionReason.MailNotCollected);
            }

            if (!CanGainGold(mail.Gold))
            {
                return OperationResult.Fail(ItemActionReason.GoldOverflow);
            }

            if (mail.Items.Count > 0)
            {
                if (!CanGainItems(mail.Items.ToArray()))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCollectWhenBagFull), ChatType.System);
                    return OperationResult.SilentFail(ItemActionReason.NoBagSpace);
                }

                for (int i = 0; i < mail.Items.Count; i++)
                {
                    GainItem(mail.Items[i]);
                }
            }

            if (mail.Gold > 0)
            {
                GainGold(mail.Gold);
            }

            mail.Items = new List<UserItem>();
            mail.Gold = 0;

            mail.Collected = true;

            GetMail();

            return OperationResult.Ok();
        }

        public void DeleteMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            Info.Mail.Remove(mail);

            GetMail();
        }

        public void LockMail(ulong mailID, bool lockMail)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            mail.Locked = lockMail;

            GetMail();
        }

        public uint GetMailCost(ulong[] items, uint gold, bool stamped)
        {
            ulong cost = 0;

            if (!Settings.MailFreeWithStamp || !stamped)
            {
                if (gold > 0 && Settings.MailCostPer1KGold > 0)
                {
                    cost += (ulong)(gold / 1000) * Settings.MailCostPer1KGold;
                }

                if (items != null && items.Length > 0 && Settings.MailItemInsurancePercentage > 0)
                {
                    for (int j = 0; j < Math.Min(items.Length, stamped ? 5 : 1); j++)
                    {
                        if (items[j] < 1) continue;

                        for (int i = 0; i < Info.Inventory.Length; i++)
                        {
                            UserItem item = Info.Inventory[i];

                            if (item == null || items[j] != item.UniqueID) continue;

                            cost += (ulong)Math.Clamp(Math.Floor((double)item.Price() / 100 * Settings.MailItemInsurancePercentage), 0, uint.MaxValue);
                        }
                    }
                }
            }


            return (uint)Math.Min(cost, uint.MaxValue);
        }

        public void GetMail()
        {
            List<ClientMail> mail = new List<ClientMail>();

            int start = (Info.Mail.Count - Settings.MailCapacity) > 0 ? (Info.Mail.Count - (int)Settings.MailCapacity) : 0;

            for (int i = start; i < Info.Mail.Count; i++)
            {
                foreach (UserItem itm in Info.Mail[i].Items)
                {
                    CheckItem(itm);
                }

                mail.Add(Info.Mail[i].CreateClientMail());
            }

            //foreach (MailInfo m in Info.Mail)
            //{
            //    foreach (UserItem itm in m.Items)
            //    {
            //        CheckItem(itm);
            //    }

            //    mail.Add(m.CreateClientMail());
            //}

            NewMail = false;

            EmitView(new MailView { Mail = mail });
        }

        public int GetMailAwaitingCollectionAmount()
        {
            int count = 0;
            for (int i = 0; i < Info.Mail.Count; i++)
            {
                if (!Info.Mail[i].Collected) count++;
            }

            return count;
        }

        #endregion

        #region IntelligentCreatures

        public void SummonIntelligentCreature(IntelligentCreatureType pType)
        {
            if (pType == IntelligentCreatureType.None) return;

            if (Dead) return;

            if (CurrentMap?.Info?.NoIntelligentCreatures == true)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IntelligentCreaturesCannotBeSummonedOnMap), ChatType.System);
                return;
            }

            if (CreatureSummoned == true || SummonedCreatureType != IntelligentCreatureType.None) return;

            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                MonsterInfo mInfo = Context.GetMonsterInfoByAI(64, (byte)pType);
                if (mInfo == null) return;

                MonsterObject monster = MonsterObject.GetMonster(mInfo);

                if (monster == null) return;
                monster.PetLevel = 0;
                monster.Master = this;
                monster.MaxPetLevel = 7;
                monster.Direction = Direction;
                monster.ActionTime = Context.Time + 1000;

                var pet = (IntelligentCreatureObject)monster;

                pet.CreatureInfo = Info.IntelligentCreatures[i];
                pet.CreatureRules = new IntelligentCreatureRules
                {
                    MinimalFullness = Info.IntelligentCreatures[i].Info.MinimalFullness,
                    MousePickupEnabled = Info.IntelligentCreatures[i].Info.MousePickupEnabled,
                    MousePickupRange = Info.IntelligentCreatures[i].Info.MousePickupRange,
                    AutoPickupEnabled = Info.IntelligentCreatures[i].Info.AutoPickupEnabled,
                    AutoPickupRange = Info.IntelligentCreatures[i].Info.AutoPickupRange,
                    SemiAutoPickupEnabled = Info.IntelligentCreatures[i].Info.SemiAutoPickupEnabled,
                    SemiAutoPickupRange = Info.IntelligentCreatures[i].Info.SemiAutoPickupRange,
                    CanProduceBlackStone = Info.IntelligentCreatures[i].Info.CanProduceBlackStone
                };

                if (!CurrentMap.ValidPoint(Front)) return;
                monster.Spawn(CurrentMap, Front);
                Pets.Add(monster);

                CreatureSummoned = true;
                SummonedCreatureType = pType;

                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureSummoned), Info.IntelligentCreatures[i].CustomName)), ChatType.System);
                break;
            }

            //update client
            GetCreaturesInfo();
        }

        public void UnSummonIntelligentCreature(IntelligentCreatureType pType, bool doUpdate = true)
        {
            if (pType == IntelligentCreatureType.None) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;
                if (doUpdate) ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureDismissed), pet.CustomName), ChatType.System);

                pet.Die();

                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
                break;
            }

            //update client
            if (doUpdate) GetCreaturesInfo();
        }

        public void ReleaseIntelligentCreature(IntelligentCreatureType pType, bool doUpdate = true)
        {
            if (pType == IntelligentCreatureType.None) return;

            //remove creature
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                if (doUpdate) ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureReleased), Info.IntelligentCreatures[i].CustomName)), ChatType.System);

                Info.IntelligentCreatures.Remove(Info.IntelligentCreatures[i]);
                break;
            }

            //re-arrange slots
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                Info.IntelligentCreatures[i].SlotIndex = i;

            //update client
            if (doUpdate) GetCreaturesInfo();
        }

        public void UpdateSummonedCreature(IntelligentCreatureType pType)
        {
            if (pType == IntelligentCreatureType.None) return;

            UserIntelligentCreature creatureInfo = null;
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                creatureInfo = Info.IntelligentCreatures[i];
                break;
            }
            if (creatureInfo == null) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;

                pet.CustomName = creatureInfo.CustomName;
                pet.ItemFilter = creatureInfo.Filter;
                pet.CurrentPickupMode = creatureInfo.petMode;
                break;
            }
        }

        public void RefreshCreaturesTimeLeft()
        {
            if (Info.IntelligentCreatures.Count == 0) return;

            if (Context.Time > CreatureTimeLeftTicker)
            {
                //ExpireTime
                List<int> releasedPets = new List<int>();
                CreatureTimeLeftTicker = Context.Time + Settings.Second;

                for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                {
                    if (Info.IntelligentCreatures[i].Expire == DateTime.MinValue) continue; //permanent

                    if (Info.IntelligentCreatures[i].Expire < Context.Now)
                    {
                        //Info.IntelligentCreatures[i].ExpireTime = 0;

                        if (CreatureSummoned && SummonedCreatureType == Info.IntelligentCreatures[i].PetType)
                        {
                            UnSummonIntelligentCreature(SummonedCreatureType, false);
                        }

                        releasedPets.Add(i);
                    }
                }

                for (int i = (releasedPets.Count - 1); i >= 0; i--)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureExpired), Info.IntelligentCreatures[releasedPets[i]].CustomName), ChatType.System);
                    ReleaseIntelligentCreature(Info.IntelligentCreatures[releasedPets[i]].PetType, false);
                }

                if (SendIntelligentCreatureUpdates && CreatureSummoned && SummonedCreatureType != IntelligentCreatureType.None)
                {
                    //update client
                    GetCreaturesInfo();
                }
            }
        }

        public void RefreshCreatureSummoned()
        {
            if (SummonedCreatureType == IntelligentCreatureType.None || !CreatureSummoned)
            {
                //make sure both are in the unsummoned state
                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
                return;
            }

            bool petFound = false;
            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;
                petFound = true;
                break;
            }

            if (!petFound)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SummonedCreatureNotExist), Name, SummonedCreatureType.ToString()));
                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
            }
        }

        public void IntelligentCreaturePickup(bool mousemode, Point atlocation)
        {
            if (!CreatureSummoned) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;

                pet.ManualPickup(mousemode, atlocation);
                break;
            }
        }

        public void IntelligentCreatureGainPearls(int amount)
        {
            Info.PearlCount += amount;
            if (Info.PearlCount > int.MaxValue) Info.PearlCount = int.MaxValue;
        }

        public void IntelligentCreatureLosePearls(int amount)
        {
            Info.PearlCount -= amount;
            if (Info.PearlCount < 0) Info.PearlCount = 0;
        }

        public void IntelligentCreatureProducePearl()
        {
            Info.PearlCount++;
        }
        public bool IntelligentCreatureProduceBlackStone()
        {
            ItemInfo iInfo = Context.GetItemInfo(Settings.CreatureBlackStoneName);
            if (iInfo == null) return false;

            UserItem item = Context.CreateDropItem(iInfo);
            item.Count = 1;

            if (!CanGainItem(item))
            {
                MailInfo mail = new MailInfo(Info.Index)
                {
                    MailID = Context.NextMailId(),
                    Sender = "BlackStone",
                    Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetProducedBlackStoneInventoryFull),
                    Items = new List<UserItem> { item },
                };

                mail.Send();
                return false;
            }

            GainItem(item);
            return true;
        }

        public void IntelligentCreatureSay(IntelligentCreatureType pType, string message)
        {
            if (!CreatureSummoned || message == "") return;
            if (pType != SummonedCreatureType) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;

                EmitView(new ObjectSpeechView { ObjectID = Pets[i].ObjectID, Text = message, Type = ChatType.Normal });
                return;
            }
        }

        public void StrongboxRewardItem(int boxtype)
        {
            int highRate = int.MaxValue;
            UserItem dropItem = null;

            foreach (DropInfo drop in Context.StrongboxDrops)
            {
                int rate = (int)(Context.Random.Next(0, drop.Chance) / Settings.DropRate);
                if (rate < 1) rate = 1;

                if (highRate > rate)
                {
                    highRate = rate;
                    dropItem = Context.CreateFreshItem(drop.Item);
                }
            }

            if (dropItem == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NothingFound), ChatType.System);
                return;
            }

            if (dropItem.Info.Type == ItemType.Pets && dropItem.Info.Shape == 26)
            {
                dropItem = CreateDynamicWonderDrug(boxtype, dropItem);
            }
            else
                dropItem = Context.CreateDropItem(dropItem.Info);

            if (FreeSpace(Info.Inventory) < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreSpace), ChatType.System);
                return;
            }

            if (dropItem != null) GainItem(dropItem);
        }

        public void BlackstoneRewardItem()
        {
            int highRate = int.MaxValue;
            UserItem dropItem = null;
            foreach (DropInfo drop in Context.BlackstoneDrops)
            {
                int rate = (int)(Context.Random.Next(0, drop.Chance) / Settings.DropRate); if (rate < 1) rate = 1;

                if (highRate > rate)
                {
                    highRate = rate;
                    dropItem = Context.CreateDropItem(drop.Item);
                }
            }
            if (FreeSpace(Info.Inventory) < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreSpace), ChatType.System);
                return;
            }
            if (dropItem != null) GainItem(dropItem);
        }

        private UserItem CreateDynamicWonderDrug(int boxtype, UserItem dropitem)
        {
            dropitem.CurrentDura = (ushort)1;//* 3600
            switch ((int)dropitem.Info.Effect)
            {
                case 0://exp low/med/high
                    dropitem.AddedStats[Stat.ExpRatePercent] = 5;
                    if (boxtype > 0) dropitem.AddedStats[Stat.ExpRatePercent] = 10;
                    if (boxtype > 1) dropitem.AddedStats[Stat.ExpRatePercent] = 20;
                    break;
                case 1://drop low/med/high
                    dropitem.AddedStats[Stat.ItemDropRatePercent] = 10;
                    if (boxtype > 0) dropitem.AddedStats[Stat.ItemDropRatePercent] = 20;
                    if (boxtype > 1) dropitem.AddedStats[Stat.ItemDropRatePercent] = 50;
                    break;
                case 2://hp low/med/high
                    dropitem.AddedStats[Stat.HP] = 50;
                    if (boxtype > 0) dropitem.AddedStats[Stat.HP] = 100;
                    if (boxtype > 1) dropitem.AddedStats[Stat.HP] = 200;
                    break;
                case 3://mp low/med/high
                    dropitem.AddedStats[Stat.MP] = 50;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MP] = 100;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MP] = 200;
                    break;
                case 4://ac low/med/high
                    dropitem.AddedStats[Stat.MaxAC] = 1;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MaxAC] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MaxAC] = 5;
                    break;
                case 5://amc low/med/high
                    dropitem.AddedStats[Stat.MaxMAC] = 1;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MaxMAC] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MaxMAC] = 5;
                    break;
                case 6://speed low/med/high
                    dropitem.AddedStats[Stat.AttackSpeed] = 2;
                    if (boxtype > 0) dropitem.AddedStats[Stat.AttackSpeed] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.AttackSpeed] = 4;
                    break;
            }

            return dropitem;
        }

        private IntelligentCreatureObject GetCreatureByName(string creatureName)
        {
            if (!CreatureSummoned || creatureName == "") return null;
            if (SummonedCreatureType == IntelligentCreatureType.None) return null;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;

                return (pet);
            }
            return null;
        }

        private void GetCreaturesInfo()
        {
            var creatureList = new List<ClientIntelligentCreature>();

            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                creatureList.Add(Info.IntelligentCreatures[i].CreateClientIntelligentCreature());

            EmitView(new IntelligentCreatureListView
            {
                CreatureSummoned = CreatureSummoned,
                SummonedCreatureType = SummonedCreatureType,
                PearlCount = Info.PearlCount,
                CreatureList = creatureList
            });
        }


        #endregion

        #region Friends
        public void AddFriend(string name, bool blocked = false)
        {
            CharacterInfo info = Context.GetCharacterInfo(name);

            if (info == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerDoesNotExist), ChatType.System);
                return;
            }

            if (Name == name)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotAddYourself), ChatType.System);
                return;
            }

            if (Info.Friends.Any(e => e.Index == info.Index))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerAlreadyAdded), ChatType.System);
                return;
            }

            FriendInfo friend = new FriendInfo(info, blocked);

            Info.Friends.Add(friend);

            GetFriends();
        }

        public void RemoveFriend(int index)
        {
            FriendInfo friend = Info.Friends.FirstOrDefault(e => e.Index == index);

            if (friend == null)
            {
                return;
            }

            Info.Friends.Remove(friend);

            GetFriends();
        }

        public void AddMemo(int index, string memo)
        {
            if (string.IsNullOrEmpty(memo) || memo.Length > 200) return;

            FriendInfo friend = Info.Friends.FirstOrDefault(e => e.Index == index);

            if (friend == null)
            {
                return;
            }

            friend.Memo = memo;

            GetFriends();
        }

        public void GetFriends()
        {
            List<ClientFriend> friends = new List<ClientFriend>();

            foreach (FriendInfo friend in Info.Friends)
            {
                if (friend.Info != null)
                {
                    friends.Add(friend.CreateClientFriend());
                }
            }

            EmitView(new FriendListView { Friends = friends });
        }

        #endregion

        #region Refining

        public OperationResult DepositRefineItem(int from, int to)
        {
            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.RefineKey, StringComparison.CurrentCultureIgnoreCase))
                return OperationResult.Fail(ItemActionReason.RefinerRequired);

            NPCObject ob = null;
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                ob = CurrentMap.NPCs[i];
                break;
            }

            if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                return OperationResult.Fail(ItemActionReason.RefinerRequired);

            if (from < 0 || from >= Info.Inventory.Length)
                return OperationResult.Fail(ItemActionReason.InvalidInventorySlot);

            if (to < 0 || to >= Info.Refine.Length)
                return OperationResult.Fail(ItemActionReason.InvalidRefineSlot);

            UserItem temp = Info.Inventory[from];

            if (temp == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags != BindMode.None)
                return OperationResult.Fail(ItemActionReason.RentalRestricted);

            if (Info.Refine[to] != null) return OperationResult.Fail(ItemActionReason.SlotOccupied);

            Info.Refine[to] = temp;
            Info.Inventory[from] = null;
            RefreshBagWeight();

            Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.Refine, from, to);

            return OperationResult.Ok();
        }
        public OperationResult RetrieveRefineItem(int from, int to)
        {
            if (from < 0 || from >= Info.Refine.Length)
                return OperationResult.Fail(ItemActionReason.InvalidRefineSlot);

            if (to < 0 || to >= Info.Inventory.Length)
                return OperationResult.Fail(ItemActionReason.InvalidInventorySlot);

            UserItem temp = Info.Refine[from];

            if (temp == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (Info.Inventory[to] != null) return OperationResult.Fail(ItemActionReason.SlotOccupied);

            Info.Inventory[to] = temp;
            Info.Refine[from] = null;

            Report.ItemMoved(temp, MirGridType.Refine, MirGridType.Inventory, from, to);

            RefreshBagWeight();

            return OperationResult.Ok();
        }
        public void RefineCancel()
        {
            for (int t = 0; t < Info.Refine.Length; t++)
            {
                UserItem temp = Info.Refine[t];

                if (temp == null) continue;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    if (Info.Inventory[i] != null) continue;

                    //Put item back in inventory
                    if (CanGainItem(temp))
                    {
                        var returned = RetrieveRefineItem(t, i);

                        // Not a client request, so the adapter has no echo to build from: the two slots
                        // are known right here, and without them the owner never learns where it went.
                        if (returned.Success)
                            EmitEffects(ItemEffect.RefineItemReturned(this, t, i));
                    }
                    else //Send item via mail if it can no longer be stored
                    {
                        EmitEffects(ItemEffect.ItemDeleted(this, temp));

                        MailInfo mail = new MailInfo(Info.Index)
                        {
                            MailID = Context.NextMailId(),
                            Sender = "Refiner",
                            Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RefiningCancelledItemNotReturned),
                            Items = new List<UserItem> { temp },
                        };

                        mail.Send();
                    }

                    Info.Refine[t] = null;

                    break;
                }
            }
        }
        public OperationResult RefineItem(ulong uniqueID)
        {
            if (Dead) return OperationResult.SilentFail(ItemActionReason.PlayerDead);

            if (!IsAtNPC(NPCScript.RefineKey)) return OperationResult.SilentFail(ItemActionReason.RefineNotAtNpc);

            if (Info.CurrentRefine != null) return OperationResult.SilentFail(ItemActionReason.AlreadyRefining);

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] == null || Info.Inventory[i].UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return OperationResult.SilentFail(ItemActionReason.ItemNotFound);

            if (Info.Inventory[index].RefineAdded != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CheckBeforeRefine), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.RefineBeforeCheck);
            }

            if ((Info.Inventory[index].Info.Type != ItemType.Weapon) && (Settings.OnlyRefineWeapon))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.ItemCannotBeRefined);
            }

            if (Info.Inventory[index].Info.Bind.HasFlag(BindMode.DontUpgrade))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.ItemCannotBeRefined);
            }

            if (Info.Inventory[index].RentalInformation != null && Info.Inventory[index].RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.ItemCannotBeRefined);
            }


            uint cost = (uint)((Info.Inventory[index].Info.RequiredAmount * 10) * Settings.RefineCost);

            if (cost > Account.Gold)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotEnoughGoldToRefine), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NotEnoughGold);
            }

            var effects = new List<ItemEffect>();

            Account.Gold -= cost;
            effects.Add(ItemEffect.GoldSpent(this, cost));

            //START OF FORMULA

            Info.CurrentRefine = Info.Inventory[index];
            Info.Inventory[index] = null;
            Info.CollectTime = (Context.Time + (Settings.RefineTime * Settings.Minute));
            effects.Add(ItemEffect.RefineStarted(this, Info.CurrentRefine));


            short orePurity = 0;
            byte oreAmount = 0;
            byte itemAmount = 0;
            short totalDC = 0;
            short totalMC = 0;
            short totalSC = 0;
            short requiredLevel = 0;
            short durability = 0;
            short currentDura = 0;
            short addedStats = 0;
            UserItem ingredient;

            for (int i = 0; i < Info.Refine.Length; i++)
            {
                ingredient = Info.Refine[i];

                if (ingredient == null) continue;
                if (ingredient.Info.Type == ItemType.Weapon)
                {
                    Info.Refine[i] = null;
                    continue;
                }

                if ((ingredient.Info.Stats[Stat.MaxDC] > 0) || (ingredient.Info.Stats[Stat.MaxMC] > 0) || (ingredient.Info.Stats[Stat.MaxSC] > 0))
                {
                    totalDC += (short)(ingredient.Info.Stats[Stat.MinDC] + ingredient.Info.Stats[Stat.MaxDC] + ingredient.AddedStats[Stat.MaxDC]);
                    totalMC += (short)(ingredient.Info.Stats[Stat.MinMC] + ingredient.Info.Stats[Stat.MaxMC] + ingredient.AddedStats[Stat.MaxMC]);
                    totalSC += (short)(ingredient.Info.Stats[Stat.MinSC] + ingredient.Info.Stats[Stat.MaxSC] + ingredient.AddedStats[Stat.MaxSC]);
                    requiredLevel += ingredient.Info.RequiredAmount;
                    if (Math.Floor(ingredient.MaxDura / 1000M) == Math.Floor(ingredient.Info.Durability / 1000M)) durability++;
                    if (Math.Floor(ingredient.CurrentDura / 1000M) == Math.Floor(ingredient.MaxDura / 1000M)) currentDura++;
                    itemAmount++;
                }

                if (ingredient.Info.FriendlyName == Settings.RefineOreName)
                {
                    orePurity += (short)Math.Floor(ingredient.CurrentDura / 1000M);
                    oreAmount++;
                }

                Info.Refine[i] = null;
            }

            if ((totalDC == 0) && (totalMC == 0) && (totalSC == 0))
            {
                Info.CurrentRefine.RefineSuccessChance = 0;
                //Info.CurrentRefine.RefinedValue = RefinedValue.None;
                Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;

                if (Settings.RefineTime == 0)
                {
                    effects.AddRange(CollectRefine().Effects);
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
                }

                return OperationResult.Ok(effects.ToArray());
            }

            if (oreAmount == 0)
            {
                Info.CurrentRefine.RefineSuccessChance = 0;
                //Info.CurrentRefine.RefinedValue = RefinedValue.None;
                Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;
                if (Settings.RefineTime == 0)
                {
                    effects.AddRange(CollectRefine().Effects);
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
                }
                return OperationResult.Ok(effects.ToArray());
            }


            short refineStat = 0;

            if ((totalDC > totalMC) && (totalDC > totalSC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.DC;
                refineStat = totalDC;
            }

            if ((totalMC > totalDC) && (totalMC > totalSC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.MC;
                refineStat = totalMC;
            }

            if ((totalSC > totalDC) && (totalSC > totalMC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.SC;
                refineStat = totalSC;
            }

            Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;


            int itemSuccess = 0; //Chance out of 35%

            itemSuccess += (refineStat * 5) - Info.CurrentRefine.Info.RequiredAmount;
            itemSuccess += 5;
            if (itemSuccess > 10) itemSuccess = 10;
            if (itemSuccess < 0) itemSuccess = 0; //10%


            if ((requiredLevel / itemAmount) > (Info.CurrentRefine.Info.RequiredAmount - 5)) itemSuccess += 10; //20%
            if (durability == itemAmount) itemSuccess += 10; //30%
            if (currentDura == itemAmount) itemSuccess += 5; //35%

            int oreSuccess = 0; //Chance out of 35%

            if (oreAmount >= itemAmount) oreSuccess += 15; //15%
            if ((orePurity / oreAmount) >= (refineStat / itemAmount)) oreSuccess += 15; //30%
            if (orePurity == refineStat) oreSuccess += 5; //35%

            int luckSuccess = (Info.CurrentRefine.AddedStats[Stat.Luck] + 5); //Chance out of 10%
            if (luckSuccess > 10) luckSuccess = 10;
            if (luckSuccess < 0) luckSuccess = 0;


            int baseSuccess = Settings.RefineBaseChance; //20% as standard

            int successChance = (itemSuccess + oreSuccess + luckSuccess + baseSuccess);

            addedStats = (byte)(Info.CurrentRefine.AddedStats[Stat.MaxDC] + Info.CurrentRefine.AddedStats[Stat.MaxMC] + Info.CurrentRefine.AddedStats[Stat.MaxSC]);
            if (Info.CurrentRefine.Info.Type == ItemType.Weapon) addedStats = (short)(addedStats * Settings.RefineWepStatReduce);
            else addedStats = (short)(addedStats * Settings.RefineItemStatReduce);
            if (addedStats > 50) addedStats = 50;

            successChance -= addedStats;

            Info.CurrentRefine.RefineSuccessChance = successChance;

            //END OF FORMULA

            if (Settings.RefineTime == 0)
            {
                effects.AddRange(CollectRefine().Effects);
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
            }

            return OperationResult.Ok(effects.ToArray());
        }
        public OperationResult CollectRefine()
        {
            if (Info.CurrentRefine == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotRefiningItems), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NotRefining, ItemEffect.RefineCollectRefused(this));
            }

            if (Info.CollectTime > Context.Time)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemReadyInMinutes), Info.CurrentRefine.FriendlyName, ((Info.CollectTime - Context.Time) / Settings.Minute)), ChatType.System);
                return OperationResult.Fail(ItemActionReason.RefineNotReady, ItemEffect.RefineCollectRefused(this));
            }

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] != null) continue;
                index = i;
                break;
            }

            if (index == -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BagNoRoomForItem), Info.CurrentRefine.FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NoBagSpace, ItemEffect.RefineCollectRefused(this));
            }

            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemReturned), ChatType.System);

            GainItem(Info.CurrentRefine);

            Info.CurrentRefine = null;
            Info.CollectTime = 0;

            return OperationResult.Ok(ItemEffect.RefineCollected(this));
        }
        public OperationResult CheckRefine(ulong uniqueID)
        {
            if (Dead) return OperationResult.SilentFail(ItemActionReason.PlayerDead);

            if (!IsAtNPC(NPCScript.RefineCheckKey)) return OperationResult.SilentFail(ItemActionReason.RefineCheckNotAtNpc);

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem temp = Info.Inventory[i];
                if (temp == null || temp.UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return OperationResult.SilentFail(ItemActionReason.ItemNotFound);

            if (Info.Inventory[index].RefineAdded == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NoCheckNotRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NothingToCheck);
            }

            if (Context.Random.Next(1, 100) > Info.Inventory[index].RefineSuccessChance)
            {
                Info.Inventory[index].RefinedValue = RefinedValue.None;
            }

            if (Context.Random.Next(1, 100) < Settings.RefineCritChance)
            {
                Info.Inventory[index].RefineAdded = (byte)(Info.Inventory[index].RefineAdded * Settings.RefineCritIncrease);
            }

            if ((Info.Inventory[index].RefinedValue == RefinedValue.DC) && (Info.Inventory[index].RefineAdded > 0))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsExtraDC), Info.Inventory[index].FriendlyName, Info.Inventory[index].RefineAdded), ChatType.System);
                Info.Inventory[index].AddedStats[Stat.MaxDC] = (int)Math.Min(int.MaxValue, Info.Inventory[index].AddedStats[Stat.MaxDC] + Info.Inventory[index].RefineAdded);
                Info.Inventory[index].RefineAdded = 0;
                Info.Inventory[index].RefinedValue = RefinedValue.None;
                Info.Inventory[index].RefineSuccessChance = 0;

            }
            else if ((Info.Inventory[index].RefinedValue == RefinedValue.MC) && (Info.Inventory[index].RefineAdded > 0))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsExtraMC), Info.Inventory[index].FriendlyName, Info.Inventory[index].RefineAdded), ChatType.System);
                Info.Inventory[index].AddedStats[Stat.MaxMC] = (int)Math.Min(int.MaxValue, Info.Inventory[index].AddedStats[Stat.MaxMC] + Info.Inventory[index].RefineAdded);
                Info.Inventory[index].RefineAdded = 0;
                Info.Inventory[index].RefinedValue = RefinedValue.None;
                Info.Inventory[index].RefineSuccessChance = 0;

            }
            else if ((Info.Inventory[index].RefinedValue == RefinedValue.SC) && (Info.Inventory[index].RefineAdded > 0))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsExtraSC), Info.Inventory[index].FriendlyName, Info.Inventory[index].RefineAdded), ChatType.System);
                Info.Inventory[index].AddedStats[Stat.MaxSC] = (int)Math.Min(int.MaxValue, Info.Inventory[index].AddedStats[Stat.MaxSC] + Info.Inventory[index].RefineAdded);
                Info.Inventory[index].RefineAdded = 0;
                Info.Inventory[index].RefinedValue = RefinedValue.None;
                Info.Inventory[index].RefineSuccessChance = 0;
            }
            else if ((Info.Inventory[index].RefinedValue == RefinedValue.None) && (Info.Inventory[index].RefineAdded > 0))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemSmashedOnTest), Info.Inventory[index].FriendlyName), ChatType.System);
                var smashed = Info.Inventory[index];
                smashed.RefineSuccessChance = 0;
                Info.Inventory[index] = null;
                return OperationResult.Ok(ItemEffect.RefineSmashed(this, smashed));
            }

            return OperationResult.Ok(ItemEffect.RefineChecked(this, Info.Inventory[index]));
        }

        #endregion

        #region Relationship

        public void NPCDivorce()
        {
            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotMarried), ChatType.System);
                return;
            }

            CharacterInfo lover = Context.GetCharacterInfo(Info.Married);
            PlayerObject player = Context.GetPlayer(lover.Name);

            Info.Married = 0;
            Info.MarriedDate = Context.Now;

            if (Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                EmitEffects(ItemEffect.RefreshedTo(this, Info.Equipment[(int)EquipmentSlot.RingL]));
            }

            GetRelationship(false);

            lover.Married = 0;
            lover.MarriedDate = Context.Now;
            if (lover.Equipment[(int)EquipmentSlot.RingL] != null)
                lover.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;

            if (player != null)
            {
                player.GetRelationship(false);
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ForcefullyDivorced), ChatType.System);
                if (player.Info.Equipment[(int)EquipmentSlot.RingL] != null)
                    EmitEffects(ItemEffect.RefreshedTo(player, player.Info.Equipment[(int)EquipmentSlot.RingL]));
            }
        }

        public bool CheckMakeWeddingRing()
        {
            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedMarriedForWeddingRing), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL] == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedRingOnLeftFinger), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing != -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyWearingWeddingRing), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL].Info.Bind.HasFlag(BindMode.NoWeddingRing))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseRingType), ChatType.System);
                return false;
            }

            return true;
        }

        public void MakeWeddingRing()
        {
            if (CheckMakeWeddingRing())
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = Info.Married;
                EmitEffects(ItemEffect.RefreshedTo(this, Info.Equipment[(int)EquipmentSlot.RingL]));
            }
        }

        public OperationResult ReplaceWeddingRing(ulong uniqueID)
        {
            if (Dead) return OperationResult.SilentFail(ItemActionReason.PlayerDead);

            if (!IsAtNPC(NPCScript.ReplaceWedRingKey)) return OperationResult.SilentFail(ItemActionReason.NotAtNpc);

            UserItem temp = null;
            UserItem CurrentRing = Info.Equipment[(int)EquipmentSlot.RingL];

            if (CurrentRing == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotWearingUpgradeRing), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NoWeddingRingEquipped);
            }

            if (CurrentRing.WeddingRing == -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotWearingWeddingRingUpgrade), ChatType.System);
                return OperationResult.Fail(ItemActionReason.RingIsNotUpgradable);
            }

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                temp = Info.Inventory[i];
                if (temp == null || temp.UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return OperationResult.SilentFail(ItemActionReason.ItemNotFound);

            temp = Info.Inventory[index];


            if (temp.Info.Type != ItemType.Ring)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotReplaceWeddingRing), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NotARing);
            }

            if (!CanEquipItem(temp, (int)EquipmentSlot.RingL))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotEquipItemInUse), ChatType.System);
                return OperationResult.Fail(ItemActionReason.CannotEquipRing);
            }

            if (temp.Info.Bind.HasFlag(BindMode.NoWeddingRing))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseRingType), ChatType.System);
                return OperationResult.Fail(ItemActionReason.WeddingRingBound);
            }

            uint cost = (uint)((Info.Inventory[index].Info.RequiredAmount * 10) * Settings.ReplaceWedRingCost);

            if (cost > Account.Gold)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotEnoughGoldForWeddingRing), ChatType.System);
                return OperationResult.Fail(ItemActionReason.NotEnoughGold);
            }

            Account.Gold -= cost;

            temp.WeddingRing = Info.Married;
            CurrentRing.WeddingRing = -1;

            Info.Equipment[(int)EquipmentSlot.RingL] = temp;
            Info.Inventory[index] = CurrentRing;

            // The swap leaves each item in the other's cell, which the client cannot work out from the
            // equip alone — hence the two refreshes after it.
            return OperationResult.Ok(
                ItemEffect.GoldSpent(this, cost),
                ItemEffect.Equipped(this, temp, MirGridType.Inventory, (int)EquipmentSlot.RingL),
                ItemEffect.Refreshed(Info.Inventory[index]),
                ItemEffect.Refreshed(Info.Equipment[(int)EquipmentSlot.RingL]));
        }

        public void MarriageRequest()
        {

            if (Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyMarried), ChatType.System);
                return;
            }

            if (Info.MarriedDate.AddDays(Settings.MarriageCooldown) > Context.Now)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MarriageCooldownAfterDivorce), Settings.MarriageCooldown), ChatType.System);
                return;
            }

            if (Info.Level < Settings.MarriageLevelRequired)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedLevelToMarry), Settings.MarriageLevelRequired), ChatType.System);
                return;
            }

            Point target = Functions.PointMove(CurrentLocation, Direction, 1);

            if (!CurrentMap.ValidPoint(target)) return;
            Cell cell = CurrentMap.GetCell(target);
            PlayerObject player = null;

            if (cell.Objects == null || cell.Objects.Count < 1) return;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Context.GetPlayer(ob.Name);
            }



            if (player != null)
            {


                if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedFaceEachOtherForMarriage), ChatType.System);
                    return;
                }

                if (player.Level < Settings.MarriageLevelRequired)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LoverMinLevelMarriage), Settings.MarriageLevelRequired), ChatType.System);
                    return;
                }

                if (player.Info.MarriedDate.AddDays(Settings.MarriageCooldown) > Context.Now)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MarriageCooldownAfterDivorceOther), player.Name, Settings.MarriageCooldown), ChatType.System);
                    return;
                }

                if (!player.AllowMarriage)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ProposalNotAllowed), ChatType.System);
                    return;
                }

                if (player == this)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantMarryYourself), ChatType.System);
                    return;
                }

                if (player.Dead || Dead)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMarryDeadPlayer), ChatType.System);
                    return;
                }

                if (player.MarriageProposal != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyHasMarriageInvitation), player.Info.Name), ChatType.System);
                    return;
                }

                if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWithinMarriageRange), player.Info.Name), ChatType.System);
                    return;
                }

                if (player.Info.Married != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyMarried), player.Info.Name), ChatType.System);
                    return;
                }

                player.MarriageProposal = this;
                player.EmitView(new MarriageRequestView { Name = Info.Name });
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerForMarriageRequest), ChatType.System);
                return;
            }
        }

        public void MarriageReply(bool accept)
        {
            if (MarriageProposal == null || MarriageProposal.Info == null)
            {
                MarriageProposal = null;
                return;
            }

            if (!accept)
            {
                MarriageProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRefusedToMarryYou), Info.Name), ChatType.System);
                MarriageProposal = null;
                return;
            }

            if (Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyMarried), ChatType.System);
                MarriageProposal = null;
                return;
            }

            if (MarriageProposal.Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyMarried), MarriageProposal.Info.Name), ChatType.System);
                MarriageProposal = null;
                return;
            }


            MarriageProposal.Info.Married = Info.Index;
            MarriageProposal.Info.MarriedDate = Context.Now;

            Info.Married = MarriageProposal.Info.Index;
            Info.MarriedDate = Context.Now;

            GetRelationship(false);
            MarriageProposal.GetRelationship(false);

            MarriageProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsMarriedTo), Info.Name), ChatType.System);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsMarriedTo), MarriageProposal.Info.Name), ChatType.System);

            MarriageProposal = null;
        }

        public void DivorceRequest()
        {

            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotMarried), ChatType.System);
                return;
            }


            Point target = Functions.PointMove(CurrentLocation, Direction, 1);
            if (!CurrentMap.ValidPoint(target)) return;
            Cell cell = CurrentMap.GetCell(target);
            PlayerObject player = null;

            if (cell.Objects == null || cell.Objects.Count < 1) return;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Context.GetPlayer(ob.Name);
            }

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                return;
            }

            if (player != null)
            {
                if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                    return;
                }

                if (player == this)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantDivorceSelf), ChatType.System);
                    return;
                }

                if (player.Dead || Dead)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantDivorceDeadPlayer), ChatType.System); //GOT TO HERE, NEED TO KEEP WORKING ON IT.
                    return;
                }

                if (player.Info.Index != Info.Married)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouNotMarriedTo), player.Info.Name), ChatType.System);
                    return;
                }

                if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInDivorceRange), player.Info.Name), ChatType.System);
                    return;
                }

                player.DivorceProposal = this;
                player.EmitView(new DivorceRequestView { Name = Info.Name });
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                return;
            }
        }

        public void DivorceReply(bool accept)
        {
            if (DivorceProposal == null || DivorceProposal.Info == null)
            {
                DivorceProposal = null;
                return;
            }

            if (!accept)
            {
                DivorceProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRefusedDivorceYou), Info.Name), ChatType.System);
                DivorceProposal = null;
                return;
            }

            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotRequireDivorce), ChatType.System);
                DivorceProposal = null;
                return;
            }

            DivorceProposal.Info.Married = 0;
            DivorceProposal.Info.MarriedDate = Context.Now;
            if (DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                EmitEffects(ItemEffect.RefreshedTo(DivorceProposal, DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL]));
            }

            Info.Married = 0;
            Info.MarriedDate = Context.Now;
            if (Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                EmitEffects(ItemEffect.RefreshedTo(this, Info.Equipment[(int)EquipmentSlot.RingL]));
            }

            DivorceProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreDivorced), Info.Name), ChatType.System);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreDivorced), ChatType.System);

            GetRelationship(false);
            DivorceProposal.GetRelationship(false);
            DivorceProposal = null;
        }

        public void GetRelationship(bool CheckOnline = true)
        {
            if (Info.Married == 0)
            {
                EmitView(new LoverView { Name = "", Date = Info.MarriedDate, MapName = "", MarriedDays = 0 });
            }
            else
            {
                CharacterInfo Lover = Context.GetCharacterInfo(Info.Married);

                PlayerObject player = Context.GetPlayer(Lover.Name);

                if (player == null)
                    EmitView(new LoverView { Name = Lover.Name, Date = Info.MarriedDate, MapName = "", MarriedDays = (short)(Context.Now - Info.MarriedDate).TotalDays });
                else
                {
                    EmitView(new LoverView { Name = Lover.Name, Date = Info.MarriedDate, MapName = player.CurrentMap.Info.Title, MarriedDays = (short)(Context.Now - Info.MarriedDate).TotalDays });
                    if (CheckOnline)
                    {
                        player.GetRelationship(false);
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasComeOnline), Info.Name), ChatType.System);
                    }
                }
            }
        }
        public void LogoutRelationship()
        {
            if (Info.Married == 0) return;
            CharacterInfo lover = Context.GetCharacterInfo(Info.Married);

            if (lover == null)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerMarriedIdNotFound), Name, Info.Married));
                return;
            }

            PlayerObject player = Context.GetPlayer(lover.Name);
            if (player != null)
            {
                player.EmitView(new LoverView { Name = Info.Name, Date = player.Info.MarriedDate, MapName = "", MarriedDays = (short)(Context.Now - Info.MarriedDate).TotalDays });
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasGoneOffline), Info.Name), ChatType.System);
            }
        }

        #endregion

        #region Mentorship

        public void MentorBreak(bool force = false)
        {
            if (Info.Mentor == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMentorship), ChatType.System);
                return;
            }

            CharacterInfo partner = Context.GetCharacterInfo(Info.Mentor);
            PlayerObject partnerP = Context.GetPlayer(partner.Name);

            if (force)
            {
                Info.MentorDate = Context.Now.AddDays(Settings.MentorLength);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouHaveMentorshipCooldown), Settings.MentorLength), ChatType.System);
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentorshipExpired), ChatType.System);
            }

            if (Info.IsMentor)
            {
                if (partnerP != null)
                {
                    Info.MentorExp += partnerP.MenteeEXP;
                    partnerP.MenteeEXP = 0;
                }
            }
            else
            {
                if (partnerP != null)
                {
                    partner.MentorExp += MenteeEXP;
                    MenteeEXP = 0;
                }
            }

            Info.Mentor = 0;
            GetMentor(false);

            if (Info.IsMentor && Info.MentorExp > 0)
            {
                GainExp((uint)Info.MentorExp);
                Info.MentorExp = 0;
            }

            partner.Mentor = 0;

            if (partnerP != null)
            {
                partnerP.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentorshipExpired), ChatType.System);
                partnerP.GetMentor(false);
                if (partner.IsMentor && partner.MentorExp > 0)
                {
                    partnerP.GainExp((uint)partner.MentorExp);
                    Info.MentorExp = 0;
                }
            }
            else
            {
                if (partner.IsMentor && partner.MentorExp > 0)
                {
                    partner.Experience += partner.MentorExp;
                    partner.MentorExp = 0;
                }
            }

            Info.IsMentor = false;
            partner.IsMentor = false;
            Info.MentorExp = 0;
            partner.MentorExp = 0;
        }

        public void AddMentor(string Name)
        {
            if (Info.Mentor != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyHaveMentor), ChatType.System);
                return;
            }

            if (Info.Name == Name)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCantMentorYourself), ChatType.System);
                return;
            }

            if (Info.MentorDate > Context.Now)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCantStartNewMentorship), ChatType.System);
                return;
            }

            PlayerObject mentor = Context.GetPlayer(Name);

            if (mentor == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotFindPlayerByName), Name), ChatType.System);
            }
            else
            {
                mentor.MentorRequest = null;

                if (!mentor.AllowMentor)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotAllowMentorRequests), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (mentor.Info.MentorDate > Context.Now)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCantStartMentorshipYet), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (mentor.Info.Mentor != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsAlreadyMentor), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (Info.Class != mentor.Info.Class)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentoredBySameClass), ChatType.System);
                    return;
                }
                if ((Info.Level + Settings.MentorLevelGap) > mentor.Level)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouCanBeMentoredByHigherLevel), Settings.MentorLevelGap), ChatType.System);
                    return;
                }

                mentor.MentorRequest = this;
                mentor.EmitView(new MentorRequestView { Name = Info.Name, Level = Info.Level });
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RequestSent), ChatType.System);
            }

        }

        public void MentorReply(bool accept)
        {
            if (MentorRequest == null || MentorRequest.Info == null)
            {
                MentorRequest = null;
                return;
            }

            if (!accept)
            {
                MentorRequest.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRefusedMentor), Info.Name), ChatType.System);
                MentorRequest = null;
                return;
            }

            if (Info.Mentor != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyHaveStudent), ChatType.System);
                return;
            }

            PlayerObject student = Context.GetPlayer(MentorRequest.Info.Name);
            MentorRequest = null;

            if (student == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNoLongerOnline), student.Name), ChatType.System);
                return;
            }
            else
            {
                if (student.Info.Mentor != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyHasMentor), student.Info.Name), ChatType.System);
                    return;
                }
                if (Info.Class != student.Info.Class)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCanOnlyMentorSameClass), ChatType.System);
                    return;
                }
                if ((Info.Level - Settings.MentorLevelGap) < student.Level)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouCanMentorBelowLevel), Settings.MentorLevelGap), ChatType.System);
                    return;
                }

                student.Info.Mentor = Info.Index;
                student.Info.IsMentor = false;
                Info.Mentor = student.Info.Index;
                Info.IsMentor = true;
                student.Info.MentorDate = Context.Now;
                Info.MentorDate = Context.Now;

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreMentorOf), student.Info.Name), ChatType.System);
                student.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreMentoredBy), Info.Name), ChatType.System);
                GetMentor(false);
                student.GetMentor(false);
            }
        }

        public void GetMentor(bool CheckOnline = true)
        {
            if (Info.Mentor == 0)
            {
                EmitView(new MentorView { Name = "", Level = 0, Online = false, MenteeEXP = 0 });
            }
            else
            {
                CharacterInfo mentor = Context.GetCharacterInfo(Info.Mentor);

                PlayerObject player = Context.GetPlayer(mentor.Name);

                EmitView(new MentorView { Name = mentor.Name, Level = mentor.Level, Online = player != null, MenteeEXP = Info.MentorExp });

                if (player != null && CheckOnline)
                {
                    player.GetMentor(false);
                    player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasComeOnline), Info.Name), ChatType.System);
                }
            }
        }

        public void LogoutMentor()
        {
            if (Info.Mentor == 0) return;

            CharacterInfo mentor = Context.GetCharacterInfo(Info.Mentor);

            if (mentor == null)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerMentorIdNotFound), Name, Info.Mentor));
                return;
            }

            PlayerObject player = Context.GetPlayer(mentor.Name);

            if (!Info.IsMentor)
            {
                mentor.MentorExp += MenteeEXP;
            }

            if (player != null)
            {
                player.EmitView(new MentorView { Name = Info.Name, Level = Info.Level, Online = false, MenteeEXP = mentor.MentorExp });
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasGoneOffline), Info.Name), ChatType.System);
            }
        }

        #endregion

        #region Gameshop

        public void GameShopStock(GameShopItem item)
        {
            int purchased;
            int StockLevel;

            if (item.iStock) //Invididual Stock
            {
                Info.GSpurchases.TryGetValue(item.GIndex, out purchased);
            }
            else //Server Stock
            {
                purchased = Context.GameshopPurchases(item.GIndex);
            }

            if (item.Stock - purchased >= 0)
            {
                StockLevel = item.Stock - purchased;
                EmitView(new GameShopStockView { GIndex = item.GIndex, StockLevel = StockLevel });
            }

        }

        public void GameshopBuy(int GIndex, byte Quantity, int PType)
        {
            if (Quantity < 1 || Quantity > 99) return;

            var shopList = Context.GameShop;
            GameShopItem Product = null;

            int purchased;
            bool stockAvailable = false;
            bool canAfford = false;
            uint CreditCost = 0;
            uint GoldCost = 0;

            List<UserItem> mailItems = new List<UserItem>();

            for (int i = 0; i < shopList.Count; i++)
            {
                if (shopList[i].GIndex == GIndex)
                {
                    Product = shopList[i];
                    break;
                }
            }

            if (Product == null || Product.Info == null || Product.Count < 1 || Product.Info.StackSize < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouBuyItemNotInShop), ChatType.System);
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyNonexistentItem), Info.Name));
                return;
            }

            if (((decimal)(Quantity * Product.Count) / Product.Info.StackSize) > 5) return;

            if (Product.Stock != 0)
            {

                if (Product.iStock) //Invididual Stock
                {
                    Info.GSpurchases.TryGetValue(Product.GIndex, out purchased);
                }
                else //Server Stock
                {
                    purchased = Context.GameshopPurchases(Product.GIndex);
                }

                if (Product.Stock - purchased - Quantity >= 0)
                {
                    stockAvailable = true;
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouBuyMoreThanAvailable), ChatType.System);
                    GameShopStock(Product);
                    MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemStockUnavailable), Info.Name, Product.Info.FriendlyName, Quantity));
                    return;
                }
            }
            else
            {
                stockAvailable = true;
            }

            if (stockAvailable)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemStockAvailable), Info.Name, Product.Info.FriendlyName, Quantity));

                if (PType == 0)
                {
                    var cost = (ulong)Product.CreditPrice * Quantity;
                    if (Product.CanBuyCredit && cost <= Account.Credit)
                    {
                        canAfford = true;
                        CreditCost = (uint)cost;
                    }
                }
                else if (PType == 1)
                {
                    var goldcost = (ulong)Product.GoldPrice * Quantity;
                    if (Product.CanBuyGold && goldcost <= Account.Gold)
                    {
                        canAfford = true;
                        GoldCost = (uint)goldcost;
                    }
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouDontHaveEnoughCurrency), ChatType.System);
                    MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemNotEnoughCurrency), Info.Name, Product.Info.FriendlyName, Quantity));
                    return;
                }
            }
            else
            {
                return;
            }

            if (canAfford)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemEnoughCurrency), Info.Name, Product.Info.FriendlyName, Quantity, PType));
                if (PType == 0)
                {
                    Account.Credit -= CreditCost;
                    Report.CreditChanged(CreditCost, true, Product.Info.FriendlyName);
                    if (CreditCost != 0) EmitEffects(ItemEffect.CreditSpent(this, CreditCost));

                }
                if (PType == 1)
                {
                    Account.Gold -= GoldCost;
                    Report.GoldChanged(GoldCost, true, Product.Info.FriendlyName);
                    if (GoldCost != 0) EmitEffects(ItemEffect.GoldSpent(this, GoldCost));
                }

                if (Product.iStock && Product.Stock != 0)
                {
                    Info.GSpurchases.TryGetValue(Product.GIndex, out purchased);
                    if (purchased == 0)
                    {
                        Info.GSpurchases[Product.GIndex] = Quantity;
                    }
                    else
                    {
                        Info.GSpurchases[Product.GIndex] += Quantity;
                    }
                }

                purchased = Context.GameshopPurchases(Product.GIndex);
                if (purchased == 0)
                {
                    Context.SetGameshopPurchases(Product.GIndex, Quantity);
                }
                else
                {
                    Context.AddGameshopPurchases(Product.GIndex, Quantity);
                }

                if (Product.Stock != 0) GameShopStock(Product);
            }
            else
            {
                return;
            }

            Report.ItemGSBought(Product, Quantity, CreditCost, GoldCost);

            int quantity = Quantity * Product.Count;

            if (Product.Info.StackSize <= 1 || quantity == 1)
            {
                for (int i = 0; i < quantity; i++)
                {
                    UserItem mailItem = Context.CreateFreshItem(Context.GetItemInfo(Product.Info.Index));

                    mailItems.Add(mailItem);
                }
            }
            else
            {
                while (quantity > 0)
                {
                    UserItem mailItem = Context.CreateFreshItem(Context.GetItemInfo(Product.Info.Index));
                    mailItem.Count = 0;
                    for (int i = 0; i < mailItem.Info.StackSize; i++)
                    {
                        mailItem.Count++;
                        quantity--;
                        if (quantity == 0) break;
                    }
                    if (mailItem.Count == 0) break;

                    mailItems.Add(mailItem);

                }
            }

            MailInfo mail = new MailInfo(Info.Index)
            {
                MailID = Context.NextMailId(),
                Sender = "Gameshop",
                Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ThankYouPurchaseGameshop),
                Items = mailItems,
            };
            mail.Send();

            MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyingItemsSent), Info.Name, Product.Info.FriendlyName, Quantity));
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PurchasesSentMailbox), ChatType.Hint);
        }

        public void GetGameShop()
        {
            int purchased;
            int stockLevel;

            for (int i = 0; i < Context.GameShop.Count; i++)
            {
                var item = Context.GameShop[i];

                if (item.Stock != 0)
                {
                    if (item.iStock) //Individual Stock
                    {
                        Info.GSpurchases.TryGetValue(item.GIndex, out purchased);
                    }
                    else //Server Stock
                    {
                        purchased = Context.GameshopPurchases(item.GIndex);
                    }

                    if (item.Stock - purchased >= 0)
                    {
                        stockLevel = item.Stock - purchased;
                        EmitView(new GameShopInfoView { Item = item, StockLevel = stockLevel });
                    }
                }
                else
                {
                    EmitView(new GameShopInfoView { Item = item, StockLevel = item.Stock });
                }
            }
        }

        #endregion

        #region ConquestWall
        public void CheckConquest(bool checkPalace = false)
        {
            if (CurrentMap.tempConquest == null && CurrentMap.Conquest != null)
            {
                ConquestObject swi = CurrentMap.GetConquest(CurrentLocation);
                if (swi != null)
                    EnterSabuk();
                else
                    LeaveSabuk();
            }
            else if (CurrentMap.tempConquest != null)
            {
                if (checkPalace && CurrentMap.Info.Index == CurrentMap.tempConquest.PalaceMap.Info.Index && CurrentMap.tempConquest.GameType == ConquestGame.CapturePalace)
                    CurrentMap.tempConquest.TakeConquest(this);

                EnterSabuk();
            }
        }
        public void EnterSabuk()
        {
            if (WarZone) return;
            WarZone = true;
            RefreshNameColour();
        }

        public void LeaveSabuk()
        {
            if (!WarZone) return;
            WarZone = false;
            RefreshNameColour();
        }
        #endregion

        #region Rental

        public void GetRentedItems()
        {
            EmitView(new RentedItemsView { RentedItems = Info.RentedItems });
        }

        public void ItemRentalRequest()
        {
            if (Dead)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableRentItemsWhileDead), ChatType.System);
                return;
            }

            if (ItemRentalPartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreRentingItem), ChatType.System);
                return;
            }

            var targetPosition = Functions.PointMove(CurrentLocation, Direction, 1);
            if (!CurrentMap.ValidPoint(targetPosition)) return;
            var targetCell = CurrentMap.GetCell(targetPosition);
            PlayerObject targetPlayer = null;

            if (targetCell.Objects == null || targetCell.Objects.Count < 1)
                return;

            foreach (var mapObject in targetCell.Objects)
            {
                if (mapObject.Race != ObjectType.Player)
                    continue;

                targetPlayer = Context.GetPlayer(mapObject.Name);
            }

            if (targetPlayer == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerToRentItem), ChatType.System);
                return;
            }

            if (Info.RentedItems.Count >= 3)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableRentMoreThan3Items), ChatType.System);
                return;
            }

            if (targetPlayer.Info.HasRentedItem)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableToRentItems), targetPlayer.Name), ChatType.System);
                return;
            }

            if (!Functions.FacingEachOther(Direction, CurrentLocation, targetPlayer.Direction,
                targetPlayer.CurrentLocation))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerToRentItem), ChatType.System);
                return;
            }

            if (targetPlayer == this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotRentItemsYourself), ChatType.System);
                return;
            }

            if (targetPlayer.Dead)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableRentItemsToPlayerWhileDead), targetPlayer.Name), ChatType.System);
                return;
            }

            if (!Functions.InRange(targetPlayer.CurrentLocation, CurrentLocation, Globals.DataRange)
                || targetPlayer.CurrentMap != CurrentMap)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetNotInRange), targetPlayer.Name), ChatType.System);
                return;
            }

            if (targetPlayer.ItemRentalPartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsBusy), targetPlayer.Name), ChatType.System);
                return;
            }

            ItemRentalPartner = targetPlayer;
            targetPlayer.ItemRentalPartner = this;

            EmitEffects(
                ItemEffect.RentalRequestSent(this, targetPlayer),
                ItemEffect.RentalRequested(targetPlayer, this));
        }

        public OperationResult SetItemRentalFee(uint amount)
        {
            if (ItemRentalFeeLocked) return OperationResult.Fail(ItemActionReason.RentalLocked);
            if ((ulong)amount + ItemRentalFeeAmount >= uint.MaxValue) return OperationResult.Fail(ItemActionReason.RentalGoldOverflow);
            if (Account.Gold < amount) return OperationResult.Fail(ItemActionReason.NotEnoughGold);
            if (ItemRentalPartner == null) return OperationResult.Fail(ItemActionReason.NoRentalPartner);

            ItemRentalFeeAmount += amount;
            Account.Gold -= amount;

            EmitEffects(ItemEffect.RentalFeeOffered(ItemRentalPartner, amount));

            return OperationResult.Ok();
        }

        public void SetItemRentalPeriodLength(uint days)
        {
            if (days < 1 || days > 30)
                return;

            if (ItemRentalItemLocked)
                return;

            if (ItemRentalPartner == null)
                return;

            ItemRentalPeriodLength = days;
            EmitEffects(ItemEffect.RentalPeriodOffered(ItemRentalPartner, days));
        }

        public OperationResult DepositRentalItem(int from, int to)
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this)
                return OperationResult.Fail(ItemActionReason.NoRentalPartner);

            if (ItemRentalItemLocked) return OperationResult.Fail(ItemActionReason.RentalLocked);

            if (from < 0 || from >= Info.Inventory.Length)
                return OperationResult.Fail(ItemActionReason.InvalidInventorySlot);

            // TODO: Change this check.
            if (to < 0 || to >= 1) return OperationResult.Fail(ItemActionReason.InvalidRentalSlot);

            var item = Info.Inventory[from];

            if (item == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (item.RentalInformation?.RentalLocked == true)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRentUntil), item.FriendlyName, item.RentalInformation.ExpiryDate), ChatType.System);
                return OperationResult.Fail(ItemActionReason.RentalStillActive);
            }

            if (item.Info.Bind.HasFlag(BindMode.UnableToRent))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRent), item.FriendlyName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.BindRestricted);
            }

            if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToRent))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRentBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                return OperationResult.Fail(ItemActionReason.RentalRestricted);
            }

            //Only one item at a time, and the slot is already taken
            if (ItemRentalDepositedItem != null) return OperationResult.Fail(ItemActionReason.RentalSlotOccupied);

            ItemRentalDepositedItem = item;
            Info.Inventory[from] = null;

            RefreshBagWeight();
            UpdateRentalItem();
            Report.ItemMoved(item, MirGridType.Inventory, MirGridType.Renting, from, to);

            return OperationResult.Ok();
        }

        public OperationResult RetrieveRentalItem(int from, int to)
        {
            if (ItemRentalItemLocked) return OperationResult.Fail(ItemActionReason.RentalLocked);

            // TODO: Change this check.
            if (from < 0 || from >= 1) return OperationResult.Fail(ItemActionReason.InvalidRentalSlot);

            if (to < 0 || to >= Info.Inventory.Length)
                return OperationResult.Fail(ItemActionReason.InvalidInventorySlot);

            var item = ItemRentalDepositedItem;

            if (item == null) return OperationResult.Fail(ItemActionReason.ItemNotFound);

            if (Info.Inventory[to] != null) return OperationResult.Fail(ItemActionReason.SlotOccupied);

            Info.Inventory[to] = item;
            ItemRentalDepositedItem = null;

            RefreshBagWeight();
            UpdateRentalItem();
            Report.ItemMoved(item, MirGridType.Renting, MirGridType.Inventory, from, to);

            return OperationResult.Ok();
        }

        private void UpdateRentalItem()
        {
            if (ItemRentalPartner == null)
                return;

            if (ItemRentalDepositedItem != null)
                ItemRentalPartner.CheckItem(ItemRentalDepositedItem);

            EmitEffects(ItemEffect.RentalItemShown(ItemRentalPartner, ItemRentalDepositedItem));
        }

        public void CancelItemRental()
        {
            if (ItemRentalPartner == null)
                return;

            ItemRentalRemoveLocks();

            var rentalPair = new[]  {
                ItemRentalPartner,
                this
            };

            for (var i = 0; i < 2; i++)
            {
                if (rentalPair[i] == null)
                    continue;

                if (rentalPair[i].ItemRentalDepositedItem != null)
                {
                    var item = rentalPair[i].ItemRentalDepositedItem;

                    if (FreeSpace(rentalPair[i].Info.Inventory) < 1)
                    {
                        rentalPair[i].GainItemMail(item, 1);
                        EmitEffects(ItemEffect.ItemDeleted(rentalPair[i], item));
                        rentalPair[i].ItemRentalDepositedItem = null;

                        Report.ItemMailed(item, item.Count, 1);
                    }

                    for (var j = 0; j < rentalPair[i].Info.Inventory.Length; j++)
                    {
                        if (rentalPair[i].Info.Inventory[j] != null)
                            continue;

                        if (rentalPair[i].CanGainItem(item))
                        {
                            var returned = rentalPair[i].RetrieveRentalItem(0, j);

                            // Not a client request, so the adapter has no echo to build from: the two
                            // slots are known right here, and without them the owner never learns
                            // where the item went back to.
                            if (returned.Success)
                                EmitEffects(ItemEffect.RentalItemReturned(rentalPair[i], 0, j));
                        }
                        else
                        {
                            rentalPair[i].GainItemMail(item, 1);
                            EmitEffects(ItemEffect.ItemDeleted(rentalPair[i], item));

                            Report.ItemMailed(item, item.Count, 1);
                        }

                        rentalPair[i].ItemRentalDepositedItem = null;

                        break;
                    }
                }

                if (rentalPair[i].ItemRentalFeeAmount > 0)
                {
                    rentalPair[i].GainGold(rentalPair[i].ItemRentalFeeAmount);
                    rentalPair[i].ItemRentalFeeAmount = 0;

                    Report.GoldChanged(rentalPair[i].ItemRentalFeeAmount, false);
                }

                rentalPair[i].ItemRentalPartner = null;
                EmitEffects(ItemEffect.RentalCancelled(rentalPair[i]));
            }
        }

        public OperationResult ItemRentalLockFee()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this)
                return OperationResult.SilentFail(ItemActionReason.NoRentalPartner);

            bool locked = false;

            if (ItemRentalFeeAmount > 0)
            {
                ItemRentalFeeLocked = true;
                locked = true;

                EmitEffects(ItemEffect.RentalFeeLocked(ItemRentalPartner));
            }

            if (ItemRentalFeeLocked && ItemRentalPartner.ItemRentalItemLocked)
                EmitEffects(ItemEffect.RentalReadyToConfirm(ItemRentalPartner));
            else if (ItemRentalFeeLocked && !ItemRentalPartner.ItemRentalItemLocked)
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLockedRentalFee), Name), ChatType.System);

            return locked ? OperationResult.Ok() : OperationResult.Fail(ItemActionReason.NothingToLock);
        }

        public OperationResult ItemRentalLockItem()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this)
                return OperationResult.SilentFail(ItemActionReason.NoRentalPartner);

            bool locked = false;

            if (ItemRentalDepositedItem != null)
            {
                ItemRentalItemLocked = true;
                locked = true;

                EmitEffects(ItemEffect.RentalItemLocked(ItemRentalPartner));
            }

            if (ItemRentalItemLocked && ItemRentalPartner.ItemRentalFeeLocked)
                EmitEffects(ItemEffect.RentalReadyToConfirm(this));
            else if (ItemRentalItemLocked && !ItemRentalPartner.ItemRentalFeeLocked)
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLockedRentalItem), Name), ChatType.System);

            return locked ? OperationResult.Ok() : OperationResult.Fail(ItemActionReason.NothingToLock);
        }

        private void ItemRentalRemoveLocks()
        {
            ItemRentalFeeLocked = false;
            ItemRentalItemLocked = false;

            if (ItemRentalPartner == null)
                return;

            ItemRentalPartner.ItemRentalFeeLocked = false;
            ItemRentalPartner.ItemRentalItemLocked = false;
        }

        public void ConfirmItemRental()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this ||
                ItemRentalPartner == this || Dead || ItemRentalPartner.Dead)
            {
                CancelItemRental();
                return;
            }

            if (Info.RentedItems.Count >= 3)
            {
                CancelItemRental();
                return;
            }

            if (ItemRentalPartner.Info.HasRentedItem)
            {
                CancelItemRental();
                return;
            }

            if (ItemRentalDepositedItem == null)
                return;

            if (ItemRentalPartner.ItemRentalFeeAmount <= 0)
                return;

            if (ItemRentalDepositedItem.Info.Bind.HasFlag(BindMode.UnableToRent))
                return;

            if (ItemRentalDepositedItem.RentalInformation != null &&
                ItemRentalDepositedItem.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToRent))
                return;

            if (!Functions.InRange(ItemRentalPartner.CurrentLocation, CurrentLocation, Globals.DataRange)
                || ItemRentalPartner.CurrentMap != CurrentMap || !Functions.FacingEachOther(Direction, CurrentLocation,
                    ItemRentalPartner.Direction, ItemRentalPartner.CurrentLocation))
            {
                CancelItemRental();
                return;
            }

            if (!ItemRentalItemLocked || !ItemRentalPartner.ItemRentalFeeLocked ||
                ItemRentalPeriodLength < 1 || ItemRentalPeriodLength > 30)
                return;

            if (!ItemRentalPartner.CanGainItem(ItemRentalDepositedItem))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableReceiveItem), ItemRentalPartner.Name), ChatType.System);
                EmitEffects(ItemEffect.RentalCancelled(this));

                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableToAcceptRentalItem), ChatType.System);
                EmitEffects(ItemEffect.RentalCancelled(ItemRentalPartner));

                ItemRentalRemoveLocks();
                return;
            }

            if (!CanGainGold(ItemRentalPartner.ItemRentalFeeAmount))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotReceiveMoreGold), ChatType.System);
                EmitEffects(ItemEffect.RentalCancelled(this));

                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableReceiveGold), Name), ChatType.System);
                EmitEffects(ItemEffect.RentalCancelled(ItemRentalPartner));

                ItemRentalRemoveLocks();
                return;
            }

            var item = ItemRentalDepositedItem;
            item.RentalInformation = new RentalInformation
            {
                OwnerName = Name,
                ExpiryDate = Context.Now.AddDays(ItemRentalPeriodLength),
                BindingFlags = BindMode.DontDrop | BindMode.DontStore | BindMode.DontSell | BindMode.DontTrade | BindMode.UnableToRent | BindMode.DontUpgrade | BindMode.UnableToDisassemble
            };

            var itemRentalInformation = new ItemRentalInformation
            {
                ItemId = item.UniqueID,
                ItemName = item.FriendlyName,
                RentingPlayerName = ItemRentalPartner.Name,
                ItemReturnDate = item.RentalInformation.ExpiryDate,

            };

            Info.RentedItems.Add(itemRentalInformation);
            ItemRentalDepositedItem = null;

            ItemRentalPartner.GainItem(item);
            ItemRentalPartner.Info.HasRentedItem = true;
            ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouHaveRentedFromUntil), item.FriendlyName, Name, item.RentalInformation.ExpiryDate), ChatType.System);

            GainGold(ItemRentalPartner.ItemRentalFeeAmount);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ReceivedGoldForItemRental), ItemRentalPartner.ItemRentalFeeAmount), ChatType.System);
            ItemRentalPartner.ItemRentalFeeAmount = 0;

            EmitEffects(ItemEffect.RentalConfirmed(this));
            EmitEffects(ItemEffect.RentalConfirmed(ItemRentalPartner));

            ItemRentalRemoveLocks();

            ItemRentalPartner.ItemRentalPartner = null;
            ItemRentalPartner = null;
        }

        #endregion

        public Server.MirEnvir.Timer GetTimer(string key)
        {
            var timerKey = Name + "-" + key;

            return Context.TimerAt(timerKey);
        }
        public void SetTimer(string key, int seconds, byte type = 0)
        {
            if (seconds < 0) seconds = 0;

            var timerKey = Name + "-" + key;

            Timer t = new Timer(timerKey, seconds, type);

            Context.SetTimer(timerKey, t);

            EmitView(new TimerSetView { Key = t.Key, Seconds = t.Seconds, Type = t.Type });
        }
        public void ExpireTimer(string key)
        {
            var timerKey = Name + "-" + key;

            Context.RemoveTimer(timerKey);

            EmitView(new TimerExpiredView { Key = timerKey });
        }
        public void SetCompass(Point location)
        {
            EmitView(new CompassView { Location = location });
        }
        public bool HasHero
        {
            get { return CurrentHero != null; }
        }
        public bool HeroSpawned
        {
            get { return Hero != null; }
        }
        public void SummonHero()
        {
            if (CurrentMap.Info.NoHero)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSummonHeroOnMap), ChatType.System);
                return;
            }

            HeroObject hero = CurrentHero.Class switch
            {
                MirClass.Warrior => new WarriorHero(CurrentHero, this),
                MirClass.Wizard => new WizardHero(CurrentHero, this),
                MirClass.Taoist => new TaoistHero(CurrentHero, this),
                MirClass.Assassin => new AssassinHero(CurrentHero, this),
                MirClass.Archer => new ArcherHero(CurrentHero, this),
                _ => new HeroObject(CurrentHero, this)
            };

            hero.ActionTime = Context.Time + 1000;
            hero.RefreshNameColour();

            if (!hero.Dead)
                SpawnHero(hero);

            Hero = hero;
            Info.HeroSpawned = true;
            EmitEffects(ItemEffect.HeroSpawnState(this, hero.Dead ? HeroSpawnState.Dead : HeroSpawnState.Summoned));
        }
        private void SpawnHero(HeroObject hero)
        {
            if (CurrentMap.ValidPoint(Front))
                hero.Spawn(CurrentMap, Front);
            else
                hero.Spawn(CurrentMap, CurrentLocation);

            for (int i = 0; i < hero.Buffs.Count; i++)
            {
                var buff = hero.Buffs[i];
                buff.LastTime = Context.Time;
                buff.ObjectID = hero.ObjectID;

                hero.AddBuff(buff.Type, null, (int)buff.ExpireTime, buff.Stats, true, true, buff.Values);
            }
        }
        public void DespawnHero()
        {
            if (Hero == null) return;

            Hero.Despawn(true);
            Hero = null;

            EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.Unsummoned));

            Console.WriteLine("[Hero] Hero forcibly despawned and removed.");
        }
        public void ReviveHero()
        {
            if (CurrentMap.Info.NoHero)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroCannotReviveOnMap), ChatType.System);
                return;
            }
            if (CurrentHero == null) return;
            if (CurrentHero.HP != 0) return;

            if (Hero != null)
            {
                if (Hero.Node != null)
                {
                    Hero.Revive(Hero.Stats[Stat.HP], true);
                }
                else
                {
                    CurrentHero.HP = Hero.Stats[Stat.HP];
                    Hero.Dead = false;
                    SpawnHero(Hero);
                }
                EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.Summoned));
            }
            else CurrentHero.HP = -1;
        }

        public void SealHero()
        {
            if (CurrentHero == null) return;
            if (FreeSpace(Info.Inventory) == 0) return;
            if (Settings.HeroSealItemName == string.Empty) return;

            if (Settings.HeroMaximumSealCount > 0 && CurrentHero.SealCount >= Settings.HeroMaximumSealCount)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroCannotBeSealed), ChatType.Hint);
                return;
            }

            ItemInfo itemInfo = Context.GetItemInfo(Settings.HeroSealItemName);
            if (itemInfo == null) return;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.None));
            }

            UserItem item = Context.CreateFreshItem(itemInfo);
            item.AddedStats[Stat.Hero] = CurrentHero.Index;
            if (CanGainItem(item))
                GainItem(item);

            CurrentHero.SealCount++;
            Info.Heroes[CurrentHeroIndex] = null;
            CurrentHero = null;
        }

        public void DeleteHero()
        {
            if (CurrentHero == null) return;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                EmitEffects(ItemEffect.HeroSpawnState(this, HeroSpawnState.None));
            }

            Info.Heroes[CurrentHeroIndex] = null;
            CurrentHero = null;
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroReleasedFromService), ChatType.Hint);
        }

        private bool AddHero(HeroInfo hero)
        {
            int heroCount = Info.Heroes.Count(x => x != null);

            if (heroCount >= Info.MaximumHeroCount)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotSummonMoreHeroes), ChatType.Hint);
                return false;
            }

            for (int i = 0; i < Info.Heroes.Length; i++)
            {
                if (Info.Heroes[i] != null) continue;

                Info.Heroes[i] = hero;
                if (!HasHero)
                {
                    CurrentHero = hero;
                    SummonHero();
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroAddedToStorage), ChatType.Hint);
                    EmitView(new HeroInfoView { Info = hero.ClientInformation, StorageIndex = i - 1 });
                }

                return true;
            }

            return false;
        }

        public void ManageHeroes()
        {
            ClientHeroInformation[] heroes = null;

            if (!Connection.HeroStorageSent)
            {
                heroes = new ClientHeroInformation[Info.Heroes.Length - 1];
                for (int i = 1; i < Info.Heroes.Length; i++)
                    heroes[i - 1] = Info.Heroes[i]?.ClientInformation;
                Connection.HeroStorageSent = true;
            }

            EmitView(new ManageHeroesView
            {
                MaximumCount = Info.MaximumHeroCount,
                CurrentHero = CurrentHero?.ClientInformation,
                Heroes = heroes
            });
        }

        public void SendNPCGoods(List<UserItem> goods, float rate, PanelType panelType, bool hideAddedStats = false)
        {
            EmitView(new NPCGoodsView { List = goods, Rate = rate, Type = panelType, HideAddedStats = hideAddedStats });
        }
    }
}
