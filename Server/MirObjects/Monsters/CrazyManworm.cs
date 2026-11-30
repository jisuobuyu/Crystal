using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class CrazyManworm : MonsterObject
    {
        protected internal CrazyManworm(MonsterInfo info)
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

            if (Context.Random.Next(3) > 0)
            {
                BroadcastAttack();

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.ACAgility, 0);
                ActionList.Add(action);
            }
            else
            {
                BroadcastAttack(AttackAnimation.Attack2);

                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.ACAgility, 1);
                ActionList.Add(action);
            }

            ShockTime = 0;
            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
        }
    }
}
