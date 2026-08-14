using WindowPip.Mirror;
using WindowPip.Picker;
using Xunit;

namespace WindowPip.Tests;

public class WindowListFilterTests
{
    /// <summary>
    /// Defaults describe an ordinary top-level application window, so each test states
    /// only the one thing it is about.
    /// </summary>
    private static WindowRecord Win(
        long handle,
        string title = "A Window",
        string exe = "app.exe",
        long owner = 0,
        long lastActivePopup = 0,
        long rootOwner = 0,
        long rootAncestor = 0,
        bool visible = true,
        bool iconic = false,
        uint cloak = 0,
        bool tool = false,
        bool appWindow = false,
        bool noCapture = false,
        double width = 800,
        double height = 600) =>
        new(
            Handle: (IntPtr)handle,
            Title: title,
            Executable: exe,
            RootAncestor: (IntPtr)(rootAncestor == 0 ? handle : rootAncestor),
            RootOwner: (IntPtr)(rootOwner == 0 ? (owner == 0 ? handle : owner) : rootOwner),
            Owner: (IntPtr)owner,
            LastActivePopup: (IntPtr)(lastActivePopup == 0 ? handle : lastActivePopup),
            IsVisible: visible,
            IsIconic: iconic,
            CloakValue: cloak,
            IsToolWindow: tool,
            IsAppWindow: appWindow,
            ExcludedFromCapture: noCapture,
            Bounds: new RectD(0, 0, width, height));

    private static IReadOnlyList<PickerEntry> Build(params WindowRecord[] records) =>
        WindowListFilter.Build(records);

    [Fact]
    public void OrdinaryWindow_IsIncludedAndSelectable()
    {
        var entries = Build(Win(1, "Untitled - Notepad", "notepad.exe"));

        var only = Assert.Single(entries);
        Assert.True(only.IsSelectable);
        Assert.Null(only.UnavailableReason);
    }

    [Fact]
    public void InvisibleWindow_IsExcluded()
    {
        Assert.Empty(Build(Win(1, visible: false)));
    }

    [Fact]
    public void CloakedWindow_IsExcluded_EvenWhenItReportsItselfVisible()
    {
        // The phantom store-app case: visible by the old API, not composited in fact.
        Assert.Empty(Build(Win(1, visible: true, cloak: 2)));
    }

    [Fact]
    public void ToolWindow_IsExcluded()
    {
        Assert.Empty(Build(Win(1, tool: true)));
    }

    [Fact]
    public void ToolWindow_WithAppWindowFlag_IsIncluded()
    {
        // The app has explicitly asked to be treated as a window in its own right.
        Assert.Single(Build(Win(1, tool: true, appWindow: true)));
    }

    [Fact]
    public void OwnedWindow_IsExcluded()
    {
        var owner = Win(1, "Main");
        var owned = Win(2, "Dialog", owner: 1);

        var entries = Build(owner, owned);

        var only = Assert.Single(entries);
        Assert.Equal("Main", only.Window.Title);
    }

    [Fact]
    public void OwnedWindow_WithAppWindowFlag_IsIncluded()
    {
        var entries = Build(Win(1, "Main"), Win(2, "Tearoff", owner: 1, appWindow: true));

        Assert.Equal(2, entries.Count);
    }

    [Fact]
    public void OwnedWindow_ThatIsTheLastActivePopup_ReplacesItsOwner()
    {
        // The owner's active popup stands in for the whole chain, and the owner must
        // not also appear or one application shows up as two entries.
        var owner = Win(1, "Main", lastActivePopup: 2);
        var popup = Win(2, "Preferences", owner: 1, rootOwner: 1, lastActivePopup: 2);

        var entries = Build(owner, popup);

        var only = Assert.Single(entries);
        Assert.Equal("Preferences", only.Window.Title);
    }

    [Fact]
    public void WindowWhoseRootAncestorIsNotItself_IsExcluded()
    {
        Assert.Empty(Build(Win(2, rootAncestor: 1)));
    }

    [Fact]
    public void EmptyTitle_IsExcluded()
    {
        Assert.Empty(Build(Win(1, title: "")));
        Assert.Empty(Build(Win(1, title: "   ")));
    }

    [Theory]
    [InlineData(0, 600)]
    [InlineData(800, 0)]
    [InlineData(0, 0)]
    public void ZeroSizedWindow_IsExcluded(double width, double height)
    {
        Assert.Empty(Build(Win(1, width: width, height: height)));
    }

