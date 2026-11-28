using Server.MirObjects;
using Server.MirDatabase;

namespace Server.MirEnvir
{
    /// <summary>
    /// The part of the world a map object needs to exist: the clock it reads, the random source it
    /// rolls against, and the id it is given at birth. Narrow on purpose — an object holding this
    /// can be built without a running server. See docs/adr/0005-map-object-context.md.
    /// </summary>
    public interface IWorldContext
    {
        long Time { get; }

        /// <summary>The same instant as <see cref="Time"/>, as a calendar date.</summary>
        DateTime Now { get; }

        RandomProvider Random { get; }
        uint NextObjectId();

        /// <summary>Monster definitions, for the AI that has to know what it is fighting.</summary>
        MonsterInfo GetMonsterInfo(int index);

        /// <inheritdoc cref="GetMonsterInfo(int)"/>
        MonsterInfo GetMonsterInfo(string name, bool strict = false);

        /// <summary>Online players, for the code that has to find one by name or id.</summary>
        PlayerObject GetPlayer(string name);

        /// <inheritdoc cref="GetPlayer(string)"/>
        PlayerObject GetPlayer(uint playerId);

        /// <summary>Item definitions, for anything that has to name or build an item.</summary>
        ItemInfo GetItemInfo(int index);

        /// <inheritdoc cref="GetItemInfo(int)"/>
        ItemInfo GetItemInfo(string name);
    }
}
