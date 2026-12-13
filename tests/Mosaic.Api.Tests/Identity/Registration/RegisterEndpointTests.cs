using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Contracts.Identity;
using Mosaic.Domain.Auditing;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Identity.Registration;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class RegisterEndpointTests(PostgresFixture postgres, ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Path = ApiPaths.Auth + AuthRoutes.Register;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // byte for byte what an installed desktop reads, so adding a field fails here
    [Fact]
    public async Task TheFirstRegistration_Is201WithAnEmptyEnvelope()
    {
        await postgres.ResetAsync(Token);

        var response = await Client().PostAsJsonAsync(Path, Request(UniqueEmail()), MosaicJson.Options, Token);
        var json = await response.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("""{"success":true}""", json);
    }

    [Fact]
    public async Task OnceClaimed_ALaterRegistrationIs403WithItsCode()
    {
        await postgres.ResetAsync(Token);

        var client = Client();

        await client.PostAsJsonAsync(Path, Request(UniqueEmail()), MosaicJson.Options, Token);

        var response = await client.PostAsJsonAsync(Path, Request(UniqueEmail()), MosaicJson.Options, Token);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ErrorCodes.RegistrationClosed, body!.Error!.Code);
    }

    // only an unclaimed instance reads the request, a claimed one refuses before the rules run
    [Fact]
    public async Task ARequestThatFailsTheRules_Is400WithEachFieldsCode()
    {
        await postgres.ResetAsync(Token);

        var request = new { FirstName = "Ada", LastName = "Lovelace", Password = "short", PostgresFixture.SetupToken };
        var response = await Client().PostAsJsonAsync(Path, request, MosaicJson.Options, Token);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);
        var fields = body!.Error!.FieldErrors!;
        var password = Assert.Single(fields["password"]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ValidationFailed, body.Error.Code);
        Assert.Equal(2, fields.Count);
        Assert.Equal(ErrorCodes.Required, Assert.Single(fields["email"]).Code);
        Assert.Equal(ErrorCodes.TooShort, password.Code);
        Assert.Equal("15", password.Params![ErrorParams.Limit]);
    }

    // the desktop shows this refusal under its token field, so the code must reach it in the envelope
    [Fact]
    public async Task WithoutAToken_AnUnclaimedInstanceIs403WithItsCode()
    {
        await postgres.ResetAsync(Token);

        var request = Request(UniqueEmail()) with { SetupToken = null };
        var response = await Client().PostAsJsonAsync(Path, request, MosaicJson.Options, Token);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ErrorCodes.SetupTokenRequired, body!.Error!.Code);
    }

    [Fact]
    public async Task WithoutAToken_TheRefusalSavesOneFailedRow()
    {
        await postgres.ResetAsync(Token);

        var request = Request(UniqueEmail()) with { SetupToken = null };
        var response = await Client().PostAsJsonAsync(Path, request, MosaicJson.Options, Token);

        await AssertTheOnlyFailedRow(response, ErrorCodes.SetupTokenRequired, rowsInTheTable: 1);
    }

    [Fact]
    public async Task AWrongToken_SavesOneFailedRow()
    {
        await postgres.ResetAsync(Token);

        var request = Request(UniqueEmail()) with { SetupToken = "guessed" };
        var response = await Client().PostAsJsonAsync(Path, request, MosaicJson.Options, Token);

        await AssertTheOnlyFailedRow(response, ErrorCodes.SetupTokenInvalid, rowsInTheTable: 1);
    }

    [Fact]
    public async Task ARequestThatFailsTheRules_SavesOneFailedRow()
    {
        await postgres.ResetAsync(Token);

        var request = Request("not an address") with { Password = "short" };
        var response = await Client().PostAsJsonAsync(Path, request, MosaicJson.Options, Token);

        await AssertTheOnlyFailedRow(response, ErrorCodes.ValidationFailed, rowsInTheTable: 1);
    }

    // the owner's own registration is the first row, so the table holds two
    [Fact]
    public async Task OnceClaimed_ALaterRegistrationSavesOneFailedRow()
    {
        await postgres.ResetAsync(Token);

        var client = Client();

        await client.PostAsJsonAsync(Path, Request(UniqueEmail()), MosaicJson.Options, Token);

        var response = await client.PostAsJsonAsync(Path, Request(UniqueEmail()), MosaicJson.Options, Token);

        await AssertTheOnlyFailedRow(response, ErrorCodes.RegistrationClosed, rowsInTheTable: 2);
    }

    // nobody is signed in at a registration, so the row names no actor, and it carries the trace id of the answer
    private async Task AssertTheOnlyFailedRow(HttpResponseMessage response, string errorCode, int rowsInTheTable)
    {
        var body = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);
        var rows = await postgres.AuditRowsAsync(Token);
        var refused = Assert.Single(rows, row => row.Outcome == AuditOutcome.Failed);

        Assert.Equal(rowsInTheTable, rows.Count);
        Assert.Equal(AuditActions.Register, refused.Action);
        Assert.Equal(errorCode, refused.ErrorCode);
        Assert.Null(refused.ActorId);
        Assert.Null(refused.TargetType);
        Assert.Equal(body!.TraceId, refused.CorrelationId);
    }

    private HttpClient Client() =>
        factory.WithWebHostBuilder(builder => builder
                .UseSetting(PersistenceServices.ConnectionSetting, postgres.ConnectionString)
                .UseSetting("Setup:TokenPath", postgres.SetupTokenPath))
            .CreateClient();

    private static RegisterRequest Request(string email) => new()
    {
        Email = email,
        FirstName = "Ada",
        LastName = "Lovelace",
        Password = "correct horse battery staple",
        SetupToken = PostgresFixture.SetupToken,
    };

    private static string UniqueEmail() => $"{Guid.CreateVersion7():N}@mosaic.test";
}
