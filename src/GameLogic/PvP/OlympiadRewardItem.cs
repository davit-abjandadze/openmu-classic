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

    /// <summary>Gets or sets a value indicating whether a weapon gets its skill.</summary>
    public bool Skill { get; set; }

    /// <summary>Gets or sets a value indicating whether the item gets the luck option.</summary>
    public bool Luck { get; set; }

    /// <summary>Gets or sets the level of the additional option, e.g. 4 for +16.</summary>
    public byte OptionLevel { get; set; }

    /// <summary>Gets or sets the bit mask of the excellent options, e.g. 32 for the excellent damage chance of a weapon.</summary>
    public byte ExcellentOptions { get; set; }
}
