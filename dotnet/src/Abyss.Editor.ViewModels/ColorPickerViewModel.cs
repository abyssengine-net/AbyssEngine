namespace Abyss.Editor.ViewModels;

/// <summary>What a color picker's sliders are: one of three ways.</summary>
public enum ColorSliders
{
    /// <summary>Red, green and blue from 0 to 255, and alpha too: what a picker opens with.</summary>
    Rgb255,

    /// <summary>Red, green and blue from 0 to 1, and alpha.</summary>
    Rgb1,

    /// <summary>Hue in degrees, saturation and value from 0 to 100, and alpha from 0 to 100.</summary>
    Hsv,
}

/// <summary>
/// A color being picked: what the picker shows, from the moment it opens to the moment it closes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the picker shows</b>: the color it opened with beside the color now, the first putting
/// it back when clicked; a square of saturation and value with the hue beside it; sliders in one of
/// three ways (<see cref="ColorSliders"/>); the color in hexadecimal; and for an HDR color its
/// intensity in stops from −10 to +10, with swatches a stop or two either side. Escape puts back
/// the color it opened with, and Enter closes it.
/// </para>
/// <para>
/// <b>An HDR color is an ordinary color and an intensity</b> (<see cref="ColorSpace.Split"/>), so
/// the sliders and the hexadecimal always hold the ordinary color, and the intensity alone takes it
/// past 1: what the sliders say means the same whether the color is HDR or not.
/// </para>
/// <para>
/// <b>The hue is kept</b> apart from the channels: a color dragged to gray or to black has no hue
/// of its own, and a picker that read it back from the channels would jump to red.
/// </para>
/// <para>
/// Every change is written at once, so the scene shows it as it is made; the panel folds those from
/// the picker's opening to its closing into one entry to take back.
/// </para>
/// </remarks>
public sealed class ColorPickerViewModel : ObservableObject
{
    /// <summary>How many stops the intensity slider reaches either way: ten, or further for an intensity already past it.</summary>
    public const double IntensityReach = 10;

    /// <summary>
    /// How many stops an intensity can be typed to either way: 2 to the 32 is as bright as a color
    /// gets before the engine's 32-bit numbers stop holding it closely.
    /// </summary>
    public const double IntensityLimit = 32;

    private readonly ColorViewModel _color;
    private double _r;
    private double _g;
    private double _b;
    private double _a;
    private double _h;
    private double _s;
    private double _v;
    private double _intensity;
    private ColorSliders _sliders;

    /// <summary>Opens a picker on a color, which holds the color on screen until it closes.</summary>
    /// <param name="color">The color being picked.</param>
    /// <param name="sliders">What the sliders are, as the last picker of its kind left them.</param>
    public ColorPickerViewModel(ColorViewModel color, ColorSliders sliders = ColorSliders.Rgb255)
    {
        ArgumentNullException.ThrowIfNull(color);

        _color = color;
        _sliders = sliders;
        Original = color.Value;
        Hdr = color.Hdr;
        Take(Original);
        Reach = Math.Max(IntensityReach, Math.Abs(_intensity));
        color.Editing = true;
    }

    /// <summary>The color being picked.</summary>
    public ColorViewModel Color => _color;

    /// <summary>The color it opened with, which Escape and the swatch beside the color now put back.</summary>
    public LinearColor Original { get; }

    /// <summary>Whether it picks an intensity too, as it was when it opened.</summary>
    public bool Hdr { get; }

    /// <summary>Whether it picks the alpha.</summary>
    public bool ShowsAlpha => _color.ShowsAlpha;

    /// <summary>The color now.</summary>
    public LinearColor Now => ColorSpace.Join(_r, _g, _b, _a, _intensity);

    /// <summary>Whether it is still open.</summary>
    public bool Open { get; private set; } = true;

    /// <summary>Red of the ordinary color, as a person sees it, from 0 to 1.</summary>
    public double Red => _r;

    /// <summary>Green of the ordinary color, from 0 to 1.</summary>
    public double Green => _g;

    /// <summary>Blue of the ordinary color, from 0 to 1.</summary>
    public double Blue => _b;

    /// <summary>Alpha, from 0 to 1.</summary>
    public double Alpha => _a;

    /// <summary>The hue, from 0 to 1 round the wheel, kept where the color has none of its own.</summary>
    public double Hue => _h;

    /// <summary>The saturation, from 0 to 1.</summary>
    public double Saturation => _s;

    /// <summary>The value, from 0 to 1: how far from black.</summary>
    public double Value => _v;

