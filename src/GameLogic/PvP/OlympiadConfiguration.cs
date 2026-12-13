// <copyright file="OlympiadConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using MUnique.OpenMU.GameLogic.HuntingRewards;

/// <summary>
/// Weekly Olympiad rules. Times are local to the configured UTC offset.
/// </summary>
public sealed class OlympiadConfiguration
{
    /// <summary>Gets or sets the single server accepting registrations for all channels.</summary>
    public byte HostServerId { get; set; }

    /// <summary>Gets or sets the offset from UTC, defaulting to Tbilisi.</summary>
    public TimeSpan UtcOffset { get; set; } = TimeSpan.FromHours(4);

    /// <summary>Gets or sets the daily registration start.</summary>
    public TimeSpan Opens { get; set; } = TimeSpan.FromHours(20);

    /// <summary>Gets or sets the exclusive daily registration end.</summary>
    public TimeSpan Closes { get; set; } = TimeSpan.FromHours(23);

    /// <summary>Gets or sets the maximum combat time.</summary>
    public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Gets or sets the minimum time a registration waits before it can be paired,
    /// so that the draw among everyone waiting decides the opponent instead of a synchronized sign-up.
    /// </summary>
    public TimeSpan QueueDelay { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets or sets the initial rating.</summary>
    public int InitialPoints { get; set; } = 100;

    /// <summary>Gets or sets the points won or lost per decisive match.</summary>
    public int PointsPerWin { get; set; } = 10;

    /// <summary>Gets or sets the daily match limit per character.</summary>
    public int DailyLimit { get; set; } = 10;

    /// <summary>Gets or sets the daily match limit per pair of accounts.</summary>
    public int PairLimit { get; set; } = 1;

    /// <summary>Gets or sets the fractional experience bonus during the Hero's term.</summary>
    public double HeroExperienceBonus { get; set; } = 0.05;

    /// <summary>Gets or sets the coins earned for a victory.</summary>
    public int WinCoins { get; set; } = 3;

    /// <summary>Gets or sets the coins earned for completing a match without winning.</summary>
    public int ParticipationCoins { get; set; } = 1;

    /// <summary>Gets or sets the item offers with their prices in Olympiad Coins.</summary>
    public ICollection<HuntingPointsConfiguration.HuntingPointOffer> Offers { get; set; } = HuntingPointsConfiguration.CreateDefault().Offers;

    /// <summary>Gets or sets the directory for the server's weekly results.</summary>
    public string DirectoryPath { get; set; } = "Olympiad";

    /// <summary>Checks the daily registration window.</summary>
    /// <param name="local">Local time.</param>
    internal bool IsOpen(DateTime local) => local.TimeOfDay >= this.Opens && local.TimeOfDay < this.Closes;
}
