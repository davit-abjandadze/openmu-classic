// <copyright file="ItemRegistrationResultPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.NPC;

using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.GameLogic.PlayerActions.Items.ItemRegistration;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.Views.NPC;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The default implementation of the <see cref="IItemRegistrationResultPlugIn"/> which is forwarding everything to the game client with specific data packets.
/// </summary>
[PlugIn]
[Guid("4A1B2C3D-4E5F-6A7B-8C9D-0E1F2A3B4C5D")]
public class ItemRegistrationResultPlugIn : IItemRegistrationResultPlugIn
{
    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="ItemRegistrationResultPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public ItemRegistrationResultPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public async ValueTask RegistrationResultAsync(short npcNumber, ItemRegistrationOperation operation)
    {
        var connection = this._player.Connection;
        if (connection is null)
        {
            return;
        }

        var feature = this._player.GameContext.FeaturePlugIns.GetPlugIn<ItemRegistrationFeaturePlugIn>();
        if (feature?.Configuration is not { } config)
        {
            return;
        }

        var rule = config.Rules.FirstOrDefault(r => r.NpcNumber == npcNumber);
        if (rule is null)
        {
            return;
        }

        var strategy = this._player.GameContext.PlugInManager.GetStrategy<short, IItemRegistrationStrategy>(npcNumber);
        if (strategy is null)
        {
            return;
        }

        // The all-time number is shown, because the progress towards the next reward would mostly be 0.
        // NPCs without such a stat (e.g. TraderBob) report 0 instead of skipping the packet entirely.
        var registered = 0;
        if ((strategy.TargetTotalStat ?? strategy.TargetStat) is { } stat)
        {
            var registeredStat = this._player.SelectedCharacter?.Attributes.FirstOrDefault(a => a.Definition is not null && (a.Definition == stat || a.Definition.Id == stat.Id));
            registered = (int)(registeredStat?.Value ?? this._player.Attributes?[stat] ?? 0);
        }

        if (operation == ItemRegistrationOperation.RegistrationCompleted)
        {
            // Another registration result would let the client close and reopen its window. By closing it, the client
            // ends the dialog with the NPC, so that the reopened window wouldn't work anymore.
            await connection.SendEventChipCountAsync((uint)registered).ConfigureAwait(false);
            return;
        }

        // The number of matching items in the inventory; a stack counts with all of its pieces.
        var inventoryCount = this._player.Inventory?.Items.Where(rule.Accepts).Sum(i => i.GetPieces()) ?? 0;

        // Only MissingItem gets a distinct result byte; the client opens the registration window just with 0.
        var result = operation == ItemRegistrationOperation.MissingItem ? (byte)1 : (byte)0;
        await connection.SendEventChipRegistrationResultAsync(result, (uint)registered, (ushort)inventoryCount).ConfigureAwait(false);
    }
}
