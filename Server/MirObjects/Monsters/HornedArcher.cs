using Server.MirDatabase;
using S = ServerPackets;

namespace Server.MirObjects.Monsters
{
    public class HornedArcher : AxeSkeleton
    {
        public long BuffTime;

        protected internal HornedArcher(MonsterInfo info)
            : base(info)
        {
        }

        protected override void ProcessTarget()
        {
            if (Context.Time > BuffTime)
            {
                var friends = FindAllFriends(Info.ViewRange, CurrentLocation);

                if (friends.Count > 0)
                {
                    var friend = friends[Context.Random.Next(friends.Count)];

                    int delay = Functions.MaxDistance(CurrentLocation, friend.CurrentLocation) * 50 + 500;

                    Direction = Functions.DirectionFromPoint(CurrentLocation, friend.CurrentLocation);

                    BroadcastRangeAttack(friend.ObjectID, RangeAttackAnimation.AttackRange2);

                    DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + delay, friend, 0, DefenceType.MACAgility);

                    ActionList.Add(action);

                    BuffTime = Context.Time + 20000;
                    ActionTime = Context.Time + 300;
                    AttackTime = Context.Time + AttackSpeed;
                    ShockTime = 0;
                    return;
                }

                BuffTime = Context.Time + 10000;
            }

            base.ProcessTarget();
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

            BroadcastRangeAttack(Target.ObjectID);

            int damage = GetAttackPower(Stats[Stat.MinDC], Stats[Stat.MaxDC]);
            if (damage == 0) return;

            int delay = Functions.MaxDistance(CurrentLocation, Target.CurrentLocation) * 50 + 500;

            DelayedAction action = new DelayedAction(DelayedType.Damage, Context.Time + delay, Target, damage, DefenceType.ACAgility);
            ActionList.Add(action);
        }

        protected override void CompleteAttack(IList<object> data)
        {
            MapObject target = (MapObject)data[0];
            int damage = (int)data[1];
            DefenceType defence = (DefenceType)data[2];

            if (target == null || target.CurrentMap != CurrentMap || target.Node == null) return;

            if (target.IsFriendlyTarget(this))
            {
                var friends = FindAllFriends(4, target.CurrentLocation);

                var min = Stats[Stat.MinMC];
                var max = Stats[Stat.MaxMC];

                for (int i = 0; i < friends.Count; i++)
                {
                    if (friends[i].Node == null) continue;

                    if (Info.Effect == 0)
                    {
                        var stats = new Stats { [Stat.MinDC] = min, [Stat.MaxDC] = max, [Stat.MinMC] = min, [Stat.MaxMC] = max };
                        friends[i].AddBuff(BuffType.HornedArcherBuff, this, Settings.Second * 10, stats);
                    }
                    else if (Info.Effect == 1)
                    {
                        var stats = new Stats { [Stat.MinAC] = min, [Stat.MaxAC] = max, [Stat.MinMAC] = min, [Stat.MaxMAC] = max };
                        friends[i].AddBuff(BuffType.ColdArcherBuff, this, Settings.Second * 10, stats);
                    }

                    friends[i].OperateTime = 0;
                }
            }
            else if (target.IsAttackTarget(this))
            {
                target.Attacked(this, damage, defence);
            }
        }
    }
}