    [Theory]
    [InlineData("TextInputHost.exe")]
    [InlineData("SearchHost.exe")]
    [InlineData("startmenuexperiencehost.EXE")]
    public void ShellInternalExecutable_IsExcluded(string exe)
    {
        Assert.Empty(Build(Win(1, exe: exe)));
    }

    [Fact]
    public void MinimizedWindow_IsListedButUnavailable()
    {
        // Listed rather than hidden: the compositor keeps the last surface, so this is
        // the window that would mirror a convincing frozen image (R18, AE1).
        var only = Assert.Single(Build(Win(1, iconic: true)));

        Assert.False(only.IsSelectable);
        Assert.Equal(WindowAvailability.Minimized, only.Availability);
        Assert.NotNull(only.UnavailableReason);
    }

    [Fact]
    public void CaptureExcludedWindow_IsListedButUnavailable()
    {
        // The silent failure R11 exists for: it registers successfully, then renders
        // blank. Hiding it would leave the user hunting for a window plainly on screen.
        var only = Assert.Single(Build(Win(1, noCapture: true)));

        Assert.False(only.IsSelectable);
        Assert.Equal(WindowAvailability.NotCapturable, only.Availability);
        Assert.NotNull(only.UnavailableReason);
    }

    [Fact]
    public void CaptureExclusion_IsReportedAheadOfMinimize()
    {
        // Restoring the window fixes one and not the other, so the permanent condition
        // is the more useful thing to say.
        var only = Assert.Single(Build(Win(1, iconic: true, noCapture: true)));

        Assert.Equal(WindowAvailability.NotCapturable, only.Availability);
    }

    [Fact]
    public void TwoWindowsOfTheSameProcess_BothAppear()
    {
        var entries = Build(
            Win(1, "one.md - Editor", "code.exe"),
            Win(2, "two.md - Editor", "code.exe"));

        Assert.Equal(2, entries.Count);
    }

    [Theory]
    [InlineData("notepad")]
    [InlineData("NOTEPAD")]
    [InlineData("Untitled")]
    [InlineData("  untitled  ")]
    public void FilterMatchesTitleAndExecutable_CaseInsensitively(string needle)
    {
        var records = new[] { Win(1, "Untitled - Notepad", "notepad.exe"), Win(2, "Spotify", "Spotify.exe") };

        var entries = WindowListFilter.Build(records, filterText: needle);

        var only = Assert.Single(entries);
        Assert.Equal(1L, (long)only.Window.Handle);
    }

    [Fact]
    public void FilterMatchingNothing_YieldsEmpty_NotTheUnfilteredList()
    {
        var records = new[] { Win(1, "Untitled - Notepad", "notepad.exe") };

        Assert.Empty(WindowListFilter.Build(records, filterText: "zzzz"));
    }

    [Fact]
    public void BlankFilter_MatchesEverything()
    {
        var records = new[] { Win(1, "One"), Win(2, "Two") };

        Assert.Equal(2, WindowListFilter.Build(records, filterText: "   ").Count);
    }

    [Fact]
    public void CurrentSource_IsMarkedAndSortsFirst()
    {
        var records = new[] { Win(1, "Aardvark"), Win(2, "Zebra") };

        var entries = WindowListFilter.Build(records, currentSource: (IntPtr)2);

        Assert.True(entries[0].IsCurrentSource);
        Assert.Equal("Zebra", entries[0].Window.Title);
        Assert.False(entries[1].IsCurrentSource);
    }

    [Fact]
    public void SelectableEntriesSortAheadOfUnavailableOnes()
    {
        var records = new[] { Win(1, "Aardvark", iconic: true), Win(2, "Zebra") };

        var entries = WindowListFilter.Build(records);

        Assert.Equal("Zebra", entries[0].Window.Title);
        Assert.True(entries[0].IsSelectable);
        Assert.False(entries[1].IsSelectable);
    }

    [Fact]
    public void OrderIsAlphabetical_NotEnumerationOrder()
    {
        // Enumeration comes back in z-order, which changes every time the user clicks
        // something. A list that reorders between summons moves the row out from under
        // whatever the user was about to press Enter on.
        var entries = Build(Win(3, "Charlie"), Win(1, "Alpha"), Win(2, "Bravo"));

        Assert.Equal(["Alpha", "Bravo", "Charlie"], entries.Select(e => e.Window.Title));
    }

    [Fact]
    public void AnOwnerCycle_DoesNotHang()
    {
        // Two windows in another process each naming the other as their last active
        // popup. Nothing stops a foreign app from producing this.
        var a = Win(1, "A", lastActivePopup: 2);
        var b = Win(2, "B", lastActivePopup: 1);

        var entries = Build(a, b);

        Assert.NotNull(entries);
    }
}
