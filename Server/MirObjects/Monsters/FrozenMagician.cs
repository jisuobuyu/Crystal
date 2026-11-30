using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class FrozenMagician : MonsterObject
    {
        private const byte AttackRange = 9;

        protected internal FrozenMagician(MonsterInfo info)
            : base(info)
        {
        }

        protected override bool InAttackRange()
        {
            return CurrentMap == Target.CurrentMap && Functions.InRange(CurrentLocation, Target.CurrentLocation, 1);
        }

        protected bool InRangeAttackRange()
        {
            return CurrentMap == Target.CurrentMap && Functions.InRange(CurrentLocation, Target.CurrentLocation, AttackRange);
        }

        protected override void ProcessTarget()
        {
            if (Target == null || Dead) return;

            if (!InAttackRange())
            {
                if (CanAttack)
                {
                    if (Context.Random.Next(2) == 0)
                        RangeAttack();
                }
                if (CurrentLocation == Target.CurrentLocation)
                {
                    MirDirection direction = (MirDirection)Context.Random.Next(8);
                    int rotation = Context.Random.Next(2) == 0 ? 1 : -1;

                    for (int d = 0; d < 8; d++)
                    {
                        if (Walk(direction)) break;

                        direction = Functions.ShiftDirection(direction, rotation);
                    }
                }
                else
                    MoveTo(Target.CurrentLocation);
            }

            if (!CanAttack) return;

            if (Context.Random.Next(3) > 0)
            {
                if (InAttackRange())
                    Attack();
            }
            else RangeAttack();

            if (Context.Time < ShockTime)
            {
                Target = null;
                return;
            }
        }

        protected override void Attack()
        {

            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            ShockTime = 0;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;


            BroadcastAttack();

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 600, Target, damage, DefenceType.ACAgility, false);
            ActionList.Add(action);

        }

        public void RangeAttack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            ShockTime = 0;
            ActionTime = Context.Time + 1500;
            AttackTime = Context.Time + AttackSpeed + 1000;
            int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
            if (damage == 0) return;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            int delay = Functions.MaxDistance(CurrentLocation, Target.CurrentLocation) * 50 + 500; //50 MS per Step

            if (Context.Random.Next(3) > 0)
            {
                BroadcastRangeAttack(Target.ObjectID);
                if (damage == 0) return;
                DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 100 + delay, Target, damage, DefenceType.MACAgility);
                ActionList.Add(action);
            }
            else
            {

                BroadcastRangeAttack(Target.ObjectID, RangeAttackAnimation.AttackRange2);
                if (damage == 0) return;
                DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 250 + delay, Target, damage * 3 / 2, DefenceType.MACAgility);
                ActionList.Add(action);
            }
        }
    }
}