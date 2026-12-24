// <copyright file="AccountMailQueue.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

using System.Threading;
using System.Threading.Channels;

/// <summary>
/// The letters which wait to be sent by the <see cref="AccountMailWorker"/>, and the limits against flooding somebody with them.
/// </summary>
/// <param name="settings">The settings.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// Because of the queue, a request is answered equally fast, no matter if there is a letter to send. So nobody finds out
/// that way which accounts exist.
/// </remarks>
public sealed class AccountMailQueue(AccountMailSettings settings, TimeProvider time)
{
    /// <summary>The letters to one address per day.</summary>
    public const int MaximumPerAddress = 5;

    /// <summary>The time between two letters to one address.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan Window = TimeSpan.FromDays(1);

    private readonly Lock _lock = new();
    private readonly Queue<(string Address, DateTimeOffset Time)> _sent = new();
    private readonly Channel<AccountLetter> _letters = Channel.CreateUnbounded<AccountLetter>();

    /// <summary>Gets the waiting letters.</summary>
    public ChannelReader<AccountLetter> Reader => this._letters.Reader;

    /// <summary>Adds a letter, if the limits allow another one.</summary>
    /// <param name="letter">The letter.</param>
    /// <returns><c>true</c>, if the letter will be sent.</returns>
    public bool TryAdd(AccountLetter letter)
    {
        var now = time.GetUtcNow();
        lock (this._lock)
        {
            while (this._sent.TryPeek(out var oldest) && oldest.Time <= now - Window)
            {
                this._sent.Dequeue();
            }

            var earlier = this._sent.Where(sent => string.Equals(sent.Address, letter.To, StringComparison.OrdinalIgnoreCase)).ToList();
            if (this._sent.Count >= settings.MaximumPerDay
                || earlier.Count >= MaximumPerAddress
                || (earlier.Count > 0 && earlier[^1].Time > now - MinimumInterval))
            {
                return false;
            }

            this._sent.Enqueue((letter.To, now));
        }

        return this._letters.Writer.TryWrite(letter);
    }
}
