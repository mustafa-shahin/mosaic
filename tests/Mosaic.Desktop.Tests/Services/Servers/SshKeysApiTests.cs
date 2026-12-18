using System.Net;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.Services.Identity;
using Mosaic.Desktop.Services.Servers;

namespace Mosaic.Desktop.Tests.Services.Servers;

// the address as a literal on purpose: an installed desktop sends exactly this, so renaming a constant must fail here
public sealed class SshKeysApiTests
{
    private static SshKeysApi ApiWith(HttpMessageHandler handler) =>
        new(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5175/") }, new CurrentSession()));

    [Fact]
    public async Task Keys_GetsTheV1AddressWithThePage()
    {
        var recorder = new RecordingHandler(HttpStatusCode.OK,
            """{"data":{"items":[],"totalItems":0,"itemsPerPage":20,"currentPage":2,"isEmptyWithoutFilters":true},"success":true}""");

        await ApiWith(recorder).GetKeysAsync(2, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, recorder.Method);
        Assert.Equal("/v1/ssh-keys", recorder.Path);
        Assert.Equal("?page=2", recorder.Query);
    }

    [Fact]
    public async Task Keys_ReadsTheAnswerTheApiWrites()
    {
        const string answer = """
            {"data":{"items":[
            {"id":"01a1dbd1-60a4-727b-bacd-c080468be164","name":"Backup key","type":"ssh-ed25519","fingerprint":"SHA256:7yBzJwq1G0Bq1ezbXyiMOCyNqGh7bVbWMIQ5ApKAqmE","publicKey":"ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIGmF6c6hS0b5cK0n3R7p2bq9pYlQe2l6YH0tJXw8Wx1k","createdAt":"2026-12-11T11:19:52.123456+00:00"}
            ],"totalItems":21,"itemsPerPage":20,"currentPage":2,"isEmptyWithoutFilters":false},"success":true}
            """;

        var response = await ApiWith(new CannedResponseHandler(HttpStatusCode.OK, answer))
            .GetKeysAsync(2, TestContext.Current.CancellationToken);

        var page = response.Data!;
        var key = Assert.Single(page.Items);

        Assert.Equal(21, page.TotalItems);
        Assert.Equal(2, page.TotalPages);
        Assert.False(page.IsEmptyWithoutFilters);
        Assert.Equal("Backup key", key.Name);
        Assert.Equal("ssh-ed25519", key.Type);
        Assert.Equal("SHA256:7yBzJwq1G0Bq1ezbXyiMOCyNqGh7bVbWMIQ5ApKAqmE", key.Fingerprint);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 11, 19, 52, 123, 456, TimeSpan.Zero), key.CreatedAt);
    }
}
