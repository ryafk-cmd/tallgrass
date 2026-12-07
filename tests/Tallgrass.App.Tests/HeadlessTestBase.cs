using Avalonia.Headless;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the one headless Avalonia session every UI test class shares. Avalonia's Application can only be
/// set up once per process, so the session is built once per test run (xUnit collection fixture), not once per test.</summary>
public sealed class HeadlessSessionFixture : IDisposable
{
    internal static HeadlessUnitTestSession Session { get; private set; } = null!;

    public HeadlessSessionFixture() => Session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));

    public void Dispose()
    {
        Session.Dispose();
        Session = null!;
    }
}

/// <summary>All headless UI test classes sit in this one collection: they run one after another (the headless
/// dispatcher is single-threaded) and share <see cref="HeadlessSessionFixture"/>.</summary>
[CollectionDefinition(Name)]
public sealed class HeadlessSessionGroup : ICollectionFixture<HeadlessSessionFixture>
{
    public const string Name = "Headless";
}

/// <summary>Base of every feature test class that drives windows on the headless session. A class names its feature
/// (VaultViewTests, MainWindowBallsTests, ...) so <c>--filter FullyQualifiedName~VaultViewTests</c> selects only that
/// feature. Each class carries <c>[Collection(HeadlessSessionGroup.Name)]</c>.</summary>
public abstract class HeadlessTestBase : IDisposable
{
    protected HeadlessUnitTestSession Session { get; } = HeadlessSessionFixture.Session
        ?? throw new InvalidOperationException("A headless test class must carry [Collection(HeadlessSessionGroup.Name)].");

    public virtual void Dispose() => GC.SuppressFinalize(this);
}
