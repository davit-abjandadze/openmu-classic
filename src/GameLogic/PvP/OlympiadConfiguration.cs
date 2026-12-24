// <copyright file="OlympiadConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using MUnique.OpenMU.DataModel.Composition;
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

    /// <summary>Gets or sets how long before the registration opens all players are told about it. Zero switches this announcement off.</summary>
    public TimeSpan AnnounceBefore { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the interval, counted from the opening, at which all players are reminded that the Olympiad is running.
    /// Zero switches the reminders off, a shorter interval than a minute counts as a minute.
    /// </summary>
    public TimeSpan ReminderInterval { get; set; } = TimeSpan.FromMinutes(20);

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
    public int PairLimit { get; set; } = 2;

    /// <summary>Gets or sets the victories of the week a class leader needs to become its Hero.</summary>
    public int MinimumHeroWins { get; set; } = 5;

    /// <summary>Gets or sets the fractional experience bonus during the Hero's term.</summary>
    public double HeroExperienceBonus { get; set; } = 0.05;

    /// <summary>Gets or sets the coins earned for a victory.</summary>
    public int WinCoins { get; set; } = 3;

    /// <summary>Gets or sets the coins earned for completing a match without winning.</summary>
    public int ParticipationCoins { get; set; } = 1;

    /// <summary>Gets or sets the item offers with their prices in Olympiad Coins.</summary>
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<HuntingPointsConfiguration.HuntingPointOffer> Offers { get; set; } = HuntingPointsConfiguration.CreateDefault().Offers;

    /// <summary>Gets or sets the item which a hero receives once per title week, e.g. a Box of Kundun +4.</summary>
    [MemberOfAggregate]
    public OlympiadRewardItem HeroBox { get; set; } = new() { ItemGroup = 14, ItemNumber = 11, ItemLevel = 11 };

    /// <summary>Gets or sets how many <see cref="HeroBox"/> items a hero receives.</summary>
    public int HeroBoxCount { get; set; } = 5;

    // Defaults of the lent weapons: +9 with additional damage +16, without excellent options.
    // Excellent would make them far stronger than the best weapons of the Box of Kundun +4.
    private const byte HeroWeaponLevel = 9;
    private const byte HeroWeaponOptionLevel = 4;
    private const byte HeroWeaponExcellentOptions = 0;

    /// <summary>
    /// Gets or sets the weapons lent to a hero for the title week. The first one the character class can equip is given.
    /// The weapon can't leave the inventory, can't be equipped in Olympiad matches and is taken back when the title ends.
    /// </summary>
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<OlympiadRewardItem> HeroWeapons { get; set; } =
    [
        new() { ItemGroup = 5, ItemNumber = 10, ItemLevel = HeroWeaponLevel, Skill = true, OptionLevel = HeroWeaponOptionLevel, ExcellentOptions = HeroWeaponExcellentOptions }, // Divine Staff of Archangel, also for the Magic Gladiator
        new() { ItemGroup = 0, ItemNumber = 19, ItemLevel = HeroWeaponLevel, Skill = true, OptionLevel = HeroWeaponOptionLevel, ExcellentOptions = HeroWeaponExcellentOptions }, // Divine Sword of Archangel
        new() { ItemGroup = 4, ItemNumber = 18, ItemLevel = HeroWeaponLevel, Skill = true, OptionLevel = HeroWeaponOptionLevel, ExcellentOptions = HeroWeaponExcellentOptions }, // Divine Crossbow of Archangel
        new() { ItemGroup = 2, ItemNumber = 13, ItemLevel = HeroWeaponLevel, Skill = true, OptionLevel = HeroWeaponOptionLevel, ExcellentOptions = HeroWeaponExcellentOptions }, // Divine Scepter of Archangel
    ];

    /// <summary>Gets or sets the directory for the server's weekly results.</summary>
    public string DirectoryPath { get; set; } = "Olympiad";

    /// <summary>Checks the daily registration window.</summary>
    /// <param name="local">Local time.</param>
    internal bool IsOpen(DateTime local) => local.TimeOfDay >= this.Opens && local.TimeOfDay < this.Closes;

    /// <summary>Gets the latest announcement of the registration window which was due at the given time.</summary>
    /// <param name="local">Local time.</param>
    /// <returns>When the announcement was due and the opening it's about, in local time; or <c>null</c> outside of the window and its lead time.</returns>
    internal (DateTime DueAt, DateTime OpensAt)? GetAnnouncement(DateTime local)
    {
        var opensAt = local.Date + this.Opens;
        if (this.IsOpen(local))
        {
            if (this.ReminderInterval <= TimeSpan.Zero)
            {
                return (opensAt, opensAt);
            }

            var interval = Math.Max(this.ReminderInterval.Ticks, TimeSpan.TicksPerMinute);
            return (opensAt.AddTicks((local - opensAt).Ticks / interval * interval), opensAt);
        }

        if (opensAt <= local)
        {
            opensAt = opensAt.AddDays(1);
        }

        var dueAt = opensAt - this.AnnounceBefore;
        return dueAt <= local && dueAt < opensAt ? (dueAt, opensAt) : null;
    }
}
