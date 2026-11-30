using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    class FrozenMiner : MonsterObject
    {

        protected internal FrozenMiner(MonsterInfo info)
            : base(info)
        {
        }

        protected override void Attack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            MirDirection dir = Functions.PreviousDir(Direction);
            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            List<MapObject> targets = FindAllTargets(1, CurrentLocation);

            if ((targets.Count > 1 && Context.Random.Next(2) == 0) || Context.Random.Next(8) == 0)
            {
                BroadcastAttack(AttackAnimation.Attack2);

                for (int i = 0; i < targets.Count; i++)
                {
                    DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 1000, targets[i], (int)(damage * 0.8), DefenceType.ACAgility);
                    ActionList.Add(action);
                }
            }
            else
            {
                BroadcastAttack();
                DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 600, Target, damage, DefenceType.ACAgility);
                ActionList.Add(action);
            }

            ShockTime = 0;
            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;

            if (Target.Dead)
                FindTarget();
        }

    }
}