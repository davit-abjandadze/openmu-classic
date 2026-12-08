// <copyright file="20261209120000_AddCaseInsensitiveCharacterNameIndex.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

#nullable disable

namespace MUnique.OpenMU.Persistence.EntityFramework.Migrations
{
    using Microsoft.EntityFrameworkCore.Infrastructure;
    using Microsoft.EntityFrameworkCore.Migrations;

    /// <inheritdoc />
    [DbContext(typeof(EntityDataContext))]
    [Migration("20261209120000_AddCaseInsensitiveCharacterNameIndex")]
    public partial class AddCaseInsensitiveCharacterNameIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Names which only differ in their letter case are the same name for the game: the online
            // players, whispers and commands look a character up ignoring the letter case. IX_Character_Name
            // compares them case-sensitively, so "Hero" and "HERO" could both be created.
            // The index is on an expression, which the model of Entity Framework can't describe, so it is
            // created here only and isn't part of the model snapshot.
            // A database which already holds such names keeps working without the index, instead of not
            // starting at all: the server checks a new name before it creates the character anyway, and
            // which of the characters gives up its name is a decision for the server owner. The names are
            // reported as a warning; the index can be created by hand after renaming the characters.
            migrationBuilder.Sql(
                @"do $$
declare
    duplicates text;
begin
    select string_agg(names, '; ')
    into duplicates
    from (
        select string_agg(""Name"", ', ' order by ""Name"") as names
        from data.""Character""
        group by lower(""Name"")
        having count(*) > 1
    ) as duplicate_names;

    if duplicates is null then
        create unique index if not exists ""IX_Character_Name_Lower"" on data.""Character"" (lower(""Name""));
    else
        raise warning 'IX_Character_Name_Lower was not created, because these character names only differ in their letter case: %', duplicates;
    end if;
end $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"drop index if exists data.""IX_Character_Name_Lower"";");
        }
    }
}
