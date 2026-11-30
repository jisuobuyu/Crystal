using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class IceCrystalSoldier : MonsterObject
    {
        private long _areaTime;
        protected internal IceCrystalSoldier(MonsterInfo info)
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

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);

            if (Context.Time < _areaTime)
            {
                if (Context.Random.Next(4) == 0)
                {
                    BroadcastAttack(AttackAnimation.Attack2);
                    DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 500, Target, damage * 3 / 2, DefenceType.ACAgility);
                    ActionList.Add(action);
                }
                else
                {
                    base.Attack();
                }
                return;
            }

            _areaTime = Context.Time + 2000 + Context.Random.Next(5) * 1000;

            BroadcastRangeAttack();
            ActionList.Add(new DelayedAction(DelayedType.RangeDamage, Context.Time + 500));

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
            ShockTime = 0;
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]) * 2;
            if (damage == 0) return;

            List<MapObject> targets = FindAllTargets(1, Functions.PointMove(CurrentLocation, Direction, 1));
            if (targets.Count == 0) return;

            for (int i = 0; i < targets.Count; i++)
                targets[i].Attacked(this, damage, DefenceType.MAC);
        }

    }
}