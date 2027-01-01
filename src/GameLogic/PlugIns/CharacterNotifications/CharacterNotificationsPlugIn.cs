// <copyright file="CharacterNotificationsPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;

using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CastleSiege;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Resets;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Publishes what a player wants to know about the own character while being away: that it died, that it reached the
/// maximum level, and what became of it after a restart of the server. Whoever turned it on gets a message about it,
/// e.g. in Telegram.
/// It also lets the characters hunt on after a restart, whose MU Helper was running.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.CharacterNotificationsPlugIn_Name), Description = nameof(PlugInResources.CharacterNotificationsPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5E0C7A52-7E0B-4B0B-9C63-3D1B2F6A8E47")]
public class CharacterNotificationsPlugIn
    : IAttackableGotKilledPlugIn,
    ICharacterLevelUpPlugIn,
    IPeriodicTaskPlugIn,
    ICharacterEnteringWorldPlugIn,
    ISupportCustomConfiguration<CharacterNotificationsConfiguration>,
    ISupportDefaultCustomConfiguration
{
    private const int MaximumRememberedDeaths = 1000;

    private readonly ConcurrentDictionary<string, DateTime> _lastDeaths = new(StringComparer.OrdinalIgnoreCase);

    private readonly CharactersAfterRestart _afterRestart = new();

    /// <inheritdoc />
    public CharacterNotificationsConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets or sets the time provider; the tests replace it.
    /// </summary>
    internal TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    private DateTime UtcNow => this.TimeProvider.GetUtcNow().UtcDateTime;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new CharacterNotificationsConfiguration();

    /// <inheritdoc />
    /// <remarks>
    /// Deaths in events, duels and the castle siege are a part of the game, so nobody needs a message about them.
    /// </remarks>
    public ValueTask AttackableGotKilledAsync(IAttackable killed, IAttacker? killer)
    {
        if (killed is not Player { SelectedCharacter: { } character, Account: not null, CurrentMiniGame: null } player
            || player is OfflinePlayer { RespawnAndContinue: true }
            || player.GameContext is not IGameServerContext context
            || IsInDuel(player)
            || IsInCastleSiege(player))
        {
            return ValueTask.CompletedTask;
        }

        // A summoned monster kills on behalf of its owner.
        var responsible = (killer as Monster)?.SummonedBy ?? killer;
        var farmReturn = FarmReturnPlugIn.Get(player.GameContext)?.OnDeath(player, responsible is Player && responsible != player);
        if (!this.TryRememberDeath(character.Name, farmReturn is { WasSentBack: true } or { ReturnsInSeconds: not null }))
        {
            return ValueTask.CompletedTask;
        }

        var killerName = responsible switch
        {
            Player killerPlayer => killerPlayer.Name,
            NonPlayerCharacter monster => monster.Definition.Designation.ValueInNeutralLanguage,
            _ => null,
        };

        return context.EventPublisher.GameEventAsync(new CharacterDiedEvent(
            context.Id,
            this.UtcNow,
            character.Name,
            killerName,
            player.CurrentMap?.Definition.Name.ValueInNeutralLanguage ?? string.Empty,
            player is OfflinePlayer,
            farmReturn?.ReturnsInSeconds));
    }

    /// <inheritdoc />
    public void CharacterLeveledUp(Player player)
    {
        if (player is not { SelectedCharacter: { } character, Account.IsBot: false, Attributes: { } attributes }
            || player.GameContext is not IGameServerContext context)
        {
            return;
        }

        var level = (int)attributes[Stats.Level];
        if (level != context.Configuration.MaximumLevel)
        {
            return;
        }

        // The plugin point is synchronous, so the event is published in the background.
        _ = PublishMaximumLevelAsync(player, context, new CharacterReachedMaximumLevelEvent(
            context.Id,
            this.UtcNow,
            character.Name,
            level,
            this.CanReset(context, level, (int)attributes[Stats.Resets])));
    }

    /// <inheritdoc />
    public ValueTask ExecuteTaskAsync(GameContext gameContext)
        => this._afterRestart.ExecuteAsync(gameContext, this.Configuration ??= new CharacterNotificationsConfiguration(), this.UtcNow);

    /// <inheritdoc />
    public void CharacterEnteringWorld(Player player, Character character)
        => this._afterRestart.PlaceAtHuntingGround(player, character);

    /// <inheritdoc />
    public void ForceStart()
    {
        // The characters are checked every second, so there's nothing to start.
    }

    private static async Task PublishMaximumLevelAsync(Player player, IGameServerContext context, CharacterReachedMaximumLevelEvent gameEvent)
    {
        try
        {
            await context.EventPublisher.GameEventAsync(gameEvent).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Error when publishing that {character} reached the maximum level", gameEvent.CharacterName);
        }
    }

    /// <summary>
    /// Determines whether the player fights in a duel or an Olympiad match. The last death may have finished it already.
    /// </summary>
    private static bool IsInDuel(Player player)
        => player.DuelRoom is { State: DuelState.DuelStarted or DuelState.DuelFinished } duelRoom && duelRoom.IsDuelist(player);

    private static bool IsInCastleSiege(Player player)
        => CastleSiegeContextResolver.GetContext(player) is { CurrentState: CastleSiegeState.Start } siege
            && siege.Configuration.CastleSiegeMapDefinition is { } siegeMap
            && siegeMap.Number == player.CurrentMap?.Definition.Number;

    /// <summary>
    /// Determines whether the level and the limit of the resets allow the next reset. Its price isn't checked, because
    /// the player can still get it.
    /// </summary>
    private bool CanReset(IGameServerContext context, int level, int resets)
        => context.FeaturePlugIns.GetPlugIn<ResetFeaturePlugIn>()?.Configuration is { } configuration
            && level >= configuration.GetRequiredLevel(resets)
            && !(resets >= configuration.GetEffectiveResetLimit(this.UtcNow, context.ServerTimeZone));

    /// <summary>
    /// Remembers the death of a character, if it's not one of several within a short time.
    /// </summary>
    /// <param name="characterName">The name of the character.</param>
    /// <param name="isAlwaysReported">
    /// If set to <c>true</c>, it's reported anyway, because the player sent the character back or it goes back by itself.
    /// The message has the buttons for the next way back, and there are only few automatic returns.
    /// </param>
    private bool TryRememberDeath(string characterName, bool isAlwaysReported)
    {
        var now = this.UtcNow;
        var interval = TimeSpan.FromMinutes((this.Configuration ??= new CharacterNotificationsConfiguration()).MinutesBetweenDeaths);
        if (!isAlwaysReported && this._lastDeaths.TryGetValue(characterName, out var lastDeath) && now - lastDeath < interval)
        {
            return false;
        }

        if (this._lastDeaths.Count >= MaximumRememberedDeaths)
        {
            foreach (var death in this._lastDeaths.Where(death => now - death.Value >= interval))
            {
                this._lastDeaths.TryRemove(death);
            }
        }

        this._lastDeaths[characterName] = now;
        return true;
    }
}
