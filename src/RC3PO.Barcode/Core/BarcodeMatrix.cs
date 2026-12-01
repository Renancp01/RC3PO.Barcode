namespace RC3PO.Barcode.Core;

/// <summary>
/// Immutable grid of modules produced by an encoder. <c>true</c> is a dark module.
/// 1D symbologies use a single row (<see cref="Height"/> = 1).
/// </summary>
public readonly struct BarcodeMatrix
{
    private readonly bool[] _modules;

    /// <summary>Creates a matrix of <paramref name="width"/> by <paramref name="height"/> modules.</summary>
    /// <param name="width">Number of columns.</param>
    /// <param name="height">Number of rows.</param>
    /// <param name="modules">Row-major modules; copied so the matrix stays immutable.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not positive.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="modules"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="modules"/> does not hold exactly <c>width * height</c> items.</exception>
    public BarcodeMatrix(int width, int height, bool[] modules) : this(width, height, modules, copy: true) { }

    private BarcodeMatrix(int width, int height, bool[] modules, bool copy)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        if (modules is null) throw new ArgumentNullException(nameof(modules));
        if (modules.Length != width * height)
            throw new ArgumentException(
                $"Expected {width * height} modules for {width}x{height}, got {modules.Length}.", nameof(modules));

        Width = width;
        Height = height;
        _modules = copy ? (bool[])modules.Clone() : modules;
    }

    /// <summary>Wraps an array the encoder just built and will not touch again, skipping the defensive copy.</summary>
    internal static BarcodeMatrix Wrap(int width, int height, bool[] modules) => new(width, height, modules, copy: false);

    /// <summary>Number of columns.</summary>
    public int Width { get; }

    /// <summary>Number of rows.</summary>
    public int Height { get; }

    /// <summary>Gets the module at column <paramref name="x"/> and row <paramref name="y"/>; <c>true</c> is dark.</summary>
    /// <param name="x">Column, from 0 to <see cref="Width"/> - 1.</param>
    /// <param name="y">Row, from 0 to <see cref="Height"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is outside the matrix.</exception>
    public bool this[int x, int y]
    {
        get
        {
            if ((uint)x >= (uint)Width) throw new ArgumentOutOfRangeException(nameof(x));
            if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
            return _modules[y * Width + x];
        }
    }

    /// <summary>Modules of row <paramref name="y"/>, without per-module bounds checks.</summary>
    /// <param name="y">Row, from 0 to <see cref="Height"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the matrix.</exception>
    public ReadOnlySpan<bool> Row(int y)
    {
        if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
        return new ReadOnlySpan<bool>(_modules, y * Width, Width);
    }
}