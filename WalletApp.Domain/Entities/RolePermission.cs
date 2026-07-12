using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities;

public class RolePermission : AuditableEntity
{
    public RolePermission() : base(Guid.NewGuid()) { }

    public Guid RoleId { get; set; }
    public virtual Role Role { get; set; } = null!;

    public Guid PermissionId { get; set; }
    public virtual Permission Permission { get; set; } = null!;
}
