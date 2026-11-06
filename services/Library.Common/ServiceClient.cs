using System.Net;
using System.Text;
using System.Text.Json;

namespace Library.Common;

public sealed class ServiceClient(
    IHttpClientFactory factory,
    IConfiguration config,
    IHttpContextAccessor context)
{
    public Task<T?> Get<T>(string service, string path, CancellationToken ct) where T : class =>
        Read<T>(service, path, HttpMethod.Get, null, ct);

    public Task<TResponse?> Post<TRequest, TResponse>(string service, string path, TRequest body, CancellationToken ct)
        where TResponse : class =>
        Read<TResponse>(service, path, HttpMethod.Post, JsonSerializer.Serialize(body, ServiceHost.Json), ct);

    public async Task Deliver(OutboxMessage message, CancellationToken ct)
    {
        using var response = await Send(message.Service, message.Path, HttpMethod.Post, message.Body, message.Id.ToString(), ct);
        if (!response.IsSuccessStatusCode)
            throw ApiError.Unavailable($"{message.Service} returned HTTP {(int)response.StatusCode}.");
    }

    private async Task<T?> Read<T>(string service, string path, HttpMethod method, string? body, CancellationToken ct)
        where T : class
    {
        using var response = await Send(service, path, method, body, context.HttpContext?.TraceIdentifier, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (response.StatusCode == HttpStatusCode.Conflict)
            throw ApiError.Conflict($"{service} rejected the operation because the resource state changed.");
        if (!response.IsSuccessStatusCode)
            throw ApiError.Unavailable($"{service} returned HTTP {(int)response.StatusCode}.");
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ServiceHost.Json, ct)
                ?? throw ApiError.Unavailable($"{service} returned an empty response.");
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            throw ApiError.Unavailable($"{service} returned an invalid response.");
        }
    }

    private async Task<HttpResponseMessage> Send(
        string service, string path, HttpMethod method, string? body, string? requestId, CancellationToken ct)
    {
        var configured = config[$"Services:{service}"];
        if (!Uri.TryCreate(configured?.TrimEnd('/') + path, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && uri.Scheme != "http"))
            throw ApiError.Unavailable($"Configure Services__{service}.");

        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("X-Library-Key", config["Auth:InternalKey"]);
        request.Headers.Add("X-Request-Id", requestId ?? Guid.NewGuid().ToString());
        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var client = factory.CreateClient("library");
        try
        {
            return await client.SendAsync(request, ct);
        }
        catch (HttpRequestException)
        {
            throw ApiError.Unavailable($"{service} is unreachable.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiError(504, $"{service} did not respond in time.");
        }
    }
}

public sealed class InventoryClient(ServiceClient client, IConfiguration config, IWebHostEnvironment environment)
{
    public static readonly Guid DemoBook = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid DemoCopy = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid DemoSecondCopy = Guid.Parse("20000000-0000-0000-0000-000000000002");

    public async Task VerifyBook(Guid bookId, CancellationToken ct)
    {
        var book = UseDemo
            ? bookId == DemoBook ? new InventoryBook(bookId) : null
            : await client.Get<InventoryBook>("Inventory", $"/internal/inventory/books/{bookId}", ct);
        if (book?.BookId != bookId)
            throw ApiError.Missing("Book");
    }

    public async Task VerifyCopy(Guid bookId, Guid copyId, CancellationToken ct)
    {
        var copy = UseDemo
            ? copyId == DemoCopy || copyId == DemoSecondCopy ? new InventoryCopy(copyId, DemoBook, true) : null
            : await client.Get<InventoryCopy>("Inventory", $"/internal/inventory/copies/{copyId}", ct);
        if (copy is null || copy.CopyId != copyId || copy.BookId != bookId)
            throw ApiError.Missing("Book copy");
        if (!copy.CanCirculate)
            throw ApiError.Conflict("This copy is outside circulation.");
    }

    public async Task Change(Guid copyId, Guid operationId, string action, CancellationToken ct, Guid? reservationId = null)
    {
        var copy = await client.Post<object, InventoryCopy>("Inventory", $"/api/copies/{copyId}/state",
            new { operationId, action, reservationId }, ct);
        if (copy is null)
            throw ApiError.Missing("Book copy");
    }
    private bool UseDemo => environment.IsDevelopment() && config.GetValue("Demo:Inventory", false);
}

public record InventoryBook(Guid BookId);
public record InventoryCopy(Guid CopyId, Guid BookId, bool CanCirculate);

