using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class HellPirate : MonsterObject
    {
        protected internal HellPirate(MonsterInfo info)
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
                base.Attack();
            }
            else
            {
                BroadcastAttack(AttackAnimation.Attack2);

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                FullmoonAttack(damage);
            }

            ShockTime = 0;
            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
        }   
    }
}
