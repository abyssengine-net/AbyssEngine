namespace Abyss.Editor.ViewModels;

/// <summary>
/// A noise texture's own settings, shown above its import settings: what it is made of, how large
/// it is, and how it is shaped, written to its file by Apply.
/// </summary>
/// <remarks>
/// <b>Held until Apply</b>, as the import settings below them are, which writes them to its file and
/// imports the texture again; Revert puts back what the file says. Each number is held within the
/// range the engine reads, black at or below white.
/// </remarks>
public sealed class NoiseViewModel
{
    private readonly string _file;
    private NoiseFile _saved = new();
    private NoiseFile _noise = new();

    /// <summary>The noise texture whose file is at <paramref name="file"/>, read as it is now.</summary>
    /// <param name="file">The file's whole path.</param>
    internal NoiseViewModel(string file)
    {
        _file = file;
        Reload();
    }

    /// <summary>What its settings say now, whether or not they have been written.</summary>
    public NoiseFile Noise => _noise;

    /// <summary>Whether its settings differ from what its file says.</summary>
    public bool Changed => _noise != _saved;

    /// <summary>Why its file could not be read or written; null where it was.</summary>
    public string? Problem { get; private set; }

    /// <summary>Every kind a list offers.</summary>
    public static IReadOnlyList<NoiseTextureKind> KindOptions { get; } = Enum.GetValues<NoiseTextureKind>();

    /// <summary>Every way of adding octaves up a list offers.</summary>
    public static IReadOnlyList<NoiseTextureFractal> FractalOptions { get; } = Enum.GetValues<NoiseTextureFractal>();

    /// <summary>What it is made of.</summary>
    public NoiseTextureKind Kind
    {
        get => _noise.Kind;
        set => Write(_noise with { Kind = value });
    }

    /// <summary>How wide it is, in texels.</summary>
    public uint Width
    {
        get => _noise.Width;
        set => Write(_noise with { Width = Math.Clamp(value, 1, NoiseFile.MostFlatSide) });
    }

    /// <summary>How tall it is, in texels.</summary>
    public uint Height
    {
        get => _noise.Height;
        set => Write(_noise with { Height = Math.Clamp(value, 1, NoiseFile.MostFlatSide) });
    }

    /// <summary>How deep it is as a 3D texture, in texels.</summary>
    public uint Depth
    {
        get => _noise.Depth;
        set => Write(_noise with { Depth = Math.Clamp(value, 2, NoiseFile.MostVolumeSide) });
    }

    /// <summary>Which noise of its kind it is.</summary>
    public uint Seed
    {
        get => _noise.Seed;
        set => Write(_noise with { Seed = value });
    }

    /// <summary>How many cells of its first octave fit across its longest side.</summary>
    public uint Frequency
    {
        get => _noise.Frequency;
        set => Write(_noise with { Frequency = Math.Clamp(value, 1, NoiseFile.MostFrequency) });
    }

    /// <summary>How its octaves add up.</summary>
    public NoiseTextureFractal Fractal
    {
        get => _noise.Fractal;
        set => Write(_noise with { Fractal = value });
    }

    /// <summary>Whether its octaves, lacunarity and gain mean anything: unless it is one octave.</summary>
    public bool HasOctaves => _noise.Fractal != NoiseTextureFractal.None;

    /// <summary>Whether its black and white points and Invert shape it: not Curl noise's ways, which they would bend.</summary>
    public bool IsShaped => _noise.Kind != NoiseTextureKind.Curl;

    /// <summary>How many octaves add up.</summary>
    public uint Octaves
    {
        get => _noise.Octaves;
        set => Write(_noise with { Octaves = Math.Clamp(value, 1, NoiseFile.MostOctaves) });
    }

    /// <summary>How many times finer each octave is than the last: 2, 3 or 4.</summary>
    public uint Lacunarity
    {
        get => _noise.Lacunarity;
        set => Write(_noise with { Lacunarity = Math.Clamp(value, 2, 4) });
    }

    /// <summary>How much fainter each octave is than the last, from 0 to 1.</summary>
    public float Gain
    {
        get => _noise.Gain;
        set => Write(_noise with { Gain = Fraction(value) });
    }

    /// <summary>The value at and below which a texel is black; raised past white, white goes with it.</summary>
    public float BlackPoint
    {
        get => _noise.BlackPoint;
        set
        {
            float black = Fraction(value);
            Write(_noise with { BlackPoint = black, WhitePoint = Math.Max(black, _noise.WhitePoint) });
        }
    }

    /// <summary>The value at and above which a texel is white; lowered past black, black goes with it.</summary>
    public float WhitePoint
    {
        get => _noise.WhitePoint;
        set
        {
            float white = Fraction(value);
            Write(_noise with { WhitePoint = white, BlackPoint = Math.Min(white, _noise.BlackPoint) });
        }
    }

    /// <summary>Whether it is turned over, black for white.</summary>
    public bool Invert
    {
        get => _noise.Invert;
        set => Write(_noise with { Invert = value });
    }

    /// <summary>Brings its width and height within a 3D texture's, as it becomes one.</summary>
    public void FitVolume() => Write(_noise with
    {
        Width = Math.Min(_noise.Width, NoiseFile.MostVolumeSide),
        Height = Math.Min(_noise.Height, NoiseFile.MostVolumeSide),
    });

    /// <summary>Reads its file again, as it is on disk now, what was not written let go of.</summary>
    public void Reload()
    {
        try
        {
            NoiseFile? read = NoiseFile.Read(File.ReadAllText(_file));
            _saved = read ?? new NoiseFile();
            _noise = _saved;
            Problem = read is null ? $"{System.IO.Path.GetFileName(_file)} is no noise file of version {NoiseFile.Format}" : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{System.IO.Path.GetFileName(_file)} could not be read: {error.Message}";
        }
    }

    /// <summary>A number from 0 to 1, what is not one 0.</summary>
    private static float Fraction(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    /// <summary>Writes its settings to its file, as Apply does; whether they were, <see cref="Problem"/> saying why not.</summary>
    internal bool Save()
    {
        try
        {
            File.WriteAllText(_file, _noise.ToJson());
            _saved = _noise;
            Problem = null;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{System.IO.Path.GetFileName(_file)} could not be written: {error.Message}";
            return false;
        }
    }

    /// <summary>Puts back what its file says, as Revert does.</summary>
    internal void Restore()
    {
        _noise = _saved;
    }

    private void Write(NoiseFile changed)
    {
        if (changed != _noise)
        {
            _noise = changed;
        }
    }
}
