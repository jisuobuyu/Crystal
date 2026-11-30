using System.Drawing;
﻿using Server.MirEnvir;
using Server.MirNetwork;
using S = ServerPackets;

namespace Server.MirObjects
{
    public sealed class DecoObject : MapObject
    {
        public override ObjectType Race
        {
            get { return ObjectType.Deco; }
        }

        public override string Name { get; set; }
        public override int CurrentMapIndex { get; set; }
        public override Point CurrentLocation { get; set; }
        public override MirDirection Direction { get; set; }
        public override ushort Level { get; set; }
        public override bool Blocking
        {
            get
            {
                return false;
            }
        }

        public int Image;

        public override int Health
        {
            get { throw new NotSupportedException(); }
        }
        public override int MaxHealth
        {
            get { throw new NotSupportedException(); }
        }


        public override void Process()
        {           
            //Cell cell = CurrentMap.GetCell(CurrentLocation);
            //for (int i = 0; i < cell.Objects.Count; i++)
            //    ProcessDeco(cell.Objects[i]);
        }

        public override void SetOperateTime()
        {
            long time = Context.Time + 2000;

            //if (TickTime < time && TickTime > Context.Time)
            //    time = TickTime;

            if (OwnerTime < time && OwnerTime > Context.Time)
                time = OwnerTime;

            if (ExpireTime < time && ExpireTime > Context.Time)
                time = ExpireTime;

            if (PKPointTime < time && PKPointTime > Context.Time)
                time = PKPointTime;

            if (LastHitTime < time && LastHitTime > Context.Time)
                time = LastHitTime;

            if (EXPOwnerTime < time && EXPOwnerTime > Context.Time)
                time = EXPOwnerTime;

            if (BrownTime < time && BrownTime > Context.Time)
                time = BrownTime;

            for (int i = 0; i < ActionList.Count; i++)
            {
                if (ActionList[i].Time >= time && ActionList[i].Time > Context.Time) continue;
                time = ActionList[i].Time;
            }

            for (int i = 0; i < PoisonList.Count; i++)
            {
                if (PoisonList[i].TickTime >= time && PoisonList[i].TickTime > Context.Time) continue;
                time = PoisonList[i].TickTime;
            }

            for (int i = 0; i < Buffs.Count; i++)
            {
                if (Buffs[i].NextTime >= time && Buffs[i].NextTime > Context.Time) continue;
                time = Buffs[i].NextTime;
            }

            if (OperateTime <= Context.Time || time < OperateTime)
                OperateTime = time;
        }

        public override Packet GetInfo()
        {
            return ObjectInfoPackets.Deco(new DecoInfoView
            {
                ObjectID = ObjectID,
                Location = CurrentLocation,
                Image = Image
            });
        }

        public override void Despawn()
        {
            base.Despawn();
        }
    }
}
