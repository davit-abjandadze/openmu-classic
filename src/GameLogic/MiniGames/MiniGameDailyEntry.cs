// <copyright file="MiniGameDailyEntry.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

using MUnique.OpenMU.AttributeSystem;

/// <summary>
/// The daily limit of the mini games: an account enters each of them once per day, with any of its characters.
/// </summary>
/// <remarks>
/// The day is the calendar day in the time zone of the server, so the limit resets at its midnight.
/// The character keeps the day of its last entry (see <see cref="MiniGameEntryStats"/>), so no job
/// has to reset anything: an entry is possible when the stored day of every character of the account
/// differs from the current one.
/// The <see cref="EventAccountsPerIpPlugIn"/> can replace this limit by a number of entries per IP address and day.
/// </remarks>
public static class MiniGameDailyEntry
{
    private static readonly DateTime DayZero = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Gets the day number (days since 2000-01-01) of the specified point in time, in the specified time zone.
    /// </summary>
    /// <param name="timeZone">The time zone of the server.</param>
    /// <param name="utcNow">The point in time, in UTC.</param>
    /// <returns>The day number.</returns>
    public static int GetDay(TimeZoneInfo timeZone, DateTime utcNow)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), timeZone);
        return (int)(local.Date - DayZero).TotalDays;
    }

    /// <summary>
    /// Determines whether the account of the player already entered the mini game of the specified type on the
    /// current day, with the selected or any other of its characters.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <param name="utcNow">The current point in time, in UTC.</param>
    /// <returns><c>true</c>, if a character of the account entered it already; otherwise, <c>false</c>.</returns>
    public static bool HasEnteredToday(Player player, MiniGameType type, DateTime utcNow)
    {
        if (MiniGameEntryStats.GetEntryDayAttribute(type) is not { } attribute)
        {
            return false;
        }

        var day = GetDay(player.GameContext.ServerTimeZone, utcNow);
        return (player.Attributes is { } attributes && HasEnteredOnDay(attributes[attribute], day))
            || player.Account?.Characters?.Any(c => HasEnteredOnDay(GetStoredEntryDay(c, attribute), day)) is true;
    }

    /// <summary>
    /// Hands the entry days of a character which gets deleted over to another character of the account,
    /// so that deleting the character doesn't give the attempts of the day back.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="deletedCharacter">The character which gets deleted.</param>
    public static void KeepEntriesOfDeletedCharacter(Account account, Character deletedCharacter)
    {
        foreach (var attribute in MiniGameEntryStats.All)
        {
            var entryDay = GetStoredEntryDay(deletedCharacter, attribute);
            var heir = account.Characters
                .Where(c => c != deletedCharacter)
                .Select(c => c.Attributes?.FirstOrDefault(a => a.Definition == attribute))
                .OfType<StatAttribute>()
                .MaxBy(a => a.Value);
            if (heir is not null && heir.Value < entryDay)
            {
                heir.Value = entryDay;
            }
        }
    }

    /// <summary>
    /// Determines whether the stored entry day is the specified day.
    /// </summary>
    /// <param name="storedEntryDay">The stored day of the last entry; 0 when the character never entered.</param>
    /// <param name="day">The day.</param>
    /// <returns><c>true</c>, if the stored day is the day; otherwise, <c>false</c>.</returns>
    public static bool HasEnteredOnDay(float storedEntryDay, int day) => (int)storedEntryDay == day;

    /// <summary>
    /// Remembers that the player entered the mini game of the specified type on the current day.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <param name="utcNow">The current point in time, in UTC.</param>
    /// <returns>
    /// <c>true</c>, if the entry was remembered; <c>false</c>, if the character class doesn't persist the
    /// attribute of the type (see <see cref="MiniGameEntryStats"/>), so the limit can't be applied.
    /// </returns>
    public static bool MarkEntered(Player player, MiniGameType type, DateTime utcNow)
    {
        return MiniGameEntryStats.GetEntryDayAttribute(type) is { } attribute
            && player.Attributes is { } attributes
            && attributes.SetStatAttribute(attribute, GetDay(player.GameContext.ServerTimeZone, utcNow));
    }

    /// <summary>
    /// Determines whether the character of the player persists the entry day of the specified type,
    /// which is required to apply the daily limit.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <returns><c>true</c>, if the entry day is persisted; otherwise, <c>false</c>.</returns>
    public static bool IsTracked(Player player, MiniGameType type)
    {
        return MiniGameEntryStats.GetEntryDayAttribute(type) is { } attribute
            && player.SelectedCharacter?.CharacterClass?.StatAttributes.Any(a => a.Attribute == attribute) is true;
    }

    private static float GetStoredEntryDay(Character character, AttributeDefinition attribute)
        => character.Attributes?.FirstOrDefault(a => a.Definition == attribute)?.Value ?? 0;
}
