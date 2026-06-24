using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Shared;

namespace WalletApp.Application.Behaviors;

/// <summary>
/// MediatR pipeline behavior that automatically runs FluentValidation validators
/// before the request reaches its handler. Returns a failure Result instead of throwing.
/// </summary>
public sealed class ValidationPipelineBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationPipelineBehavior(IEnumerable<IValidator<TRequest>> validators)
    {
        _validators = validators;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!_validators.Any())
            return await next();

        var context = new ValidationContext<TRequest>(request);

        var validationResults = await Task.WhenAll(
            _validators.Select(v => v.ValidateAsync(context, cancellationToken)));

        var failures = validationResults
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .ToList();

        if (failures.Count == 0)
            return await next();

        // Build a combined error message from all validation failures
        var errorMessage = string.Join("; ", failures.Select(f => f.ErrorMessage));

        // If TResponse is a Result or Result<T>, return a failure result
        if (typeof(TResponse) == typeof(Result))
        {
            return (TResponse)(object)Result.Failure(new Error("Validation.Failed", errorMessage));
        }

        if (typeof(TResponse).IsGenericType &&
            typeof(TResponse).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var resultType = typeof(TResponse).GetGenericArguments()[0];
            var failureMethod = typeof(Result)
                .GetMethod(nameof(Result.Failure), 1, [typeof(Error)])!
                .MakeGenericMethod(resultType);

            return (TResponse)failureMethod.Invoke(null, [new Error("Validation.Failed", errorMessage)])!;
        }

        throw new ValidationException(failures);
    }
}
