namespace FulfillmentWireInterop;

internal sealed class SingleHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}
