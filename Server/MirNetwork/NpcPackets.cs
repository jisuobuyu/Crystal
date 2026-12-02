using System.Drawing;
using S = ServerPackets;

namespace Server.MirNetwork
{
    /// <summary>
    /// Names the bytes an NPC script uses to talk to one client: open one of its panels, ask for a
    /// line of input, hand back a page of dialogue, and the two commands a script can issue (open a
    /// browser, play a sound). It also owns the NPC object's own incremental update, the portrait
    /// change. The decisions stay where they were — the script says when and <c>player.Enqueue</c>
    /// says who — and this is the only place these packet types are named (docs/adr/0015).
    /// </summary>
    public static class NpcPackets
    {
        /// <summary>The sell panel, with no figures of its own.</summary>
        public static Packet Sell()
        {
            return new S.NPCSell();
        }

        /// <summary>The repair panel and what it charges.</summary>
        public static Packet Repair(float rate)
        {
            return new S.NPCRepair { Rate = rate };
        }

        /// <summary>The special repair panel, which charges differently.</summary>
        public static Packet SRepair(float rate)
        {
            return new S.NPCSRepair { Rate = rate };
        }

        /// <summary>The refine panel: the cost, and whether a job is already on the table.</summary>
        public static Packet Refine(float rate, bool refining)
        {
            return new S.NPCRefine { Rate = rate, Refining = refining };
        }

        /// <summary>The panel that checks a finished refine.</summary>
        public static Packet CheckRefine()
        {
            return new S.NPCCheckRefine();
        }

        /// <summary>The wedding-ring replacement panel and its charge.</summary>
        public static Packet ReplaceWeddingRing(float rate)
        {
            return new S.NPCReplaceWedRing { Rate = rate };
        }

        /// <summary>The storage panel. The grid itself goes out as a view.</summary>
        public static Packet Storage()
        {
            return new S.NPCStorage();
        }

        /// <summary>The consignment panel.</summary>
        public static Packet Consign()
        {
            return new S.NPCConsign();
        }

        /// <summary>The awakening, disassembly, downgrade and reset panels carry nothing but themselves.</summary>
        public static Packet Awakening()
        {
            return new S.NPCAwakening();
        }

        /// <inheritdoc cref="Awakening"/>
        public static Packet Disassemble()
        {
            return new S.NPCDisassemble();
        }

        /// <inheritdoc cref="Awakening"/>
        public static Packet Downgrade()
        {
            return new S.NPCDowngrade();
        }

        /// <inheritdoc cref="Awakening"/>
        public static Packet Reset()
        {
            return new S.NPCReset();
        }

        /// <summary>The pearl merchant's stock, its rate and which buying panel it is.</summary>
        public static Packet PearlGoods(List<UserItem> items, float rate, PanelType type)
        {
            return new S.NPCPearlGoods { List = items, Rate = rate, Type = type };
        }

        /// <summary>Asking the player for a line of input, so the client can show a box.</summary>
        public static Packet RequestInput(uint npcId, string pageName)
        {
            return new S.NPCRequestInput { NPCID = npcId, PageName = pageName };
        }

        /// <summary>One page of NPC dialogue, as the lines the script collected for it.</summary>
        public static Packet Response(List<string> page)
        {
            return new S.NPCResponse { Page = page };
        }

        /// <summary>The guild-creation name box, which the client draws as a request.</summary>
        public static Packet GuildNameRequest()
        {
            return new S.GuildNameRequest();
        }

        /// <summary>The war declaration panel.</summary>
        public static Packet GuildRequestWar()
        {
            return new S.GuildRequestWar();
        }

        /// <summary>The parcel-sending form.</summary>
        public static Packet MailSendRequest()
        {
            return new S.MailSendRequest();
        }

        /// <summary>Whether the parcels were there to collect, answered from the script or the request.</summary>
        public static Packet ParcelCollected(sbyte result)
        {
            return new S.ParcelCollected { Result = result };
        }

        /// <summary>The hero-creation screen, told which classes it may offer.</summary>
        public static Packet HeroCreateRequest(bool[] canCreateClass)
        {
            return new S.HeroCreateRequest { CanCreateClass = canCreateClass };
        }

        /// <summary>The crafting panel's verdict on the attempt it just ran.</summary>
        public static Packet CraftItem(bool success)
        {
            return new S.CraftItem { Success = success };
        }

        /// <summary>A script asking the client to open a browser.</summary>
        public static Packet OpenBrowser(string url)
        {
            return new S.OpenBrowser { Url = url };
        }

        /// <summary>A script asking the client to play a sound.</summary>
        public static Packet PlaySound(int sound)
        {
            return new S.PlaySound { Sound = sound };
        }

        /// <summary>The NPC's portrait changed, so observers redraw that one body.</summary>
        public static Packet ImageUpdate(uint objectId, ushort image, Color colour)
        {
            return new S.NPCImageUpdate { ObjectID = objectId, Image = image, Colour = colour };
        }

        /// <summary>The dice-roll dialog: which roll, the page to continue to, and the number rolled.</summary>
        public static Packet Roll(int type, string page, int result, bool autoRoll)
        {
            return new S.Roll { Type = type, Page = page, Result = result, AutoRoll = autoRoll };
        }
    }
}
