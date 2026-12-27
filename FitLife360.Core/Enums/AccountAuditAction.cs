namespace FitLife360.Core.Enums
{
    /// <summary>Stored as int in AccountAuditLog; never renumber.</summary>
    public enum AccountAuditAction
    {
        Created = 1,
        Activated = 2,
        Deactivated = 3,
        RoleAdded = 4,
        RoleRemoved = 5,
        Locked = 6,
        Unlocked = 7,
        ResetLinkCreated = 8,
        PasswordReset = 9
    }
}
