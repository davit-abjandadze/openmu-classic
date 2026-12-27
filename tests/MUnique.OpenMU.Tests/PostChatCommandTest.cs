// <copyright file="PostChatCommandTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Chat;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the <see cref="PostChatCommandPlugIn"/>.
/// </summary>
[TestFixture]
public class PostChatCommandTest
{
    /// <summary>
    /// Tests that a post reaches the other players of the game server.
    /// </summary>
    [Test]
    public async Task PostReachesOtherPlayersAsync()
    {
        var (sender, receiver) = await CreatePlayersAsync().ConfigureAwait(false);

        await new PostChatCommandPlugIn().HandleCommandAsync(sender, "/post Hello").ConfigureAwait(false);

        VerifyPosts(receiver, Times.Once());
    }

    /// <summary>
    /// Tests that an item link of a post reaches the chat view, which resolves it for each receiver.
    /// </summary>
    [Test]
    public async Task PostKeepsItemLinkAsync()
    {
        var (sender, receiver) = await CreatePlayersAsync().ConfigureAwait(false);

        await new PostChatCommandPlugIn().HandleCommandAsync(sender, "/post Hello {item:12}").ConfigureAwait(false);

        VerifyPosts(receiver, Times.Once(), "[POST] Hello {item:12}");
    }

    /// <summary>
    /// Tests that the post of a chat banned player isn't sent, and that the player is told about the ban.
    /// </summary>
    [Test]
    public async Task PostOfChatBannedPlayerIsNotSentAsync()
    {
        var (sender, receiver) = await CreatePlayersAsync().ConfigureAwait(false);
        sender.Account!.ChatBanUntil = DateTime.UtcNow.AddHours(1);

        await new PostChatCommandPlugIn().HandleCommandAsync(sender, "/post Hello").ConfigureAwait(false);

        VerifyPosts(receiver, Times.Never());
        VerifyPosts(sender, Times.Never());
        Mock.Get(sender.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(v => v!.ShowMessageAsync(It.Is<string>(m => m.Contains("60")), MessageType.BlueNormal), Times.Once());
    }

    /// <summary>
    /// Tests that a player can post again when the chat ban is over.
    /// </summary>
    [Test]
    public async Task PostIsSentAfterChatBanAsync()
    {
        var (sender, receiver) = await CreatePlayersAsync().ConfigureAwait(false);
        sender.Account!.ChatBanUntil = DateTime.UtcNow.AddMinutes(-1);

        await new PostChatCommandPlugIn().HandleCommandAsync(sender, "/post Hello").ConfigureAwait(false);

        VerifyPosts(receiver, Times.Once());
    }

    private static void VerifyPosts(Player receiver, Times times, string text = "[POST] Hello")
        => Mock.Get(receiver.ViewPlugIns.GetPlugIn<IChatViewPlugIn>()!)
            .Verify(v => v!.ChatMessageAsync(text, "Sender", ChatMessageType.Gens), times);

    private static async ValueTask<(Player Sender, Player Receiver)> CreatePlayersAsync()
    {
        var gameContext = (GameContext)(await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).GameContext;
        return (await CreatePlayerAsync(gameContext, "Sender").ConfigureAwait(false), await CreatePlayerAsync(gameContext, "Receiver").ConfigureAwait(false));
    }

    private static async ValueTask<Player> CreatePlayerAsync(GameContext gameContext, string name)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.Name = name;
        await gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        return player;
    }
}
