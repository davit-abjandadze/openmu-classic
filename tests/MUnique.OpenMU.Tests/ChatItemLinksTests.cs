// <copyright file="ChatItemLinksTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameServer.RemoteView;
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
    /// A message without links stays as it is.
    /// </summary>
    [Test]
    public void MessageWithoutLinkIsUnchanged()
    {
        const string message = "hello {world}";

        Assert.That(this.Resolve(message), Is.SameAs(message));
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
