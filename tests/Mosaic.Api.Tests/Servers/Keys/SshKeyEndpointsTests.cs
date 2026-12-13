using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mosaic.Api.Authorization;
using Mosaic.Api.Identity.Sessions;
using Mosaic.Contracts;
using Mosaic.Contracts.Auditing;
using Mosaic.Contracts.Servers;
using Mosaic.Domain.Auditing;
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

    [Fact]
    public async Task AnEmptyName_IsRefusedWithItsRow()
    {
        var owner = Owner();
        var ownerToken = await SessionOf(owner);
        var body = JsonContent.Create(new GenerateSshKeyRequest { Name = "   " }, options: MosaicJson.Options);

        var response = await Send(Client(), HttpMethod.Post, ApiPaths.SshKeys, ownerToken, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await AssertTheOnlyFailedRow(response, owner, rowsInTheTable: 1);
    }

    // the first key's own row is in the table too, so it holds two
    [Fact]
    public async Task ATakenName_IsRefusedWithItsRow()
    {
        var owner = Owner();
        var ownerToken = await SessionOf(owner);
        var client = Client();
        var first = JsonContent.Create(new GenerateSshKeyRequest { Name = "Backup key" }, options: MosaicJson.Options);
        var second = JsonContent.Create(new GenerateSshKeyRequest { Name = "backup KEY" }, options: MosaicJson.Options);

        Assert.Equal(HttpStatusCode.Created, (await Send(client, HttpMethod.Post, ApiPaths.SshKeys, ownerToken, first)).StatusCode);

        var response = await Send(client, HttpMethod.Post, ApiPaths.SshKeys, ownerToken, second);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await AssertTheOnlyFailedRow(response, owner, rowsInTheTable: 2);
    }

    // every request passes the check for a taken name before the first one saves, so only the unique index can
    // refuse the others; each of them must still get the answer of a taken name, never an unexpected error
    [Fact]
    public async Task TheSameNameAtTheSameMoment_MakesOneKeyAndRefusesTheRest()
    {
        const int Requests = 10;

        var ownerToken = await SessionOf(Owner());
        var client = Client();

        var responses = await Task.WhenAll(Enumerable.Range(0, Requests).Select(_ => Send(
            client,
            HttpMethod.Post,
            ApiPaths.SshKeys,
            ownerToken,
            JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options))));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(Requests - 1, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));

        var rows = await postgres.AuditRowsAsync(Token);

        Assert.Single(rows, row => row.Outcome == AuditOutcome.Succeeded);
        Assert.Equal(Requests - 1, rows.Count(row => row.Outcome == AuditOutcome.Failed));

        await using var scope = postgres.CreateScope();

        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().SshKeys.CountAsync(Token));
    }

    // the owner passes without a role, so only a member whose permission comes from a role shows that the roles are loaded
    [Fact]
    public async Task AMemberWhoseRoleGrantsIt_GeneratesAKey()
    {
        var member = Member();

        member.AddRole(Role.Create("Server managers", null, [CorePermissions.ManageServers], TimeProvider.System.GetUtcNow()));

        var memberToken = await SessionOf(member);
        var body = JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options);

        var response = await Send(Client(), HttpMethod.Post, ApiPaths.SshKeys, memberToken, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    // the permission is checked before the use case runs, so nothing is made for a caller without it
    [Fact]
    public async Task AMemberWithoutTheRole_IsRefusedAndNoKeyIsMade()
    {
        var memberToken = await SessionOf(Member());
        var body = JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options);

        var response = await Send(Client(), HttpMethod.Post, ApiPaths.SshKeys, memberToken, body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var answer = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);

        Assert.Equal(ErrorCodes.NotPermitted, answer!.Error!.Code);
        Assert.NotNull(answer.TraceId);

        await using var scope = postgres.CreateScope();

        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ManagementDbContext>().SshKeys.CountAsync(Token));
    }

    // no use case runs for this caller, so the handler that refuses him is what writes the attempt to the audit trail
    [Fact]
    public async Task AMemberWithoutTheRole_IsRefusedWithItsRow()
    {
        var member = Member();
        var memberToken = await SessionOf(member);
        var body = JsonContent.Create(new GenerateSshKeyRequest { Name = "Deploy key" }, options: MosaicJson.Options);

        var response = await Send(Client(), HttpMethod.Post, ApiPaths.SshKeys, memberToken, body);
        var answer = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);

        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(AuditActions.AccessDenied, row.Action);
        Assert.Equal(AuditOutcome.Failed, row.Outcome);
        Assert.Equal(ErrorCodes.NotPermitted, row.ErrorCode);
        Assert.Equal(member.Id, row.ActorId);
        Assert.Equal(member.FullName, row.ActorName);
        Assert.Equal(member.Email, row.ActorEmail);
        Assert.Null(row.TargetType);
        Assert.Equal(answer!.TraceId, row.CorrelationId);

        // one permission guards several actions, so the request is what tells which one was tried
        Assert.Equal(
            [
                new AuditDetail(AuditDetailNames.Permission, CorePermissions.ManageServersKey),
                new AuditDetail(AuditDetailNames.Request, $"{HttpMethod.Post.Method} {ApiPaths.SshKeys}"),
            ],
            row.Details);
    }

    // the owner gets 400 for the same body, so the member's 403 comes before the body is read
    [Fact]
    public async Task AMemberWithoutTheRole_IsRefusedBeforeTheBodyIsRead()
    {
        var client = Client();
        var memberToken = await SessionOf(Member());

        var refused = await Send(client, HttpMethod.Post, ApiPaths.SshKeys, memberToken, Unreadable());

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var ownerToken = await SessionOf(Owner());

        var unreadable = await Send(client, HttpMethod.Post, ApiPaths.SshKeys, ownerToken, Unreadable());

        Assert.Equal(HttpStatusCode.BadRequest, unreadable.StatusCode);
    }

    // a refused read is an attempt too, so it leaves the same kind of row as a refused change
    [Fact]
    public async Task AMemberWithoutTheRole_CannotReadTheList()
    {
        var memberToken = await SessionOf(Member());

        var response = await Send(Client(), HttpMethod.Get, ApiPaths.SshKeys, memberToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var row = Assert.Single(await postgres.AuditRowsAsync(Token));

        Assert.Equal(AuditActions.AccessDenied, row.Action);
        Assert.Equal(
            [
                new AuditDetail(AuditDetailNames.Permission, CorePermissions.ViewServersKey),
                new AuditDetail(AuditDetailNames.Request, $"{HttpMethod.Get.Method} {ApiPaths.SshKeys}"),
            ],
            row.Details);
    }

    // reading needs core.servers.view, which core.servers.manage does not include, so the role names it itself
    [Fact]
    public async Task AMemberWhoseRoleGrantsViewing_ReadsThePage()
    {
        var member = Member();

        member.AddRole(Role.Create("Server viewers", null, [CorePermissions.ViewServers], TimeProvider.System.GetUtcNow()));

        var memberToken = await SessionOf(member);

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

    private static StringContent Unreadable() => new("{", Encoding.UTF8, MediaTypeNames.Application.Json);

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

    // both refusals are broken rules, so the code is the same; the row names the caller and carries the trace id of the answer
    private async Task AssertTheOnlyFailedRow(HttpResponseMessage response, User caller, int rowsInTheTable)
    {
        var answer = await response.Content.ReadFromJsonAsync<ApiResponse>(MosaicJson.Options, Token);
        var rows = await postgres.AuditRowsAsync(Token);
        var refused = Assert.Single(rows, row => row.Outcome == AuditOutcome.Failed);

        Assert.Equal(rowsInTheTable, rows.Count);
        Assert.Equal(AuditActions.GenerateSshKey, refused.Action);
        Assert.Equal(ErrorCodes.ValidationFailed, refused.ErrorCode);
        Assert.Equal(caller.Id, refused.ActorId);
        Assert.Equal(caller.FullName, refused.ActorName);
        Assert.Equal(caller.Email, refused.ActorEmail);
        Assert.Null(refused.TargetType);
        Assert.Equal(answer!.TraceId, refused.CorrelationId);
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
