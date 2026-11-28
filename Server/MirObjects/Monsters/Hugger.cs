using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects.Monsters
{
    public class Hugger : MonsterObject
    {
        public long ExplosionTime;

        protected internal Hugger(MonsterInfo info)
            : base(info)
        {
            ExplosionTime = Context.Time + 1000 * 60 * 5;
        }

        protected override void ProcessTarget()
        {
            if (!CanAttack) return;

            if (Target == null)
            {
                Die(); return;
            }

            if (Context.Time > ExplosionTime)
            {
                Die(); return;
            }

            if (InAttackRange())
            {
                Attack();

                if (Target.Dead)
                    Die();

                return;
            }

            if (Context.Time < ShockTime)
            {
                Target = null;
                return;
            }

            MoveTo(Target.CurrentLocation);
        }

        public override void Die()
        {
            ActionList.Add(new DelayedAction(DelayedType.Die, Context.Time + 500));
            base.Die();
        }

        protected override void CompleteDeath(IList<object> data)
        {
            List<MapObject> targets = FindAllTargets(1, CurrentLocation, false);
            if (targets.Count == 0) return;

            for (int i = 0; i < targets.Count; i++)
            {
                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                if (targets[i].Attacked(this, damage, DefenceType.ACAgility) <= 0) return;

                PoisonTarget(targets[i], 5, 5, PoisonType.Green, 2000);
            }
        }

    }
}
