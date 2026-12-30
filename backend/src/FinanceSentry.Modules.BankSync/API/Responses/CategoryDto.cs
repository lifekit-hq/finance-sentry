namespace FinanceSentry.Modules.BankSync.API.Responses;

using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Domain;

/// <summary>
/// A canonical spending category surfaced to the frontend for label resolution. A transaction's category can be
/// changed only to another category of the same <paramref name="ChangeGroup"/>, and never in the <c>fixed</c> one
/// (<see cref="CategoryChangeGroups"/>).
/// </summary>
public record CategoryDto(string Key, string Label, int SortOrder, string ChangeGroup)
{
    public static CategoryDto From(Category category) => new(
        category.Key, category.Label, category.SortOrder, RecategorizeTransactionCommandHandler.ChangeGroupOf(category.Key));
}
