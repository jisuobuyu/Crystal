using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class ArmadilloElder : Armadillo
    {
        protected internal ArmadilloElder(MonsterInfo info)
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

            ShockTime = 0;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;

            switch (Context.Random.Next(0, 6))
            {
                case 0:
                    {
                        Retreat();
                        _runAway = true;
                    }
                    break;
                case 1:
                    {
                        BroadcastAttack(AttackAnimation.Attack2);
                        int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                        if (damage == 0) return;

                        Target.Pushed(this, Direction, 2);
                    }
                    break;
                default:
                    {
                        BroadcastAttack();
                        int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]) * 2;
                        if (damage == 0) return;

                        DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 400, Target, damage, DefenceType.ACAgility);
                        ActionList.Add(action);
                    }
                    break;
            }
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            //Retreat attack does no damage
        }
    }
}