    /// <summary>How many stops past the ordinary color it is; 0 for a color that is not HDR.</summary>
    public double Intensity => _intensity;

    /// <summary>How far the intensity slider reaches either way.</summary>
    public double Reach { get; private set; }

    /// <summary>The ordinary color in hexadecimal, <c>RRGGBB</c>.</summary>
    public string Hex => ColorSpace.Hex(_r, _g, _b);

    /// <summary>What the sliders are.</summary>
    public ColorSliders Sliders
    {
        get => _sliders;
        set => Set(ref _sliders, value);
    }

    /// <summary>What each slider is called: R, G and B, or H, S and V; then A.</summary>
    public IReadOnlyList<string> Channels => _sliders == ColorSliders.Hsv ? ["H", "S", "V", "A"] : ["R", "G", "B", "A"];

    /// <summary>What one slider holds, in the units it shows: 0 to 255, 0 to 1, or degrees and hundredths.</summary>
    /// <param name="channel">0, 1 or 2 for the color's three, 3 for alpha.</param>
    public double Channel(int channel) => Fraction(channel) * Most(channel);

    /// <summary>The top of one slider, in the units it shows.</summary>
    /// <param name="channel">0 to 3, as <see cref="Channel"/>.</param>
    public double Most(int channel) => (_sliders, channel) switch
    {
        (ColorSliders.Rgb255, _) => 255,
        (ColorSliders.Rgb1, _) => 1,
        (ColorSliders.Hsv, 0) => 360,
        _ => 100,
    };

    /// <summary>How far along its slider one channel is, from 0 to 1.</summary>
    /// <param name="channel">0 to 3, as <see cref="Channel"/>.</param>
    public double Fraction(int channel) => (_sliders, channel) switch
    {
        (_, 3) => _a,
        (ColorSliders.Hsv, 0) => _h,
        (ColorSliders.Hsv, 1) => _s,
        (ColorSliders.Hsv, 2) => _v,
        (_, 0) => _r,
        (_, 1) => _g,
        _ => _b,
    };

    /// <summary>
    /// What the ordinary color would be with one channel at a point along its slider, the others as
    /// they are, as a person sees it: what the slider is painted with under that point.
    /// </summary>
    /// <param name="channel">0 to 2, as <see cref="Channel"/>; alpha's slider is the color, fading.</param>
    /// <param name="along">From 0 to 1 along the slider.</param>
    public (double R, double G, double B) Along(int channel, double along) => (_sliders, channel) switch
    {
        (ColorSliders.Hsv, 0) => ColorSpace.FromHsv(along, _s, _v),
        (ColorSliders.Hsv, 1) => ColorSpace.FromHsv(_h, along, _v),
        (ColorSliders.Hsv, 2) => ColorSpace.FromHsv(_h, _s, along),
        (_, 0) => (along, _g, _b),
        (_, 1) => (_r, along, _b),
        (_, 2) => (_r, _g, along),
        _ => (_r, _g, _b),
    };

    /// <summary>Sets one slider, in the units it shows.</summary>
    /// <param name="channel">0 to 3, as <see cref="Channel"/>.</param>
    /// <param name="value">What it is set to; held between the slider's ends.</param>
    public void SetChannel(int channel, double value)
    {
        if (!double.IsFinite(value))
        {
            return;
        }

        double fraction = Math.Clamp(value / Most(channel), 0, 1);

        switch (_sliders, channel)
        {
            case (_, 3):
                SetAlpha(fraction);
                break;
            case (ColorSliders.Hsv, 0):
                // A full turn is the same hue as none; kept just short of it, so the hue bar's bottom is red.
                SetHsv(Math.Min(fraction, 1 - 1e-9), _s, _v);
                break;
            case (ColorSliders.Hsv, 1):
                SetHsv(_h, fraction, _v);
                break;
            case (ColorSliders.Hsv, 2):
                SetHsv(_h, _s, fraction);
                break;
            case (_, 0):
                SetRgb(fraction, _g, _b);
                break;
            case (_, 1):
                SetRgb(_r, fraction, _b);
                break;
            default:
                SetRgb(_r, _g, fraction);
                break;
        }
    }

    /// <summary>Sets the ordinary color by its red, green and blue, each from 0 to 1.</summary>
    public void SetRgb(double r, double g, double b)
    {
        _r = Math.Clamp(r, 0, 1);
        _g = Math.Clamp(g, 0, 1);
        _b = Math.Clamp(b, 0, 1);
        (double h, double s, double v) = ColorSpace.ToHsv(_r, _g, _b);
        Keep(h, s, v);
        Write();
    }

