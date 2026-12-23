// <copyright file="LegendConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Legend;

/// <summary>
/// The limits of the <see cref="LegendPlugIn"/>, which keep its messages and effects from flooding the game.
/// </summary>
public sealed class LegendConfiguration
{
    /// <summary>Gets or sets the time which has to pass between two messages of the Legend chat of an account.</summary>
    public TimeSpan ChatCooldown { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the time which has to pass between two fireworks of an account.</summary>
    public TimeSpan FireworksCooldown { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets or sets the time in which the arrival of an account in the game is announced only once.</summary>
    public TimeSpan ArrivalInterval { get; set; } = TimeSpan.FromHours(1);
}
