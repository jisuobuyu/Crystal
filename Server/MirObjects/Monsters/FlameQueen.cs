using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class FlameQueen : MonsterObject
    {
        public long FearTime;
        public byte AttackRange = 3;
        private long MassAttackTime;

        protected internal FlameQueen(MonsterInfo info)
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

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            if ((HP * 100 / Stats[Stat.HP]) < 20 && MassAttackTime < Context.Time)
            {
                ShockTime = 0;
                ActionTime = Context.Time + 500;
                AttackTime = Context.Time + (AttackSpeed);

                BroadcastRangeAttack(0);

                List<MapObject> targets = FindAllTargets(7, CurrentLocation, false);

                if (targets.Count == 0) return;

                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);

                for (int i = 0; i < targets.Count; i++)
                {
                    int delay = Functions.MaxDistance(CurrentLocation, targets[i].CurrentLocation) * 50 + 750; //50 MS per Step

                    DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + delay, Target, damage, DefenceType.ACAgility);
                    ActionList.Add(action);
                }

                MassAttackTime = Context.Time + 2000 + (Context.Random.Next(5) * 1000);
                ActionTime = Context.Time + 800;
                AttackTime = Context.Time + (AttackSpeed);
                return;
            }

            if (!Functions.InRange(CurrentLocation, Target.CurrentLocation, 1) || Context.Random.Next(3) == 0)
            {
                BroadcastAttack(AttackAnimation.Attack2);

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.ACAgility);
                ActionList.Add(action);
            }
            else
            {
                BroadcastAttack();

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);

                DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 300, Target, damage, DefenceType.ACAgility);
                ActionList.Add(action);
            }

            ShockTime = 0;
            ActionTime = Context.Time + 500;
            AttackTime = Context.Time + (AttackSpeed);
        }
       
    }
}
