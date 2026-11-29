// <copyright file="BossAndBoxAnnouncementsPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Announces to all players when a boss got killed, and who killed it,
/// and when a player opened a configured box (e.g. a Box of Kundun +5), with the item which dropped from it.
/// </summary>
/// <remarks>
/// In the all-in-one deployment, the announcements reach the players of all game servers of the process;
/// otherwise only the ones of the own game server.
/// </remarks>
[PlugIn]
[Display(Name = "Boss and box announcements", Description = "Announces to all players when a boss got killed and by whom, and when a player opened a configured box, e.g. a Box of Kundun +5, with the dropped item.")]
[Guid("B4E81C6A-2F37-4D9B-A5C0-8E3D61F7A29C")]
public class BossAndBoxAnnouncementsPlugIn : IAttackableGotKilledPlugIn, IItemBoxOpenedPlugIn, ISupportCustomConfiguration<BossAndBoxAnnouncementsConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private readonly ICollection<IGameServer>? _gameServers;

    /// <summary>
    /// Initializes a new instance of the <see cref="BossAndBoxAnnouncementsPlugIn"/> class,
    /// which only announces to the players of the own game server.
    /// </summary>
    public BossAndBoxAnnouncementsPlugIn()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BossAndBoxAnnouncementsPlugIn"/> class.
    /// </summary>
    /// <param name="gameServers">The game servers of this process, whose players get the announcements, too.
    /// It's available in the all-in-one deployment; otherwise, only the players of the own game server get them.</param>
    [ActivatorUtilitiesConstructor]
    public BossAndBoxAnnouncementsPlugIn(ICollection<IGameServer>? gameServers = null)
    {
        this._gameServers = gameServers;
    }

    /// <inheritdoc />
    public BossAndBoxAnnouncementsConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new BossAndBoxAnnouncementsConfiguration();

    /// <inheritdoc />
    public async ValueTask AttackableGotKilledAsync(IAttackable killed, IAttacker? killer)
    {
        var configuration = this.Configuration ??= new BossAndBoxAnnouncementsConfiguration();
        if (killed is not Monster { SummonedBy: null } monster
            || monster.SpawnArea.SpawnTrigger != SpawnTrigger.Automatic
            || !configuration.BossMonsterNumbers.Contains(monster.Definition.Number)
            || (killer as Player ?? (killer as Monster)?.SummonedBy) is not { } player)
        {
            return;
        }

        await this.AnnounceAsync(
                player.GameContext,
                configuration,
                culture => Format(culture, configuration.BossKilledMessage, player.Name, monster.Definition.Designation.GetTranslation(culture)))
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask ItemBoxOpenedAsync(Player player, Item box, Item? droppedItem)
    {
        var configuration = this.Configuration ??= new BossAndBoxAnnouncementsConfiguration();
        if (droppedItem?.Definition is not { } droppedDefinition
            || box.Definition is not { } boxDefinition
            || configuration.Boxes.FirstOrDefault(b => b.ItemGroup == boxDefinition.Group && b.ItemNumber == boxDefinition.Number && b.ItemLevel == box.Level) is not { } announcedBox)
        {
            return;
        }

        var itemLevel = droppedItem.Level;
        await this.AnnounceAsync(
                player.GameContext,
                configuration,
                culture =>
                {
                    var itemName = droppedDefinition.Name.GetTranslation(culture);
                    if (itemLevel > 0)
                    {
                        itemName += $" +{itemLevel}";
                    }

                    return Format(culture, configuration.BoxOpenedMessage, player.Name, announcedBox.Name.GetTranslation(culture), itemName);
                })
            .ConfigureAwait(false);
    }

    private static string? Format(CultureInfo culture, LocalizedString message, params object?[] arguments)
        => message.GetTranslation(culture) is { Length: > 0 } text ? string.Format(culture, text, arguments) : null;

    private async ValueTask AnnounceAsync(IGameContext ownContext, BossAndBoxAnnouncementsConfiguration configuration, Func<CultureInfo, string?> getText)
    {
        foreach (var gameContext in this.GetGameContexts(ownContext))
        {
            foreach (var player in await gameContext.GetPlayersAsync().ConfigureAwait(false))
            {
                if (getText(player.Culture) is { } text)
                {
                    await player.InvokeViewPlugInAsync<IShowMessagePlugIn>(p => p.ShowMessageAsync(text, configuration.MessageType)).ConfigureAwait(false);
                }
            }
        }
    }

    private List<IGameContext> GetGameContexts(IGameContext ownContext)
    {
        var contexts = this._gameServers?
            .OfType<IGameServerContextProvider>()
            .Select(provider => (IGameContext)provider.Context)
            .ToList() ?? [];
        if (!contexts.Contains(ownContext))
        {
            contexts.Add(ownContext);
        }

        return contexts;
    }
}
