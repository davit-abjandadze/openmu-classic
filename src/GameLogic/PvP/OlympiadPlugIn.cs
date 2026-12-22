// <copyright file="OlympiadPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Runs weekly matches on the configured host and shares the titles across channels.
/// </summary>
[Guid("07C50A4B-11DB-4BC9-BF85-FA7C3F54B0A1")]
[PlugIn]
[Display(Name = nameof(PlugInResources.Olympiad_Name), Description = nameof(PlugInResources.Olympiad_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command)]
public sealed class OlympiadPlugIn : IChatCommandPlugIn, IPeriodicTaskPlugIn, IObjectAddedToMapPlugIn, IPlayerTalkToNpcPlugIn, IItemConsumingPlugIn, IItemMovingPlugIn, IItemDropPlugIn, IItemSellingToMerchantPlugIn, IExperienceCalculationPlugIn, ISupportCustomConfiguration<OlympiadConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>The Season 6 orbit effect shared by the title holder and their display.</summary>
    public const byte HeroAuraNumber = 43;

    private const string Command = "/oly";
    private readonly ConditionalWeakTable<IGameContext, OlympiadLeague> _leagues = new();
    private OlympiadConfiguration? _configuration;

    /// <summary>Gets the persistent character balance of Olympiad Coins.</summary>
    public static AttributeDefinition Coins { get; } = new(new Guid("0A852CCD-C59D-40B8-B212-7FA4EA4CCCE5"), "Olympiad Coins", "Coins earned in ranked duels.");

    /// <inheritdoc />
    public OlympiadConfiguration? Configuration
    {
        get => this._configuration;
        set
        {
            this._configuration = value;

            // Leagues which already run take an edited configuration at once, e.g. a changed registration time.
            if (value is not null)
            {
                foreach (var (_, league) in this._leagues)
                {
                    league.Rules = value;
                }
            }
        }
    }

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <summary>Checks whether a player currently holds a weekly class title.</summary>
    /// <param name="player">The player being displayed.</param>
    public static bool IsHero(Player player)
        => player.GameContext.PlugInManager.GetStrategy<IChatCommandPlugIn>(Command) is OlympiadPlugIn plugin
            && plugin._leagues.TryGetValue(player.GameContext, out var league) && league.IsHero(player);

    /// <inheritdoc />
    public object CreateDefaultConfig() => new OlympiadConfiguration();

    /// <inheritdoc />
    public void ForceStart()
    {
        // The calendar is checked on every tick.
    }

    /// <inheritdoc />
    public ValueTask ExecuteTaskAsync(GameContext gameContext)
        => this.GetLeague(gameContext).TickAsync();

    /// <inheritdoc />
    public ValueTask ObjectAddedToMapAsync(GameMap map, ILocateable addedObject)
        => addedObject is Player player ? this.GetLeague(player.GameContext).SettleAsync(player) : ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask PlayerTalksToNpcAsync(Player player, NonPlayerCharacter npc, NpcTalkEventArgs eventArgs)
    {
        if (npc is not OlympiadStatue statue)
        {
            return ValueTask.CompletedTask;
        }

        eventArgs.HasBeenHandled = true;
        return this.GetLeague(player.GameContext).InspectAsync(player, statue);
    }

    /// <inheritdoc />
    public ValueTask HandleCommandAsync(Player player, string command)
        => this.GetLeague(player.GameContext).HandleAsync(player, command[Command.Length..].Trim());

    /// <inheritdoc />
    public ValueTask CalculateExperienceAsync(Player player, ExperienceCalculationArgs args)
    {
        if (this._leagues.TryGetValue(player.GameContext, out var league) && league.HasHeroBenefits(player))
        {
            args.Experience *= 1 + league.Rules.HeroExperienceBonus;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public void ItemConsuming(Player player, Item item, Item? targetItem, CancelEventArgs eventArgs)
    {
        if (player.DuelRoom is { RestrictAssistance: true } room && room.IsDuelist(player)
            && item.Definition is { } definition
            && player.GameContext.PlugInManager.GetStrategy<ItemIdentifier, IItemConsumeHandlerPlugIn>(new ItemIdentifier(definition.Number, definition.Group))
                is HealthPotionConsumeHandlerPlugIn or ComplexPotionConsumeHandlerPlugIn or EliteHealingPotionConsumeHandlerPlugIn or MediumEliteHealingPotionConsumeHandlerPlugIn)
        {
            eventArgs.Cancel = true;
        }
    }

    /// <inheritdoc />
    public void ItemMoving(Player player, Item item, Storages targetStorage, int slot, CancelEventArgs eventArgs)
    {
        // The lent weapon stays in the inventory and can't be used in Olympiad matches.
        if (this.IsHeroWeapon(player, item)
            && (targetStorage != Storages.Inventory
                || (slot <= InventoryConstants.LastEquippableItemSlotIndex && player.DuelRoom is { RestrictAssistance: true })))
        {
            eventArgs.Cancel = true;
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleItemDropAsync(Player player, Item item, Point target, IItemDropPlugIn.ItemDropArguments dropArgs)
    {
        if (this.IsHeroWeapon(player, item))
        {
            dropArgs.WasHandled = true;
            dropArgs.Success = false;
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemCannotBeDropped)).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void ItemSelling(Player player, Item item, CancelEventArgs eventArgs)
    {
        if (this.IsHeroWeapon(player, item))
        {
            eventArgs.Cancel = true;
        }
    }

    /// <summary>Gets the current titles and eligible leaders for an administrator preview.</summary>
    /// <param name="host">The active event host.</param>
    public ValueTask<(DateOnly Monday, OlympiadHero[] Current, OlympiadHero[] Leaders)> PreviewHeroesAsync(IGameContext host)
        => this.GetLeague(host).PreviewAsync();

    /// <summary>Declares the confirmed leaders and refreshes titles on the other local channels.</summary>
    /// <param name="host">The active event host.</param>
    /// <param name="channels">All running game channels.</param>
    /// <param name="preview">The approved standings.</param>
    /// <returns>False when the preview is empty or stale.</returns>
    public async ValueTask<bool> DeclareHeroesAsync(IGameContext host, IEnumerable<IGameContext> channels, (DateOnly Monday, OlympiadHero[] Current, OlympiadHero[] Leaders) preview)
    {
        if (!await this.GetLeague(host).DeclareAsync(preview.Monday, preview.Current, preview.Leaders).ConfigureAwait(false))
        {
            return false;
        }

        foreach (var channel in channels.Where(c => c != host))
        {
            if (channel.PlugInManager.GetStrategy<IChatCommandPlugIn>(Command) is OlympiadPlugIn plugin)
            {
                await plugin.GetLeague(channel).RefreshHeroesAsync(preview.Monday).ConfigureAwait(false);
            }
        }

        return true;
    }

    /// <summary>Previews the earned and temporary holders of a character's class.</summary>
    /// <param name="host">The active event host.</param>
    /// <param name="characterClass">The character's class.</param>
    public ValueTask<OlympiadTitlePreview> PreviewTitleAsync(IGameContext host, CharacterClass characterClass)
        => this.GetLeague(host).PreviewTitleAsync(OlympiadSeason.GetFamily(characterClass).Number);

    /// <summary>Updates a confirmed manual title across running channels.</summary>
    /// <param name="host">The active event host.</param>
    /// <param name="channels">All running channels.</param>
    /// <param name="accountId">The owning account.</param>
    /// <param name="character">The selected character.</param>
    /// <param name="preview">The confirmed class state.</param>
    /// <param name="mode">test, real or remove.</param>
    /// <param name="hours">Duration, or zero until Monday.</param>
    public async ValueTask<bool> SetTitleAsync(IGameContext host, IEnumerable<IGameContext> channels, Guid accountId, Character character, OlympiadTitlePreview preview, string mode, int hours)
    {
        var candidate = new OlympiadSeason.Entrant(character.Id, accountId, character.Name, OlympiadSeason.GetFamily(character.CharacterClass!).Number);
        if (!await this.GetLeague(host).SetTitleAsync(candidate, preview, mode, hours).ConfigureAwait(false))
        {
            return false;
        }

        foreach (var channel in channels.Where(c => c != host))
        {
            if (channel.PlugInManager.GetStrategy<IChatCommandPlugIn>(Command) is OlympiadPlugIn plugin)
            {
                await plugin.GetLeague(channel).RefreshManualAsync().ConfigureAwait(false);
            }
        }

        return true;
    }

    private bool IsHeroWeapon(Player player, Item item)
        => this._leagues.TryGetValue(player.GameContext, out var league) && league.Rewards.IsWeapon(item);

    /// <summary>Gets the league of a game server, creating it with the current configuration.</summary>
    /// <param name="game">The game server.</param>
    internal OlympiadLeague GetLeague(IGameContext game)
        => this._leagues.GetValue(game, context => new OlympiadLeague(context, this.Configuration ??= new OlympiadConfiguration(), TimeProvider.System));
}
