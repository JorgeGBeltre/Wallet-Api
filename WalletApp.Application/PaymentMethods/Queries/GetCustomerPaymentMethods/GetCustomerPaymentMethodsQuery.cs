using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.PaymentMethods.Queries.GetCustomerPaymentMethods;

public sealed record GetCustomerPaymentMethodsQuery(Guid UserId) : IRequest<Result<IReadOnlyList<PaymentMethodDto>>>;

internal sealed class GetCustomerPaymentMethodsQueryHandler : IRequestHandler<GetCustomerPaymentMethodsQuery, Result<IReadOnlyList<PaymentMethodDto>>>
{
    private readonly IPaymentMethodRepository _paymentMethodRepository;

    public GetCustomerPaymentMethodsQueryHandler(IPaymentMethodRepository paymentMethodRepository)
    {
        _paymentMethodRepository = paymentMethodRepository;
    }

    public async Task<Result<IReadOnlyList<PaymentMethodDto>>> Handle(GetCustomerPaymentMethodsQuery request, CancellationToken cancellationToken)
    {
        var methods = await _paymentMethodRepository.GetByUserIdAsync(request.UserId);

        var dtos = methods
            .Where(m => m.IsActive)
            .Select(m => new PaymentMethodDto(
                Id: m.Id,
                CardBrand: m.CardBrand,
                Last4: m.Last4,
                MaskedNumber: $"**** **** **** {m.Last4}",
                ExpirationMonth: m.ExpirationMonth,
                ExpirationYear: m.ExpirationYear,
                CardholderName: m.CardholderName,
                Provider: m.Provider,
                IsDefault: m.IsDefault,
                CreatedAt: m.CreatedAt))
            .ToList();

        return Result.Create<IReadOnlyList<PaymentMethodDto>>(dtos);
    }
}
