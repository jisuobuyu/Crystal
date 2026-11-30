using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects.Monsters;
using S = ServerPackets;
using Server.MirObjects.Combat;

namespace Server.MirObjects
{
    public abstract class MapObject
    {
        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public readonly uint ObjectID;

        /// <summary>
        /// The slice of the world this object needs. Set at construction so an object can be built
        /// against anything, not just the running server.
        /// </summary>
        protected readonly IWorldContext Context;

        protected MapObject() : this(Server.MirEnvir.Envir.Main)
        {
        }

        protected MapObject(IWorldContext context)
        {
            Context = context;
            ObjectID = context.NextObjectId();
        }

        public abstract ObjectType Race { get; }

        public abstract string Name { get; set; }

        public long ExplosionInflictedTime;
        public int ExplosionInflictedStage;

        internal int SpawnThread;

        private Map _currentMap;
        public Map CurrentMap
        {
            set
            {
                _currentMap = value;
                CurrentMapIndex = _currentMap != null ? _currentMap.Info.Index : 0;
            }
            get { return _currentMap; }
        }

        public abstract int CurrentMapIndex { get; set; }
        public abstract Point CurrentLocation { get; set; }
        public abstract MirDirection Direction { get; set; }

        public abstract ushort Level { get; set; }

        public abstract int Health { get; }
        public abstract int MaxHealth { get; }
        public byte PercentHealth
        {
            get { return (byte)(Health / (float)MaxHealth * 100); }
        }

        public byte Light;
        public int AttackSpeed;

        protected long brownTime;
        public virtual long BrownTime
        {
            get { return brownTime; }
            set { brownTime = value; }
        }

        public long CellTime, PKPointTime, LastHitTime, EXPOwnerTime;
        public Color NameColour = Color.White;

        public bool Dead, Undead, Harvested, AutoRev;

        public List<KeyValuePair<string, string>> NPCVar = new List<KeyValuePair<string, string>>();

        public virtual int PKPoints { get; set; }

        public ushort PotHealthAmount, PotManaAmount, HealAmount, VampAmount;

        public bool CoolEye;
        private bool _hidden;

        public bool Hidden
        {
            get
            {
                return _hidden;
            }
            set
            {
                if (_hidden == value) return;
                _hidden = value;
                CurrentMap.Broadcast(new S.ObjectHidden { ObjectID = ObjectID, Hidden = value }, CurrentLocation);
            }
        }

        private bool _observer;
        public bool Observer
        {
            get
            {
                return _observer;
            }
            set
            {
                if (_observer == value) return;
                _observer = value;
                if (!_observer)
                    BroadcastInfo();
                else
                    BroadcastRemove();
            }
        }

        #region Sneaking
        private bool _sneakingActive;
        public bool SneakingActive
        {
            get { return _sneakingActive; }
            set
            {
                if (_sneakingActive == value) return;
                _sneakingActive = value;

                Observer = _sneakingActive;
            }
        }

        private bool _sneaking;
        public bool Sneaking
        {
            get { return _sneaking; }
            set { _sneaking = value; SneakingActive = value; }
        }
        #endregion

        public MapObject _target;
        public virtual MapObject Target
        {
            get { return _target; }
            set
            {
                if (_target == value) return;
                _target = value;
            }

        }

        protected MapObject master;
        public virtual MapObject Master
        {
            get { return master; }
            set { master = value; }
        }

        public MapObject LastHitter, EXPOwner, Owner;
        public long ExpireTime, OwnerTime, OperateTime;
        public int OperateDelay = 100;

        public Stats Stats;

        public List<MonsterObject> Pets = new List<MonsterObject>();
        public virtual List<Buff> Buffs { get; set; } = new List<Buff>();

        public List<PlayerObject> GroupMembers;

        public virtual AttackMode AMode { get; set; }
        public virtual PetMode PMode { get; set; }

        private bool _inSafeZone;
        public bool InSafeZone {
            get { return _inSafeZone; }
            set
            {
                if (_inSafeZone == value) return;
                _inSafeZone = value;
                OnSafeZoneChanged();
            }
        }

        public float ArmourRate, DamageRate; //recieved not given

        public virtual List<Poison> PoisonList { get; set; } = new List<Poison>();
        public PoisonType CurrentPoison = PoisonType.None;
        public List<DelayedAction> ActionList = new List<DelayedAction>();

        public LinkedListNode<MapObject> Node;
        public LinkedListNode<MapObject> NodeThreaded;
        public long RevTime;

        public virtual bool Blocking
        {
            get { return true; }
        }

        public Point Front
        {
            get { return Functions.PointMove(CurrentLocation, Direction, 1); }
        }

        public Point Back
        {
            get { return Functions.PointMove(CurrentLocation, Direction, -1); }

        }

