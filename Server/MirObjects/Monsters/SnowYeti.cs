using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class SnowYeti : MonsterObject
    {
        private const byte AttackRange = 9;

        protected internal SnowYeti(MonsterInfo info)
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
                    if (Context.Random.Next(5) == 0)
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

            if (Context.Random.Next(5) > 0)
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

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            BroadcastAttack();
            DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 500, Target, damage, DefenceType.ACAgility);
            ActionList.Add(action);

            BroadcastAttack(AttackAnimation.Attack2);
            action = new DelayedAction(DelayedType.Damage, Context.Time + 1500, Target, damage, DefenceType.ACAgility);
            ActionList.Add(action);


            ActionTime = Context.Time + 1500;
            AttackTime = Context.Time + AttackSpeed;
            ShockTime = 0;


        }

        public void RangeAttack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            ShockTime = 0;
            ActionTime = Context.Time + 1000;
            AttackTime = Context.Time + AttackSpeed + 1000;
            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            int delay = Functions.MaxDistance(CurrentLocation, Target.CurrentLocation) * 50 + 500; //50 MS per Step

            BroadcastRangeAttack(Target.ObjectID);
            if (damage == 0) return;
            DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + delay, Target, damage, DefenceType.MAC);
            ActionList.Add(action);

        }



        protected override void CompleteRangeAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];

            if (target == null || !target.IsAttackTarget(this) || target.CurrentMap != CurrentMap || target.Node == null) return;

            if (target.Attacked(this, damage, DefenceType.MAC) > 0)
            {
                if (Context.Random.Next(Settings.PoisonResistWeight) >= target.Stats[Stat.PoisonResist])
                {
                    if (Context.Random.Next(3) == 0)
                        target.ApplyPoison(new Poison { PType = PoisonType.Frozen, Duration = 5, TickSpeed = 1000 }, this);
                }
            }
        }
    }
}