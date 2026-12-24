// <copyright file="AccountMailControllerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="AccountMailController"/>, with which players confirm their address and recover their password.
/// </summary>
[TestFixture]
public class AccountMailControllerTests
{
    private const string Password = "secret1";
    private const string Address = "Player@example.com";

    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private AccountMailSettings _settings = null!;
    private AccountMailQueue _letters = null!;
    private AccountMailController _controller = null!;
    private InMemoryAdminAuditRepository _audit = null!;
    private ManualTimeProvider _time = null!;
    private bool _isOnline;
    private string _role = null!;

    /// <summary>Sets up an account with an address which isn't confirmed.</summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
        }

        await this.AddAccountAsync("player", Address).ConfigureAwait(false);
        this._isOnline = false;
        this._role = AdminRoles.Registration;
        this._time = new ManualTimeProvider();
        this._audit = new InMemoryAdminAuditRepository();
        this._settings = new AccountMailSettings { Host = "127.0.0.1", From = "noreply@example.com", ServerName = "Test MU", SiteUrl = "https://mu.example.com/", UseTls = false };
        this._letters = new AccountMailQueue(this._settings, this._time);
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.TryReserveAccountAsync(It.IsAny<string>(), It.IsAny<int>())).Returns(() => ValueTask.FromResult(!this._isOnline));
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        var executor = AdminOperationTestServices.CreateExecutor("api", this._audit, () => new AdminActor("website-id", "website", "api", [this._role]));
        this._controller = new AccountMailController(new AccountMailOperations(
            this._persistence, configurations.Object, login.Object, new EphemeralDataProtectionProvider(), this._settings, this._letters, this._time, executor));
    }

    /// <summary>The way of a player who forgot the password: confirm the address, ask for the letter, set a new password.</summary>
    /// <param name="account">What the player enters: the login or the address, in any case.</param>
    /// <returns>The task.</returns>
    [TestCase("player")]
    [TestCase("PLAYER@EXAMPLE.COM")]
    public async Task ConfirmedAddressRecoversPasswordAsync(string account)
    {
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.RequestRecoveryAsync(account).ConfigureAwait(false);
        var token = GetTokens(this.ReadLetter()!, "password").Single();

        var result = await this._controller.RecoverPasswordAsync(new AccountRecovery { Token = token, NewPassword = "better22" }, CancellationToken.None).ConfigureAwait(false);

        Assert.That((string?)result["loginName"], Is.EqualTo("player"));
        Assert.That(await this.IsPasswordAsync("better22").ConfigureAwait(false), Is.True);
        Assert.That(await this.IsPasswordAsync(Password).ConfigureAwait(false), Is.False);

        // The link works once.
        this.AssertRecoveryFails(token, AdminOperationErrorKind.InvalidInput);

        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_recover_password"));
        Assert.That(entries, Does.Not.Contain(token).And.Not.Contain("better22").And.Not.Contain(Password));
        Assert.That(entries, Does.Not.Contain("example.com").IgnoreCase);
    }

    /// <summary>
    /// An unknown account and an unconfirmed address, which may be mistyped, get no letter, but the answer doesn't tell it.
    /// </summary>
    /// <param name="account">What the player enters.</param>
    /// <returns>The task.</returns>
    [TestCase("player")]
    [TestCase(Address)]
    [TestCase("nobody")]
    [TestCase("nobody@example.com")]
    public async Task NoLetterWithoutConfirmedAddressAsync(string account)
    {
        var answer = await this.RequestRecoveryAsync(account).ConfigureAwait(false);

        Assert.That(answer, Is.EqualTo("accepted"));
        Assert.That(this.ReadLetter(), Is.Null);
    }

    /// <summary>The accounts of a game master get no letter.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task NoLetterForGameMasterAsync()
    {
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.ChangeAccountAsync(account => account.State = AccountState.GameMaster).ConfigureAwait(false);

        await this.RequestRecoveryAsync("player").ConfigureAwait(false);

        Assert.That(this.ReadLetter(), Is.Null);
        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SendConfirmationAsync(Address).ConfigureAwait(false));
        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
    }

    /// <summary>An address can belong to several accounts; one letter has a link for each of them.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task LetterHasAllAccountsAsync()
    {
        await this.AddAccountAsync("second", Address).ConfigureAwait(false);
        await this.AddAccountAsync("third", Address).ConfigureAwait(false);
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.ConfirmAsync("second").ConfigureAwait(false);

        await this.RequestRecoveryAsync(Address).ConfigureAwait(false);

        var letter = this.ReadLetter()!;
        Assert.That(GetTokens(letter, "password"), Has.Length.EqualTo(2));
        Assert.That(letter.Text, Does.Contain("player").And.Contain("second").And.Not.Contain("third"));
        Assert.That(this.ReadLetter(), Is.Null);
    }

    /// <summary>The account keeps its address until the new one is confirmed, and an older link doesn't bring the earlier one back.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task NewAddressCountsWhenConfirmedAsync()
    {
        await this.SendConfirmationAsync(Address).ConfigureAwait(false);
        var first = GetTokens(this.ReadLetter()!, "email").Single();
        await this.ConfirmAsync(first, isToken: true).ConfigureAwait(false);

        await this.SendConfirmationAsync("new@example.org").ConfigureAwait(false);
        var second = GetTokens(this.ReadLetter()!, "email").Single();
        Assert.That(await this.GetAddressAsync().ConfigureAwait(false), Is.EqualTo(Address));

        await this.ConfirmAsync(second, isToken: true).ConfigureAwait(false);
        Assert.That(await this.GetAddressAsync().ConfigureAwait(false), Is.EqualTo("new@example.org"));

        // Clicking the link twice is fine.
        await this.ConfirmAsync(second, isToken: true).ConfigureAwait(false);

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.ConfirmAsync(first, isToken: true).ConfigureAwait(false));
        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));

        this._time.Advance(AccountMailQueue.MinimumInterval);
        await this.RequestRecoveryAsync(Address).ConfigureAwait(false);
        Assert.That(this.ReadLetter(), Is.Null);
        await this.RequestRecoveryAsync("new@example.org").ConfigureAwait(false);
        Assert.That(this.ReadLetter()?.To, Is.EqualTo("new@example.org"));
    }

    /// <summary>
    /// When an administrator corrects the address of an account, it isn't confirmed anymore, and an already sent link is worthless.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task AddressChangedByAdministratorIsUnconfirmedAsync()
    {
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.RequestRecoveryAsync("player").ConfigureAwait(false);
        var token = GetTokens(this.ReadLetter()!, "password").Single();

        await this.ChangeAccountAsync(account => account.EMail = "other@example.com").ConfigureAwait(false);

        this.AssertRecoveryFails(token, AdminOperationErrorKind.InvalidInput);
        await this.RequestRecoveryAsync("player").ConfigureAwait(false);
        Assert.That(this.ReadLetter(), Is.Null);
    }

    /// <summary>A password change makes the links of earlier letters worthless.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PasswordChangeEndsLinksAsync()
    {
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.SendConfirmationAsync("thief@example.com").ConfigureAwait(false);
        var confirmation = GetTokens(this.ReadLetter()!, "email").Single();
        await this.RequestRecoveryAsync("player").ConfigureAwait(false);
        var recovery = GetTokens(this.ReadLetter()!, "password").Single();

        await this.ChangeAccountAsync(account => account.PasswordHash = BCrypt.Net.BCrypt.HashPassword("changed1", 4)).ConfigureAwait(false);

        this.AssertRecoveryFails(recovery, AdminOperationErrorKind.InvalidInput);
        Assert.ThrowsAsync<AdminOperationException>(async () => await this.ConfirmAsync(confirmation, isToken: true).ConfigureAwait(false));
        Assert.That(await this.GetAddressAsync().ConfigureAwait(false), Is.EqualTo(Address));
    }

    /// <summary>Nothing changes while the account is in the game, and the same link works after leaving it.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OnlineAccountKeepsPasswordAsync()
    {
        await this.ConfirmAsync().ConfigureAwait(false);
        await this.RequestRecoveryAsync("player").ConfigureAwait(false);
        var token = GetTokens(this.ReadLetter()!, "password").Single();

        this._isOnline = true;
        this.AssertRecoveryFails(token, AdminOperationErrorKind.Conflict);
        Assert.That(await this.IsPasswordAsync(Password).ConfigureAwait(false), Is.True);

        this._isOnline = false;
        await this._controller.RecoverPasswordAsync(new AccountRecovery { Token = token, NewPassword = "better22" }, CancellationToken.None).ConfigureAwait(false);
        Assert.That(await this.IsPasswordAsync("better22").ConfigureAwait(false), Is.True);
    }

    /// <summary>A link for the one thing doesn't work for the other, and an invented one for nothing.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WrongLinksAreRefusedAsync()
    {
        await this.SendConfirmationAsync(Address).ConfigureAwait(false);
        var confirmation = GetTokens(this.ReadLetter()!, "email").Single();
        await this.ConfirmAsync(confirmation, isToken: true).ConfigureAwait(false);

        this.AssertRecoveryFails(confirmation, AdminOperationErrorKind.InvalidInput);
        this.AssertRecoveryFails("abc", AdminOperationErrorKind.InvalidInput);
        this.AssertRecoveryFails(confirmation[..^4] + "AAAA", AdminOperationErrorKind.InvalidInput);
        Assert.ThrowsAsync<AdminOperationException>(async () => await this.ConfirmAsync("abc", isToken: true).ConfigureAwait(false));
    }

    /// <summary>A letter needs the right password and a usable address.</summary>
    /// <param name="password">The password.</param>
    /// <param name="address">The address.</param>
    [TestCase("wrong12", Address)]
    [TestCase(Password, "nobody")]
    [TestCase(Password, "a b@example.com")]
    [TestCase(Password, "a@example.com\r\nBcc: b@example.com")]
    [TestCase(Password, "Name <a@example.com>")]
    public void InvalidConfirmationIsRefused(string password, string address)
    {
        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SendConfirmationAsync(address, password: password).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
        Assert.That(this.ReadLetter(), Is.Null);
    }

    /// <summary>Nobody gets flooded with letters, and nobody uses up the letters of the day.</summary>
    [Test]
    public void LettersAreLimited()
    {
        this._settings.MaximumPerDay = AccountMailQueue.MaximumPerAddress + 1;
        bool Add(string to) => this._letters.TryAdd(new AccountLetter(to, "s", "t", "h"));

        Assert.That(Add("a@example.com"), Is.True);
        Assert.That(Add("A@example.com"), Is.False);
        for (var i = 1; i < AccountMailQueue.MaximumPerAddress; i++)
        {
            this._time.Advance(AccountMailQueue.MinimumInterval);
            Assert.That(Add("a@example.com"), Is.True);
        }

        this._time.Advance(AccountMailQueue.MinimumInterval);
        Assert.That(Add("a@example.com"), Is.False);
        Assert.That(Add("b@example.com"), Is.True);
        Assert.That(Add("c@example.com"), Is.False);

        this._time.Advance(TimeSpan.FromDays(1));
        Assert.That(Add("a@example.com"), Is.True);
    }

    /// <summary>Without settings there are no letters, and the website is told so.</summary>
    [Test]
    public void MissingSettingsAreReported()
    {
        this._settings.Host = string.Empty;

        var confirmation = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SendConfirmationAsync(Address).ConfigureAwait(false));
        var recovery = Assert.ThrowsAsync<AdminOperationException>(async () => await this.RequestRecoveryAsync("player").ConfigureAwait(false));

        Assert.That(confirmation!.Kind, Is.EqualTo(AdminOperationErrorKind.Unavailable));
        Assert.That(recovery!.Kind, Is.EqualTo(AdminOperationErrorKind.Unavailable));
    }

    /// <summary>An API key without the registration role is refused.</summary>
    [Test]
    public void OtherRoleIsRefused()
    {
        this._role = AdminRoles.CashShop;

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.RequestRecoveryAsync("player").ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
    }

    /// <summary>The letter is in the language of the player and leads to the page in that language; an unknown one falls back to English.</summary>
    /// <param name="language">The language.</param>
    /// <param name="subject">A part of the subject.</param>
    /// <param name="link">The start of the link.</param>
    /// <returns>The task.</returns>
    [TestCase("en", "confirm your", "https://mu.example.com/recover#email=")]
    [TestCase("ru", "подтвердите", "https://mu.example.com/ru/recover#email=")]
    [TestCase("ka", "დაადასტურეთ", "https://mu.example.com/ka/recover#email=")]
    [TestCase("xx/..", "confirm your", "https://mu.example.com/recover#email=")]
    [TestCase(null, "confirm your", "https://mu.example.com/recover#email=")]
    public async Task LetterIsLocalizedAsync(string? language, string subject, string link)
    {
        await this.SendConfirmationAsync(Address, language).ConfigureAwait(false);

        var letter = this.ReadLetter()!;
        Assert.That(letter.Subject, Does.StartWith("Test MU").And.Contain(subject));
        Assert.That(letter.Text, Does.Contain(link).And.Contain("player"));
        Assert.That(letter.Html, Does.Contain($"href=\"{link}"));
    }

    /// <summary>The worker hands the letter over to the mail server.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WorkerSendsLetterAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        this._settings.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var received = ReceiveMailAsync(listener, timeout.Token);
        using var worker = new AccountMailWorker(this._letters, this._settings, NullLogger<AccountMailWorker>.Instance);
        await worker.StartAsync(timeout.Token).ConfigureAwait(false);

        await this.SendConfirmationAsync(Address, "ka").ConfigureAwait(false);

        var mail = await received.ConfigureAwait(false);
        await worker.StopAsync(timeout.Token).ConfigureAwait(false);
        Assert.That(mail, Does.Contain($"RCPT TO:<{Address}>"));
        Assert.That(mail, Does.Contain("noreply@example.com"));
        Assert.That(mail, Does.Contain("multipart/alternative"));
        Assert.That(mail, Does.Contain("Auto-Submitted: auto-generated"));
    }

    private static string[] GetTokens(AccountLetter letter, string kind)
        => Regex.Matches(letter.Text, $"#{kind}=(\\S+)").Select(match => match.Groups[1].Value).ToArray();

    private static async Task<string> ReceiveMailAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        var received = new StringBuilder();
        var isData = false;
        await writer.WriteLineAsync("220 test").ConfigureAwait(false);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            received.AppendLine(line);
            if (isData && line != ".")
            {
                continue;
            }

            if (line == "QUIT")
            {
                await writer.WriteLineAsync("221 bye").ConfigureAwait(false);
                break;
            }

            isData = line == "DATA";
            await writer.WriteLineAsync(isData ? "354 go on" : "250 ok").ConfigureAwait(false);
        }

        return received.ToString();
    }

    private AccountLetter? ReadLetter() => this._letters.Reader.TryRead(out var letter) ? letter : null;

    private async Task SendConfirmationAsync(string address, string? language = "en", string loginName = "player", string password = Password)
        => await this._controller.SendConfirmationAsync(loginName, new AccountMailConfirmationRequest { Password = password, EMail = address, Language = language }, CancellationToken.None).ConfigureAwait(false);

    /// <summary>Confirms the address of an account and waits until it may get the next letter.</summary>
    private async Task ConfirmAsync(string loginNameOrToken = "player", bool isToken = false)
    {
        if (!isToken)
        {
            await this.SendConfirmationAsync(Address, loginName: loginNameOrToken).ConfigureAwait(false);
            loginNameOrToken = GetTokens(this.ReadLetter()!, "email").Single();
        }

        await this._controller.ConfirmAsync(new AccountMailToken { Token = loginNameOrToken }, CancellationToken.None).ConfigureAwait(false);
        this._time.Advance(AccountMailQueue.MinimumInterval);
    }

    private async Task<string?> RequestRecoveryAsync(string account)
        => (string?)(await this._controller.RequestRecoveryAsync(new AccountRecoveryRequest { Account = account, Language = "en" }, CancellationToken.None).ConfigureAwait(false))["status"];

    private void AssertRecoveryFails(string token, AdminOperationErrorKind kind)
    {
        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.RecoverPasswordAsync(new AccountRecovery { Token = token, NewPassword = "another3" }, CancellationToken.None).ConfigureAwait(false));
        Assert.That(error!.Kind, Is.EqualTo(kind));
    }

    private async Task AddAccountAsync(string loginName, string address)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var account = context.CreateNew<Account>();
        account.LoginName = loginName;
        account.EMail = address;
        account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private async Task ChangeAccountAsync(Action<Account> change)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        change((await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!);
        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private async Task<string> GetAddressAsync()
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!.EMail;
    }

    private async Task<bool> IsPasswordAsync(string password)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        return await context.GetAccountByLoginNameAsync("player", password).ConfigureAwait(false) is not null;
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => this._now;

        public void Advance(TimeSpan time) => this._now += time;
    }
}
