using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class Mandrill : MutatedManworm
    {
        public override byte TeleportEffect { get { return 7; } }

        protected internal Mandrill(MonsterInfo info)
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

            BroadcastAttack(0);

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 300, Target, damage, DefenceType.ACAgility);
            ActionList.Add(action);

            ShockTime = 0;
            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
        }
    }
}
