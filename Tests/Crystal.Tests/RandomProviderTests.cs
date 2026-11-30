using System.Reflection;
using Server.MirEnvir;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// docs/adr/0005: the random source travels with the context, so a provider has to own its
    /// streams instead of funnelling to a process-wide one. These pin that: a seed replays, two
    /// providers never advance each other, and the test fixture is deterministic.
    /// </summary>
    public class RandomProviderTests
    {
        [Fact]
        public void ASeedReplaysTheSeededStream()
        {
            var provider = new RandomProvider(1234);
            var expected = new Random(1234);

            for (var i = 0; i < 20; i++)
            {
                Assert.Equal(expected.Next(10_000), provider.Next(10_000));
            }
        }

        [Fact]
        public void TwoProvidersDoNotAdvanceEachOther()
        {
            var provider = new RandomProvider(7);
            var noise = new RandomProvider(7);
            var expected = new Random(7);

            for (var i = 0; i < 20; i++)
            {
                noise.Next(10_000);

                Assert.Equal(expected.Next(10_000), provider.Next(10_000));
            }
        }

        [Fact]
        public void DefaultProvidersGetDifferentSeeds()
        {
            Assert.NotEqual(new RandomProvider().Seed, new RandomProvider().Seed);
        }

        [Fact]
        public async Task EachThreadGetsItsOwnStream()
        {
            var provider = new RandomProvider(5);
            var here = provider.CurrentThreadRandom;

            Random there = null;
            await Task.Run(() => there = provider.CurrentThreadRandom);

            Assert.NotNull(there);
            Assert.NotSame(here, there);
        }

        /// <summary>
        /// The only static is the counter that hands out distinct seeds. A process-wide stream is
        /// exactly what this change removed, so a new static member has to be a deliberate decision
        /// rather than a quiet helper.
        /// </summary>
        [Fact]
        public void TheProviderKeepsNoProcessWideRandomState()
        {
            var statics = typeof(RandomProvider)
                .GetMembers(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(member => member.MemberType != MemberTypes.Constructor)
                .Select(member => member.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(new[] { "_nextSeed" }, statics);
        }

        [Fact]
        public void FakeContextsReplayInsteadOfSharingTheProcessStream()
        {
            var first = new FakeWorldContext();
            var second = new FakeWorldContext();

            for (var i = 0; i < 10; i++)
            {
                Assert.Equal(first.Random.Next(100), second.Random.Next(100));
            }
        }
    }
}
