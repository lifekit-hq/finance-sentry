namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FluentAssertions;
using Xunit;

/// <summary>
/// The change groups the category list publishes are the moves the recategorise command accepts: a client that offers
/// only same-group moves never offers one the command refuses, and never one it would accept being left out.
/// </summary>
public class CategoryChangeGroupTests
{
    private static readonly string?[] Categories =
    [
        null,
        CategoryKeys.Uncategorized,
        CategoryKeys.Income, CategoryKeys.TransferIn, CategoryKeys.TransferOut, CategoryKeys.LoanPayments,
        CategoryKeys.RentAndUtilities, CategoryKeys.FamilySupport,
        CategoryKeys.FoodAndDrink, CategoryKeys.Transportation, CategoryKeys.GeneralMerchandise,
        CategoryKeys.Entertainment, CategoryKeys.PersonalCare,
        CategoryKeys.BankFees, CategoryKeys.HomeImprovement, CategoryKeys.Medical, CategoryKeys.GeneralServices,
        CategoryKeys.GovernmentAndNonProfit, CategoryKeys.Travel,
    ];

    [Theory]
    [InlineData(CategoryKeys.Income, "fixed")]
    [InlineData(CategoryKeys.TransferIn, "fixed")]
    [InlineData(CategoryKeys.TransferOut, "fixed")]
    [InlineData(CategoryKeys.LoanPayments, "fixed")]
    [InlineData(CategoryKeys.RentAndUtilities, "fixed")]
    [InlineData(CategoryKeys.FamilySupport, "fixed")]
    [InlineData(CategoryKeys.FoodAndDrink, "daily")]
    [InlineData(CategoryKeys.PersonalCare, "daily")]
    [InlineData(CategoryKeys.Travel, "other")]
    [InlineData(CategoryKeys.Uncategorized, "other")]
    [InlineData(null, "other")]
    public void ChangeGroupOf_NamesTheGroupACategoryMovesWithin(string? category, string group)
        => RecategorizeTransactionCommandHandler.ChangeGroupOf(category).Should().Be(group);

    [Theory]
    [InlineData(CategoryKeys.FoodAndDrink, CategoryKeys.Entertainment, false)]
    [InlineData(CategoryKeys.GeneralServices, CategoryKeys.Travel, false)]
    [InlineData(null, CategoryKeys.Travel, false)]
    [InlineData(CategoryKeys.FoodAndDrink, CategoryKeys.Travel, true)]
    [InlineData(null, CategoryKeys.FoodAndDrink, true)]
    [InlineData(CategoryKeys.TransferOut, CategoryKeys.FoodAndDrink, true)]
    [InlineData(CategoryKeys.GeneralServices, CategoryKeys.FamilySupport, true)]
    [InlineData(CategoryKeys.Income, CategoryKeys.Income, true)]
    public void AffectsMoneyFigures_RefusesEveryMoveOutOfItsGroup_AndEveryMoveOfAFixedCategory(
        string? previous, string category, bool affects)
        => RecategorizeTransactionCommandHandler.AffectsMoneyFigures(previous, category).Should().Be(affects);

    [Fact]
    public void ASameGroupMove_IsAcceptedForEveryPairOutsideTheFixedGroup()
    {
        foreach (var previous in Categories)
        {
            foreach (var category in Categories.OfType<string>())
            {
                var previousGroup = RecategorizeTransactionCommandHandler.ChangeGroupOf(previous);
                var group = RecategorizeTransactionCommandHandler.ChangeGroupOf(category);
                var offered = group != CategoryChangeGroups.Fixed && group == previousGroup;

                RecategorizeTransactionCommandHandler.AffectsMoneyFigures(previous, category)
                    .Should().Be(!offered, $"{previous ?? "none"} -> {category}");
            }
        }
    }
}
