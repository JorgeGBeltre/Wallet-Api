namespace WalletApp.API.Extensions;

public static class HttpRequestExtensions
{
    /// <summary>
    /// Reads the raw request body as a string without consuming it for downstream
    /// model binding. Used for HMAC webhook signature verification.
    /// </summary>
    public static async Task<string> ReadRawBodyAsync(this HttpRequest request)
    {
        request.EnableBuffering();
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Position = 0;
        return body;
    }
}
