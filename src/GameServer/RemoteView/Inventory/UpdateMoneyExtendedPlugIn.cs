// <copyright file="UpdateMoneyExtendedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.Inventory;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The extended implementation of the <see cref="IUpdateMoneyPlugIn"/> for the open source client, which can show more
/// than 2147483647 zen.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.UpdateMoneyExtendedPlugIn_Name), Description = nameof(PlugInResources.UpdateMoneyExtendedPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5D2B6C1E-7F43-4A98-B0C5-61E8D93A2F74")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
public class UpdateMoneyExtendedPlugIn : IUpdateMoneyPlugIn
{
    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateMoneyExtendedPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public UpdateMoneyExtendedPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public ValueTask UpdateMoneyAsync()
    {
        var money = this._player.Money;
        return this._player.Connection.SendInventoryMoneyUpdateExtendedAsync(money.ToPacketMoney(), (ulong)money);
    }
}
