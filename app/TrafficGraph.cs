using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace NetCenter;

public sealed class TrafficGraph : FrameworkElement
{
    private readonly TrafficHistory samples = new();
    private string? link;
    private int? selected;
    private bool keyboard;
    private bool held;
    public static readonly DependencyProperty ReadoutProperty = DependencyProperty.Register(
        nameof(Readout), typeof(string), typeof(TrafficGraph), new PropertyMetadata("等待网速采样"));
    public string Readout => (string)GetValue(ReadoutProperty);
    private static readonly Pen Marker = Stroke(194, 219, 233, 1);
    private static readonly Pen Download = Stroke(255, 255, 255, 1.9);
    private static readonly Pen Upload = Stroke(153, 255, 235);
    private static readonly Pen Guide = Stroke(255, 255, 255, 0.8, 49);
    private static readonly Brush Fill = Gradient();

    public TrafficGraph()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Refresh();
            else { selected = null; keyboard = held = false; }
        };
    }

    internal void Reset()
    {
        samples.Clear();
        link = null;
        selected = null;
        keyboard = held = false;
        Refresh();
    }

    internal void Add(NetworkSnapshot snapshot, bool redraw = true)
    {
        if (link != snapshot.Link.Sig)
        {
            samples.Clear();
            selected = null;
            keyboard = held = false;
        }
        link = snapshot.Link.Sig;
        samples.Add(snapshot.Speed);
        if (!redraw) return;
        // A held point moves left on each sample. Never reuse its index for another reading.
        if ((keyboard || held) && selected is int age)
        {
            selected = age + 1 < samples.Count ? age + 1 : null;
            if (selected == null) held = false;
        }
        else if (!keyboard && !held && IsMouseOver)
            selected = samples.AgeAt(Mouse.GetPosition(this).X, ActualWidth);
        Refresh();
    }

    internal void Refresh()
    {
        var text = (held ? "已固定  " : "") + samples.Describe(selected);
        if (text != Readout) SetValue(ReadoutProperty, text);
        InvalidateVisual();
    }

    internal void Inspect(double x)
    {
        if (held) return;
        keyboard = false;
        var age = samples.AgeAt(x, ActualWidth);
        if (age == selected) return;
        selected = age;
        Refresh();
    }

    internal bool Navigate(Key key)
    {
        if (samples.Count == 0 || key is not (Key.Left or Key.Right or Key.Home or Key.End)) return false;
        keyboard = true;
        if (key == Key.End) held = false;
        selected = key switch
        {
            Key.Left => Math.Min((selected ?? 0) + 1, samples.Count - 1),
            Key.Right => Math.Max((selected ?? 0) - 1, 0),
            Key.Home => samples.Count - 1,
            _ => null
        };
        Refresh();
        return true;
    }

    internal void ToggleHold(double? x = null)
    {
        if (held)
        {
            selected = null;
            keyboard = held = false;
        }
        else
        {
            if (samples.Count == 0) return;
            selected = x is double pointer ? samples.AgeAt(pointer, ActualWidth) : selected ?? 0;
            if (selected == null) return;
            held = true;
        }
        Refresh();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        ToggleHold(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Inspect(e.GetPosition(this).X);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!keyboard) Inspect(-1);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        if (keyboard || held)
        {
            held = false;
            Inspect(-1);
        }
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            if (!e.IsRepeat) ToggleHold();
            e.Handled = true;
        }
        else if (Navigate(e.Key)) e.Handled = true;
        else base.OnKeyDown(e);
    }

    protected override void OnRender(DrawingContext context)
    {
        var bottom = ActualHeight - 3;
        if (ActualWidth < 2 || bottom <= 1) return;
        context.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(RenderSize));
        for (var i = 0; i <= 2; i++)
        {
            var y = 1 + i * (bottom - 1) / 2;
            context.DrawLine(Guide, new Point(0, y), new Point(ActualWidth, y));
        }
        if (IsKeyboardFocused)
            context.DrawRoundedRectangle(null, Marker, new Rect(0.5, 0.5, ActualWidth - 1, bottom), 3, 3);
        if (samples.Count == 0) return;
        var peak = samples.Peak();
        var max = Math.Max(1024, Math.Max(peak.Down ?? 0, peak.Up ?? 0));
        var step = (ActualWidth - 2) / (TrafficHistory.Capacity - 1);
        double X(int age) => ActualWidth - 1 - age * step;
        double Y(double value) => bottom - (bottom - 4) * (value / max);
        DrawSeries(true);
        DrawSeries(false);

        if (selected is int age)
        {
            var x = X(age);
            context.DrawLine(Marker, new Point(x, 0), new Point(x, ActualHeight));
            var reading = samples[age];
            if (reading.Down is double down) context.DrawEllipse(Download.Brush, null, new Point(x, Y(down)), 3, 3);
            if (reading.Up is double up) context.DrawEllipse(Upload.Brush, null, new Point(x, Y(up)), 3, 3);
        }

        void DrawSeries(bool down)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                var drawing = false;
                for (int age = samples.Count - 1; age >= 0; --age)
                {
                    var reading = samples[age];
                    var value = down ? reading.Down : reading.Up;
                    if (value == null)
                    {
                        // An unavailable counter is a gap, not zero throughput.
                        if (drawing) path.LineTo(new Point(X(age + 1), bottom), false, false);
                        drawing = false;
                        continue;
                    }
                    if (!drawing) path.BeginFigure(new Point(X(age), bottom), down, false);
                    path.LineTo(new Point(X(age), Y(value.Value)), drawing, false);
                    drawing = true;
                }
                if (drawing) path.LineTo(new Point(X(0), bottom), false, false);
            }
            geometry.Freeze();
            context.DrawGeometry(down ? Fill : null, down ? Download : Upload, geometry);
        }
    }

    private static Pen Stroke(byte r, byte g, byte b, double width = 1.6, byte opacity = 255)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(opacity, r, g, b)), width) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static Brush Gradient()
    {
        var brush = new LinearGradientBrush(Color.FromArgb(92, 255, 255, 255), Color.FromArgb(3, 255, 255, 255), 90);
        brush.Freeze();
        return brush;
    }
}
