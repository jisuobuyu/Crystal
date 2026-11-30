using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class TucsonGeneral : MonsterObject
    {

        private long _RageTime;

        private const int _RockCount = 15;

        protected internal TucsonGeneral(MonsterInfo info)
            : base(info)
        {
        }

        protected override bool InAttackRange()
        {
            return CurrentMap == Target.CurrentMap && Functions.InRange(CurrentLocation, Target.CurrentLocation, Info.ViewRange);
        }

        protected override void Attack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
            ShockTime = 0;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            bool ranged = CurrentLocation == Target.CurrentLocation || !Functions.InRange(CurrentLocation, Target.CurrentLocation, 2);

            if (Context.Time > _RageTime)
            {
                BroadcastRangeAttack(0);

                _RageTime = Context.Time + 20000;

                AttackTime = Context.Time + 8000;

                var targets = FindAllTargets(10, CurrentLocation, false);

                for (int i = 0; i < _RockCount; i++)
                {
                    Point location = new Point(CurrentLocation.X + Context.Random.Next(-Info.ViewRange, Info.ViewRange + 1),
                                                                 CurrentLocation.Y + Context.Random.Next(-Info.ViewRange, Info.ViewRange + 1));

                    if (Context.Random.Next(3) == 0 && targets.Count > 0)
                    {
                        location = targets[Context.Random.Next(targets.Count)].CurrentLocation;
                    }

                    if (location.X == CurrentLocation.X || location.Y == CurrentLocation.Y) continue;

                    var start = Context.Random.Next(0, 5000);
                    var value = Context.Random.Next(Stats[Stat.MinDC], Stats[Stat.MaxDC]);

                    var spellObj = new SpellObject
                    {
                        Spell = Spell.TucsonGeneralRock,
                        Value = value,
                        ExpireTime = Context.Time + 2000 + start,
                        TickSpeed = 1000,
                        Caster = this,
                        CurrentLocation = location,
                        CurrentMap = CurrentMap,
                        Direction = MirDirection.Up,
                        StartTime = Context.Time + 1000 + start
                    };

                    DelayedAction action = new DelayedAction(DelayedType.Spawn, Context.Time + start, spellObj);
                    CurrentMap.ActionList.Add(action);
                }

                return;
            }

            if (!ranged && Context.Random.Next(4) > 0)
            {
                if (Context.Random.Next(3) > 0)
                {
                    BroadcastAttack();
                    int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                    if (damage == 0) return;

                    DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 500, Target, damage, DefenceType.ACAgility, false);
                    ActionList.Add(action);
                }
                else
                {
                    BroadcastAttack(AttackAnimation.Attack2);
                    int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                    if (damage == 0) return;

                    DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 500, Target, damage, DefenceType.ACAgility, true);
                    ActionList.Add(action);
                }
            }
            else
            {
                if (Context.Random.Next(4) > 0)
                {
                    BroadcastRangeAttack(Target.ObjectID, RangeAttackAnimation.AttackRange2);
                    int damage = GetAttackPower(Stats[Stat.MinSC], Stats[Stat.MaxSC]);
                    if (damage == 0) return;

                    ProjectileAttack(damage, DefenceType.MACAgility);
                }
                else
                {
                    BroadcastRangeAttack(Target.ObjectID, RangeAttackAnimation.AttackRange3);
                    int damage = GetAttackPower(Stats[Stat.MinSC], Stats[Stat.MaxSC] * 2);
                    if (damage == 0) return;

                    DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 500, Target, damage, DefenceType.ACAgility, true);
                    ActionList.Add(action);
                }
            }
        }

        protected override void CompleteAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];
            bool stomp = (bool)data[3];

            if (target == null || !target.IsAttackTarget(this) || target.CurrentMap != CurrentMap || target.Node == null) return;

            if (stomp)
            {
                var targets = FindAllTargets(3, CurrentLocation, false);

                for (int i = 0; i < targets.Count; i++)
                {
                    if (targets[i].Attacked(this, damage, defence) <= 0) continue;

                    PoisonTarget(targets[i], 3, 5, PoisonType.Paralysis, 1000);
                }
            }
            else
            {
                target.Attacked(this, damage, defence);
            }
        }

        protected override void ProcessTarget()
        {
            if (Target == null) return;

            if (InAttackRange() && CanAttack)
            {
                Attack();
                return;
            }

            if (Context.Time < ShockTime)
            {
                Target = null;
                return;
            }

            MoveTo(Target.CurrentLocation);
        }
    }
}
