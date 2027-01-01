// <copyright file="MoneyExtensions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView;

/// <summary>
/// Extensions to send money to the client.
/// </summary>
internal static class MoneyExtensions
{
    /// <summary>
    /// Converts the money to the value of the 32 bit packet fields. More than <see cref="int.MaxValue"/> is sent as this maximum:
    /// the open source client keeps the amount it got by a field with 64 bits then, and any other client shows the maximum.
    /// </summary>
    /// <param name="money">The money.</param>
    /// <returns>The value of the packet field.</returns>
    public static uint ToPacketMoney(this long money) => (uint)Math.Clamp(money, 0, int.MaxValue);
}
