using Godot;

/// <summary>
/// Lightweight live price-trend sparkline for the Intel Market tab.
/// Draws a recessed background, faint mid-line and a 1.5px polyline
/// normalised to the series range, with a bright dot at the latest point.
/// Colour encodes trend vs the first sample: coral-amber when rising
/// (&gt;3%), emerald when falling (&lt;−3%), cyan-slate when stable.
/// </summary>
public sealed partial class PriceSparkline : Control
{
    static readonly Color Background = new(0.05f, 0.08f, 0.13f, 0.7f);
    static readonly Color MidLine = new(0.55f, 0.70f, 0.85f, 0.25f);
    static readonly Color Rising = new(1.0f, 0.62f, 0.35f);   // coral-amber
    static readonly Color Falling = new(0.36f, 0.89f, 0.59f); // emerald
    static readonly Color Stable = new(0.55f, 0.78f, 0.88f);  // cyan-slate
    static readonly Color LatestDot = new(1.0f, 0.95f, 0.85f);

    double[] _series = [];

    public PriceSparkline()
    {
        CustomMinimumSize = new Vector2(96, 22);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public double[] Series
    {
        get => _series;
        set { _series = value ?? []; QueueRedraw(); }
    }

    public void SetSeries(double[] series) => Series = series;

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        DrawRect(rect, Background, filled: true);
        DrawLine(new Vector2(0, Size.Y * 0.5f), new Vector2(Size.X, Size.Y * 0.5f), MidLine, 1f, antialiased: true);
        if (_series.Length < 2) return;

        double min = _series[0], max = _series[0];
        foreach (double v in _series)
        {
            if (v < min) min = v;
            if (v > max) max = v;
        }
        bool flat = max - min < 0.01;
        double first = _series[0], latest = _series[^1];
        Color lineColor = latest > first * 1.03 ? Rising
            : latest < first * 0.97 ? Falling
            : Stable;

        const float padX = 3f, padY = 3f;
        float plotW = Math.Max(1f, Size.X - padX * 2f);
        float plotH = Math.Max(1f, Size.Y - padY * 2f);
        var points = new Vector2[_series.Length];
        for (int i = 0; i < _series.Length; i++)
        {
            float x = _series.Length == 1 ? padX : padX + plotW * i / (_series.Length - 1);
            float frac = flat ? 0.5f : (float)((_series[i] - min) / (max - min));
            float y = padY + plotH * (1f - frac);
            points[i] = new Vector2(x, y);
        }
        DrawPolyline(points, lineColor, 1.5f, antialiased: true);
        DrawCircle(points[^1], 2.5f, LatestDot);
    }
}
