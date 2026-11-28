using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class HellLord : MonsterObject
    {   
        protected override bool CanMove { get { return false; } }
        protected override bool CanRegen { get { return false; } }

        private byte _stage = 0;
        private bool _begin = false;

        private bool _raged = false;
        private long _rageDelay = Settings.Minute * 2;
        private long _rageTime;

        private int _bombChance = 3;
        private int _bombSpreadMin = 5;
        private int _bombSpreadMax = 20;

        private int _quakeSpreadMin = 5;
        private int _quakeSpreadMax = 15;
        private int _quakeCount = 5;

        protected internal HellLord(MonsterInfo info) : base(info)
        {
            Direction = MirDirection.Up;
            _begin = true;
        }

        protected override bool InAttackRange()
        {
            if (Target.CurrentMap != CurrentMap) return false;

            return true;
        }

        public override void Turn(MirDirection dir)
        {
        }
        public override bool Walk(MirDirection dir) { return false; }


        public override int Attacked(MonsterObject attacker, int damage, DefenceType type = DefenceType.ACAgility)
        {
            if (_stage >= 4)
            {
                return base.Attacked(attacker, damage, type);
            }

            return 0;
        }
        public override int Attacked(HumanObject attacker, int damage, DefenceType type = DefenceType.ACAgility, bool damageWeapon = true)
        {
            if (_stage >= 4)
            {
                return base.Attacked(attacker, damage, type, damageWeapon);
            }

            return 0;
        }

        public override void ApplyPoison(Poison p, MapObject Caster = null, bool NoResist = false, bool ignoreDefence = true)
        {

        }

        public override void Process()
        {
            if(CurrentMap.Players.Count == 0 && _stage > 0)
            {
                _stage = 0;
                _begin = true;
            }

            base.Process();
        }

        protected override void ProcessTarget()
        {
            if (CurrentMap.Players.Count == 0) return;

            if (!CanAttack) return;

            if (_raged && _rageTime < Context.Time && _stage < 4 || _begin)
            {
                if (_begin)
                {
                    _begin = false;
                }

                _raged = false;

                SpawnKnight();

                BroadcastAttack();
            }

            if (Context.Random.Next(_bombChance) == 0 || _raged)
            {
                SpawnBomb();
            }

            SpawnQuakes();

            ActionTime = Context.Time + 600;
            AttackTime = Context.Time + AttackSpeed;
        }

        protected override void Attack() { }

        private void SpawnQuakes()
        {
            int count = Context.Random.Next(1, _raged ? _quakeCount * 2 : _quakeCount);
            int distance = Context.Random.Next(_quakeSpreadMin, _quakeSpreadMax);

            for (int j = 0; j < CurrentMap.Players.Count; j++)
            {
                Point playerLocation = CurrentMap.Players[j].CurrentLocation;

                for (int i = 0; i < count; i++)
                {
                    Point location = new Point(playerLocation.X + Context.Random.Next(-distance, distance + 1),
                                             playerLocation.Y + Context.Random.Next(-distance, distance + 1));

                    if(Context.Random.Next(10) == 0)
                    {
                        location = playerLocation;
                    }

                    if (!CurrentMap.ValidPoint(location)) continue;

                    var start = Context.Random.Next(5000);

                    var spellObj = new SpellObject
                    {
                        Spell = Context.Random.Next(2) == 0 ? Spell.MapQuake1 : Spell.MapQuake2,
                        Value = Context.Random.Next(Context.Random.Next(Stats[Stat.MinDC], Stats[Stat.MaxDC])),
                        ExpireTime = Context.Time + 2000 + start,
                        TickSpeed = 500,
                        Caster = null,
                        CurrentLocation = location,
                        CurrentMap = CurrentMap,
                        Direction = MirDirection.Up
                    };

                    DelayedAction action = new DelayedAction(DelayedType.Spawn, Context.Time + start, spellObj);
                    CurrentMap.ActionList.Add(action);
                }
            }

        }

        private void SpawnBomb()
        {
            int distance = Context.Random.Next(_bombSpreadMin, _bombSpreadMax);

            for (int j = 0; j < CurrentMap.Players.Count; j++)
            {
                Point playerLocation = CurrentMap.Players[j].CurrentLocation;

                Point location = new Point(playerLocation.X + Context.Random.Next(-distance, distance + 1),
                                             playerLocation.Y + Context.Random.Next(-distance, distance + 1));

                MonsterObject mob = null;
                switch (Context.Random.Next(3))
                {
                    case 0:
                        mob = GetMonster(Context.GetMonsterInfo(Settings.HellBomb1));
                        break;
                    case 1:
                        mob = GetMonster(Context.GetMonsterInfo(Settings.HellBomb2));
                        break;
                    case 2:
                        mob = GetMonster(Context.GetMonsterInfo(Settings.HellBomb3));
                        break;
                }

                if (mob == null) return;

                mob.Spawn(CurrentMap, location);
            }     
        }

        private void SpawnKnight()
        {
            MonsterObject mob = null;

            switch (_stage)
            {
                case 0:
                    mob = GetMonster(Context.GetMonsterInfo(Settings.HellKnight1));
                    break;
                case 1:
                    mob = GetMonster(Context.GetMonsterInfo(Settings.HellKnight2));
                    break;
                case 2:
                    mob = GetMonster(Context.GetMonsterInfo(Settings.HellKnight3));
                    break;
                case 3:
                    mob = GetMonster(Context.GetMonsterInfo(Settings.HellKnight4));
                    break;
            }

            if (mob == null || !(mob is HellKnight)) return;

            HellKnight knight = (HellKnight)mob;
            knight.Owner = this;
            knight.Lord = this;

            Point front = Functions.PointMove(CurrentLocation, MirDirection.DownLeft, 12);

            for (int i = 0; i < 50; i++)
            {
                Point location = new Point(front.X + Context.Random.Next(-10, 10),
                                         front.Y + Context.Random.Next(-10, 10));

                if (CurrentMap.ValidPoint(location))
                {
                    DelayedAction action = new DelayedAction(DelayedType.Spawn, Context.Time + 500, knight, location);
                    CurrentMap.ActionList.Add(action);
                    break;
                }
            }
        }

        public void KnightKilled()
        {
            _rageTime = Context.Time + _rageDelay;
            _raged = true;

            _stage += 1;

            Broadcast(GetInfo());
        }

        public override Packet GetInfo()
        {
            var packet = (S.ObjectMonster)base.GetInfo();
            packet.ExtraByte = _stage;
            return packet;
        }
    }
}
