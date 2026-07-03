using System.Net.Http.Json;
using WalletApp.API.Filters;

namespace WalletApp.IntegrationTests;

/// <summary>
/// The API wraps every response in <see cref="ApiResponseEnvelope{T}"/> (via ApiResponseFilter):
/// <c>{ success, message, data, errors }</c>. Tests must read the inner <c>data</c> payload — a
/// direct <c>ReadFromJsonAsync&lt;T&gt;()</c> would bind the envelope, leaving the real fields null.
/// </summary>
internal static class ApiEnvelopeExtensions
{
    public static async Task<T?> ReadEnvelopeDataAsync<T>(this HttpContent content)
    {
        var envelope = await content.ReadFromJsonAsync<ApiResponseEnvelope<T>>();
        return envelope is null ? default : envelope.Data;
    }
}
