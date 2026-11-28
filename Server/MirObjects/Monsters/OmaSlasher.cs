using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class OmaSlasher : MonsterObject
    {
        protected internal OmaSlasher(MonsterInfo info)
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
            
            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            BroadcastAttack();

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            HalfmoonAttack(damage);
        }
    }
}