        public virtual void Process()
        {
            if (Master != null && Master.Node == null) Master = null;
            if (LastHitter != null && LastHitter.Node == null) LastHitter = null;
            if (EXPOwner != null && EXPOwner.Node == null) EXPOwner = null;
            if (Target != null && (Target.Node == null || Target.Dead)) Target = null;
            if (Owner != null && Owner.Node == null) Owner = null;

            if (PKPoints > 0 && Context.Time > PKPointTime)
            {
                PKPointTime = Context.Time + Settings.PKDelay * Settings.Second;
                PKPoints--;
            }

            if (LastHitter != null && Context.Time > LastHitTime)
            {
                LastHitter = null;
            }

            if (EXPOwner != null && Context.Time > EXPOwnerTime)
            {
                EXPOwner = null;
            }

            for (int i = 0; i < ActionList.Count; i++)
            {
                if (Context.Time < ActionList[i].Time) continue;
                Process(ActionList[i]);
                ActionList.RemoveAt(i);
            }
        }

        public virtual void OnSafeZoneChanged()
        {

        }

        public abstract void SetOperateTime();

        public int GetAttackPower(int min, int max)
        {
            if (min < 0) min = 0;
            if (min > max) max = min;

            if (Stats[Stat.Luck] > 0)
            {
                if (Stats[Stat.Luck] > Context.Random.Next(Settings.MaxLuck))
                    return max;
            }
            else if (Stats[Stat.Luck] < 0)
            {
                if (Stats[Stat.Luck] < -Context.Random.Next(Settings.MaxLuck))
                    return min;
            }

            return Context.Random.Next(min, max + 1);
        }

        public int GetRangeAttackPower(int min, int max, int range)
        {
            //maxRange = highest possible damage
            //minRange = lowest possible damage

            decimal x = ((decimal)min / (Globals.MaxAttackRange)) * (Globals.MaxAttackRange - range);

            min -= (int)Math.Floor(x);

            return GetAttackPower(min, max);
        }

        public int GetDefencePower(int min, int max)
        {
            if (min < 0) min = 0;
            if (min > max) max = min;

            return Context.Random.Next(min, max + 1);
        }

        public virtual void Remove(HumanObject player)
        {
            player.Enqueue(PresencePackets.Remove(ObjectID));
        }
        public virtual void Add(HumanObject player)
        {
            if (player.Race != ObjectType.Player) return;

            if (Race == ObjectType.Merchant)
            {
                NPCObject npc = (NPCObject)this;
                npc.CheckVisible((PlayerObject)player, true);
                return;
            }

            player.Enqueue(GetInfo());

            //if (Race == ObjectType.Player)
            //{
            //    PlayerObject me = (PlayerObject)this;
            //    player.Enqueue(me.GetInfoEx(player));
            //}
            //else
            //{
            //    player.Enqueue(GetInfo());
            //}
        }
        public virtual void Remove(MonsterObject monster)
        {

        }
        public virtual void Add(MonsterObject monster)
        {

        }

        /// <summary>Delayed actions an object schedules for itself. Ignoring one is harmless.</summary>
        public virtual void Process(DelayedAction action)
        {
        }


        public bool CanFly(Point target)
        {
            Point location = CurrentLocation;

            while (location != target)
            {
                MirDirection dir = Functions.DirectionFromPoint(location, target);

                location = Functions.PointMove(location, dir, 1);

                if (location.X < 0 || location.Y < 0 || location.X >= CurrentMap.Width || location.Y >= CurrentMap.Height) return false;

                if (!CurrentMap.GetCell(location).Valid) return false;
            }

            return true;
        }

        public virtual void Spawned()
        {
            if (Node != null)
                throw new InvalidOperationException("Node is not null, Object already spawned");

            Context.RegisterSpawned(this);

            OperateTime = Context.Time + Context.Random.Next(OperateDelay);

            BroadcastInfo();
            BroadcastHealthChange();

            InSafeZone = CurrentMap != null && CurrentMap.GetSafeZone(CurrentLocation) != null;
        }
        public virtual void Despawn()
        {
            if (Node == null)
                throw new InvalidOperationException("Node is null, Object already Despawned");
            
            BroadcastRemove();
            Context.UnregisterSpawned(this);

            ActionList.Clear();

            for (int i = Pets.Count - 1; i >= 0; i--)
                Pets[i].Die();

            Node = null;
        }

        public MapObject FindObject(uint targetID, int dist)
        {
            for (int d = 0; d <= dist; d++)
            {
                for (int y = CurrentLocation.Y - d; y <= CurrentLocation.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = CurrentLocation.X - d; x <= CurrentLocation.X + d; x += Math.Abs(y - CurrentLocation.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (!cell.Valid || cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob.ObjectID != targetID) continue;

                            return ob;
                        }
                    }
                }
            }
            return null;
        }

