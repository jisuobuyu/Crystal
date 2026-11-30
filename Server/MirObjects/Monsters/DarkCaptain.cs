using System.Drawing;
﻿using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class DarkCaptain : MonsterObject
    {
        protected long _ThunderTime;
        protected long _MassThunderTime;
        protected long _OrbTime;

        protected internal DarkCaptain(MonsterInfo info)
            : base(info)
        {
            _ThunderTime = Context.Time + 10000;
            _MassThunderTime = Context.Time + 20000;
        }

        protected override void Attack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            ShockTime = 0;
            ActionTime = Context.Time + 300;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            if (_ThunderTime < Context.Time)
            {
                AttackTime = Context.Time + AttackSpeed;

                _ThunderTime = Context.Time + 10000 + Context.Random.Next(0, 10000);

                BroadcastRangeAttack(0);

                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.MACAgility, 2);
                ActionList.Add(action);
                return;
            }

            if (_MassThunderTime < Context.Time)
            {
                AttackTime = Context.Time + AttackSpeed;

                _MassThunderTime = Context.Time + 20000 + Context.Random.Next(0, 30000);

                BroadcastRangeAttack(0, RangeAttackAnimation.AttackRange2);

                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.MACAgility, 5);
                ActionList.Add(action);
                return;
            }

            if (_OrbTime < Context.Time)
            {
                AttackTime = Context.Time + AttackSpeed;

                _OrbTime = Context.Time + 30000 + Context.Random.Next(0, 10000);

                BroadcastRangeAttack(0, RangeAttackAnimation.AttackRange3);

                var attempts = 4;
                var distance = 4;

                for (int i = 0; i < attempts; i++)
                {
                    var location = new Point(CurrentLocation.X + Context.Random.Next(-distance, distance + 1),
                                         CurrentLocation.Y + Context.Random.Next(-distance, distance + 1));

                    if (PowerBead.SpawnRandom(this, location, Context)) break;
                }           

                return;
            }

            if (Context.Random.Next(5) == 0)
            {
                BroadcastAttack(AttackAnimation.Attack3);

                TeleportBehindWeakerTarget();
                return;
            }

            if (Context.Random.Next(5) > 0)
            {
                AttackTime = Context.Time + AttackSpeed;

                //Sword Attack
                BroadcastAttack();

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                LineAttack(damage, 2, 300, DefenceType.ACAgility, Context.Random.Next(5) == 0);
            }
            else
            {
                AttackTime = Context.Time + AttackSpeed;

                BroadcastAttack(AttackAnimation.Attack2);

                //PushAttack
                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                FullmoonAttack(damage, 500, DefenceType.ACAgility, Context.Random.Next(1, 3));
            }
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];
            int range = (int)data[3];

            if (target == null || !target.IsAttackTarget(this) || target.CurrentMap != CurrentMap || target.Node == null) return;

            var targets = FindAllTargets(range, CurrentLocation, false);

            for (int i = 0; i < targets.Count; i++)
            {
                targets[i].Attacked(this, damage, defence);
            }
        }

        private void TeleportBehindWeakerTarget()
        {
            List<MapObject> targets = FindAllTargets(Info.ViewRange, CurrentLocation);

            var newTarget = Target;

            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Stats[Stat.MinDC] > Target.Stats[Stat.MinDC]) continue;

                newTarget = targets[i];
                break;
            }

            Target = newTarget;

            MirDirection reverse = Functions.ReverseDirection(Target.Direction);

            Point location = Functions.PointMove(Target.CurrentLocation, reverse, 1);

            Direction = Functions.DirectionFromPoint(location, Target.CurrentLocation);

            Teleport(CurrentMap, location, true, Info.Effect);
        }

        public override void Die()
        {
            base.Die();

            //Kill Minions
            for (int i = SlaveList.Count - 1; i >= 0; i--)
            {
                if (!SlaveList[i].Dead && SlaveList[i].Node != null)
                {
                    SlaveList[i].Die();
                }
            }
        }
    }
}
