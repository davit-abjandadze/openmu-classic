// <copyright file="OlympiadSeason.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.IO;
using System.Text.Json;

/// <summary>
/// Results of one local calendar week. The preceding week's standings determine the current Heroes.
/// </summary>
internal sealed class OlympiadSeason
{
    private readonly string _path;
    private readonly Dictionary<(DateOnly Day, Guid Character), int> _counts = [];
    private readonly Dictionary<(DateOnly Day, Guid First, Guid Second), int> _pairs = [];
    private volatile List<Match> _results = [];

    /// <summary>Initializes a new instance of the <see cref="OlympiadSeason"/> class.</summary>
    /// <param name="directory">Server storage directory.</param>
    /// <param name="server">Game server number.</param>
    /// <param name="monday">Season start.</param>
    internal OlympiadSeason(string directory, byte server, DateOnly monday)
    {
        this.Monday = monday;
        this._path = Path.Combine(directory, $"server-{server}-{monday:yyyy-MM-dd}.json");
    }

    /// <summary>Gets the first day of the season.</summary>
    internal DateOnly Monday { get; }

    /// <summary>Gets the common title for every promotion in a class family.</summary>
    /// <param name="characterClass">Any promotion stage.</param>
    internal static CharacterClass GetFamily(CharacterClass characterClass)
    {
        while (characterClass.NextGenerationClass is { } next)
        {
            characterClass = next;
        }

        return characterClass;
    }

    /// <summary>Finds the Monday containing the given server-local time.</summary>
    /// <param name="local">Local time.</param>
    internal static DateOnly StartOfWeek(DateTime local)
        => DateOnly.FromDateTime(local).AddDays(-(((int)local.DayOfWeek + 6) % 7));

    /// <summary>Restores the saved results, if any.</summary>
    internal async ValueTask LoadAsync()
    {
        try
        {
            await using var stream = File.OpenRead(this._path);
            this._results = await JsonSerializer.DeserializeAsync<List<Match>>(stream).ConfigureAwait(false) ?? throw new InvalidDataException(this._path);
        }
        catch (FileNotFoundException)
        {
            this._results = [];
        }

        this._counts.Clear();
        this._pairs.Clear();
        foreach (var match in this._results)
        {
            this.Count(match);
        }
    }

    /// <summary>Commits both sides of a result together.</summary>
    /// <param name="match">Completed duel.</param>
    internal async ValueTask RecordAsync(Match match)
    {
        if (StartOfWeek(match.Day.ToDateTime(TimeOnly.MinValue)) != this.Monday)
        {
            throw new ArgumentOutOfRangeException(nameof(match));
        }

        // Publish only complete snapshots, including after a process restart.
        List<Match> updated = [.. this._results, match];
        var temporary = this._path + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, updated).ConfigureAwait(false);
        }

        File.Move(temporary, this._path, true);
        this._results = updated;
        this.Count(match);
    }

    /// <summary>Counts matches including draws.</summary>
    /// <param name="character">Character identity.</param>
    /// <param name="day">Local match day.</param>
    internal int Played(Guid character, DateOnly day)
        => this._counts.GetValueOrDefault((day, character));

    /// <summary>Checks both daily limits and prevents self-matching.</summary>
    /// <param name="first">First participant.</param>
    /// <param name="second">Second participant.</param>
    /// <param name="day">Local match day.</param>
    /// <param name="rules">Season rules.</param>
    internal bool CanPair(Entrant first, Entrant second, DateOnly day, OlympiadConfiguration rules)
        => first.Account != second.Account && first.Id != second.Id
            && this.Played(first.Id, day) < rules.DailyLimit && this.Played(second.Id, day) < rules.DailyLimit
            && this._pairs.GetValueOrDefault(Pair(day, first, second)) < rules.PairLimit;

    /// <summary>Orders players by points, wins, fewest losses and stable character identity.</summary>
    /// <param name="rules">Season rules.</param>
    internal Standing[] Ranking(OlympiadConfiguration rules)
    {
        var standings = new Dictionary<Guid, Standing>();
        foreach (var match in this._results)
        {
            Update(match.First, match.Winner);
            Update(match.Second, match.Winner);
        }

        return standings.Values.OrderByDescending(s => s.Points).ThenByDescending(s => s.Wins)
            .ThenBy(s => s.Losses).ThenBy(s => s.Player.Id).ToArray();

        void Update(Entrant player, Guid? winner)
        {
            // After a class change the character starts over, because its results count for the title of another class.
            var previous = standings.GetValueOrDefault(player.Id) is { } standing && standing.Player.ClassNumber == player.ClassNumber
                ? standing
                : new Standing(player, rules.InitialPoints, 0, 0);
            var won = winner == player.Id;
            var lost = winner.HasValue && !won;
            var delta = winner is null ? 0 : won ? rules.PointsPerWin : -rules.PointsPerWin;
            standings[player.Id] = new Standing(player, previous.Points + delta, previous.Wins + (won ? 1 : 0), previous.Losses + (lost ? 1 : 0));
        }
    }

    /// <summary>Selects the highest ranked player with the minimum victories in each class family.</summary>
    /// <param name="rules">Season rules.</param>
    internal Standing[] Heroes(OlympiadConfiguration rules)
        => this.Ranking(rules).Where(s => s.Wins >= Math.Max(1, rules.MinimumHeroWins)).DistinctBy(s => s.Player.ClassNumber).ToArray();

    private static (DateOnly Day, Guid First, Guid Second) Pair(DateOnly day, Entrant first, Entrant second)
        => first.Account.CompareTo(second.Account) < 0 ? (day, first.Account, second.Account) : (day, second.Account, first.Account);

    private void Count(Match match)
    {
        var key = Pair(match.Day, match.First, match.Second);
        this._pairs[key] = this._pairs.GetValueOrDefault(key) + 1;
        this._counts[(match.Day, match.First.Id)] = this.Played(match.First.Id, match.Day) + 1;
        this._counts[(match.Day, match.Second.Id)] = this.Played(match.Second.Id, match.Day) + 1;
    }

    /// <summary>The character and account at registration.</summary>
    /// <param name="Id">Character identity.</param>
    /// <param name="Account">Account identity.</param>
    /// <param name="Name">Character name.</param>
    /// <param name="ClassNumber">Final class in the promotion chain.</param>
    internal sealed record Entrant(Guid Id, Guid Account, string Name, byte ClassNumber);

    /// <summary>A finished match with a null winner for a draw.</summary>
    /// <param name="Day">Local match day.</param>
    /// <param name="First">First participant.</param>
    /// <param name="Second">Second participant.</param>
    /// <param name="Winner">Winning character or null for a draw.</param>
    internal sealed record Match(DateOnly Day, Entrant First, Entrant Second, Guid? Winner);

    /// <summary>The score of one participant.</summary>
    /// <param name="Player">Participant.</param>
    /// <param name="Points">Current rating.</param>
    /// <param name="Wins">Victories.</param>
    /// <param name="Losses">Defeats.</param>
    internal sealed record Standing(Entrant Player, int Points, int Wins, int Losses);
}
