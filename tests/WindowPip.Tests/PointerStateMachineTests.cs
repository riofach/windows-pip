using WindowPip.Interaction;
using WindowPip.Mirror;
using Xunit;

namespace WindowPip.Tests;

public class PointerStateMachineTests
{
    private static readonly RectD Frame = new(X: 1000, Y: 800, Width: 320, Height: 180);

    private static readonly PointD Inside = new(1100, 850);
    private static readonly PointD FarOutside = new(200, 200);

    private static CursorSample At(
        PointD position,
        bool modifier = false,
        bool left = false,
        bool right = false) =>
        new(position, modifier, left, right);

    [Fact]
    public void Outside_PointerArrives_BecomesInside()
    {
        var next = PointerStateMachine.Next(PointerState.Outside, At(Inside), Frame);

        Assert.Equal(PointerState.Inside, next);
    }

    [Fact]
    public void Inside_PointerLeaves_BecomesOutside()
    {
        var next = PointerStateMachine.Next(PointerState.Inside, At(FarOutside), Frame);

        Assert.Equal(PointerState.Outside, next);
    }

    [Fact]
    public void Inside_ModifierDown_Grabs()
    {
        var next = PointerStateMachine.Next(PointerState.Inside, At(Inside, modifier: true), Frame);

        Assert.Equal(PointerState.Grabbed, next);
    }

    [Fact]
    public void Outside_ModifierDown_DoesNotGrab()
    {
        // Arriving with the modifier already held must not capture input from
        // whatever the user was doing; it lands on Inside and grabs a sample later.
        var next = PointerStateMachine.Next(PointerState.Outside, At(Inside, modifier: true), Frame);

        Assert.Equal(PointerState.Inside, next);
    }

    [Fact]
    public void Grabbed_ModifierUp_ButtonStillDown_StaysGrabbed()
    {
        // The mid-drag case: releasing the modifier must not drop the frame out
        // from under the pointer.
        var next = PointerStateMachine.Next(
            PointerState.Grabbed,
            At(Inside, modifier: false, left: true),
            Frame);

        Assert.Equal(PointerState.Grabbed, next);
    }

    [Fact]
    public void Grabbed_ModifierUp_NoButton_InBounds_BecomesInside()
    {
        var next = PointerStateMachine.Next(PointerState.Grabbed, At(Inside), Frame);

        Assert.Equal(PointerState.Inside, next);
    }

    [Fact]
    public void Grabbed_ModifierUp_NoButton_OutOfBounds_BecomesOutside()
    {
        var next = PointerStateMachine.Next(PointerState.Grabbed, At(FarOutside), Frame);

        Assert.Equal(PointerState.Outside, next);
    }

    [Fact]
    public void Grabbed_ButtonDown_IgnoresLeavingTheFrame()
    {
        // A drag that travels off the frame is still that drag.
        var next = PointerStateMachine.Next(
            PointerState.Grabbed,
            At(FarOutside, modifier: true, left: true),
            Frame);

        Assert.Equal(PointerState.Grabbed, next);
    }

    [Theory]
    [InlineData(PointerState.Outside)]
    [InlineData(PointerState.Inside)]
    [InlineData(PointerState.Grabbed)]
    public void RepeatedIdenticalSample_Converges(PointerState start)
    {
        // The level-triggered invariant, stated as convergence rather than as
        // one-step fixedness.
        //
        // U6's scenario list asks for both "a repeated identical sample returns the
        // same state" and "Outside plus modifier-down does not grab", and those
        // cannot both hold: refusing to grab on arrival is precisely what makes
        // Outside -> Inside -> Grabbed take two samples. Convergence is the property
        // that actually protects against a stuck or oscillating machine, and it
        // permits the deliberate two-step guard.
        var sample = At(Inside, modifier: true, left: true);

        var state = start;
        var seen = new List<PointerState> { state };

        for (var i = 0; i < 8; i++)
        {
            state = PointerStateMachine.Next(state, sample, Frame);
            seen.Add(state);
        }

        Assert.Equal(PointerState.Grabbed, state);

        // Settled well inside the budget, and never moved again once settled.
        var settledAt = seen.IndexOf(PointerState.Grabbed);
        Assert.InRange(settledAt, 0, 2);
        Assert.All(seen[settledAt..], s => Assert.Equal(PointerState.Grabbed, s));
    }

    [Fact]
    public void PointerOscillatingOnTheEdge_DoesNotChatter()
    {
        // Two samples a pixel apart across the boundary. Entering uses the true edge
        // and leaving uses the inflated one, so Inside must survive both.
        var justOutside = new PointD(Frame.Right + 1, Frame.Y + 10);
        var justInside = new PointD(Frame.Right - 1, Frame.Y + 10);

        var a = PointerStateMachine.Next(PointerState.Inside, At(justOutside), Frame);
        var b = PointerStateMachine.Next(a, At(justInside), Frame);
        var c = PointerStateMachine.Next(b, At(justOutside), Frame);

        Assert.Equal(PointerState.Inside, a);
        Assert.Equal(PointerState.Inside, b);
        Assert.Equal(PointerState.Inside, c);
    }

    [Fact]
    public void LeavingBeyondTheHysteresisMargin_DoesFlipToOutside()
    {
        // The counterpart to the test above: hysteresis must delay the exit, not
        // prevent it, or the frame would never become click-through again.
        var wellClear = new PointD(Frame.Right + PointerStateMachine.DefaultHysteresis + 2, Frame.Y + 10);

        var next = PointerStateMachine.Next(PointerState.Inside, At(wellClear), Frame);

        Assert.Equal(PointerState.Outside, next);
    }

    [Theory]
    [InlineData(PointerState.Inside, 320, true)]
    [InlineData(PointerState.Grabbed, 320, true)]
    [InlineData(PointerState.Outside, 320, false)]
    [InlineData(PointerState.Inside, 199, false)]
    [InlineData(PointerState.Grabbed, 199, false)]
    public void ControlsShown_IsDerivedFromStateAndWidth(PointerState state, double width, bool expected)
    {
        Assert.Equal(expected, PointerStateMachine.ControlsShown(state, width, thresholdWidth: 200));
    }
}
