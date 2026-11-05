using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.Notifications;

/// <summary>
/// Sends transactional SMS messages via the Twilio REST API using configured SmsOptions (.env).
/// </summary>
public sealed class TwilioSmsSender : ISmsSender
{
    private readonly HttpClient _httpClient;
    private readonly SmsOptions _options;
    private readonly ILogger<TwilioSmsSender> _logger;

    public TwilioSmsSender(HttpClient httpClient, IOptions<SmsOptions> options, ILogger<TwilioSmsSender> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string toPhone, string message)
    {
        if (string.IsNullOrWhiteSpace(toPhone))
            return;

        var url = $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(_options.AccountSid)}/Messages.json";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);

        var basicCredentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_options.AccountSid}:{_options.AuthToken}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicCredentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["To"] = toPhone.Trim(),
            ["From"] = _options.FromNumber.Trim(),
            ["Body"] = message
        });

        using var response = await _httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            _logger.LogError("Twilio SMS delivery failed ({StatusCode}): {ErrorBody}", (int)response.StatusCode, body);
            throw new InvalidOperationException($"SMS provider returned HTTP {(int)response.StatusCode}.");
        }

        _logger.LogInformation("SMS delivered via Twilio to phone ending in {PhoneSuffix}",
            toPhone.Length >= 4 ? toPhone[^4..] : "****");
    }
}

