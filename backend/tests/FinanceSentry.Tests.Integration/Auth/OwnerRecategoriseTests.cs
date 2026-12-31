namespace FinanceSentry.Tests.Integration.Auth;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinanceSentry.Core.Auditing;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Modules.Auth.Infrastructure.Persistence;
using FinanceSentry.Tests.Integration.BankSync;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>
/// The Transactions detail's Change category: a person's session files their own transaction under another category of
/// the same change group, the response names the previous one for Undo, and the change is on the audit trail as the
/// person. A move that would change a money figure, another person's transaction and a fleet token are refused.
/// </summary>
public class OwnerRecategoriseTests : IClassFixture<FleetAgentApiFactory>
{
    private readonly FleetAgentApiFactory _factory;

    public OwnerRecategoriseTests(FleetAgentApiFactory factory)
    {
        _factory = factory;
        _factory.Seed();
    }

    private string Path(Guid id) => $"/api/v1/accounts/transactions/{id}/category";

    [Fact]
    public async Task OwnersSession_ChangesTheCategory_AndPuttingThePreviousBackUndoesIt()
    {
        var change = await PutAsOwner(Path(_factory.RecategorisedTransactionId), CategoryKeys.FoodAndDrink);

        change.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await change.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("previousCategory").GetString().Should().Be(CategoryKeys.Entertainment);
        body.GetProperty("category").GetString().Should().Be(CategoryKeys.FoodAndDrink);
        body.GetProperty("changed").GetBoolean().Should().BeTrue();
        _factory.CategoryOf(_factory.RecategorisedTransactionId).Should().Be(CategoryKeys.FoodAndDrink);

        var undo = await PutAsOwner(Path(_factory.RecategorisedTransactionId), CategoryKeys.Entertainment);

        undo.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.CategoryOf(_factory.RecategorisedTransactionId).Should().Be(CategoryKeys.Entertainment);
    }

    [Fact]
    public async Task OwnersSession_RecordsTheChangeOnTheAuditTrailAsTheOwnersSession()
    {
        (await PutAsOwner(Path(_factory.AuditedTransactionId), CategoryKeys.Entertainment))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var events = await scope.ServiceProvider.GetRequiredService<AuthDbContext>().AuditEvents
            .IgnoreQueryFilters([OwnerQueryFilter.Name])
            .Where(e => e.ResourceId == _factory.AuditedTransactionId)
            .ToListAsync();
        events.Should().ContainSingle();
        events[0].ActorKind.Should().Be(AuditActorKind.OwnerSession);
        events[0].SubjectUserId.Should().Be(_factory.OwnerId);
        events[0].FieldNames.Should().Equal("MerchantCategory");
    }

    [Theory]
    [InlineData(CategoryKeys.Income)]
    [InlineData(CategoryKeys.FamilySupport)]
    [InlineData(CategoryKeys.Travel)]
    public async Task OwnersSession_AMoveThatWouldChangeAMoneyFigure_Returns409_AndChangesNothing(string category)
    {
        var response = await PutAsOwner(Path(_factory.FoodTransactionId), category);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString()
            .Should().Be("CATEGORY_AFFECTS_MONEY_FLOW");
        _factory.CategoryOf(_factory.FoodTransactionId).Should().Be(CategoryKeys.FoodAndDrink);
    }

    [Fact]
    public async Task AnotherPersonsSession_CannotChangeTheOwnersTransaction()
    {
        var session = await _factory.SignInMemberAsync();
        using var client = _factory.CookieClient(("fs_access_token", session));

        var response = await client.PutAsJsonAsync(Path(_factory.FoodTransactionId), new { category = CategoryKeys.Entertainment });

        // The error code tells the owner filter's 404 apart from a route that does not exist.
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString()
            .Should().Be("TRANSACTION_NOT_FOUND");
        _factory.CategoryOf(_factory.FoodTransactionId).Should().Be(CategoryKeys.FoodAndDrink);
    }

    [Fact]
    public async Task FleetToken_CannotReachTheOwnersChangeCategory()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.Token($"{FleetScopes.Read} {FleetScopes.Recategorise}"));

        var response = await client.PutAsJsonAsync(Path(_factory.FoodTransactionId), new { category = CategoryKeys.Entertainment });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _factory.CategoryOf(_factory.FoodTransactionId).Should().Be(CategoryKeys.FoodAndDrink);
        // The owner's session reaches the same path, so the 401 above is the fleet token refused, not a missing route.
        var owners = await PutAsOwner(Path(_factory.FoodTransactionId), CategoryKeys.FoodAndDrink);
        owners.StatusCode.Should().Be(HttpStatusCode.OK);
        (await owners.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("changed").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task CategoryList_NamesEachCategorysChangeGroup()
    {
        using var client = OwnerClient();

        var response = await client.GetAsync("/api/v1/categories");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var groups = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .ToDictionary(c => c.GetProperty("key").GetString()!, c => c.GetProperty("changeGroup").GetString());
        groups[CategoryKeys.FoodAndDrink].Should().Be("daily");
        groups[CategoryKeys.Entertainment].Should().Be("daily");
        groups[CategoryKeys.Travel].Should().Be("other");
        groups[CategoryKeys.GeneralServices].Should().Be("other");
        groups[CategoryKeys.Income].Should().Be("fixed");
        groups[CategoryKeys.RentAndUtilities].Should().Be("fixed");
    }

    private HttpClient OwnerClient()
        => _factory.CookieClient(("fs_access_token", BankSyncApiFactory.GenerateTestJwt(_factory.OwnerId)));

    private async Task<HttpResponseMessage> PutAsOwner(string path, string category)
    {
        using var client = OwnerClient();
        return await client.PutAsJsonAsync(path, new { category });
    }
}
