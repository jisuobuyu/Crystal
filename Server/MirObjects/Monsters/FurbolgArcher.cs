using System.Drawing;
﻿using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class FurbolgArcher : MonsterObject
    {
        public long FearTime;

        protected virtual byte AttackRange
        {
            get
            {
                return 6;
            }
        }

        protected internal FurbolgArcher(MonsterInfo info)
            : base(info)
        {
        }

        protected override bool InAttackRange()
        {
            return CurrentMap == Target.CurrentMap && Functions.InRange(CurrentLocation, Target.CurrentLocation, AttackRange);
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

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            int dist = Functions.MaxDistance(CurrentLocation, Target.CurrentLocation);

            Point location = Functions.PointMove(CurrentLocation, Functions.ReverseDirection(Direction), 2);

            if (dist <= 2 && CurrentMap.ValidPoint(location) && Context.Random.Next(5) == 0)
            {
                JumpBack(2);
                return;
            }

            if (Context.Random.Next(5) > 0)
            {
                Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
                BroadcastRangeAttack(Target.ObjectID);
                ProjectileAttack(damage);
            }
            else
            {
                Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
                BroadcastRangeAttack(Target.ObjectID, RangeAttackAnimation.AttackRange2);
                ProjectileAttack(damage + (damage / 2));
            }
        }

        protected override void ProcessTarget()
        {
            if (Target == null || !CanAttack) return;

            if (InAttackRange() && Context.Time < FearTime)
            {
                Attack();
                return;
            }

            FearTime = Context.Time + 5000;

            if (Context.Time < ShockTime)
            {
                Target = null;
                return;
            }

            int dist = Functions.MaxDistance(CurrentLocation, Target.CurrentLocation);

            if (dist >= AttackRange)
                MoveTo(Target.CurrentLocation);
            else
            {
                MirDirection dir = Functions.DirectionFromPoint(Target.CurrentLocation, CurrentLocation);

                if (Walk(dir)) return;

                switch (Context.Random.Next(2)) //No favour
                {
                    case 0:
                        for (int i = 0; i < 7; i++)
                        {
                            dir = Functions.NextDir(dir);

                            if (Walk(dir))
                                return;
                        }
                        break;
                    default:
                        for (int i = 0; i < 7; i++)
                        {
                            dir = Functions.PreviousDir(dir);

                            if (Walk(dir))
                                return;
                        }
                        break;
                }

            }
        }
    }
}
