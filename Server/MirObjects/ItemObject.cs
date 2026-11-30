using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using S = ServerPackets;

namespace Server.MirObjects
{
    public sealed class ItemObject : MapObject
    {
        public override ObjectType Race
        {
            get { return ObjectType.Item; }
        }

        public override string Name
        {
            get { return Item == null ? string.Empty : Item.Info.FriendlyName; }
            set { throw new NotSupportedException(); }
        }

        public override int CurrentMapIndex { get; set; }
        public override Point CurrentLocation { get; set; }
        public override MirDirection Direction
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }
        public override ushort Level
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override bool Blocking
        {
            get { return false; }
        }

        public uint Gold;
        public UserItem Item;


        public override int Health
        {
            get { throw new NotSupportedException(); }
        }

        public override int MaxHealth
        {
            get { throw new NotSupportedException(); }
        }

        public ItemObject(MapObject dropper, UserItem item, bool deathDrop = false)
        {
            if (deathDrop)//player dropped it when he died: allow for time to run back and pickup his drops
                ExpireTime = Context.Time + Settings.PlayerDiedItemTimeOut * Settings.Minute;
            else
                ExpireTime = Context.Time + Settings.ItemTimeOut * Settings.Minute;

            Item = item;

            if (Item.IsAdded)
                NameColour = Color.Cyan;
			else
			{
				if (item.Info.Grade == ItemGrade.None)
					NameColour = Color.White;
				if (item.Info.Grade == ItemGrade.Common)
					NameColour = Color.White;
				if (item.Info.Grade == ItemGrade.Rare)
					NameColour = Color.DeepSkyBlue;
				if (item.Info.Grade == ItemGrade.Legendary)
					NameColour = Color.DarkOrange;
				if (item.Info.Grade == ItemGrade.Mythical)
					NameColour = Color.Plum;
                if (item.Info.Grade == ItemGrade.Heroic)
                    NameColour = Color.Red;
            }

			CurrentMap = dropper.CurrentMap;
            CurrentLocation = dropper.CurrentLocation;
        }
        public ItemObject(MapObject dropper, UserItem item, Point manualpoint)
        {
            ExpireTime = Context.Time + Settings.ItemTimeOut * Settings.Minute;

            Item = item;

			if (Item.IsAdded)
				NameColour = Color.Cyan;
			else
			{
				if (item.Info.Grade == ItemGrade.None)
					NameColour = Color.White;
				if (item.Info.Grade == ItemGrade.Common)
					NameColour = Color.White;
				if (item.Info.Grade == ItemGrade.Rare)
					NameColour = Color.DeepSkyBlue;
				if (item.Info.Grade == ItemGrade.Legendary)
					NameColour = Color.DarkOrange;
				if (item.Info.Grade == ItemGrade.Mythical)
					NameColour = Color.Plum;
                if (item.Info.Grade == ItemGrade.Heroic)
                    NameColour = Color.Red;
            }

            CurrentMap = dropper.CurrentMap;
            CurrentLocation = manualpoint;
        }
        public ItemObject(MapObject dropper, uint gold)
        {
            ExpireTime = Context.Time + Settings.ItemTimeOut * Settings.Minute;

            Gold = gold;

            CurrentMap = dropper.CurrentMap;
            CurrentLocation = dropper.CurrentLocation;
        }
        public ItemObject(MapObject dropper, uint gold, Point manualLocation)
        {
            ExpireTime = Context.Time + Settings.ItemTimeOut * Settings.Minute;

            Gold = gold;

            CurrentMap = dropper.CurrentMap;
            CurrentLocation = manualLocation;
        }
         
        public override void Process()
        {
            if (Context.Time > ExpireTime)
            {
                CurrentMap.RemoveObject(this);
                Despawn();
                return;
            }

            if (Owner != null && Context.Time > OwnerTime)
                Owner = null;

            base.Process();
        }

