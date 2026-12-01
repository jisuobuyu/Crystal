using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirObjects;
using Xunit;
using S = ServerPackets;

namespace Crystal.Tests
{
    /// <summary>
    /// The guild's windows are views: the guild walks its roster to decide who hears a drawing, and
    /// the presenter decides the bytes (docs/adr/0013). The status line is the exception that proves
    /// the rule — it is per member, because the rank name and the options it grants differ by rank.
    /// </summary>
    public class GuildViewTests
    {
        /// <summary>
        /// Two online members and one who has logged off, which is enough to show the walk skips a
        /// member with no player behind the record.
        /// </summary>
        private static (TestPlayer First, TestPlayer Second, GuildObject Guild) TwoMembers()
        {
            var first = Headless.Player(1, "First");
            var second = Headless.Player(2, "Second");

            // The record's own constructors want a player or a saved file; the fields the window
            // reads are set here instead, which keeps the test off the running server.
            var info = (GuildInfo)RuntimeHelpers.GetUninitializedObject(typeof(GuildInfo));
            info.GuildIndex = 1;
            info.Name = "TestGuild";
            info.Level = 3;
            info.Gold = 500;
            info.Experience = 40;
            info.MaxExperience = 100;
            info.Membercount = 3;
            info.Ranks = new List<GuildRank>();
            info.StoredItems = new GuildStorageItem[112];
            info.BuffList = new List<GuildBuff>();
            info.Notice = new List<string>();

            var rank = new GuildRank { Name = "Leader", Index = 0, Options = (GuildRankOptions)255 };
            rank.Members.Add(new GuildMember { Name = "First", Player = first, Online = true });
            rank.Members.Add(new GuildMember { Name = "Second", Player = second, Online = true });
            rank.Members.Add(new GuildMember { Name = "Gone", Player = null, Online = false });
            info.Ranks.Add(rank);

            var guild = new GuildObject(info, new FakeWorldContext());

            first.MyGuildRank = rank;

            return (first, second, guild);
        }

        [Fact]
        public void ADrawingReachesEveryOnlineMember()
        {
            var (first, second, guild) = TwoMembers();

            guild.SendView(new GuildExpGainView { Amount = 25 });

            Assert.Equal(25u, Assert.Single(first.Packets.OfType<S.GuildExpGain>()).Amount);
            Assert.Equal(25u, Assert.Single(second.Packets.OfType<S.GuildExpGain>()).Amount);
        }

        /// <summary>
        /// Every guild-wide drawing goes through the same walk. They used to go through a helper that
        /// took a packet, which is why this pins four of them separately: the walk is the thing that
        /// was duplicated six times.
        /// </summary>
        [Fact]
        public void EachGuildWindowDrawingUsesTheSameWalk()
        {
            var (first, second, guild) = TwoMembers();

            guild.SendView(new GuildMemberChangeView { Name = "First", Status = 8, Ranks = new List<GuildRank>() });
            guild.SendView(new GuildBuffListView { ActiveBuffs = new List<GuildBuff>() });
            guild.SendView(new GuildNoticeView { Update = -1 });
            guild.SendView(new GuildStorageGoldView { Type = 2, Amount = 40 });

            Assert.Equal(8, Assert.Single(first.Packets.OfType<S.GuildMemberChange>()).Status);
            Assert.Single(first.Packets.OfType<S.GuildBuffList>());
            Assert.Equal(-1, Assert.Single(first.Packets.OfType<S.GuildNoticeChange>()).update);
            Assert.Equal(40u, Assert.Single(first.Packets.OfType<S.GuildStorageGoldChange>()).Amount);

            Assert.Single(second.Packets.OfType<S.GuildMemberChange>());
            Assert.Single(second.Packets.OfType<S.GuildBuffList>());
            Assert.Single(second.Packets.OfType<S.GuildNoticeChange>());
            Assert.Single(second.Packets.OfType<S.GuildStorageGoldChange>());
        }

        [Fact]
        public void TheStatusLineIsBuiltFromTheGuildAndTheMembersOwnRank()
        {
            var (first, _, guild) = TwoMembers();

            guild.SendGuildStatus(first);

            var status = Assert.Single(first.Packets.OfType<S.GuildStatus>());

            Assert.Equal("TestGuild", status.GuildName);
            Assert.Equal("Leader", status.GuildRankName);
            Assert.Equal(3, status.Level);
            Assert.Equal(40, status.Experience);
            Assert.Equal(100, status.MaxExperience);
            Assert.Equal(500u, status.Gold);
            Assert.Equal(3, status.MemberCount);
            Assert.Equal((byte)112, status.ItemCount);
            Assert.Equal((GuildRankOptions)255, status.MyOptions);
            Assert.Equal(0, status.MyRankId);
        }

        /// <summary>
        /// The gold drawing without a name used to travel as the null-string encoding, because the
        /// packet's field default was empty and the view's was null. The view defaults to empty now:
        /// the guild itself spending gold is not a member with no name.
        /// </summary>
        [Fact]
        public void AGoldDrawingWithoutANameSendsAnEmptyOne()
        {
            var (first, _, guild) = TwoMembers();

            guild.SendView(new GuildStorageGoldView { Type = 2, Amount = 40 });

            Assert.Equal(string.Empty, Assert.Single(first.Packets.OfType<S.GuildStorageGoldChange>()).Name);
        }
    }
}