    /// <summary>Sets the ordinary color by its hue, saturation and value, each from 0 to 1.</summary>
    /// <remarks>What the square and the hue bar set, and kept as set, whatever the channels make of them.</remarks>
    public void SetHsv(double h, double s, double v)
    {
        _h = Math.Clamp(h, 0, 1);
        _s = Math.Clamp(s, 0, 1);
        _v = Math.Clamp(v, 0, 1);
        (_r, _g, _b) = ColorSpace.FromHsv(_h, _s, _v);
        Write();
    }

    /// <summary>Sets the alpha, from 0 to 1.</summary>
    public void SetAlpha(double a)
    {
        _a = Math.Clamp(a, 0, 1);
        Write();
    }

    /// <summary>Sets how many stops past the ordinary color it is; for an HDR color only.</summary>
    /// <remarks>
    /// Anything from −32 to 32 can be typed, and the slider grows to reach it.
    /// </remarks>
    public void SetIntensity(double stops)
    {
        if (!Hdr || !double.IsFinite(stops))
        {
            return;
        }

        _intensity = Math.Clamp(stops, -IntensityLimit, IntensityLimit);
        Reach = Math.Max(Reach, Math.Abs(_intensity));
        Write();
    }

    /// <summary>
    /// What the color would be that many stops brighter, or darker: what one of the swatches under
    /// the intensity shows, five from −2 to +2.
    /// </summary>
    public LinearColor Stop(int stops) => ColorSpace.Join(_r, _g, _b, 1, _intensity + stops);

    /// <summary>Makes it that many stops brighter, or darker, as a click on one of those swatches does.</summary>
    public void Step(int stops) => SetIntensity(Math.Clamp(_intensity + stops, -Reach, Reach));

    /// <summary>Sets the ordinary color from hexadecimal, and the alpha too where eight digits say one.</summary>
    /// <param name="text">What was typed; see <see cref="ColorSpace.TryHex"/>.</param>
    /// <returns>Whether it was a color; nothing changes if it was not.</returns>
    public bool SetHex(string text)
    {
        if (!ColorSpace.TryHex(text, out (double R, double G, double B, double? A) typed))
        {
            return false;
        }

        if (typed.A is { } alpha && ShowsAlpha)
        {
            _a = alpha;
        }

        SetRgb(typed.R, typed.G, typed.B);
        return true;
    }

    /// <summary>Puts back the color it opened with, and stays open: the swatch of the color it opened with.</summary>
    public void Reset()
    {
        Take(Original);

        // The color itself rather than the color read apart and put together again, so what is
        // written is what was there to the last digit, and a picker put back changed nothing.
        Write(Original);
    }

    /// <summary>Closes it, keeping the color picked or, for Escape, putting back the one it opened with.</summary>
    /// <param name="keep">False for Escape.</param>
    public void Close(bool keep = true)
    {
        if (!Open)
        {
            return;
        }

        if (!keep)
        {
            Reset();
        }

        Open = false;
        _color.Editing = false;
        Notify(nameof(Open));
    }

    /// <summary>Reads a color into the ordinary color, its alpha and its intensity.</summary>
    private void Take(LinearColor color)
    {
        (double r, double g, double b, double intensity) = ColorSpace.Split(color);
        _r = Math.Clamp(r, 0, 1);
        _g = Math.Clamp(g, 0, 1);
        _b = Math.Clamp(b, 0, 1);
        _a = Math.Clamp(color.A, 0, 1);
        // None for a color that is not HDR, whose brightest channel is not past 1.
        _intensity = intensity;
        (double h, double s, double v) = ColorSpace.ToHsv(_r, _g, _b);
        Keep(h, s, v);
    }

    /// <summary>Takes a color's hue and saturation where it has them, and keeps the last where it does not.</summary>
    private void Keep(double h, double s, double v)
    {
        if (v > 0)
        {
            if (s > 0)
            {
                _h = h;
            }

            _s = s;
        }

        _v = v;
    }

    /// <summary>Writes the color now to what holds it, and says everything the picker shows may have moved.</summary>
    private void Write() => Write(Now);

    private void Write(LinearColor now)
    {
        if (!Open)
        {
            return;
        }

        // What was not shown is kept: a color with no alpha on screen keeps the one it had.
        if (!ShowsAlpha)
        {
            now = now with { A = Original.A };
        }

        _color.Set(now);
        Notify(string.Empty);
    }
}
