using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WalletApp.Shared;

namespace WalletApp.API.Filters;

public sealed class ApiResponseFilter : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult objectResult)
        {
            var statusCode = objectResult.StatusCode ?? 200;

            if (statusCode >= 200 && statusCode < 300)
            {
                // Successful response wrapping
                // Check if it's already in the envelope format
                if (objectResult.Value is not null && objectResult.Value.GetType().IsGenericType &&
                    objectResult.Value.GetType().GetGenericTypeDefinition() == typeof(ApiResponseEnvelope<>))
                {
                    // Already wrapped
                }
                else
                {
                    var envelopeType = typeof(ApiResponseEnvelope<>).MakeGenericType(objectResult.Value?.GetType() ?? typeof(object));
                    var envelope = Activator.CreateInstance(envelopeType, true, "Operation completed successfully.", objectResult.Value, null);
                    objectResult.Value = envelope;
                }
            }
            else
            {
                // Error response wrapping
                if (objectResult.Value is Error error)
                {
                    objectResult.Value = new ApiResponseEnvelope<object>(false, error.Description, null, new List<string> { error.Code });
                }
                else if (objectResult.Value is ValidationProblemDetails validationProblemDetails)
                {
                    var errorsList = new List<string>();
                    foreach (var kvp in validationProblemDetails.Errors)
                    {
                        foreach (var errorMsg in kvp.Value)
                        {
                            errorsList.Add($"{kvp.Key}: {errorMsg}");
                        }
                    }
                    objectResult.Value = new ApiResponseEnvelope<object>(false, "Validation failed.", null, errorsList);
                }
                else if (objectResult.Value is ProblemDetails problemDetails)
                {
                    objectResult.Value = new ApiResponseEnvelope<object>(false, problemDetails.Title ?? "An error occurred.", null, new List<string> { problemDetails.Detail ?? "" });
                }
                else if (objectResult.Value is string stringError)
                {
                    objectResult.Value = new ApiResponseEnvelope<object>(false, stringError, null, new List<string> { "Error" });
                }
                else
                {
                    var msg = objectResult.Value?.ToString() ?? "An error occurred.";
                    objectResult.Value = new ApiResponseEnvelope<object>(false, msg, null, new List<string> { "Error" });
                }
            }
        }
        else if (context.Result is StatusCodeResult statusCodeResult)
        {
            var statusCode = statusCodeResult.StatusCode;
            var success = statusCode >= 200 && statusCode < 300;
            var message = success ? "Operation completed successfully." : $"HTTP error {statusCode}.";
            
            var envelope = new ApiResponseEnvelope<object>(success, message, null, success ? null : new List<string> { $"HTTP_{statusCode}" });
            context.Result = new ObjectResult(envelope) { StatusCode = statusCode };
        }

        await next();
    }
}

public sealed record ApiResponseEnvelope<T>(
    bool Success,
    string Message,
    T? Data,
    List<string>? Errors);