        public override void SetOperateTime()
        {
            long time = Context.Time + 2000;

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


        public bool Drop(int distance)
        {
            if (CurrentMap == null) return false;

            Cell best = null;
            int bestCount = 0;
            Point bestLocation = Point.Empty;

            for (int d = 0; d <= distance; d++)
            {
                for (int y = CurrentLocation.Y - d; y <= CurrentLocation.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = CurrentLocation.X - d; x <= CurrentLocation.X + d; x += Math.Abs(y - CurrentLocation.Y) == d ? 1 : d*2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;
                        if (!CurrentMap.ValidPoint(x, y)) continue;

                        bool movement = false;
                        for (int i = 0; i < CurrentMap.Info.Movements.Count; i++)
                        {
                            MovementInfo info = CurrentMap.Info.Movements[i];
                            if (info.Source != new Point(x,y)) continue;
                            movement = true;
                            break;
                        }

                        if (movement) continue;

                        Cell cell = CurrentMap.GetCell(x, y);

                        if (cell.Objects == null)
                        {
                            CurrentLocation = new Point(x, y);
                            CurrentMap.AddObject(this);
                            Spawned();
                            return true;
                        }

                        int count = 0;
                        bool blocking = false;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob.Blocking)
                            {
                                blocking = true;
                                break;
                            }
                            if (ob.Race == ObjectType.Item)
                                count++;
                        }

                        if (blocking || count >= Settings.DropStackSize) continue;

                        if (count == 0)
                        {
                            CurrentLocation = new Point(x, y);
                            CurrentMap.AddObject(this);
                            Spawned();
                            return true;
                        }

                        if (best == null || count < bestCount)
                        {
                            best = cell;
                            bestCount = count;
                            bestLocation = new Point(x, y);
                        }
                    }
                }
            }

            if (best == null)

                return false;

            CurrentLocation = bestLocation;
            CurrentMap.AddObject(this);
            Spawned();
            return true;
        }

        public bool DragonDrop(int distance)
        {
            if (CurrentMap == null) return false;

            Cell best = null;
            int bestCount = 0;
            Point bestLocation = Point.Empty;

            for (int d = 0; d <= distance; d++)
            {
                for (int y = CurrentLocation.Y + 3; y <= CurrentLocation.Y + (d * 2); y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = CurrentLocation.X - d; x <= CurrentLocation.X + d; x += Math.Abs(y - CurrentLocation.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;
                        if (!CurrentMap.ValidPoint(x, y)) continue;

                        bool movement = false;
                        for (int i = 0; i < CurrentMap.Info.Movements.Count; i++)
                        {
                            MovementInfo info = CurrentMap.Info.Movements[i];
                            if (info.Source != new Point(x, y)) continue;
                            movement = true;
                            break;
                        }

                        if (movement) continue;

                        Cell cell = CurrentMap.GetCell(x, y);

                        if (cell.Objects == null)
                        {
                            CurrentLocation = new Point(x, y);
                            CurrentMap.AddObject(this);
                            Spawned();
                            return true;
                        }

                        int count = 0;
                        bool blocking = false;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob.Blocking)
                            {
                                blocking = true;
                                break;
                            }
                            if (ob.Race == ObjectType.Item)
                                count++;
                        }

                        if (blocking || count >= Settings.DropStackSize) continue;

                        if (count == 0)
                        {
                            CurrentLocation = new Point(x, y);
                            CurrentMap.AddObject(this);
                            Spawned();
                            return true;
                        }

                        if (best == null || count < bestCount)
                        {
                            best = cell;
                            bestCount = count;
                            bestLocation = new Point(x, y);
                        }
                    }
                }
            }

            if (best == null)

                return false;

            CurrentLocation = bestLocation;
            CurrentMap.AddObject(this);
            Spawned();
            return true;
        }


        public override Packet GetInfo()
        {
            if (Item != null)
                return ObjectInfoPackets.Item(BuildItemInfoView());

            return ObjectInfoPackets.Gold(BuildGoldInfoView());
        }

        /// <summary>
        /// One item on the ground. The stack count belongs to the name because that is what the client
        /// draws, and computing it here is what keeps the seam from formatting text.
        /// </summary>
        private GroundItemInfoView BuildItemInfoView()
        {
            return new GroundItemInfoView
            {
                ObjectID = ObjectID,
                Name = Item.Count > 1 ? string.Format("{0} ({1})", Name, Item.Count) : Name,
                NameColour = NameColour,
                Location = CurrentLocation,
                Image = Item.Image
            };
        }

        private GroundGoldInfoView BuildGoldInfoView()
        {
            return new GroundGoldInfoView
            {
                ObjectID = ObjectID,
                Gold = Gold,
                Location = CurrentLocation,
            };
        }

        public override Buff AddBuff(BuffType type, MapObject owner, int duration, Stats stats, bool refreshStats = true, bool updateOnly = false, params int[] values)
        {
            throw new NotSupportedException();
        }

    }
}
