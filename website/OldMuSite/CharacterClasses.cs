namespace OldMu.Site;

/// <summary>The classes of the characters, as far as a class change needs them.</summary>
internal static class CharacterClasses
{
    /// <summary>The classes which players can have, by the number of the first one. The game server knows them by it.</summary>
    private static readonly (byte Number, string[] Names)[] Families =
    [
        (0, ["Dark Wizard", "Soul Master", "Grand Master"]),
        (4, ["Dark Knight", "Blade Knight", "Blade Master"]),
        (8, ["Fairy Elf", "Muse Elf", "High Elf"]),
        (12, ["Magic Gladiator", "Duel Master"]),
    ];

    /// <summary>Checks whether a player can choose this class: the promotions come only with the class quests.</summary>
    /// <param name="name">The English name of the class.</param>
    /// <returns><c>true</c> if a new character can have the class.</returns>
    public static bool IsFirstClass(string name) => Families.Any(f => f.Names[0] == name);

    /// <summary>Gets the number of the first class of a family.</summary>
    /// <param name="name">The English name of any class of the family.</param>
    /// <returns>The number; <c>null</c> if the class isn't known.</returns>
    public static byte? GetNumber(string? name) => Families.Where(f => f.Names.Contains(name)).Select(f => (byte?)f.Number).FirstOrDefault();
}
