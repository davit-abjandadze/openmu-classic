// <copyright file="AccountStatusIcon.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using MUnique.OpenMU.AttributeSystem;

/// <summary>
/// Shows a status of an account, e.g. VIP, as an icon next to the effects of its characters, with the time until it ends.
/// </summary>
/// <remarks>The icon is an effect without any attributes, and only the player sees it.</remarks>
internal sealed class AccountStatusIcon
{
    /// <summary>
    /// The longest time which the client can show: it counts the milliseconds with 32 bits, like the timer of an effect.
    /// A status which lasts longer has an icon without a time, until less than this is left.
    /// </summary>
    private static readonly TimeSpan MaximumShownTime = TimeSpan.FromDays(49);

    private readonly byte _number;
    private readonly AttributeDefinition _status;
    private readonly IconDefinition _iconWithTime;
    private readonly IconDefinition _iconWithoutTime;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountStatusIcon"/> class.
    /// </summary>
    /// <param name="number">The number of the effect in the client, which has a fixed list with an icon and a text for each.</param>
    /// <param name="name">The name of the effect.</param>
    /// <param name="status">The attribute which is granted to an account with the status.</param>
    public AccountStatusIcon(byte number, string name, AttributeDefinition status)
    {
        this._number = number;
        this._status = status;
        this._iconWithTime = new IconDefinition(number, name, true);
        this._iconWithoutTime = new IconDefinition(number, name, false);
    }

    /// <summary>
    /// Shows the icon, if the account of the player has the status. It's called whenever the player enters a map, because the
    /// client forgets its icons when the character revives after a death.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="now">The current time (UTC).</param>
    public async ValueTask ShowAsync(Player player, DateTime now)
    {
        if (this.GetRemainingTime(player, now) is not { } remaining)
        {
            return;
        }

        if (player.MagicEffectList.TryGetEffect(this._number, out var existing))
        {
            if (existing.Definition is not IconDefinition)
            {
                // An effect of the configuration with the same number has its own meaning.
                return;
            }

            await existing.DisposeAsync().ConfigureAwait(false);
        }

        var icon = remaining > MaximumShownTime
            ? new MagicEffect(MaximumShownTime, this._iconWithoutTime)
            : new MagicEffect(remaining, this._iconWithTime);
        await player.MagicEffectList.AddEffectAsync(icon).ConfigureAwait(false);
    }

    /// <summary>Gets the time until the status of the account of a player ends; <c>null</c>, if it has none.</summary>
    private TimeSpan? GetRemainingTime(Player player, DateTime now)
    {
        if (player.IsTemplatePlayer || player.Account?.AttributeGrants is not { } grants)
        {
            return null;
        }

        var ends = grants.Where(grant => grant.Attribute == this._status && grant.IsValidAt(now)).Select(grant => grant.ValidUntil ?? DateTime.MaxValue).ToList();
        return ends.Count > 0 ? ends.Max() - now : null;
    }

    private sealed class IconDefinition : MagicEffectDefinition
    {
        internal IconDefinition(byte number, string name, bool hasTime)
        {
            this.Number = number;
            this.Name = name;
            this.InformObservers = false;
            this.StopByDeath = false;
            this.SendDuration = hasTime;
            this.PowerUpDefinitions = [];
        }
    }
}
