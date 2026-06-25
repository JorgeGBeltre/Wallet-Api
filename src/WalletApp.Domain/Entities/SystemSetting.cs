using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities;

public class SystemSetting : AuditableEntity
{
    public SystemSetting() : base(Guid.NewGuid()) { }

    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
