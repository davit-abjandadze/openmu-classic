// <copyright file="DiscordAccountCommandsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Discord;

using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Discord;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.LoginServer;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests for the <see cref="DiscordAccountCommands"/>.
/// </summary>
[TestFixture]
public class DiscordAccountCommandsTest
{
    private AccountLinkService _service = null!;
    private DiscordAccountCommands _commands = null!;
    private Guid _accountId;
    private InMemoryPersistenceContextProvider _persistence = null!;
    private LoginServer _loginServer = null!;

    /// <summary>
    /// Sets up an account.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        var persistence = new InMemoryPersistenceContextProvider();
        this._service = new AccountLinkService(() => persistence.CreateNewPlayerContext(new GameConfiguration()));
        this._persistence = persistence;
        this._loginServer = new LoginServer();
        var passwordService = new LinkedPasswordService(() => persistence.CreateNewPlayerContext(new GameConfiguration()), this._loginServer);
        this._commands = new DiscordAccountCommands(this._service, passwordService, CultureInfo.GetCultureInfo("en"), NullLogger<DiscordAccountCommands>.Instance);
        using var context = persistence.CreateNewPlayerContext(new GameConfiguration());
        var account = context.CreateNew<Account>();
        account.LoginName = "hero";
        account.PasswordHash = BCrypt.Net.BCrypt.HashPassword("forgotten", 4);
        await context.SaveChangesAsync().ConfigureAwait(false);
        this._accountId = account.GetId();
    }

    /// <summary>
    /// Tests that linking with a code links the user and gives it the role, and that unlinking removes it again.
    /// </summary>
    [Test]
    public async Task LinkAndUnlinkAsync()
    {
        var code = await this._service.CreateCodeAsync(this._accountId, AccountLinkService.DiscordProvider, "Hero").ConfigureAwait(false);

        var linkAnswer = await this._commands.ExecuteAsync("link", code, 42, "hero").ConfigureAwait(false);
        var unlinkAnswer = await this._commands.ExecuteAsync("unlink", null, 42, "hero").ConfigureAwait(false);

        Assert.That(linkAnswer.Embed.Description, Does.StartWith("Your Discord user is linked to your game account now. You appear as **Hero**"));
        Assert.That(linkAnswer.RoleChanges, Is.EqualTo(new[] { new DiscordRoleChange(42, true) }));
        Assert.That(unlinkAnswer.Embed.Description, Is.EqualTo("Your Discord user isn't linked to a game account anymore."));
        Assert.That(unlinkAnswer.RoleChanges, Is.EqualTo(new[] { new DiscordRoleChange(42, false) }));
    }

    /// <summary>
    /// Tests the answer to an invalid code.
    /// </summary>
    [Test]
    public async Task InvalidCodeIsRejectedAsync()
    {
        var answer = await this._commands.ExecuteAsync("link", "WRONG-CODE", 42, "hero").ConfigureAwait(false);

        Assert.That(answer.Embed.Description, Does.StartWith("The code is invalid or expired."));
        Assert.That(answer.RoleChanges, Is.Empty);
    }

    /// <summary>
    /// Tests that the previous user of the account loses the role, when another user links the account.
    /// </summary>
    [Test]
    public async Task PreviousUserLosesRoleAsync()
    {
        var firstCode = await this._service.CreateCodeAsync(this._accountId, AccountLinkService.DiscordProvider, "Hero").ConfigureAwait(false);
        await this._commands.ExecuteAsync("link", firstCode, 42, "hero").ConfigureAwait(false);
        var secondCode = await this._service.CreateCodeAsync(this._accountId, AccountLinkService.DiscordProvider, "Hero").ConfigureAwait(false);

        var answer = await this._commands.ExecuteAsync("link", secondCode, 43, "new").ConfigureAwait(false);

        Assert.That(answer.RoleChanges, Is.EqualTo(new[] { new DiscordRoleChange(43, true), new DiscordRoleChange(42, false) }));
    }

    /// <summary>
    /// Tests the answers for a user who isn't linked.
    /// </summary>
    [Test]
    public async Task NotLinkedUserAsync()
    {
        var unlinkAnswer = await this._commands.ExecuteAsync("unlink", null, 42, "hero").ConfigureAwait(false);
        var characterAnswer = await this._commands.ExecuteAsync("character", "Hero", 42, "hero").ConfigureAwait(false);

        Assert.That(unlinkAnswer.Embed.Description, Does.StartWith("Your Discord user isn't linked to a game account."));
        Assert.That(characterAnswer.Embed.Description, Is.EqualTo(unlinkAnswer.Embed.Description));
    }

    /// <summary>
    /// Tests that a linked user gets a new password which works, and that the account isn't blocked afterwards.
    /// </summary>
    [Test]
    public async Task LinkedUserGetsNewPasswordAsync()
    {
        await this.LinkAsync().ConfigureAwait(false);

        var answer = await this._commands.ExecuteAsync("password", null, 42, "hero").ConfigureAwait(false);

        var match = System.Text.RegularExpressions.Regex.Match(answer.Embed.Description, @"^Your game account \*\*hero\*\* has a new password: \|\|([a-z2-9]{10})\|\|");
        Assert.That(match.Success, Is.True, answer.Embed.Description);
        Assert.That(answer.RoleChanges, Is.Empty);
        Assert.That(await this.CanLogInAsync(match.Groups[1].Value).ConfigureAwait(false), Is.True);
        Assert.That(await this.CanLogInAsync("forgotten").ConfigureAwait(false), Is.False);
        Assert.That(await this._loginServer.TryLoginAsync("hero", 0).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// Tests that the password stays as it is, when the user isn't linked, not linked anymore, or the account is in the game or privileged.
    /// </summary>
    /// <param name="reason">The reason of the refusal.</param>
    /// <param name="expectedAnswer">The start of the expected answer.</param>
    [TestCase("other user", "Your Discord user isn't linked to a game account.")]
    [TestCase("unlinked", "Your Discord user isn't linked to a game account.")]
    [TestCase("pending code", "Your Discord user isn't linked to a game account.")]
    [TestCase("online", "Your account is in the game right now")]
    [TestCase("game master", "The password of this account can only be changed by an administrator.")]
    public async Task PasswordIsKeptAsync(string reason, string expectedAnswer)
    {
        if (reason == "pending code")
        {
            await this._service.CreateCodeAsync(this._accountId, AccountLinkService.DiscordProvider, "Hero").ConfigureAwait(false);
        }
        else
        {
            await this.LinkAsync().ConfigureAwait(false);
        }

        if (reason == "unlinked")
        {
            await this._commands.ExecuteAsync("unlink", null, 42, "hero").ConfigureAwait(false);
        }
        else if (reason == "online")
        {
            await this._loginServer.TryLoginAsync("hero", 0).ConfigureAwait(false);
        }
        else if (reason == "game master")
        {
            using var context = this._persistence.CreateNewPlayerContext(new GameConfiguration());
            (await context.GetAccountByLoginNameAsync("hero").ConfigureAwait(false))!.State = AccountState.GameMaster;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var answer = await this._commands.ExecuteAsync("password", null, reason == "other user" ? 43ul : 42ul, "hero").ConfigureAwait(false);

        Assert.That(answer.Embed.Description, Does.StartWith(expectedAnswer));
        Assert.That(answer.Embed.Description, Does.Not.Contain("||"));
        Assert.That(await this.CanLogInAsync("forgotten").ConfigureAwait(false), Is.True);
    }

    private async Task LinkAsync()
    {
        var code = await this._service.CreateCodeAsync(this._accountId, AccountLinkService.DiscordProvider, "Hero").ConfigureAwait(false);
        await this._commands.ExecuteAsync("link", code, 42, "hero").ConfigureAwait(false);
    }

    private async Task<bool> CanLogInAsync(string password)
    {
        using var context = this._persistence.CreateNewPlayerContext(new GameConfiguration());
        return await context.AuthenticateAsync("hero", password).ConfigureAwait(false) is not null;
    }
}
