namespace OldMu.Site;

/// <summary>
/// Limits how often the password of one account can be guessed, no matter from how many addresses.
/// </summary>
/// <remarks>
/// It only closes the forms of the site for that account, never the login of the game, so nobody can lock a player
/// out of the game with it. The attempts are counted before they are checked, so many at once don't slip through.
/// </remarks>
public sealed class LoginGuard
{
    /// <summary>The wrong passwords per account within the window.</summary>
    public const int MaximumFailures = 10;

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly object _lock = new();
    private readonly LinkedList<Attempt> _attempts = new();
    private readonly Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of the <see cref="LoginGuard"/> class.</summary>
    /// <param name="time">The clock.</param>
    public LoginGuard(TimeProvider time) => this._time = time;

    /// <summary>Counts an attempt for the account, if it may have another one.</summary>
    /// <param name="login">The login name.</param>
    /// <param name="attempt">The attempt, which is forgiven if the password wasn't wrong.</param>
    /// <returns><c>true</c>, if the password may be checked.</returns>
    public bool TryBegin(string login, out object? attempt)
    {
        attempt = null;
        var now = this._time.GetUtcNow();
        lock (this._lock)
        {
            while (this._attempts.First is { } oldest && oldest.Value.Time <= now - Window)
            {
                this.Remove(oldest);
            }

            var count = this._counts.GetValueOrDefault(login);
            if (count >= MaximumFailures)
            {
                return false;
            }

            this._counts[login] = count + 1;
            attempt = this._attempts.AddLast(new Attempt(login, now));
            return true;
        }
    }

    /// <summary>Doesn't count the attempt, because the password was right or couldn't be checked.</summary>
    /// <param name="attempt">The attempt of <see cref="TryBegin"/>.</param>
    public void Forgive(object? attempt)
    {
        lock (this._lock)
        {
            if (attempt is LinkedListNode<Attempt> node && node.List == this._attempts)
            {
                this.Remove(node);
            }
        }
    }

    private void Remove(LinkedListNode<Attempt> node)
    {
        this._attempts.Remove(node);
        var count = this._counts[node.Value.Login] - 1;
        if (count > 0)
        {
            this._counts[node.Value.Login] = count;
        }
        else
        {
            this._counts.Remove(node.Value.Login);
        }
    }

    /// <summary>One attempt.</summary>
    /// <param name="Login">The login name.</param>
    /// <param name="Time">When it was made.</param>
    private sealed record Attempt(string Login, DateTimeOffset Time);
}
