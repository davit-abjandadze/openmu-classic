// <copyright file="AccountControllerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.ComponentModel.DataAnnotations;
using System.Threading;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="AccountController"/>, which registers accounts through the public API.
/// </summary>
[TestFixture]
public class AccountControllerTests
{
    private InMemoryPersistenceContextProvider _persistenceContextProvider = null!;

    private AccountController _controller = null!;

    private Dictionary<string, byte> _onlineAccounts = null!;

    /// <summary>
    /// Sets up an empty in-memory database and the controller.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._persistenceContextProvider = new InMemoryPersistenceContextProvider();
        var gameConfigurationSource = new Mock<IDataSource<GameConfiguration>>();
        gameConfigurationSource
            .Setup(s => s.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GameConfiguration());
        this._onlineAccounts = new Dictionary<string, byte>();
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._onlineAccounts));

        // Like the API key of the website, the caller has only the registration role.
        var executor = AdminOperationTestServices.CreateExecutor("api", actor: () => new AdminActor("website-id", "website", "api", [AdminRoles.Registration]));
        this._controller = new AccountController(new AccountWriteOperations(this._persistenceContextProvider, gameConfigurationSource.Object, loginServer.Object, executor))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
    }

    /// <summary>
    /// A valid registration creates an account which can log in with the chosen password.
    /// </summary>
    [Test]
    public async Task RegisterCreatesAccountAsync()
    {
        var result = await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", "newbie@example.com"), CancellationToken.None).ConfigureAwait(false);

        Assert.That(result, Is.InstanceOf<StatusCodeResult>());
        Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(StatusCodes.Status201Created));

        var account = await this.GetAccountAsync("newbie").ConfigureAwait(false);
        Assert.That(account, Is.Not.Null);
        Assert.That(BCrypt.Net.BCrypt.Verify("secret1", account!.PasswordHash), Is.True);
        Assert.That(account.EMail, Is.EqualTo("newbie@example.com"));
        Assert.That(account.State, Is.EqualTo(AccountState.Normal));
        Assert.That(account.Characters, Is.Empty);
    }

    /// <summary>
    /// The e-mail address is optional.
    /// </summary>
    [Test]
    public async Task RegisterWithoutEMailAsync()
    {
        var result = await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", null), CancellationToken.None).ConfigureAwait(false);

        Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(StatusCodes.Status201Created));
        Assert.That((await this.GetAccountAsync("newbie").ConfigureAwait(false))!.EMail, Is.Empty);
    }

    /// <summary>
    /// A taken login name is answered with a conflict, and the existing account stays untouched.
    /// </summary>
    [Test]
    public async Task RegisterRejectsTakenLoginNameAsync()
    {
        await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", null), CancellationToken.None).ConfigureAwait(false);

        var result = await this._controller.RegisterAsync(CreateRegistration("newbie", "other12", null), CancellationToken.None).ConfigureAwait(false);

        Assert.That(result, Is.InstanceOf<ConflictResult>());
        var account = await this.GetAccountAsync("newbie").ConfigureAwait(false);
        Assert.That(BCrypt.Net.BCrypt.Verify("secret1", account!.PasswordHash), Is.True);
    }

    /// <summary>
    /// A registration within the limits of the game client is valid.
    /// </summary>
    [Test]
    public void RegistrationWithinLimitsIsValid()
    {
        Assert.That(GetInvalidMembers(CreateRegistration("abc", "abc", null)), Is.Empty);
        Assert.That(GetInvalidMembers(CreateRegistration("abcdefghij", "pass word with 20 ch", "a@b.c")), Is.Empty);
    }

    /// <summary>
    /// Registrations which the game client couldn't use to log in, or which are incomplete, are invalid.
    /// </summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="eMail">The e-mail address.</param>
    /// <param name="invalidMember">The member which is expected to be invalid.</param>
    [TestCase("", "secret1", null, nameof(AccountRegistration.LoginName))]
    [TestCase("ab", "secret1", null, nameof(AccountRegistration.LoginName))]
    [TestCase("abcdefghijk", "secret1", null, nameof(AccountRegistration.LoginName))]
    [TestCase("new bie", "secret1", null, nameof(AccountRegistration.LoginName))]
    [TestCase("björn", "secret1", null, nameof(AccountRegistration.LoginName))]
    [TestCase("newbie", "", null, nameof(AccountRegistration.Password))]
    [TestCase("newbie", "ab", null, nameof(AccountRegistration.Password))]
    [TestCase("newbie", "123456789012345678901", null, nameof(AccountRegistration.Password))]
    [TestCase("newbie", "pässwort", null, nameof(AccountRegistration.Password))]
    [TestCase("newbie", "secret1", "not an address", nameof(AccountRegistration.EMail))]
    public void InvalidRegistrationIsRejected(string loginName, string password, string? eMail, string invalidMember)
    {
        Assert.That(GetInvalidMembers(CreateRegistration(loginName, password, eMail)), Is.EqualTo(new[] { invalidMember }));
    }

    /// <summary>
    /// The owner of an account changes its password by giving the current one.
    /// </summary>
    [Test]
    public async Task ChangePasswordWithCurrentPasswordAsync()
    {
        await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", null), CancellationToken.None).ConfigureAwait(false);

        var result = await this._controller.ChangePasswordAsync("newbie", new OwnPasswordChange { CurrentPassword = "secret1", NewPassword = "better2" }, CancellationToken.None).ConfigureAwait(false);

        Assert.That((string?)result["status"], Is.EqualTo("password_changed"));
        var account = await this.GetAccountAsync("newbie").ConfigureAwait(false);
        Assert.That(BCrypt.Net.BCrypt.Verify("better2", account!.PasswordHash), Is.True);
    }

    /// <summary>
    /// A wrong current password and an unknown login give the same error, and nothing changes.
    /// </summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="currentPassword">The given current password.</param>
    [TestCase("newbie", "wrong12")]
    [TestCase("newbie", "")]
    [TestCase("nobody", "secret1")]
    public async Task ChangePasswordRejectsWrongCredentialsAsync(string loginName, string currentPassword)
    {
        await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", null), CancellationToken.None).ConfigureAwait(false);

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.ChangePasswordAsync(loginName, new OwnPasswordChange { CurrentPassword = currentPassword, NewPassword = "better2" }, CancellationToken.None).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
        Assert.That(error.Message, Is.EqualTo("The login or the current password is wrong."));
        Assert.That(BCrypt.Net.BCrypt.Verify("secret1", (await this.GetAccountAsync("newbie").ConfigureAwait(false))!.PasswordHash), Is.True);
    }

    /// <summary>
    /// The password of a game master can't be changed this way, even with the right current password.
    /// </summary>
    [Test]
    public async Task ChangePasswordRejectsGameMasterAsync()
    {
        await this._controller.RegisterAsync(CreateRegistration("gamemaster", "secret1", null), CancellationToken.None).ConfigureAwait(false);
        using (var context = this._persistenceContextProvider.CreateNewPlayerContext(new GameConfiguration()))
        {
            var account = await context.GetAccountByLoginNameAsync("gamemaster").ConfigureAwait(false);
            account!.State = AccountState.GameMaster;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.ChangePasswordAsync("gamemaster", new OwnPasswordChange { CurrentPassword = "secret1", NewPassword = "better2" }, CancellationToken.None).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
        Assert.That(BCrypt.Net.BCrypt.Verify("secret1", (await this.GetAccountAsync("gamemaster").ConfigureAwait(false))!.PasswordHash), Is.True);
    }

    /// <summary>
    /// The password of an account which is logged in can't be changed, because the game server would save the old one again.
    /// </summary>
    [Test]
    public async Task ChangePasswordRejectsOnlineAccountAsync()
    {
        await this._controller.RegisterAsync(CreateRegistration("newbie", "secret1", null), CancellationToken.None).ConfigureAwait(false);
        this._onlineAccounts["newbie"] = 0;

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.ChangePasswordAsync("newbie", new OwnPasswordChange { CurrentPassword = "secret1", NewPassword = "better2" }, CancellationToken.None).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Conflict));
        Assert.That(BCrypt.Net.BCrypt.Verify("secret1", (await this.GetAccountAsync("newbie").ConfigureAwait(false))!.PasswordHash), Is.True);
    }

    private static AccountRegistration CreateRegistration(string loginName, string password, string? eMail)
    {
        return new AccountRegistration { LoginName = loginName, Password = password, EMail = eMail };
    }

    private static IEnumerable<string> GetInvalidMembers(AccountRegistration registration)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(registration, new ValidationContext(registration), results, validateAllProperties: true);
        return results.SelectMany(r => r.MemberNames).Distinct();
    }

    private async ValueTask<Account?> GetAccountAsync(string loginName)
    {
        using var context = this._persistenceContextProvider.CreateNewPlayerContext(new GameConfiguration());
        return await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
    }
}
