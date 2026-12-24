// <copyright file="OwnAccountControllerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Text.Json.Nodes;
using System.Threading;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="OwnAccountController"/>, with which players see their own account on the website.
/// </summary>
[TestFixture]
public class OwnAccountControllerTests
{
    private const string Password = "secret1";

    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private OwnAccountController _controller = null!;
    private InMemoryAdminAuditRepository _audit = null!;
    private Dictionary<string, byte> _online = null!;
    private string _role = null!;

    /// <summary>
    /// Sets up an account with a VIP status and three characters.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            foreach (var definition in new[] { Stats.IsVip, LegendPlugIn.Status, Stats.Level, Stats.Resets })
            {
                var attribute = context.CreateNew<AttributeDefinition>();
                attribute.Id = definition.Id;
                attribute.Designation = definition.Designation;
                this._configuration.Attributes.Add(attribute);
            }
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            var account = context.CreateNew<Account>();
            account.LoginName = "player";
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
            foreach (var (name, level, resets) in new[] { ("Mage", 380, 2), ("Hunter", 10, 5), ("Elf", 399, 2) })
            {
                var character = context.CreateNew<Character>();
                character.Name = name;
                character.Attributes.Add(context.CreateNew<StatAttribute>(this.GetAttribute(Stats.Level), (float)level));
                character.Attributes.Add(context.CreateNew<StatAttribute>(this.GetAttribute(Stats.Resets), (float)resets));
                account.Characters.Add(character);
            }

            this.AddGrant(context, account, Stats.IsVip, DateTime.UtcNow.AddDays(3));
            this.AddGrant(context, account, LegendPlugIn.Status, DateTime.UtcNow.AddDays(-1));
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._online = [];
        this._role = AdminRoles.Registration;
        this._audit = new InMemoryAdminAuditRepository();
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        var executor = AdminOperationTestServices.CreateExecutor("api", this._audit, () => new AdminActor("website-id", "website", "api", [this._role]));
        this._controller = new OwnAccountController(new OwnAccountOperations(this._persistence, configurations.Object, login.Object, new AccountMailSettings(), executor));
    }

    /// <summary>The right password shows the statuses and the characters, the strongest one first, but no secret.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OwnerSeesAccountAsync()
    {
        this._online["player"] = 1;

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That((string?)account["loginName"], Is.EqualTo("player"));
        Assert.That((string?)account["state"], Is.EqualTo("Normal"));
        Assert.That((bool?)account["online"], Is.True);
        Assert.That((bool?)account["vip"]!["permanent"], Is.False);
        Assert.That((DateTime?)account["vip"]!["untilUtc"], Is.InRange(DateTime.UtcNow.AddDays(2.9), DateTime.UtcNow.AddDays(3)));
        Assert.That(account["legend"], Is.Null);
        Assert.That(account["discord"], Is.Null);
        Assert.That(account["characters"]!.AsArray().Select(c => (string?)c!["name"]), Is.EqualTo(new[] { "Hunter", "Elf", "Mage" }));
        Assert.That((int?)account["characters"]![0]!["resets"], Is.EqualTo(5));
        Assert.That((int?)account["characters"]![0]!["level"], Is.EqualTo(10));
        Assert.That(account.ToJsonString(), Does.Not.Contain("$2"));
    }

    /// <summary>A status without an end is shown as a permanent one.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PermanentStatusAsync()
    {
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            this.AddGrant(context, (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!, LegendPlugIn.Status, null);
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That((bool?)account["legend"]!["permanent"], Is.True);
        Assert.That(account["legend"]!["untilUtc"], Is.Null);
    }

    /// <summary>An unknown login and a wrong password give the same error.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    [TestCase("player", "wrong12")]
    [TestCase("player", "")]
    [TestCase("nobody", Password)]
    public void WrongCredentialsAreRejected(string loginName, string password)
    {
        var credentials = new OwnAccountPassword { Password = password };
        var signIn = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.SignInAsync(loginName, credentials, CancellationToken.None).ConfigureAwait(false));
        var code = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.CreateDiscordCodeAsync(loginName, credentials, CancellationToken.None).ConfigureAwait(false));

        Assert.That(signIn!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
        Assert.That(signIn.Message, Is.EqualTo("The login or the password is wrong."));
        Assert.That(code!.Message, Is.EqualTo(signIn.Message));
    }

    /// <summary>Without the right stamp the API key of the website can't read an account.</summary>
    /// <param name="stamp">The stamp.</param>
    [TestCase("")]
    [TestCase("0000000000000000000000000000000000000000000000000000000000000000")]
    public void WrongStampIsRejected(string stamp)
    {
        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.GetAsync(stamp).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
    }

    /// <summary>A new password and a promotion to game master end the session.</summary>
    /// <param name="becomesGameMaster">If set to <c>true</c>, the account becomes a game master; otherwise, its password changes.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ChangeEndsSessionAsync(bool becomesGameMaster)
    {
        var stamp = await this.SignInAsync().ConfigureAwait(false);
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            var account = (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!;
            if (becomesGameMaster)
            {
                account.State = AccountState.GameMaster;
            }
            else
            {
                Assert.That(await context.TryReplacePasswordHashAsync(account.GetId(), BCrypt.Net.BCrypt.HashPassword("better2", 4)).ConfigureAwait(false), Is.True);
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        Assert.ThrowsAsync<AdminOperationException>(async () => await this.GetAsync(stamp).ConfigureAwait(false));
        if (becomesGameMaster)
        {
            var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SignInAsync().ConfigureAwait(false));
            Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
            Assert.That(error.Message, Does.Contain("administrator"));
        }
    }

    /// <summary>The code links a Discord user, which the account shows then, and neither the code nor the password is audited.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task DiscordCodeLinksUserAsync()
    {
        var result = await this._controller.CreateDiscordCodeAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false);
        var code = (string)result["code"]!;
        var links = new AccountLinkService(() => this._persistence.CreateNewPlayerContext(this._configuration));

        Assert.That((await links.LinkAsync(AccountLinkService.DiscordProvider, code, "42", "discorduser").ConfigureAwait(false))?.CharacterName, Is.EqualTo("Hunter"));

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);
        Assert.That((string?)account["discord"]!["userName"], Is.EqualTo("discorduser"));
        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_create_discord_code"));
        Assert.That(entries, Does.Not.Contain(code));
        Assert.That(entries, Does.Not.Contain(Password));
    }

    /// <summary>An API key without the registration role is refused.</summary>
    [Test]
    public void OtherRoleIsRefused()
    {
        this._role = AdminRoles.CashShop;

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SignInAsync().ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
    }

    private AttributeDefinition GetAttribute(AttributeDefinition definition) => this._configuration.Attributes.Single(a => a.Id == definition.Id);

    private void AddGrant(IContext context, Account account, AttributeDefinition status, DateTime? validUntil)
    {
        var grant = context.CreateNew<AccountAttributeGrant>();
        grant.Attribute = this.GetAttribute(status);
        grant.Value = 1;
        grant.ValidUntil = validUntil;
        account.AttributeGrants.Add(grant);
    }

    private async Task<string> SignInAsync()
        => (string)(await this._controller.SignInAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false))["stamp"]!;

    private async Task<JsonObject> GetAsync(string stamp)
        => await this._controller.GetAsync("player", new OwnAccountSession { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false);
}
