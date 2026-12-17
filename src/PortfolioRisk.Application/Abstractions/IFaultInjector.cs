/// <summary>
/// Seam that can inject faults into provisioning workflows.
/// Default implementation is a no-op; tests can replace with a fault-throwing stub.
/// </summary>
public interface IFaultInjector
{
    /// <summary>
    /// Called after critical provisioning steps but before transaction commit.
    /// Returns true if a fault was injected (caller should abort/commit-or-rollback accordingly).
    /// </summary>
    bool MaybeInjectFault(CancellationToken cancellationToken = default);
}
