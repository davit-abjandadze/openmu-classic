// <copyright file="ChatItemLinksTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Tests for the <see cref="ChatItemLinks"/>.
/// </summary>
[TestFixture]
public class ChatItemLinksTests
{
    private const byte LinkedSlot = 12;

    private readonly Item _item = new();

    /// <summary>
    /// A link to an item of the sender's inventory gets the serialized item.
    /// </summary>
    [Test]
    public void LinkToSenderItemIsResolved()
    {
        var result = this.Resolve("look {item:12} nice");

        Assert.That(result, Is.EqualTo("look {item:0A0B0C0D0E} nice"));
    }

    /// <summary>
    /// A link to an empty slot is removed.
    /// </summary>
    [Test]
    public void LinkToEmptySlotIsRemoved()
    {
        var result = this.Resolve("look {item:13} nice");

        Assert.That(result, Is.EqualTo("look  nice"));
    }

    /// <summary>
    /// Only the first link is resolved, every other one is removed.
    /// </summary>
    [Test]
    public void OnlyFirstLinkIsResolved()
    {
        var result = this.Resolve("{item:12} and {item:12}");

        Assert.That(result, Is.EqualTo("{item:0A0B0C0D0E} and "));
    }

    /// <summary>
    /// A link which already carries item data is removed, so a client can't make up an item.
    /// </summary>
    [TestCase("{item:0A0B0C0D0E}")]
    [TestCase("{item:123456789012}")]
    [TestCase("{item:-1}")]
    [TestCase("{item:}")]
    public void ForgedLinkIsRemoved(string link)
    {
        var result = this.Resolve("x" + link + "y");

        Assert.That(result, Is.EqualTo("xy"));
    }

    /// <summary>
    /// A made-up link doesn't appear when the link which was written between its parts is removed or resolved.
    /// </summary>
    /// <param name="message">The message with the made-up item 0102030405.</param>
    /// <param name="linkCount">The number of links to the sender's item in the result.</param>
    [TestCase("{it{item:13}em:0102030405}", 0)]
    [TestCase("{it{item:x}em:0102030405}", 0)]
    [TestCase("{item:12} {it{item:13}em:0102030405}", 1)]
    [TestCase("{it{it{item:13}em:13}em:0102030405}", 0)]
    [TestCase("{item:{item:13}0102030405}", 0)]
    [TestCase("{item:{item:12}0102030405}", 1)]
    [TestCase("{item:0102030405{item:12}}", 1)]
    [TestCase("{it{item:12}em:0102030405}", 1)]
    [TestCase("{item:12}{it{item:em:0102030405}", 1)]
    public void SplitForgedLinkDoesNotAppear(string message, int linkCount)
    {
        var result = this.Resolve(message);

        Assert.That(result.Split("{item:0A0B0C0D0E}"), Has.Length.EqualTo(linkCount + 1));
        Assert.That(result.Replace("{item:0A0B0C0D0E}", "|", StringComparison.Ordinal), Does.Not.Contain("{item:"));
    }

    /// <summary>
    /// A message without links stays as it is.
    /// </summary>
    [Test]
    public void MessageWithoutLinkIsUnchanged()
    {
        const string message = "hello {world}";

        Assert.That(this.Resolve(message), Is.SameAs(message));
    }

    /// <summary>
    /// A message which fits into a chat packet stays as it is.
    /// </summary>
    [Test]
    public void FittingMessageIsNotShortened()
    {
        var message = new string('a', ChatItemLinks.MaximumMessageBytes);

        Assert.That(ChatItemLinks.ShortenToPacketSize(message), Is.SameAs(message));
        Assert.That(ChatMessageRef.GetRequiredSize(message), Is.EqualTo(byte.MaxValue));
    }

    /// <summary>
    /// A too long message is cut at its end, without splitting a character.
    /// </summary>
    [TestCase("a")]
    [TestCase("\u10D0")]
    [TestCase("\U0001F600")]
    public void LongMessageIsCutAtTheEnd(string character)
    {
        var message = string.Concat(Enumerable.Repeat(character, 300));

        var result = ChatItemLinks.ShortenToPacketSize(message);

        Assert.That(ChatMessageRef.GetRequiredSize(result), Is.InRange(byte.MaxValue - 3, byte.MaxValue));
        Assert.That(message, Does.StartWith(result));
        Assert.That(result.Length % character.Length, Is.Zero);
    }

    /// <summary>
    /// The item link of a too long message stays whole, wherever it is: a post in Georgian
    /// with a link got longer than a packet can be.
    /// </summary>
    /// <param name="charactersBefore">The number of characters before the link.</param>
    /// <param name="charactersAfter">The number of characters after the link.</param>
    [TestCase(0, 80)]
    [TestCase(40, 40)]
    [TestCase(80, 0)]
    public void LinkOfLongMessageStaysWhole(int charactersBefore, int charactersAfter)
    {
        const string link = "{item:0102030405060708090A0B0C0D0E0F}";
        var before = "[POST] " + new string('\u10D0', charactersBefore);

        var result = ChatItemLinks.ShortenToPacketSize(before + link + new string('\u10D1', charactersAfter));

        Assert.That(result, Does.Contain(link));
        Assert.That(result, Does.StartWith("[POST] "));
        Assert.That(ChatMessageRef.GetRequiredSize(result), Is.InRange(byte.MaxValue - 2, byte.MaxValue));
        if (charactersAfter > 0)
        {
            Assert.That(result, Does.StartWith(before + link), "The text after the link is cut first.");
        }
    }

    private string Resolve(string message)
    {
        return ChatItemLinks.Resolve(message, slot => slot == LinkedSlot ? this._item : null, new FixedItemSerializer(this._item));
    }

    private sealed class FixedItemSerializer(Item expectedItem) : IItemSerializer
    {
        public int NeededSpace => 15;

        public int SerializeItem(Span<byte> target, Item item)
        {
            Assert.That(item, Is.SameAs(expectedItem));
            byte[] data = [0x0A, 0x0B, 0x0C, 0x0D, 0x0E];
            data.CopyTo(target);
            return data.Length;
        }

        public Item DeserializeItem(Span<byte> source, GameConfiguration gameConfiguration, IContext persistenceContext)
            => throw new NotSupportedException();
    }
}
