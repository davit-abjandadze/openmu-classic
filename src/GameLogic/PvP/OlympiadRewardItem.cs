// <copyright file="OlympiadRewardItem.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// An item which is given to an Olympiad hero.
/// </summary>
public sealed class OlympiadRewardItem
{
    /// <summary>Gets or sets the group of the item definition.</summary>
    public byte ItemGroup { get; set; }

    /// <summary>Gets or sets the number of the item definition.</summary>
    public short ItemNumber { get; set; }

    /// <summary>Gets or sets the level of the created item.</summary>
    public byte ItemLevel { get; set; }
}
