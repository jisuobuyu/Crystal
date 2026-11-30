using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class RhinoPriest : AxeSkeleton
    {
        protected internal RhinoPriest(MonsterInfo info)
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
            bool range = CurrentLocation == Target.CurrentLocation || !Functions.InRange(CurrentLocation, Target.CurrentLocation, 1);

            ActionTime = Context.Time + 300;
            AttackTime = Context.Time + AttackSpeed;

            if (!range)
            {
                BroadcastAttack();
                int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
                if (damage == 0) return;

                DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + 600, Target, damage, DefenceType.ACAgility);
                ActionList.Add(action);
            }
            else
            {
                AttackTime = Context.Time + AttackSpeed + 500;

                int damage = GetAttackPower(Stats[Stat.MinMC], Stats[Stat.MaxMC]);
                if (damage == 0) return;

                if (Context.Random.Next(3) > 0)
                {
                    //Rhino Ranged Attack
                    BroadcastRangeAttack(Target.ObjectID);

                    DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 600, Target, damage, DefenceType.MACAgility, false);
                    ActionList.Add(action);
                }
                else
                {
                    //Blue Circle Attack
                    BroadcastRangeAttack(Target.ObjectID, RangeAttackAnimation.AttackRange2);

                    DelayedAction action = new DelayedAction(DelayedType.RangeDamage, Context.Time + 500, Target, damage, DefenceType.MAC, true);
                    ActionList.Add(action);
                }
            }
        }

        protected override void CompleteRangeAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];
            bool poison = (bool)data[3];

            if (target == null || !target.IsAttackTarget(this) || target.CurrentMap != CurrentMap || target.Node == null) return;

            if (target.Attacked(this, damage, defence) <= 0) return;

            if (poison)
            {
                if (Context.Random.Next(4) > 0)
                {
                    PoisonTarget(target, 2, 5, PoisonType.Slow, 1000);
                }
                else
                {
                    PoisonTarget(target, 4, 5, PoisonType.Frozen, 1000);
                }
            }
            else
            {
                var stats = new Stats
                {
                    [Stat.MaxDC] = damage * -1,
                    [Stat.MaxMC] = damage * -1,
                    [Stat.MaxSC] = damage * -1
                };

                target.AddBuff(BuffType.RhinoPriestDebuff, this, Settings.Second * (5 + damage), stats);
            }
        }
    }
}
