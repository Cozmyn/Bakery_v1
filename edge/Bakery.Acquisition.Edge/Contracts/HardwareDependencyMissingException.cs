namespace Bakery.Acquisition.Edge.Contracts;

public sealed class HardwareDependencyMissingException : InvalidOperationException
{
    public HardwareDependencyMissingException(EdgeBlocker blocker)
        : base($"Hardware dependency missing: {blocker.MissingDependency}. Expected interface: {blocker.ExpectedInterface}")
    {
        Blocker = blocker;
    }

    public EdgeBlocker Blocker { get; }
}
