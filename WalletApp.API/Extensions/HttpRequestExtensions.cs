namespace WalletApp.API.Extensions;

public static class HttpRequestExtensions
{
    private const int MaxWebhookBodyBytes = 256 * 1024; // 256 KB upper bound for unauthenticated webhook payloads

    /// <summary>
    /// Reads the raw request body as a string without consuming it for downstream
    /// model binding. Used for HMAC webhook signature verification.
    /// </summary>
    public static async Task<string> ReadRawBodyAsync(this HttpRequest request)
    {
        if (request.ContentLength.HasValue && request.ContentLength.Value > MaxWebhookBodyBytes)
        {
            throw new InvalidOperationException($"Request payload exceeds the {MaxWebhookBodyBytes} byte maximum.");
        }

        request.EnableBuffering();
        request.Body.Position = 0;

        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int totalRead = 0;
        int read;
        while ((read = await request.Body.ReadAsync(buffer, 0, buffer.Length, request.HttpContext.RequestAborted)) > 0)
        {
            totalRead += read;
            if (totalRead > MaxWebhookBodyBytes)
            {
                throw new InvalidOperationException($"Request payload exceeds the {MaxWebhookBodyBytes} byte maximum.");
            }
            ms.Write(buffer, 0, read);
        }

        request.Body.Position = 0;
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }
}
