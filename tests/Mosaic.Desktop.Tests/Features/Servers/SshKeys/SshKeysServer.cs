using System.Globalization;
using System.Net;
using System.Text;
using System.Web;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Tests.Features.Servers.SshKeys;

// the keys address of a server the test controls: it keeps every request, and while Holding is on an answer waits for Release
internal sealed class SshKeysServer : HttpMessageHandler
{
    // every key gets the same texts; the rows show the fingerprint and never the public key
    public const string Fingerprint ="SHA256:7yBzJwq1G0Bq1ezbXyiMOCyNqGh7bVbWMIQ5ApKAqmE";
    private const string PublicKey = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIGmF6c6hS0b5cK0n3R7p2bq9pYlQe2l6YH0tJXw8Wx1k";

    private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // the text after the path of each request, such as "?page=2"
    public List<string> Queries { get; } = [];

    // the requests that were cancelled while they waited
    public int Cancelled { get; private set; }

    public bool Holding { get; set; }

    // every request fails the way it does when nothing answers at the address
    public bool Down { get; set; }

    // what the server answers for each page number; 25 keys unless a test says otherwise
    public Func<int, (HttpStatusCode Status, string Body)> Answer { get; set; } = page => (HttpStatusCode.OK, PageOf(page, 25));

    // one page of keys made one day apart, newest first, 20 keys to a page; the list counts as empty when it holds no key
    public static string PageOf(int page, int totalItems)
    {
        var first = (page - 1) * Paging.DefaultPageSize;
        var count = Math.Clamp(totalItems - first, 0, Paging.DefaultPageSize);
        var items = new List<string>();

        for (var index = first; index < first + count; index++)
        {
            var id = new Guid(index, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
            var created = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero).AddDays(-index);

            items.Add(string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"id":"{{id}}","name":"Key {{index + 1}}","type":"ssh-ed25519","fingerprint":"{{Fingerprint}}","publicKey":"{{PublicKey}}","createdAt":"{{created:O}}"}"""));
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"data":{"items":[{{string.Join(',', items)}}],"totalItems":{{totalItems}},"itemsPerPage":{{Paging.DefaultPageSize}},"currentPage":{{page}},"isEmptyWithoutFilters":{{(totalItems == 0 ? "true" : "false")}}},"success":true}""");
    }

    public void Release()
    {
        var gate = _gate;

        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var query = request.RequestUri.Query;

        // a path the test gave no answer for is a mistake in the test, so it must not read as a server refusal
        if (path != ApiPaths.SshKeys)
        {
            throw new InvalidOperationException($"The test has no answer for {path}.");
        }

        Queries.Add(query);

        if (Holding)
        {
            try
            {
                await _gate.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled++;
                throw;
            }
        }

        if (Down)
        {
            throw new HttpRequestException("no route to host");
        }

        var (status, body) = Answer(PageNumberOf(query));

        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private static int PageNumberOf(string query) =>
        int.Parse(HttpUtility.ParseQueryString(query)[Paging.PageParameter]!, CultureInfo.InvariantCulture);
}
