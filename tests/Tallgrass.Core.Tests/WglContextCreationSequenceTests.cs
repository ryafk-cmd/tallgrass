using Xunit;

namespace Tallgrass.Core.Tests;

public class WglContextCreationSequenceTests
{
    /// <summary>Every handle-returning call yields a distinct nonzero value unless told to fail; every
    /// call is recorded in order for tests to assert cleanup happened, and nothing extra.</summary>
    private sealed class FakeWglNativeCalls : IWglNativeCalls
    {
        public List<string> Calls { get; } = [];
        public HashSet<string> FailSteps { get; } = [];

        private nint _nextHandle = 1;
        private int _realMakeCurrentCalls;

        public nint CreateWindow()
        {
            Calls.Add("CreateWindow");
            return FailSteps.Contains("CreateWindow") ? 0 : _nextHandle++;
        }

        public nint GetDeviceContext(nint hwnd)
        {
            Calls.Add("GetDeviceContext");
            return FailSteps.Contains("GetDeviceContext") ? 0 : _nextHandle++;
        }

        public int ChoosePixelFormat(nint hdc)
        {
            Calls.Add("ChoosePixelFormat");
            return FailSteps.Contains("ChoosePixelFormat") ? 0 : 1;
        }

        public bool SetPixelFormat(nint hdc, int format)
        {
            Calls.Add("SetPixelFormat");
            return !FailSteps.Contains("SetPixelFormat");
        }

        public nint CreateLegacyContext(nint hdc)
        {
            Calls.Add("CreateLegacyContext");
            return FailSteps.Contains("CreateLegacyContext") ? 0 : _nextHandle++;
        }

        public bool MakeCurrent(nint hdc, nint hglrc)
        {
            Calls.Add($"MakeCurrent(hdc={hdc},hglrc={hglrc})");
            if (hdc == 0 && hglrc == 0)
            {
                return true; // releasing the current context always succeeds
            }

            _realMakeCurrentCalls++;
            var step = _realMakeCurrentCalls == 1 ? "MakeCurrentLegacy" : "MakeCurrentModern";
            return !FailSteps.Contains(step);
        }

        public nint GetCreateContextAttribsArb()
        {
            Calls.Add("GetCreateContextAttribsArb");
            return FailSteps.Contains("GetCreateContextAttribsArb") ? 0 : _nextHandle++;
        }

        public nint CreateModernContext(nint hdc, nint createContextAttribsArb, int major, int minor, bool coreProfile)
        {
            Calls.Add("CreateModernContext");
            return FailSteps.Contains("CreateModernContext") ? 0 : _nextHandle++;
        }

        public void DeleteContext(nint hglrc) => Calls.Add($"DeleteContext({hglrc})");

        public void ReleaseDeviceContext(nint hwnd, nint hdc) => Calls.Add($"ReleaseDeviceContext({hwnd},{hdc})");

        public void DestroyWindow(nint hwnd) => Calls.Add($"DestroyWindow({hwnd})");
    }

    [Fact]
    public void SucceedsAndReturnsEveryHandleWhenNothingFails()
    {
        var calls = new FakeWglNativeCalls();

        var handles = WglContextCreationSequence.Create(calls, 4, 3, coreProfile: true);

        Assert.NotEqual(0, handles.Hwnd);
        Assert.NotEqual(0, handles.Hdc);
        Assert.NotEqual(0, handles.Hglrc);
        Assert.DoesNotContain(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal) || c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
    }

    [Fact]
    public void SuccessAlwaysCleansUpTheLegacyContextBeforeReturning()
    {
        var calls = new FakeWglNativeCalls();

        WglContextCreationSequence.Create(calls, 4, 3, coreProfile: false);

        // Exactly one DeleteContext call: the legacy one, cleaned up unconditionally once the modern
        // context is created — the modern context itself is returned to the caller, not deleted here.
        Assert.Single(calls.Calls, c => c.StartsWith("DeleteContext", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CreateWindow")]
    [InlineData("GetDeviceContext")]
    [InlineData("ChoosePixelFormat")]
    [InlineData("SetPixelFormat")]
    [InlineData("CreateLegacyContext")]
    [InlineData("MakeCurrentLegacy")]
    [InlineData("GetCreateContextAttribsArb")]
    [InlineData("CreateModernContext")]
    [InlineData("MakeCurrentModern")]
    public void EveryFailurePointThrowsInsteadOfReturningPartialHandles(string failStep)
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add(failStep);

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));
    }

    [Fact]
    public void FailingAfterTheWindowIsCreatedStillDestroysIt()
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("GetDeviceContext");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        Assert.Contains(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal));
        // GetDeviceContext itself failed (returned 0), so there's no HDC to release.
        Assert.DoesNotContain(calls.Calls, c => c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
    }

    [Fact]
    public void FailingAfterThePixelFormatIsSetReleasesTheDeviceContextAndDestroysTheWindow()
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("CreateLegacyContext");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        Assert.Contains(calls.Calls, c => c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal));
        // No context of any kind was ever created, so nothing to delete.
        Assert.DoesNotContain(calls.Calls, c => c.StartsWith("DeleteContext", StringComparison.Ordinal));
    }

    [Fact]
    public void FailingTheLegacyMakeCurrentDeletesTheLegacyContextBeforeReleasingEverythingElse()
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("MakeCurrentLegacy");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        Assert.Single(calls.Calls, c => c.StartsWith("DeleteContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal));
    }

    [Fact]
    public void FailingToGetTheModernContextExtensionStillDeletesTheLegacyContext()
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("GetCreateContextAttribsArb");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        Assert.Single(calls.Calls, c => c.StartsWith("DeleteContext", StringComparison.Ordinal));
    }

    [Fact]
    public void FailingToCreateTheModernContextDoesNotDoubleDeleteTheLegacyContext()
    {
        // The legacy context is already deleted unconditionally right after CreateModernContext runs
        // (success or failure), before the hglrc==0 check — the catch block's own "delete legacy if still
        // set" branch must not run again on top of that.
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("CreateModernContext");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        Assert.Single(calls.Calls, c => c.StartsWith("DeleteContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal));
    }

    [Fact]
    public void FailingTheModernMakeCurrentDeletesTheModernContextNotTheAlreadyDeletedLegacyOne()
    {
        var calls = new FakeWglNativeCalls();
        calls.FailSteps.Add("MakeCurrentModern");

        Assert.Throws<InvalidOperationException>(() => WglContextCreationSequence.Create(calls, 4, 3, false));

        // One DeleteContext for the legacy context (unconditional), one more for the modern context that
        // failed to activate — never leaked, and the legacy one is never targeted a second time.
        Assert.Equal(2, calls.Calls.Count(c => c.StartsWith("DeleteContext", StringComparison.Ordinal)));
        Assert.Contains(calls.Calls, c => c.StartsWith("ReleaseDeviceContext", StringComparison.Ordinal));
        Assert.Contains(calls.Calls, c => c.StartsWith("DestroyWindow", StringComparison.Ordinal));
    }
}
