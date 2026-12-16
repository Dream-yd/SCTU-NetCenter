using System.Windows;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace NetCenter;

public partial class MainWindow
{
    private readonly double fullWidth;
    private System.Windows.Point? miniAnchor;
    private bool IsMini => MiniPanel.Visibility == Visibility.Visible;

    private void PanelShortcut(object sender, KeyEventArgs e)
    {
        if (e.IsRepeat || hiding) return;
        if (ClearPrompt.IsVisible && e.Key == Key.Escape)
        {
            CancelClearHistory(sender, e);
            e.Handled = true;
            return;
        }
        if (HistoryPage.IsVisible && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.Home) ShowNewestEvent(sender, e);
            else if (e.Key == Key.C && CopyEvents.IsEnabled) CopyHistory(sender, e);
            else return;
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.M && ActivePage == DashboardPage)
        {
            if (IsMini) OpenPanel();
            else SetMini(true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Left && ActivePage != DashboardPage)
        {
            ShowDashboard(sender, e);
            e.Handled = true;
        }
    }

    private void OpenMini(object sender, RoutedEventArgs e)
    {
        if (!hiding) SetMini(true);
    }

    private void RestorePanel(object sender, RoutedEventArgs e) => OpenPanel();

    internal void SetMini(bool mini)
    {
        // Keep the same sampler and tray. Only the compact readout remains visible.
        if (mini == IsMini) return;
        var right = Left + Width;
        var bottom = panelTop + Height;
        FullPanel.Visibility = mini ? Visibility.Collapsed : Visibility.Visible;
        MiniPanel.Visibility = mini ? Visibility.Visible : Visibility.Collapsed;
        Width = mini ? 296 : fullWidth;
        Height = mini ? 60 : MaxHeight;
        if (!mini) return;
        BeginAnimation(TopProperty, null);
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (double.IsFinite(right)) Left = right - Width;
        panelTop = Top = bottom - Height;
        // Reuse a dragged position only while its window would remain reachable.
        if (miniAnchor is { } anchor && CanRestoreMini(anchor, Width, Height, SystemParameters.WorkArea))
        {
            Left = anchor.X;
            panelTop = Top = anchor.Y;
        }
        RestoreButton.Focus();
    }

    internal static bool CanRestoreMini(System.Windows.Point anchor, double width, double height, Rect workArea) =>
        double.IsFinite(anchor.X) && double.IsFinite(anchor.Y) &&
        workArea.Contains(new Rect(anchor.X, anchor.Y, width, height));

    private void DragMini(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { OpenPanel(); return; }
        if (e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        if (IsMini)
        {
            panelTop = Top;
            miniAnchor = new(Left, Top);
        }
    }
}
