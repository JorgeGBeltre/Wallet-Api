using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities;

public class UserRole : AuditableEntity
{
    public UserRole() : base(Guid.NewGuid()) { }

    public Guid UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public Guid RoleId { get; set; }
    public virtual Role Role { get; set; } = null!;
}
