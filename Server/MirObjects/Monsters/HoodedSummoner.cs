using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class HoodedSummoner : MonsterObject
    {
        public long SlaveSpawnTime;
        public long FearTime;
        public bool slaves1 = false;
        public bool slaves2 = false;

        protected internal HoodedSummoner(MonsterInfo info)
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

            ShockTime = 0;
            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            switch (Context.Random.Next(6))
            {
                case 0:
                case 1:
                case 2:
                case 3:
                    {
                        RangedAttack();
                    }
                    break;
                case 4:
                    {
                        if (Context.Time > SlaveSpawnTime)
                        {
                            BroadcastAttack();
                            slaves1 = true;
                            SpawnSlaves();

                            // Timer added so if many of these mobs are around it doesn't overwhelm players too quickly with scrolls.
                            SlaveSpawnTime = Context.Time + (Settings.Second * 15);
                        }
                        else
                        {
                            RangedAttack();
                        }
                    }
                    break;
                case 5:
                    {
                        if (Context.Time > SlaveSpawnTime)
                        {
                            BroadcastAttack(AttackAnimation.Attack2);
                            slaves2 = true;
                            SpawnSlaves();

                            // Timer added so if many of these mobs are around it doesn't overwhelm players too quickly with scrolls.
                            SlaveSpawnTime = Context.Time + (Settings.Second * 15);
                        }
                        else
                        {
                            RangedAttack();
                        }
                    }
                    break;
                default:
                    {
                        RangedAttack();
                    }
                    break;
            }

            slaves1 = false;
            slaves2 = false;
        }

        private void RangedAttack()
        {
            BroadcastRangeAttack(Target.ObjectID);

            int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
            if (damage == 0) return;
            DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 500, Target, damage, DefenceType.MAC);
            ActionList.Add(action);
        }

        private void SpawnSlaves()
        {
            int count = Math.Min(1, 4 - SlaveList.Count);

            for (int i = 0; i < count; i++)
            {
                MonsterObject mob = null;

                if (slaves1 == true)
                {
                    switch (Context.Random.Next(2))
                    {
                        case 0:
                            mob = GetMonster(Context.GetMonsterInfo(Settings.ScrollMob1));
                            break;
                        case 1:
                            mob = GetMonster(Context.GetMonsterInfo(Settings.ScrollMob2));
                            break;
                    }
                }

                if (slaves2 == true)
                {
                    switch (Context.Random.Next(2))
                    {
                        case 0:
                            mob = GetMonster(Context.GetMonsterInfo(Settings.ScrollMob3));
                            break;
                        case 1:
                            mob = GetMonster(Context.GetMonsterInfo(Settings.ScrollMob4));
                            break;
                    }
                }

                if (mob == null) continue;

                if (!mob.Spawn(CurrentMap, Front))
                    mob.Spawn(CurrentMap, Target.CurrentLocation);

                mob.ActionTime = Context.Time + 2000;
                SlaveList.Add(mob);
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

            if (dist >= Info.ViewRange)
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
