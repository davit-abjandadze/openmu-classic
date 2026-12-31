// <copyright file="IGameServer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// Interface for the inter-server communication.
/// </summary>
public interface IGameServer : IManageableServer, IFriendSystemSubscriber
{
    /// <summary>
    /// Sends a chat message to all connected guild members.
    /// </summary>
    /// <param name="guildId">The guild identifier.</param>
    /// <param name="sender">The sender character name.</param>
    /// <param name="message">The message which should be sent.</param>
    ValueTask GuildChatMessageAsync(uint guildId, string sender, string message);

    /// <summary>
    /// Notifies the game server that a guild got deleted.
    /// </summary>
    /// <param name="guildId">The guild identifier.</param>
    ValueTask GuildDeletedAsync(uint guildId);

    /// <summary>
    /// Notifies the game server that a guild member got removed from a guild.
    /// </summary>
    /// <param name="playerName">Name of the player which got removed from a guild.</param>
    ValueTask GuildPlayerKickedAsync(string playerName);

    /// <summary>
    /// Sends a chat message to all connected alliance members.
    /// </summary>
    /// <param name="guildId">The guild identifier.</param>
    /// <param name="sender">The sender character name.</param>
    /// <param name="message">The message.</param>
    ValueTask AllianceChatMessageAsync(uint guildId, string sender, string message);

    /// <summary>
    /// Sends a message of the world chat to all connected players.
    /// </summary>
    /// <param name="sender">The sender, e.g. the character name.</param>
    /// <param name="message">The message.</param>
    ValueTask WorldChatMessageAsync(string sender, string message);

    /// <summary>
    /// Sends a global message to all connected players with the specified message type.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="messageType">Type of the message.</param>
    ValueTask SendGlobalMessageAsync(string message, MessageType messageType);

    /// <summary>
    /// Disconnects the player from the game.
    /// </summary>
    /// <param name="playerName">Name of the player.</param>
    /// <returns>True, if the player has been disconnected; False, otherwise.</returns>
    ValueTask<bool> DisconnectPlayerAsync(string playerName);

    /// <summary>
    /// Disconnects the account from the game.
    /// </summary>
    /// <param name="accountName">Name of the account.</param>
    /// <returns>True, if the account has been disconnected; False, otherwise.</returns>
    ValueTask<bool> DisconnectAccountAsync(string accountName);

    /// <summary>
    /// Logs the account out of the game, because its owner asked for it outside of the game, e.g. on the website.
    /// </summary>
    /// <param name="accountName">Name of the account.</param>
    /// <returns>True, if the account has been logged out; False, otherwise.</returns>
    /// <remarks>
    /// Unlike after <see cref="DisconnectAccountAsync"/>, the game client goes back to its login screen. It would take
    /// a mere disconnect for a lost connection and log in again by itself.
    /// </remarks>
    ValueTask<bool> LogOutAccountAsync(string accountName);

    /// <summary>
    /// Ends the session of an account, because the player logs in on another device. Its progress is saved before.
    /// </summary>
    /// <param name="accountName">Name of the account.</param>
    /// <returns>True, if the account had a session on this game server, which has ended; False, otherwise.</returns>
    /// <remarks>
    /// The game client goes back to its login screen, like after <see cref="LogOutAccountAsync"/>, and tells the player why.
    /// </remarks>
    ValueTask<bool> EndSessionForNewLoginAsync(string accountName);

    /// <summary>
    /// Moves a character to the town Lorencia, because its owner asked for it outside of the game, e.g. on the website.
    /// </summary>
    /// <param name="accountName">Name of the account.</param>
    /// <param name="characterName">Name of the character.</param>
    /// <returns>The result. After <see cref="TownMoveResult.NotInGame"/>, the caller can move the saved character.</returns>
    /// <remarks>An offline session of the account, i.e. offline leveling or an offline store, ends.</remarks>
    ValueTask<TownMoveResult> MoveCharacterToTownAsync(string accountName, string characterName);

