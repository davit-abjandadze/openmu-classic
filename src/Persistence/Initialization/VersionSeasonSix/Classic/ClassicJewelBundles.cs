// <copyright file="ClassicJewelBundles.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Configures the jewel bundles of the classic server: Lahap, who combines jewels into bundles of 10, 20 and 30
/// and disbands them again, also stands next to the fountain of Lorencia, and the Jewel of Creation can be bundled, too.
/// </summary>
/// <remarks>
/// The Season 6 data places Lahap in Devias, the Crywolf Fortress and Elvenland. The players of the classic server
/// can't reach the last two, and Devias isn't the town where they gather.
/// In Lorencia, Lahap stands on the spot of Gens Duprian, whom the classic server doesn't have.
/// The game client opens the jewel bundle window of Lahap on any map.
/// </remarks>
public static class ClassicJewelBundles
{
    /// <summary>
    /// The x coordinate of Lahap in Lorencia, east of the fountain.
    /// </summary>
    public const byte X = 144;

    /// <summary>
    /// The y coordinate of Lahap in Lorencia, east of the fountain.
    /// </summary>
    public const byte Y = 127;

    /// <summary>
    /// The number of the monster spawn of Lahap in Lorencia, after the spawn of the medal merchant.
    /// </summary>
    private const short SpawnNumber = 29;

    private const short LorenciaNumber = 0;

    private const short LahapNumber = 256;

    /// <summary>
    /// The number of the jewel mix of the Jewel of Creation, which the client sends with its request.
    /// It's the same as in the Season 6 data.
    /// </summary>
    private const byte JewelOfCreationMixNumber = 3;

    /// <summary>
    /// Applies the Lahap spawn in Lorencia and the jewel mix of the Jewel of Creation.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        ApplyLahapSpawn(context, gameConfiguration);
        ApplyJewelOfCreationMix(context, gameConfiguration);
    }

    /// <summary>
    /// Gets the identifier of the monster spawn of Lahap in Lorencia.
    /// </summary>
    /// <returns>The identifier.</returns>
    internal static Guid GetSpawnId() => GuidHelper.CreateGuid<MonsterSpawnArea>(LorenciaNumber, SpawnNumber);

    private static void ApplyLahapSpawn(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == LahapNumber) is not { } lahap
            || gameConfiguration.Maps.FirstOrDefault(m => m.Number == LorenciaNumber) is not { } lorencia)
        {
            return;
        }

        var id = GetSpawnId();
        var spawn = lorencia.MonsterSpawns.FirstOrDefault(s => s.GetId() == id);
        if (spawn is null)
        {
            spawn = context.CreateNew<MonsterSpawnArea>();
            spawn.SetGuid(id);
            lorencia.MonsterSpawns.Add(spawn);
        }

        spawn.GameMap = lorencia;
        spawn.MonsterDefinition = lahap;
        spawn.Quantity = 1;
        spawn.Direction = Direction.South;
        spawn.SpawnTrigger = SpawnTrigger.Automatic;
        spawn.X1 = X;
        spawn.X2 = X;
        spawn.Y1 = Y;
        spawn.Y2 = Y;
    }

    private static void ApplyJewelOfCreationMix(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.JewelMixes.Any(m => m.SingleJewel is { Group: 14, Number: 22 })
            || gameConfiguration.JewelMixes.Any(m => m.Number == JewelOfCreationMixNumber)
            || gameConfiguration.Items.FirstOrDefault(i => i is { Group: 14, Number: 22 }) is not { } jewelOfCreation
            || gameConfiguration.Items.FirstOrDefault(i => i is { Group: 12, Number: 137 }) is not { } packedJewelOfCreation)
        {
            return;
        }

        var mix = context.CreateNew<JewelMix>();
        mix.SetGuid(JewelOfCreationMixNumber);
        mix.Number = JewelOfCreationMixNumber;
        mix.SingleJewel = jewelOfCreation;
        mix.MixedJewel = packedJewelOfCreation;
        gameConfiguration.JewelMixes.Add(mix);
    }
}
