using System.Text.RegularExpressions;
using Server;
using Xunit;

namespace Crystal.Tests
{
    /// <summary>
    /// The client clamps its own resolution down to the server's cap before it opens the game
    /// window (<c>SelectScene.StartGame</c>: <c>if (p.Resolution &lt; Settings.Resolution) Settings.Resolution = p.Resolution;</c>).
    /// The server shipped that cap at 1024 while the client offered 2560, so every fresh install was
    /// silently forced back to 1024x768 — and because the cap lives in <c>Setup.ini</c>, which is
    /// generated into the gitignored <c>Build/</c> folder, the mistake came back on every redeploy.
    /// </summary>
    public class ResolutionCapTests
    {
        /// <summary>
        /// The cap is a default, so it only has to cover what the client can ask for. Anything lower
        /// disables a resolution the client is willing to draw at.
        /// </summary>
        [Fact]
        public void TheDefaultCapCoversEveryResolutionTheClientOffers()
        {
            var widest = WidestClientResolution();

            Assert.True(Settings.AllowedResolution >= widest,
                "the server's default MaxResolution is " + Settings.AllowedResolution +
                " but the client offers up to " + widest + ", so a fresh Setup.ini would lower it");
        }

        /// <summary>Reading the client's enum from source keeps the two numbers from drifting apart.</summary>
        private static int WidestClientResolution()
        {
            var path = Path.Combine(RepositoryRoot(), "Client", "Resolution", "eSupportedResolution.cs");

            var declared = Regex.Matches(File.ReadAllText(path), @"w\d+h\d+\s*=\s*(\d+)")
                .Select(match => int.Parse(match.Groups[1].Value))
                .ToList();

            Assert.NotEmpty(declared);

            return declared.Max();
        }

        private static string RepositoryRoot()
        {
            var root = Directory.GetParent(AppContext.BaseDirectory);

            while (root != null && !File.Exists(Path.Combine(root.FullName, "Legend of Mir.sln"))) root = root.Parent;

            if (root == null) throw new InvalidOperationException("Could not find the repository root from " + AppContext.BaseDirectory);

            return root.FullName;
        }
    }
}