    /// <summary>
    /// Gets where the characters of an account are, and where their owner can send them back to hunt from outside of the game, e.g. in Telegram.
    /// </summary>
    /// <param name="accountName">The login name of the account.</param>
    /// <returns>The characters which hunted already, the last one first; empty, if the game server doesn't offer it.</returns>
    ValueTask<IReadOnlyList<FarmReturnInfo>> GetFarmReturnInfosAsync(string accountName);

    /// <summary>
    /// Sends a character back to one of its hunting grounds, because its owner asked for it outside of the game. A character
    /// which isn't in the game continues without its game client there.
    /// </summary>
    /// <param name="accountName">The login name of the account of the character.</param>
    /// <param name="characterName">Name of the character.</param>
    /// <param name="placeNumber">The <see cref="FarmReturnPlace.Number"/> of the place.</param>
    /// <param name="evenIfHunting">If set to <c>true</c>, it also goes there when it hunts at the moment.</param>
    /// <returns>The answer. The final result is published as <see cref="CharacterReturnedToFarmEvent"/>.</returns>
    /// <remarks>The caller has to make sure that the character belongs to the one who asks.</remarks>
    ValueTask<FarmReturnAnswer> ReturnToFarmAsync(string accountName, string characterName, int placeNumber, bool evenIfHunting);

    /// <summary>
    /// Turns on or off that a character goes back to its hunting ground by itself after a death.
    /// </summary>
    /// <param name="accountName">The login name of the account of the character.</param>
    /// <param name="characterName">Name of the character.</param>
    /// <param name="isOn">If set to <c>true</c>, it goes back by itself.</param>
    /// <returns><c>true</c>, if it was changed; <c>false</c>, if the account didn't unlock it.</returns>
    /// <remarks>The caller has to make sure that the character belongs to the one who asks.</remarks>
    ValueTask<bool> SetAutomaticFarmReturnAsync(string accountName, string characterName, bool isOn);

    /// <summary>
    /// Bans the player from the game.
    /// </summary>
    /// <param name="playerName">Name of the player.</param>
    /// <returns>True, if the player has been banned; False, otherwise.</returns>
    ValueTask<bool> BanPlayerAsync(string playerName);

    /// <summary>
    /// Assigns the guild to the player.
    /// </summary>
    /// <param name="characterName">Name of the character.</param>
    /// <param name="guildStatus">The guild status of the character.</param>
    ValueTask AssignGuildToPlayerAsync(string characterName, GuildMemberStatus guildStatus);

    /// <summary>
    /// Notifies that a client tried to log into an already logged-in account.
    /// The connected player can be notified about that.
    /// </summary>
    /// <param name="serverId">The identifier of the server on which the client tried to enter.</param>
    /// <param name="loginName">The login name.</param>
    ValueTask PlayerAlreadyLoggedInAsync(byte serverId, string loginName);

    /// <summary>
    /// Notifies the game server that an alliance between two guilds has been created.
    /// </summary>
    /// <param name="masterGuildId">The master guild identifier.</param>
    /// <param name="memberGuildId">The member guild identifier.</param>
    ValueTask AllianceCreatedAsync(uint masterGuildId, uint memberGuildId);

    /// <summary>
    /// Notifies the game server that an alliance between two guilds has been disbanded.
    /// </summary>
    /// <param name="masterGuildId">The master guild identifier.</param>
    /// <param name="memberGuildId">The member guild identifier.</param>
    ValueTask AllianceDisbandedAsync(uint masterGuildId, uint memberGuildId);

    /// <summary>
    /// Notifies the game server that the hostility between two guilds (or alliances) has changed.
    /// </summary>
    /// <param name="guildIdA">The identifier of the first guild.</param>
    /// <param name="allianceGuildIdsA">The affected guild IDs on the first side, including all alliance members for a direct hostility change.</param>
    /// <param name="guildIdB">The identifier of the second guild.</param>
    /// <param name="allianceGuildIdsB">The affected guild IDs on the second side. Membership reconciliation may send a single changed pair.</param>
    /// <param name="created"><c>true</c> if hostility was created; <c>false</c> if it was removed.</param>
    ValueTask GuildHostilityChangedAsync(uint guildIdA, IReadOnlyList<uint> allianceGuildIdsA, uint guildIdB, IReadOnlyList<uint> allianceGuildIdsB, bool created);
}
