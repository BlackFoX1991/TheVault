namespace TheVault.WinForms;

public partial class MainForm
{
    private WindowLayoutSettings? _restoredWindowLayout;
    private bool _splitterLayoutApplied;

    private void InitializeWindowLayoutPersistence()
    {
        _restoredWindowLayout = UiStateStore.Instance.GetMainWindowLayout();
        ApplyStoredWindowBounds(_restoredWindowLayout);

        Load += MainForm_LoadWindowLayout;
        FormClosing += MainForm_FormClosingWindowLayout;
    }

    private void MainForm_LoadWindowLayout(object? sender, EventArgs e)
    {
        if (_splitterLayoutApplied)
        {
            return;
        }

        _splitterLayoutApplied = true;
        ApplyStoredSplitterDistances(_restoredWindowLayout);
    }

    private void MainForm_FormClosingWindowLayout(object? sender, FormClosingEventArgs e)
    {
        UiStateStore.Instance.SaveMainWindowLayout(CaptureCurrentWindowLayout());
    }

    private void ApplyStoredWindowBounds(WindowLayoutSettings? layout)
    {
        if (layout is null)
        {
            return;
        }

        if (TryCreateRestoredBounds(layout, out Rectangle restoredBounds))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = restoredBounds;
        }

        if (layout.WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private void ApplyStoredSplitterDistances(WindowLayoutSettings? layout)
    {
        if (layout is null)
        {
            return;
        }

        ApplySplitterDistance(browserSplitContainer, layout.BrowserSplitterDistance);
        ApplySplitterDistance(splitContainer1, layout.SidebarSplitterDistance);
    }

    private WindowLayoutSettings CaptureCurrentWindowLayout()
    {
        Rectangle restoredBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (restoredBounds.Width <= 0 || restoredBounds.Height <= 0)
        {
            restoredBounds = Bounds;
        }

        return new WindowLayoutSettings
        {
            Left = restoredBounds.Left,
            Top = restoredBounds.Top,
            Width = Math.Max(restoredBounds.Width, MinimumSize.Width),
            Height = Math.Max(restoredBounds.Height, MinimumSize.Height),
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Maximized : FormWindowState.Normal,
            BrowserSplitterDistance = browserSplitContainer.SplitterDistance,
            SidebarSplitterDistance = splitContainer1.SplitterDistance
        };
    }

    private bool TryCreateRestoredBounds(WindowLayoutSettings layout, out Rectangle restoredBounds)
    {
        int minimumWidth = MinimumSize.Width > 0 ? MinimumSize.Width : 100;
        int minimumHeight = MinimumSize.Height > 0 ? MinimumSize.Height : 100;

        if (layout.Width < minimumWidth || layout.Height < minimumHeight)
        {
            restoredBounds = Rectangle.Empty;
            return false;
        }

        restoredBounds = new Rectangle(layout.Left, layout.Top, layout.Width, layout.Height);
        Rectangle candidateBounds = restoredBounds;
        return Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(candidateBounds));
    }

    private static void ApplySplitterDistance(SplitContainer splitContainer, int? storedDistance)
    {
        if (!storedDistance.HasValue || storedDistance.Value <= 0)
        {
            return;
        }

        int availableSpace = splitContainer.Orientation == Orientation.Vertical
            ? splitContainer.ClientSize.Width
            : splitContainer.ClientSize.Height;

        int maxDistance = availableSpace - splitContainer.Panel2MinSize - splitContainer.SplitterWidth;
        if (maxDistance <= splitContainer.Panel1MinSize)
        {
            return;
        }

        splitContainer.SplitterDistance = Math.Max(splitContainer.Panel1MinSize, Math.Min(storedDistance.Value, maxDistance));
    }
}
