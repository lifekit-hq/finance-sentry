namespace FinanceSentry.Tests.Integration.Auth;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

/// <summary>
/// GET and PATCH /me/preferences carry the account tier of the app-shell standard: a present top-level field
/// replaces the stored one wholesale, an omitted one is untouched, and the response is always the full object.
/// </summary>
public class MePreferencesTests(AuthApiFactory factory) : IClassFixture<AuthApiFactory>
{
    private const string Password = "TestPass123!";
    private const string Url = "/api/v1/me/preferences";

    [Fact]
    public async Task Get_ForANewPerson_DefaultsToSystemWithNoSeed()
    {
        using var client = await ClientAsync();

        var json = await client.GetStringAsync(Url);

        using var doc = JsonDocument.Parse(json);
        var appearance = doc.RootElement.GetProperty("appearance");
        appearance.GetProperty("theme").GetString().Should().Be("system");
        appearance.TryGetProperty("seed", out _).Should().BeFalse();
        doc.RootElement.GetProperty("verdictDisplay").GetString().Should().Be("simple");
    }

    [Fact]
    public async Task Patch_WithAVerdictDisplay_StoresItAndLeavesTheAppearanceUntouched()
    {
        using var client = await ClientAsync();
        await PatchAsync(client, """{"appearance":{"theme":"dark","seed":"#4f46e5"}}""");

        var response = await PatchAsync(client, """{"verdictDisplay":"detailed"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await response.Content.ReadFromJsonAsync<PreferencesShape>();
        saved!.VerdictDisplay.Should().Be("detailed");
        saved.Appearance.Should().Be(new AppearanceShape("dark", "#4f46e5"));
        (await client.GetFromJsonAsync<PreferencesShape>(Url))!.VerdictDisplay.Should().Be("detailed");
    }

    [Fact]
    public async Task Patch_WithoutAVerdictDisplay_LeavesItUntouched()
    {
        using var client = await ClientAsync();
        await PatchAsync(client, """{"verdictDisplay":"detailed"}""");

        var response = await PatchAsync(client, """{"appearance":{"theme":"light"}}""");

        (await response.Content.ReadFromJsonAsync<PreferencesShape>())!.VerdictDisplay.Should().Be("detailed");
    }

    [Fact]
    public async Task Patch_WritesTheWholeAppearance_AndReturnsTheFullObject()
    {
        using var client = await ClientAsync();

        var response = await PatchAsync(client, """{"appearance":{"theme":"dark","seed":"#4F46E5"}}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await response.Content.ReadFromJsonAsync<PreferencesShape>();
        saved!.Appearance.Should().Be(new AppearanceShape("dark", "#4f46e5"));
        (await client.GetFromJsonAsync<PreferencesShape>(Url))!.Appearance.Should().Be(saved.Appearance);
    }

    [Fact]
    public async Task Patch_WithAnOmittedSeed_ClearsTheStoredSeed()
    {
        using var client = await ClientAsync();
        await PatchAsync(client, """{"appearance":{"theme":"light","seed":"#4f46e5"}}""");

        var response = await PatchAsync(client, """{"appearance":{"theme":"light"}}""");

        (await response.Content.ReadFromJsonAsync<PreferencesShape>())!.Appearance
            .Should().Be(new AppearanceShape("light", null));
    }

    // @lifekit-hq 7.0 removed the theme intensity and the backend dropped it with M022. An app built before 7.0
    // still sends one, out of the old 0-1 range included: the rest of its appearance is saved, the intensity is
    // not read, and no response carries it.
    [Fact]
    public async Task Patch_WithAnIntensity_SavesTheRestAndNeverReturnsIt()
    {
        using var client = await ClientAsync();

        var response = await PatchAsync(client, """{"appearance":{"theme":"dark","seed":"#4f46e5","intensity":1.5}}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var saved = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var read = JsonDocument.Parse(await client.GetStringAsync(Url));
        foreach (var appearance in new[] { saved.RootElement.GetProperty("appearance"), read.RootElement.GetProperty("appearance") })
        {
            appearance.GetProperty("theme").GetString().Should().Be("dark");
            appearance.GetProperty("seed").GetString().Should().Be("#4f46e5");
            appearance.TryGetProperty("intensity", out _).Should().BeFalse();
        }
    }

    [Fact]
    public async Task Patch_WithoutAppearance_LeavesItUntouched()
    {
        using var client = await ClientAsync();
        await PatchAsync(client, """{"appearance":{"theme":"dark","seed":"#4f46e5"}}""");

        var response = await PatchAsync(client, "{}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PreferencesShape>())!.Appearance
            .Should().Be(new AppearanceShape("dark", "#4f46e5"));
    }

    [Theory]
    [InlineData("""{"appearance":{"theme":"sepia"}}""")]
    [InlineData("""{"appearance":{"theme":"dark","seed":"blue"}}""")]
    [InlineData("""{"verdictDisplay":"verbose"}""")]
    public async Task Patch_WithAnInvalidValue_Returns400AndSavesNothing(string body)
    {
        using var client = await ClientAsync();

        var response = await PatchAsync(client, body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("VALIDATION_ERROR");
        (await client.GetFromJsonAsync<PreferencesShape>(Url))!.Appearance.Theme.Should().Be("system");
    }

    [Fact]
    public async Task Preferences_AreThePersonsOwn()
    {
        using var first = await ClientAsync();
        using var second = await ClientAsync();
        await PatchAsync(first, """{"appearance":{"theme":"dark","seed":"#4f46e5"},"verdictDisplay":"detailed"}""");

        var other = (await second.GetFromJsonAsync<PreferencesShape>(Url))!;
        other.Appearance.Should().Be(new AppearanceShape("system", null));
        other.VerdictDisplay.Should().Be("simple");
    }

    [Fact]
    public async Task Get_WithoutASession_Returns401()
    {
        using var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpClient> ClientAsync()
    {
        var email = $"prefs-{Guid.NewGuid():N}@test.com";
        await factory.EnsureUserExistsAsync(email, Password);
        return factory.CookieClient(("fs_access_token", await factory.SignInAsync(email, Password)));
    }

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, string json) =>
        client.PatchAsync(Url, new StringContent(json, Encoding.UTF8, "application/json"));

    private sealed record AppearanceShape(string Theme, string? Seed);

    private sealed record PreferencesShape(AppearanceShape Appearance, string VerdictDisplay);
}
