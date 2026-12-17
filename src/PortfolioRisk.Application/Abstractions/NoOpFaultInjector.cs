using System.Threading;

/// <summary>
/// Default fault injector that does nothing. Use as DI default.
/// </summary>
public sealed class NoOpFaultInjector : IFaultInjector
{
    public bool MaybeInjectFault(CancellationToken cancellationToken = default) => false;
}
