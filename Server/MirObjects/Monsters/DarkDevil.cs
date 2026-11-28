using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class DarkDevil : MonsterObject
    {
        private long _areaTime;

        protected internal DarkDevil(MonsterInfo info) : base(info)
        {
        }

        protected override bool InAttackRange()
        {
            if (Target.CurrentMap != CurrentMap) return false;
            if (Target.CurrentLocation == CurrentLocation) return false;

            return Functions.InRange(CurrentLocation, Target.CurrentLocation, Context.Time > _areaTime ? 3 : 1);
        }

        protected override void Attack()
        {
            if (!Target.IsAttackTarget(this))
            {
                Target = null;
                return;
            }

            if (Context.Time < _areaTime)
            {
                base.Attack();
                return;
            }

            _areaTime = Context.Time + 2000 + Context.Random.Next(3)*1000;

            Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            BroadcastRangeAttack();
            ActionList.Add(new DelayedAction(DelayedType.RangeDamage, Context.Time + 500));

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;
            ShockTime = 0;
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]) * 3;
            if (damage == 0) return;

            List<MapObject> targets = FindAllTargets(1, Functions.PointMove(CurrentLocation, Direction, 2));
            if (targets.Count == 0) return;

            for (int i = 0; i < targets.Count; i++)
            {
                targets[i].Attacked(this, damage, DefenceType.MACAgility);
            }
        }
    }
}
