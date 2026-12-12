using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Identity.Sessions;
using Mosaic.Contracts;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Identity;
using Mosaic.Persistence;

namespace Mosaic.Api.Tests.Servers.Keys;

[Collection<PostgresCollectionDefinition>]
[Trait("Requires", "Docker")]
public sealed class SshKeyEndpointsTests(PostgresFixture postgres, ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // the name must arrive from the body, and the desktop reads the new key from a 201
    [Fact]
    public async Task TheOwner_GeneratesAKey()
    {
        var ownerToken = await SessionOf(Owner());
        var body = JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options);

        var response = await Send(Client(), HttpMethod.Post, ApiPaths.SshKeys, ownerToken, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var key = (await response.Content.ReadFromJsonAsync<ApiResponse<SshKeyResult>>(MosaicJson.Options, Token))!.Data!;

        await using var scope = postgres.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().SshKeys.SingleAsync(Token);

        Assert.Equal("Deploy key", key.Name);
        Assert.Equal(stored.Id, key.Id);
    }

    // the desktop shows a field's error under that field, so the code must arrive on "name"
    [Fact]
    public async Task ATakenName_Is400WithTheFieldError()
    {
        var ownerToken = await SessionOf(Owner());
        var client = Client();
        var first = JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options);
        var second = JsonContent.Create(new GenerateSshKeyRequest { Name = "DEPLOY KEY" }, options: MosaicJson.Options);

        Assert.Equal(HttpStatusCode.Created, (await Send(client, HttpMethod.Post, ApiPaths.SshKeys, ownerToken, first)).StatusCode);

        var response = await Send(client, HttpMethod.Post, ApiPaths.SshKeys, ownerToken, second);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);
        var error = Assert.Single(body!.Error!.FieldErrors!["name"]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ValidationFailed, body.Error.Code);
        Assert.Equal(ErrorCodes.AlreadyTaken, error.Code);
    }

    // generating a key needs core.servers.manage, but every signed-in person may read the list
    [Fact]
    public async Task AMemberWithoutTheRole_ReadsThePage()
    {
        var memberToken = await SessionOf(Member());

        var response = await Send(
            Client(), HttpMethod.Get, $"{ApiPaths.SshKeys}?{Paging.PageParameter}=3&{Paging.PageSizeParameter}=7", memberToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = (await response.Content.ReadFromJsonAsync<ApiResponse<PageResult<SshKeyResult>>>(MosaicJson.Options, Token))!.Data!;

        // neither number is a default, so a value lost on its way from the address shows here
        Assert.Equal(3, page.CurrentPage);
        Assert.Equal(7, page.ItemsPerPage);
    }

    private static User Owner() =>
        User.CreateOwner("bruce.wayne@example.com", "Bruce", "Wayne", "unused here", TimeProvider.System.GetUtcNow());

    // until invitations exist, a member is made as an owner whose flag is then taken away
    private static User Member()
    {
        var member = User.CreateOwner("clark.kent@example.com", "Clark", "Kent", "unused here", TimeProvider.System.GetUtcNow());

        member.SetOwner(false);

        return member;
    }

    // the person and the session are written straight to the database, so no sign-in is needed
    private async Task<string> SessionOf(User user)
    {
        await postgres.ResetAsync(Token);

        var (token, hash) = SessionTokenFormat.Create();

        await using var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();

        context.Users.Add(user);
        context.SessionTokens.Add(SessionToken.Issue(user, hash, TimeProvider.System.GetUtcNow()));

        await context.SaveChangesAsync(Token);

        return token;
    }

    private static async Task<HttpResponseMessage> Send(
        HttpClient client, HttpMethod method, string path, string token, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await client.SendAsync(request, Token);
    }

    private HttpClient Client() =>
        factory.WithWebHostBuilder(builder => builder
                .UseSetting(PersistenceServices.ConnectionSetting, postgres.ConnectionString)
                .UseSetting("Setup:TokenPath", postgres.SetupTokenPath))
            .CreateClient();
}
