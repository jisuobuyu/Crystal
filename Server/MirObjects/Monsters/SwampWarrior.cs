using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class SwampWarrior : MonsterObject
    {
        protected virtual byte AttackRange
        {
            get
            {
                return 6;
            }
        }

        protected internal SwampWarrior(MonsterInfo info)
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

            ShockTime = 0;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            bool ranged = CurrentLocation == Target.CurrentLocation || !Functions.InRange(CurrentLocation, Target.CurrentLocation, 1);

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;

            if (!ranged)
            {
                BroadcastAttack();
                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.ACAgility);
                ActionList.Add(action);
            }
            else
            {
                BroadcastRangeAttack(Target.ObjectID);

                AttackTime = Context.Time + AttackSpeed + 500;
                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 500, Target, damage, DefenceType.MAC);
                ActionList.Add(action);
            }
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];

            if (target == null || !target.IsAttackTarget(this) || target.CurrentMap != CurrentMap || target.Node == null) return;

            target.Attacked(this, damage, defence);

            if (Context.Random.Next(1) > 0) // Random chance for poison to be either Green or Red (set to 50/50 chance)
            {
                PoisonTarget(target, 8, 5, PoisonType.Green, 2000);
            }
            else
            {
                PoisonTarget(target, 8, 5, PoisonType.Red, 2000);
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
        }
    }
}
