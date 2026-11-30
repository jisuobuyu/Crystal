using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class DragonWarrior : MonsterObject
    {
        protected internal DragonWarrior(MonsterInfo info)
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

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
            ShockTime = 0;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            if (Context.Random.Next(5) > 0)
            {
                if (Context.Random.Next(3) > 0)
                {
                    base.Attack();        
                }
                else
                {
                    BroadcastAttack(AttackAnimation.Attack2);

                    int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                    if (damage == 0) return;

                    HalfmoonAttack(damage);
                }
            }
            else
            {
                BroadcastAttack(AttackAnimation.Attack3);
                //Shield Bash Attack

                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);

                SinglePushAttack(damage);

                //TODO - Delay
                PoisonTarget(Target, 3, 5, PoisonType.Dazed);
            }
        }
    }
}

