// <copyright file="LegendPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Legend;

using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions.Chat;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Gives the characters of an account with the <see cref="Status"/> an aura, the Legend chat, fireworks in the town
/// and an announcement when they enter the game.
/// </summary>
/// <remarks>
/// The status is sold for donations, so it's cosmetic on purpose: it has no attributes and gives no items or experience,
/// and it's kept apart from the Hero title, which can only be earned in the Olympiad (see <see cref="OlympiadPlugIn"/>).
/// Like the VIP status, it's an <see cref="AccountAttributeGrant"/>, so it ends by itself.
/// </remarks>
[Guid("8AC98C25-B318-4C7E-A1B0-6ADF4B547800")]
[PlugIn]
[Display(Name = nameof(PlugInResources.LegendPlugIn_Name), Description = nameof(PlugInResources.LegendPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command)]
public sealed class LegendPlugIn : IChatCommandPlugIn, IObjectAddedToMapPlugIn, IPlayerStateChangedPlugIn, ISupportCustomConfiguration<LegendConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The number of the visual effect: a Legend has exactly the aura of a Hero. It's fixed in the client, so it can't be configured.
    /// </summary>
    public const byte AuraNumber = OlympiadPlugIn.HeroAuraNumber;

    private const string Command = "/legend";
    private const string AuraArgument = "aura";
    private const string FireworksArgument = "fire";

    private static readonly LegendAuraDefinition Aura = new();

    /// <summary>The longest duration of the timer of an effect. It's renewed when the character enters a map.</summary>
    private static readonly TimeSpan MaximumAuraDuration = TimeSpan.FromMilliseconds(int.MaxValue);

    // Shared by all game servers of the process, so that changing the server doesn't reset them.
    private static readonly ConcurrentDictionary<(string LoginName, LimitedAction Action), DateTime> LastUses = new();
    private static readonly ConcurrentDictionary<string, bool> HiddenAccounts = new();

    private enum LimitedAction
    {
        Chat,
        Fireworks,
        Arrival,
    }

    /// <summary>Gets the attribute which is granted to an account with the Legend status.</summary>
    public static AttributeDefinition Status { get; } = new(new Guid("8544BA1E-0FD6-4450-932C-6867E333C126"), "Is Legend", "The flag, if an account has the Legend status with its aura and chat.");

    /// <inheritdoc />
    public LegendConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    /// <remarks>The command itself checks the Legend status, which belongs to the account and not to the character.</remarks>
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <summary>Gets or sets the clock; tests replace it.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    private LegendConfiguration Limits => this.Configuration ??= new LegendConfiguration();

    private DateTime UtcNow => this.Clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Shows or removes the aura of a player, e.g. because it won or lost the Hero title, whose aura takes the place of this one.
    /// </summary>
    /// <param name="player">The player.</param>
    public static ValueTask RefreshAuraAsync(Player player)
        => player.GameContext.PlugInManager.GetStrategy<IChatCommandPlugIn>(Command) is LegendPlugIn plugIn
            ? plugIn.UpdateAuraAsync(player)
            : ValueTask.CompletedTask;

    /// <summary>
    /// Shows a message of the Legend chat to a player.
    /// </summary>
    /// <param name="receiver">The player who reads the message.</param>
    /// <param name="sender">The sender, see <see cref="LegendChatSender"/>.</param>
    /// <param name="message">The message.</param>
    public static ValueTask ShowChatMessageAsync(Player receiver, string sender, string message)
        => receiver.ShowTaggedChatMessageAsync(LegendChatSender.GetName(sender), nameof(PlayerMessage.LegendChat), message);

    /// <inheritdoc />
    public object CreateDefaultConfig() => new LegendConfiguration();

    /// <inheritdoc />
    public ValueTask ObjectAddedToMapAsync(GameMap map, ILocateable addedObject)
        => addedObject is Player player ? this.UpdateAuraAsync(player) : ValueTask.CompletedTask;

    /// <inheritdoc />
    public async ValueTask PlayerStateChangedAsync(Player player, State previousState, State currentState)
    {
        if (previousState != PlayerState.CharacterSelection
            || currentState != PlayerState.EnteredWorld
            || player is OfflinePlayer
            || player.SelectedCharacter is not { } character
            || this.GetStatusEnd(player) is null
            || HiddenAccounts.ContainsKey(player.Account!.LoginName)
            || this.TryUse(player, LimitedAction.Arrival, this.Limits.ArrivalInterval) > TimeSpan.Zero)
        {
            return;
        }

        await player.GameContext.ShowGlobalLocalizedMessageAsync(MessageType.BlueNormal, nameof(PlayerMessage.LegendArrived), character.Name).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        if (this.GetStatusEnd(player) is not { } end)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.LegendRequired)).ConfigureAwait(false);
            return;
        }

        var argument = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        switch (argument.ToLowerInvariant())
        {
            case "":
                await this.ShowInfoAsync(player, end).ConfigureAwait(false);
                break;
            case AuraArgument:
                await this.ToggleAuraAsync(player).ConfigureAwait(false);
                break;
            case FireworksArgument:
                await this.ShowFireworksAsync(player).ConfigureAwait(false);
                break;
            default:
                await this.ChatAsync(player, argument).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>Synchronizes the visible effect, which has no attributes, with the status of the account.</summary>
    /// <param name="player">The player.</param>
    internal async ValueTask UpdateAuraAsync(Player player)
    {
        var end = this.GetStatusEnd(player);
        var active = end is not null && !HiddenAccounts.ContainsKey(player.Account!.LoginName) && !OlympiadPlugIn.IsHero(player);
        if (player.MagicEffectList.TryGetEffect(AuraNumber, out var existing))
        {
            if (existing.Definition != Aura || (active && existing.TimeLeft > TimeSpan.FromSeconds(1)))
            {
                return;
            }

            await existing.DisposeAsync().ConfigureAwait(false);
        }

        // An effect of the configuration with the same number has its own meaning, so it isn't replaced.
        if (!active || player.GameContext.Configuration.MagicEffects?.Any(e => e.Number == AuraNumber) is true)
        {
            return;
        }

        var remaining = end!.Value - this.UtcNow;
        var duration = remaining < MaximumAuraDuration ? remaining : MaximumAuraDuration;
        if (duration > TimeSpan.Zero)
        {
            await player.MagicEffectList.AddEffectAsync(new MagicEffect(duration, Aura)).ConfigureAwait(false);
        }
    }

    /// <summary>Gets the end (UTC) of the Legend status of the account of a player; <c>null</c>, if it has none.</summary>
    private DateTime? GetStatusEnd(Player player)
    {
        if (player.IsTemplatePlayer || player.Account?.AttributeGrants is not { } grants)
        {
            return null;
        }

        var now = this.UtcNow;
        DateTime? end = null;
        foreach (var grant in grants)
        {
            if (grant.Attribute != Status || !grant.IsValidAt(now))
            {
                continue;
            }

            var grantEnd = grant.ValidUntil ?? DateTime.MaxValue;
            end = end > grantEnd ? end : grantEnd;
        }

        return end;
    }

    /// <summary>Counts the use of an action, if its account may use it again.</summary>
    /// <returns>The time which has to pass until then; zero, if the action was counted.</returns>
    private TimeSpan TryUse(Player player, LimitedAction action, TimeSpan interval)
    {
        var key = (player.Account!.LoginName, action);
        var now = this.UtcNow;
        while (true)
        {
            if (!LastUses.TryGetValue(key, out var last))
            {
                if (LastUses.TryAdd(key, now))
                {
                    return TimeSpan.Zero;
                }

                continue;
            }

            var remaining = last + interval - now;
            if (remaining > TimeSpan.Zero)
            {
                return remaining;
            }

            if (LastUses.TryUpdate(key, now, last))
            {
                return TimeSpan.Zero;
            }
        }
    }

    private async ValueTask<bool> TryUseOrInformAsync(Player player, LimitedAction action, TimeSpan interval)
    {
        var remaining = this.TryUse(player, action, interval);
        if (remaining <= TimeSpan.Zero)
        {
            return true;
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.LegendWait), (int)Math.Ceiling(remaining.TotalSeconds)).ConfigureAwait(false);
        return false;
    }

    private async ValueTask ShowInfoAsync(Player player, DateTime end)
    {
        if (end < DateTime.MaxValue)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.LegendUntil), end.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).ConfigureAwait(false);
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.LegendHelp)).ConfigureAwait(false);
    }

    /// <summary>Hides the aura and the arrival of the account, or shows them again. It's kept until the server restarts.</summary>
    private async ValueTask ToggleAuraAsync(Player player)
    {
        var loginName = player.Account!.LoginName;
        var hidden = !HiddenAccounts.TryRemove(loginName, out _) && HiddenAccounts.TryAdd(loginName, true);
        await this.UpdateAuraAsync(player).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(hidden ? nameof(PlayerMessage.LegendAuraOff) : nameof(PlayerMessage.LegendAuraOn)).ConfigureAwait(false);
    }

    private async ValueTask ShowFireworksAsync(Player player)
    {
        if (!player.IsAtSafezone())
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.LegendFireworksInTown)).ConfigureAwait(false);
            return;
        }

        if (await this.TryUseOrInformAsync(player, LimitedAction.Fireworks, this.Limits.FireworksCooldown).ConfigureAwait(false))
        {
            await player.ForEachWorldObserverAsync<IShowItemDropEffectPlugIn>(p => p.ShowEffectAsync(ItemDropEffect.Fireworks, player.Position), true).ConfigureAwait(false);
        }
    }

    private async ValueTask ChatAsync(Player player, string message)
    {
        if (player.SelectedCharacter is not { } character || player.GameContext is not IGameServerContext context)
        {
            return;
        }

        var remainingChatBan = (player.Account?.ChatBanUntil ?? default) - this.UtcNow;
        if (remainingChatBan > TimeSpan.Zero)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ChatBanMinutesRemaining), (int)Math.Ceiling(remainingChatBan.TotalMinutes)).ConfigureAwait(false);
            return;
        }

        var eventArgs = new CancelEventArgs();
        player.GameContext.PlugInManager.GetPlugInPoint<IChatMessageReceivedPlugIn>()?.ChatMessageReceived(player, message, eventArgs);
        if (eventArgs.Cancel || !await this.TryUseOrInformAsync(player, LimitedAction.Chat, this.Limits.ChatCooldown).ConfigureAwait(false))
        {
            return;
        }

        await context.EventPublisher.WorldChatMessageAsync(LegendChatSender.Create(character.Name), message).ConfigureAwait(false);
        await player.NotifyChatMessageSentAsync(message, ChatMessageType.World).ConfigureAwait(false);
    }

    private sealed class LegendAuraDefinition : MagicEffectDefinition
    {
        internal LegendAuraDefinition()
        {
            this.Number = AuraNumber;
            this.Name = "Legend";
            this.InformObservers = true;
            this.StopByDeath = false;
            this.PowerUpDefinitions = [];
        }
    }
}