        public virtual void Broadcast(Packet p)
        {
            if (p == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    player.Enqueue(p);
            }
        }

        /// <summary>
        /// The same walk for a view: everybody in range is sent the same drawing, and the packet that
        /// carries it stays in the presenter. The object model picks who; the seam picks bytes. See
        /// docs/adr/0013-views-are-pushed.md.
        /// </summary>
        public void BroadcastView(FishingView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.Fishing(player, view);
            }
        }

        /// <summary>The same walk for a line of speech drawn over this object's head.</summary>
        public void BroadcastView(ObjectSpeechView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.ObjectSpeech(player, view);
            }
        }

        /// <summary>The same walk for a pet turning.</summary>
        public void BroadcastView(PetTurnView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.PetTurn(player, view);
            }
        }        /// <summary>The same walk for a corpse appearance.</summary>
        public void BroadcastView(ObjectDiedView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.ObjectDied(player, view);
            }
        }

        /// <summary>The same walk for a revival.</summary>
        public void BroadcastView(ObjectRevivedView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.ObjectRevived(player, view);
            }
        }

        /// <summary>The same walk for a pick swing.</summary>
        public void BroadcastView(ObjectHarvestView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.ObjectHarvest(player, view);
            }
        }        /// <summary>The same walk for a door opening.</summary>
        public void BroadcastView(DoorView view)
        {
            if (view == null || CurrentMap == null) return;

            for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject player = CurrentMap.Players[i];
                if (player == this) continue;

                if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                    ViewPresenter.Door(player, view);
            }
        }

        public virtual void BroadcastInfo()
        {
            Broadcast(GetInfo());
        }

        /// <summary>
        /// Announces a melee attack. Every monster subclass used to build the packet by hand — 232 of
        /// the 243 copies were the same three fields with a different <paramref name="animation"/> — so
        /// the shape lives here and the packet itself is named by the network layer (docs/adr/0015).
        /// The original sweep is docs/adr/0007-attack-packet-shape.md.
        /// </summary>
        /// <param name="animation">Which attack animation the client draws; the first swing by default.</param>
        /// <param name="spell">The spell a swing is cast through, for the few attackers that do that.</param>
        /// <param name="level">The spell level, alongside <paramref name="spell"/>.</param>
        /// <param name="direction">The direction to draw it in; this object's own by default.</param>
        /// <param name="location">The cell to draw it on; this object's own by default.</param>
        protected void BroadcastAttack(
            AttackAnimation animation = AttackAnimation.Attack1,
            Spell spell = Spell.None,
            byte level = 0,
            MirDirection? direction = null,
            Point? location = null)
        {
            Broadcast(ActionPackets.Melee(this, animation, spell, level, direction, location));
        }

        /// <summary>Announces a ranged attack. <paramref name="targetId"/> 0 means "animation only".</summary>
        protected void BroadcastRangeAttack(
            uint targetId = 0,
            RangeAttackAnimation animation = RangeAttackAnimation.AttackRange1,
            Spell spell = Spell.None,
            byte level = 0,
            Point? target = null)
        {
            Broadcast(ActionPackets.Ranged(this, targetId, animation, spell, level, target));
        }

        /// <summary>Announces one step from this object's current cell.</summary>
        protected void BroadcastWalk()
        {
            Broadcast(ActionPackets.Walk(this));
        }

        /// <summary>Announces a run, drawn at the destination when it already differs from the current cell.</summary>
        protected void BroadcastRun(MirDirection? direction = null, Point? location = null)
        {
            Broadcast(ActionPackets.Run(this, direction, location));
        }

        public bool IsAttackTarget(MapObject attacker)
        {
            if (attacker == null || attacker.Node == null) return false;
            if (Dead || attacker == this) return false;

            var flag = true;
            if (Race == ObjectType.Monster)
            {
                // Check if we are a training AI - we can be attacked in safezones
                if (((MonsterObject)this).Info.AI == 56)
                    flag = false;
            }
            if (flag && (InSafeZone || attacker.InSafeZone)) return false;

            switch (attacker.Race)
            {
                case ObjectType.Player:
                    return IsAttackTarget((PlayerObject)attacker);
                case ObjectType.Hero:
                    return IsAttackTarget((HeroObject)attacker);
                case ObjectType.Monster:
                    return IsAttackTarget((MonsterObject)attacker);
                default:
                    throw new NotSupportedException();
            }
        }

        /// <summary>
        /// Nothing that relies on this default can be aimed at. Items, decorations, spells and NPCs
        /// used to throw or restate the same answer from both overloads; they are leaves that can
        /// never be a target, so `false` is what they meant.
        /// </summary>
        public virtual bool IsAttackTarget(HumanObject attacker)
        {
            return false;
        }

        /// <inheritdoc cref="IsAttackTarget(HumanObject)"/>
        public virtual bool IsAttackTarget(MonsterObject attacker)
        {
            return false;
        }
        /// <summary>
        /// Nothing that relies on this default can be hit, so no damage lands and the caller's
        /// attack loop stops. The decorative types that used to throw here — items, spells,
        /// decorations, NPCs and guards — all report <c>IsAttackTarget == false</c>, so the default
        /// says the same thing without an identical stub in each of them.
        /// </summary>
        public virtual int Attacked(HumanObject attacker, int damage, DefenceType type = DefenceType.ACAgility, bool damageWeapon = true)
        {
            return 0;
        }

        /// <inheritdoc cref="Attacked(HumanObject, int, DefenceType, bool)"/>
        public virtual int Attacked(MonsterObject attacker, int damage, DefenceType type = DefenceType.ACAgility)
        {
            return 0;
        }

        public virtual int GetArmour(DefenceType type, MapObject attacker, out bool hit)
        {
            var armour = 0;
            hit = true;
            switch (type)
            {
                case DefenceType.ACAgility:
                    if (Context.Random.Next(Stats[Stat.Agility] + 1) > attacker.Stats[Stat.Accuracy])
                    {
                        BroadcastDamageIndicator(DamageType.Miss);
                        hit = false;
                    }
                    armour = GetDefencePower(Stats[Stat.MinAC], Stats[Stat.MaxAC]);
                    break;
                case DefenceType.AC:
                    armour = GetDefencePower(Stats[Stat.MinAC], Stats[Stat.MaxAC]);
                    break;
                case DefenceType.MACAgility:
                    if (Context.Random.Next(Settings.MagicResistWeight) < Stats[Stat.MagicResist])
                    {
                        BroadcastDamageIndicator(DamageType.Miss);
                        hit = false;
                    }
                    if (Context.Random.Next(Stats[Stat.Agility] + 1) > attacker.Stats[Stat.Accuracy])
                    {
                        BroadcastDamageIndicator(DamageType.Miss);
                        hit = false;
                    }
                    armour = GetDefencePower(Stats[Stat.MinMAC], Stats[Stat.MaxMAC]);
                    break;
                case DefenceType.MAC:
                    if (Context.Random.Next(Settings.MagicResistWeight) < Stats[Stat.MagicResist])
                    {
                        BroadcastDamageIndicator(DamageType.Miss);
                        hit = false;
                    }
                    armour = GetDefencePower(Stats[Stat.MinMAC], Stats[Stat.MaxMAC]);
                    break;
                case DefenceType.Agility:
                    if (Context.Random.Next(Stats[Stat.Agility] + 1) > attacker.Stats[Stat.Accuracy])
                    {
                        BroadcastDamageIndicator(DamageType.Miss);
                        hit = false;
                    }
                    break;
            }
            return armour;
        }

        public virtual void ApplyNegativeEffects(HumanObject attacker, DefenceType type, ushort levelOffset)
        {
            if (attacker.SpecialMode.HasFlag(SpecialItemMode.Paralize) && type != DefenceType.MAC && type != DefenceType.MACAgility && 1 == Context.Random.Next(1, 15))
            {
                ApplyPoison(new Poison { PType = PoisonType.Paralysis, Duration = 5, TickSpeed = 1000 }, attacker);
            }
            if ((attacker.Stats[Stat.Freezing] > 0) && (Settings.PvpCanFreeze || Race != ObjectType.Player) && type != DefenceType.MAC && type != DefenceType.MACAgility)
            {
                if ((Context.Random.Next(Settings.FreezingAttackWeight) < attacker.Stats[Stat.Freezing]) && (Context.Random.Next(levelOffset) == 0))
                    ApplyPoison(new Poison { PType = PoisonType.Slow, Duration = Math.Min(10, (3 + Context.Random.Next(attacker.Stats[Stat.Freezing]))), TickSpeed = 1000 }, attacker);
            }
            if (attacker.Stats[Stat.PoisonAttack] > 0 && type != DefenceType.MAC && type != DefenceType.MACAgility)
            {
                if ((Context.Random.Next(Settings.PoisonAttackWeight) < attacker.Stats[Stat.PoisonAttack]) && (Context.Random.Next(levelOffset) == 0))
                    ApplyPoison(new Poison { PType = PoisonType.Green, Duration = 5, TickSpeed = 1000, Value = Math.Min(10, 3 + Context.Random.Next(attacker.Stats[Stat.PoisonAttack])) }, attacker);
            }
        }

        /// <summary>
        /// Damage that arrives without an attacker, such as a trap or a thorns effect. Objects that
        /// cannot be hit take none of it; items, decorations, NPCs and spells used to throw here.
        /// </summary>
        public virtual int Struck(int damage, DefenceType type = DefenceType.ACAgility)
        {
            return 0;
        }

        public bool IsFriendlyTarget(MapObject ally)
        {
            switch (ally.Race)
            {
                case ObjectType.Player:
                    return IsFriendlyTarget((PlayerObject)ally);
                case ObjectType.Hero:
                    return IsFriendlyTarget((HeroObject)ally);
                case ObjectType.Monster:
                    return IsFriendlyTarget((MonsterObject)ally);
                default:
                    throw new NotSupportedException();
            }
        }

        /// <summary>An object that can never take a side is on nobody's side.</summary>
        public virtual bool IsFriendlyTarget(HumanObject ally)
        {
            return false;
        }

        /// <inheritdoc cref="IsFriendlyTarget(HumanObject)"/>
        public virtual bool IsFriendlyTarget(MonsterObject ally)
        {
            return false;
        }

        /// <summary>Objects that cannot speak have nothing to say back.</summary>
        public virtual void ReceiveChat(string text, ChatType type)
        {
        }

        public abstract Packet GetInfo();

        public virtual void WinExp(uint amount, uint targetLevel = 0)
        {


        }

        public virtual bool CanGainGold(uint gold)
        {
            return false;
        }
        public virtual void WinGold(uint gold)
        {

        }

        public virtual bool Harvest(PlayerObject player) { return false; }

        /// <summary>Objects that cannot be poisoned simply do not keep the poison.</summary>
        public virtual void ApplyPoison(Poison p, MapObject Caster = null, bool NoResist = false, bool ignoreDefence = true)
        {
        }

        public virtual Buff AddBuff(BuffType type, MapObject owner, int duration, Stats stats, bool refreshStats = true, bool updateOnly = false, params int[] values)
        {
            if (!HasBuff(type, out Buff buff))
            {
                buff = new Buff(type)
                {
                    Caster = owner,
                    ObjectID = ObjectID,
                    ExpireTime = duration,
                    LastTime = Context.Time,
                    Stats = stats
                };

                Buffs.Add(buff);
            }
            else
            {
                if (!updateOnly)
                {
                    switch (buff.StackType)
                    {
                        case BuffStackType.ResetDuration:
                            {
                                buff.ExpireTime = duration;
                            }
                            break;
                        case BuffStackType.StackDuration:
                            {
                                buff.ExpireTime += duration;
                            }
                            break;
                        case BuffStackType.StackStat:
                            {
                                if (stats != null)
                                {
                                    buff.Stats.Add(stats);
                                }
                            }
                            break;
                        case BuffStackType.StackStatAndDuration:
                            {
                                if (stats != null)
                                {
                                    buff.Stats.Add(stats);
                                }

                                buff.ExpireTime += duration;
                            }
                            break;
                        case BuffStackType.ResetStat:
                        {
                            if (stats != null)
                            {
                                buff.Stats = stats;
                            }
                        }
                            break;
                        case BuffStackType.ResetStatAndDuration:
                        {
                            buff.ExpireTime = duration;
                            if (stats != null)
                            {
                                buff.Stats = stats;
                            }
                        }
                            break;
                        case BuffStackType.Infinite:
                        case BuffStackType.None:
                            break;
                    }
                }
            }

            if (buff.Properties.HasFlag(BuffProperty.PauseInSafeZone) && InSafeZone)
            {
                buff.Paused = true;
            }

            buff.Stats ??= new Stats();
            buff.Values = values ?? new int[0];

            if (buff.Caster?.Node == null)
                buff.Caster = owner;

            switch (buff.Type)
            {
                case BuffType.MoonLight:
                case BuffType.DarkBody:
                    Hidden = true;
                    Sneaking = true;
                    HideFromTargets();
                    break;
                case BuffType.Hiding:
                case BuffType.ClearRing:
                    Hidden = true;
                    HideFromTargets();
                    break;
            }

            return buff;
        }

        public virtual void RemoveBuff(BuffType b)
        {
            for (int i = 0; i < Buffs.Count; i++)
            {
                if (Buffs[i].Type != b) continue;

                Buffs[i].FlagForRemoval = true;
                Buffs[i].Paused = false;
                Buffs[i].ExpireTime = 0;

                switch(b)
                {
                    case BuffType.Hiding:
                    case BuffType.MoonLight:
                    case BuffType.DarkBody:
                        if (!HasAnyBuffs(b, BuffType.ClearRing, BuffType.Hiding, BuffType.MoonLight, BuffType.DarkBody))
                        {
                            Hidden = false;
                        }
                        break;
                }
            }
        }
        public bool HasBuff(BuffType type)
        {
            for (int i = 0; i < Buffs.Count; i++)
            {
                if (Buffs[i].Type != type) continue;
                return true;
            }
            return false;
        }
        public bool HasBuff(BuffType type, out Buff buff)
        {
            for (int i = 0; i < Buffs.Count; i++)
            {
                if (Buffs[i].Type != type) continue;

                buff = Buffs[i];
                return true;
            }

            buff = null;
            return false;
        }

        public bool HasAnyBuffs(BuffType exceptBuff, params BuffType[] types)
        {
            return Buffs.Select(x => x.Type).Except(new List<BuffType> { exceptBuff }).Intersect(types).Any();
        }

        public virtual void PauseBuff(Buff b)
        {
            if (b.Paused) return;

            b.Paused = true;
        }

        public virtual void UnpauseBuff(Buff b)
        {
            if (!b.Paused) return;

            b.Paused = false;
        }

        protected void HideFromTargets()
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
                        if (ob.Race != ObjectType.Monster) continue;

                        if (ob.Target == this && (!ob.CoolEye || ob.Level < Level)) ob.Target = null;
                    }
                }
            }
        }

        public bool CheckStacked()
        {
            Cell cell = CurrentMap.GetCell(CurrentLocation);

            if (cell.Objects != null)
                for (int i = 0; i < cell.Objects.Count; i++)
                {
                    MapObject ob = cell.Objects[i];
                    if (ob == this || !ob.Blocking) continue;
                    return true;
                }

            return false;
        }

        public virtual bool Teleport(Map temp, Point location, bool effects = true, byte effectnumber = 0)
        {
            if (temp == null || !temp.ValidPoint(location)) return false;

            CurrentMap.RemoveObject(this);
            if (effects) Broadcast(new S.ObjectTeleportOut {ObjectID = ObjectID, Type = effectnumber});
            BroadcastRemove();

            OnTeleportingMap(CurrentMap, temp);

            CurrentMap = temp;
            CurrentLocation = location;

            InTrapRock = false;

            CurrentMap.AddObject(this);
            BroadcastInfo();

            if (effects) Broadcast(new S.ObjectTeleportIn { ObjectID = ObjectID, Type = effectnumber });
            
            BroadcastHealthChange();
            
            return true;
        }

        /// <summary>
        /// Called after leaving the old map and before joining the new one, so a subclass can keep
        /// per-map bookkeeping in step without copying the whole teleport sequence.
        /// </summary>
        protected virtual void OnTeleportingMap(Map from, Map to) { }

        public virtual bool TeleportRandom(int attempts, int distance, Map map = null)
        {
            if (map == null) map = CurrentMap;
            if (map.Cells == null) return false;
            if (map.WalkableCells.Count == 0) return false;

            int cellIndex = Context.Random.Next(map.WalkableCells.Count);

            return Teleport(map, map.WalkableCells[cellIndex]);
        }

        public Point GetRandomPoint(int attempts, int distance, Map map)
        {
            byte edgeoffset = 0;

            if (map.Width < 150)
            {
                if (map.Height < 30) edgeoffset = 2;
                else edgeoffset = 20;
            }

            for (int i = 0; i < attempts; i++)
            {
                Point location;

                if (distance <= 0)
                    location = new Point(edgeoffset + Context.Random.Next(map.Width - edgeoffset), edgeoffset + Context.Random.Next(map.Height - edgeoffset)); //Can adjust Random Range...
                else
                    location = new Point(CurrentLocation.X + Context.Random.Next(-distance, distance + 1),
                                         CurrentLocation.Y + Context.Random.Next(-distance, distance + 1));


                if (map.ValidPoint(location)) return location;
            }

            return new Point(0, 0);
        }

        public virtual void BroadcastHealthChange()
        {
            if (Race != ObjectType.Player && Race != ObjectType.Monster) return;

            byte time = Math.Min(byte.MaxValue, (byte)Math.Max(5, (RevTime - Context.Time) / 1000));
            Packet p = ObjectHealthPacket(time);

            if (Context.Time < RevTime)
            {
                CurrentMap.Broadcast(p, CurrentLocation);
                return;
            }

            if (Race == ObjectType.Monster && !AutoRev && Master == null) return;

            if (Race == ObjectType.Player)
            {
                if (GroupMembers != null) //Send HP to group
                {
                    for (int i = 0; i < GroupMembers.Count; i++)
                    {
                        PlayerObject member = GroupMembers[i];

                        if (this == member) continue;
                        if (member.CurrentMap != CurrentMap || !Functions.InRange(member.CurrentLocation, CurrentLocation, Globals.DataRange)) continue;
                        member.Enqueue(p);
                    }
                }

                return;
            }

            if (Master != null && Master.Race == ObjectType.Player)
            {
                PlayerObject player = (PlayerObject)Master;

                player.Enqueue(p);

                if (player.GroupMembers != null) //Send pet HP to group
                {
                    for (int i = 0; i < player.GroupMembers.Count; i++)
                    {
                        PlayerObject member = player.GroupMembers[i];

                        if (player == member) continue;

                        if (member.CurrentMap != CurrentMap || !Functions.InRange(member.CurrentLocation, CurrentLocation, Globals.DataRange)) continue;
                        member.Enqueue(p);
                    }
                }
            }


            if (EXPOwner != null && EXPOwner.Race == ObjectType.Player)
            {
                PlayerObject player = (PlayerObject)EXPOwner;

                if (player.IsMember(Master)) return;
                
                player.Enqueue(p);

                if (player.GroupMembers != null)
                {
                    for (int i = 0; i < player.GroupMembers.Count; i++)
                    {
                        PlayerObject member = player.GroupMembers[i];

                        if (player == member) continue;
                        if (member.CurrentMap != CurrentMap || !Functions.InRange(member.CurrentLocation, CurrentLocation, Globals.DataRange)) continue;
                        member.Enqueue(p);
                    }
                }
            }
        }

        public void BroadcastDamageIndicator(DamageType type, int damage = 0)
        {
            Packet p = new S.DamageIndicator { ObjectID = ObjectID, Damage = damage, Type = type };

            if (Race == ObjectType.Player)
            {
                PlayerObject player = (PlayerObject)this;
                player.Enqueue(p);
            }
            Broadcast(p);
        }

        /// <summary>Objects that cannot be killed have nothing to do here.</summary>
        public virtual void Die()
        {
        }

        /// <summary>Objects that cannot be shoved stay where they are.</summary>
        public virtual int Pushed(MapObject pusher, MirDirection dir, int distance)
        {
            return 0;
        }

        public bool IsMember(MapObject member)
        {
            if (member == this) return true;
            if (GroupMembers == null || member == null) return false;

            for (int i = 0; i < GroupMembers.Count; i++)
                if (GroupMembers[i] == member) return true;

            return false;
        }

        /// <summary>Objects with no health bar never send one.</summary>
        public virtual void SendHealth(HumanObject player)
        {
        }

        /// <summary>A fresh hit shakes off the paralysis that wears off on contact.</summary>
        protected void ClearParalysisOnHit()
        {
            for (int i = PoisonList.Count - 1; i >= 0; i--)
            {
                if (PoisonList[i].PType != PoisonType.LRParalysis) continue;

                PoisonList.RemoveAt(i);
                OperateTime = 0;
            }
        }

        /// <summary>Tells everyone in range that this object has just been struck.</summary>
        protected void BroadcastStruck(MapObject attacker)
        {
            Broadcast(ObjectStruckPacket(attacker.ObjectID));
        }

        /// <summary>
        /// The health bar for this object, as a value the caller sends wherever it belongs. Six
        /// call sites used to assemble this packet by hand. See
        /// docs/adr/0009-packets-as-values.md.
        /// </summary>
        public Packet ObjectHealthPacket(byte expire)
        {
            return new S.ObjectHealth { ObjectID = ObjectID, Percent = PercentHealth, Expire = expire };
        }

        /// <summary>A spell effect anchored on this object, as a value the caller sends.</summary>
        public Packet ObjectEffectPacket(SpellEffect effect, uint effectType = 0, uint time = 0, uint delayTime = 0)
        {
            return new S.ObjectEffect { ObjectID = ObjectID, Effect = effect, EffectType = effectType, Time = time, DelayTime = delayTime };
        }

        /// <summary>This object being hit. A zero attacker means "no attacker", as in a trap.</summary>
        public Packet ObjectStruckPacket(uint attackerId)
        {
            return new S.ObjectStruck { ObjectID = ObjectID, AttackerID = attackerId, Direction = Direction, Location = CurrentLocation };
        }

        /// <summary>
        /// A spell this object is casting. <paramref name="target"/> null means the spell has no
        /// aimed target; <paramref name="cast"/> distinguishes a wind-up from an instant effect.
        /// </summary>
        public Packet ObjectMagicPacket(Spell spell, MapObject target = null, bool cast = false, byte level = 0)
        {
            return new S.ObjectMagic
            {
                ObjectID = ObjectID,
                Direction = Direction,
                Location = CurrentLocation,
                Spell = spell,
                TargetID = target?.ObjectID ?? 0,
                Target = target?.CurrentLocation ?? default,
                Cast = cast,
                Level = level
            };
        }

        /// <summary>Tells everyone in range about an effect on this object.</summary>
        protected void ShowEffect(SpellEffect effect, uint effectType = 0, uint time = 0, uint delayTime = 0)
        {
            Broadcast(ObjectEffectPacket(effect, effectType, time, delayTime));
        }

        /// <summary>Tells everyone in range that this object has left the map.</summary>
        protected void BroadcastRemove()
        {
            Broadcast(PresencePackets.Remove(ObjectID));
        }

        /// <summary>Tells everyone in range that this object is visible again in its cell.</summary>
        protected void BroadcastShow()
        {
            Broadcast(PresencePackets.Show(ObjectID));
        }

        /// <summary>Tells everyone in range that this object is hidden, without leaving its cell.</summary>
        protected void BroadcastHide()
        {
            Broadcast(PresencePackets.Hide(ObjectID));
        }

        /// <summary>
        /// Tells everyone in range that this object died. Heroes and pets are marked, so the client
        /// can draw them differently.
        /// </summary>
        protected void BroadcastDied()
        {
            Broadcast(new S.ObjectDied
            {
                ObjectID = ObjectID,
                Direction = Direction,
                Location = CurrentLocation,
                Type = (byte)(Master != null ? 1 : 0),
            });
        }

        /// <summary>Tells everyone in range that this object turned on the spot.</summary>
        protected void BroadcastTurn()
        {
            Broadcast(new S.ObjectTurn { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });
        }

        /// <summary>
        /// MagicShield and ElementalBarrier burn their remaining time in proportion to the damage
        /// that got through, so a soft hit barely scratches them. Appears six times inline.
        /// </summary>
        protected static int ShortenShield(long expireTime, int damage, int armour)
        {
            return (int)Math.Min(int.MaxValue, expireTime - ((damage - armour) * 60));
        }

        /// <summary>
        /// Life-steal. The attacker banks what the hit drained and pockets it once it adds up past
        /// two, so fractional gains are not lost.
        /// </summary>
        protected static void DrainLife(HumanObject attacker, int damage, int armour, bool damageWeapon)
        {
            if (attacker.Stats[Stat.HPDrainRatePercent] <= 0 || !damageWeapon) return;

            attacker.HpDrain += DamageMath.HpDrainGain(damage, armour, attacker.Stats[Stat.HPDrainRatePercent]);

            if (attacker.HpDrain <= 2) return;

            int gain = (int)Math.Floor(attacker.HpDrain);
            attacker.ChangeHP(gain);
            attacker.HpDrain -= gain;
        }

        /// <summary>
        /// Applies nothing itself — health belongs to the subclasses — but reports the damage that
        /// survived the armour so both <c>Attacked</c> bodies agree on the number they show.
        /// </summary>
        protected int ReportHit(int damage, int armour)
        {
            var applied = DamageMath.AppliedDamage(damage, armour);

            BroadcastDamageIndicator(DamageType.Hit, -applied);

            return applied;
        }

        public bool InTrapRock
        {
            set
            {
                if (this is PlayerObject)
                {
                    var player = (PlayerObject)this;
                    player.Enqueue(new S.InTrapRock { Trapped = value });
                }
            }
            get
            {
                Point checklocation;

                for (int i = 0; i <= 6; i += 2)
                {
                    checklocation = Functions.PointMove(CurrentLocation, (MirDirection)i, 1);

                    if (checklocation.X < 0) continue;
                    if (checklocation.X >= CurrentMap.Width) continue;
                    if (checklocation.Y < 0) continue;
                    if (checklocation.Y >= CurrentMap.Height) continue;

                    Cell cell = CurrentMap.GetCell(checklocation.X, checklocation.Y);
                    if (!cell.Valid || cell.Objects == null) continue;

                    for (int j = 0; j < cell.Objects.Count; j++)
                    {
                        MapObject ob = cell.Objects[j];
                        switch (ob.Race)
                        {
                            case ObjectType.Monster:
                                if (ob is TrapRock)
                                {
                                    TrapRock rock = (TrapRock)ob;
                                    if (rock.Dead) continue;
                                    if (rock.Target != this) continue;
                                    if (!rock.Visible) continue;
                                }
                                else continue;

                                return true;
                            default:
                                continue;
                        }
                    }
                }
                return false;
            }
        }

    }

    public class Poison
    {
        private MapObject owner;
        public MapObject Owner
        {
            get 
            { 
                return owner switch
                {
                    HeroObject hero => hero.Owner,
                    _ => owner
                };
            }
            set { owner = value; }
        }
        public PoisonType PType;
        public int Value;
        public long Duration, Time, TickTime, TickSpeed;

        public Poison() { }

        public Poison(BinaryReader reader)
        {
            Owner = null;
            PType = (PoisonType)reader.ReadByte();
            Value = reader.ReadInt32();
            Duration = reader.ReadInt64();
            Time = reader.ReadInt64();
            TickTime = reader.ReadInt64();
            TickSpeed = reader.ReadInt64();
        }
    }
}
