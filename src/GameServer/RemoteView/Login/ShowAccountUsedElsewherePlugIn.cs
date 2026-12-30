// <copyright file="ShowAccountUsedElsewherePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.Login;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The default implementation of the <see cref="IShowAccountUsedElsewherePlugIn"/> which is forwarding everything to the game client with specific data packets.
/// </summary>
[PlugIn]
[Display(Name = "Account used elsewhere", Description = "Tells the game client that its account is played on another device.")]
[Guid("6C0D3C1F-9A57-4B8E-8E0B-4F7D25A1C39E")]
public class ShowAccountUsedElsewherePlugIn : IShowAccountUsedElsewherePlugIn
{
    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShowAccountUsedElsewherePlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public ShowAccountUsedElsewherePlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public ValueTask ShowSessionReplacedAsync() => this.SendAsync(false);

    /// <inheritdoc/>
    public ValueTask ShowLoginRefusedAsync() => this.SendAsync(true);

    private async ValueTask SendAsync(bool isLoginRefused)
    {
        // Other clients don't know the packet.
        if (this._player.LoginOrigin is not null)
        {
            await this._player.Connection.SendAccountUsedElsewhereAsync(isLoginRefused).ConfigureAwait(false);
        }
    }
}
