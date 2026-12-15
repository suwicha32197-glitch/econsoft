namespace EconSoft.Core.Drawing;

/// <summary>A point in mm. Origin is the bottom-left of the sheet, Y up (CAD convention).</summary>
public readonly record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public Pt Offset(double dx, double dy) => new(X + dx, Y + dy);
}

/// <summary>Fixed layer scheme so exported DXF stays clean in AutoCAD.</summary>
public static class Layers
{
    public const string Frame = "FRAME";
    public const string TitleBlock = "TITLEBLOCK";
    public const string Symbols = "SYMBOLS";
    public const string Wires = "WIRES";
    public const string Text = "TEXT";
    public const string Dimensions = "DIMENSIONS";
    public const string Outline = "OUTLINE";
    public const string CrossRef = "XREF";

    public static readonly string[] All = [Frame, TitleBlock, Symbols, Wires, Text, Dimensions, Outline, CrossRef];
}

public enum HAlign { Left, Center, Right }

/// <summary>Which edge of the sheet the title block is docked to.</summary>
public enum TitleBlockSide { Bottom, Top, Left, Right }

/// <summary>
/// Reading direction of the title block text.
/// Normal: left-to-right at the top or bottom, bottom-to-top on the left or right side.
/// Flipped: turned 180 degrees from Normal (upside down at the top or bottom, top-to-bottom on the sides).
/// </summary>
public enum TitleTextDirection { Normal, Flipped }

public abstract record Primitive(string Layer);

public sealed record LineP(Pt A, Pt B, string Layer, double Weight = 0.25) : Primitive(Layer);

public sealed record RectP(Pt Min, Pt Max, string Layer, double Weight = 0.25) : Primitive(Layer);

public sealed record CircleP(Pt Center, double Radius, string Layer, double Weight = 0.25) : Primitive(Layer);

/// <summary>
/// Text anchored at its baseline. Height in mm. Rotation in degrees counter-clockwise.
/// Key identifies a movable label (e.g. "wire:OUT00"); the engineer's offset for it is stored on the sheet.
/// </summary>
public sealed record TextP(Pt At, string Value, double Height, string Layer, HAlign Align = HAlign.Left, double Rotation = 0,
    string? Key = null) : Primitive(Layer)
{
    /// <summary>Approximate outline of the text on the sheet (mm), for picking and overlap checks.</summary>
    public (double X1, double Y1, double X2, double Y2) Bounds()
    {
        double len = Value.Length * Height * 0.8;
        double start = Align switch { HAlign.Center => -len / 2, HAlign.Right => -len, _ => 0 };
        if (Math.Abs(Rotation - 90) < 0.01)
            return (At.X - Height, At.Y + start, At.X, At.Y + start + len);
        return (At.X + start, At.Y, At.X + start + len, At.Y + Height);
    }
}

/// <summary>A linear dimension between two points, text showing the real length in mm.</summary>
public sealed record DimP(Pt A, Pt B, double Offset, string Label, string Layer = Layers.Dimensions) : Primitive(Layer)
{
    /// <summary>
    /// Breaks the dimension into extension lines, a dimension line with ticks and its text.
    /// Horizontal when A and B share Y, otherwise vertical. Positive offset = above / right.
    /// </summary>
    public IEnumerable<Primitive> Explode()
    {
        const double tick = 1.2, textH = 2.5;
        bool horizontal = Math.Abs(A.Y - B.Y) < 1e-9;
        if (horizontal)
        {
            double y = A.Y + Offset;
            yield return new LineP(A, new Pt(A.X, y + Math.Sign(Offset) * 1.5), Layer, 0.13);
            yield return new LineP(B, new Pt(B.X, y + Math.Sign(Offset) * 1.5), Layer, 0.13);
            yield return new LineP(new Pt(A.X, y), new Pt(B.X, y), Layer, 0.18);
            yield return new LineP(new Pt(A.X - tick, y - tick), new Pt(A.X + tick, y + tick), Layer, 0.25);
            yield return new LineP(new Pt(B.X - tick, y - tick), new Pt(B.X + tick, y + tick), Layer, 0.25);
            yield return new TextP(new Pt((A.X + B.X) / 2, y + 0.8), Label, textH, Layer, HAlign.Center);
        }
        else
        {
            double x = A.X + Offset;
            yield return new LineP(A, new Pt(x + Math.Sign(Offset) * 1.5, A.Y), Layer, 0.13);
            yield return new LineP(B, new Pt(x + Math.Sign(Offset) * 1.5, B.Y), Layer, 0.13);
            yield return new LineP(new Pt(x, A.Y), new Pt(x, B.Y), Layer, 0.18);
            yield return new LineP(new Pt(x - tick, A.Y - tick), new Pt(x + tick, A.Y + tick), Layer, 0.25);
            yield return new LineP(new Pt(x - tick, B.Y - tick), new Pt(x + tick, B.Y + tick), Layer, 0.25);
            yield return new TextP(new Pt(x - 0.8, (A.Y + B.Y) / 2), Label, textH, Layer, HAlign.Center, 90);
        }
    }
}

/// <summary>Device-neutral vector drawing of one sheet, in mm.</summary>
public sealed class SheetDrawing(double width, double height, string title)
{
    public double Width { get; } = width;
    public double Height { get; } = height;
    public string Title { get; } = title;
    public TitleBlockSide TitleSide { get; set; } = TitleBlockSide.Bottom;
    public TitleTextDirection TitleDirection { get; set; } = TitleTextDirection.Normal;
    public List<Primitive> Items { get; } = [];

    public void Line(Pt a, Pt b, string layer, double weight = 0.25) => Items.Add(new LineP(a, b, layer, weight));
    public void Line(double x1, double y1, double x2, double y2, string layer, double weight = 0.25) =>
        Items.Add(new LineP(new(x1, y1), new(x2, y2), layer, weight));
    public void Rect(double x1, double y1, double x2, double y2, string layer, double weight = 0.25) =>
        Items.Add(new RectP(new(Math.Min(x1, x2), Math.Min(y1, y2)), new(Math.Max(x1, x2), Math.Max(y1, y2)), layer, weight));
    public void Circle(double x, double y, double r, string layer, double weight = 0.25) =>
        Items.Add(new CircleP(new(x, y), r, layer, weight));
    public void Text(double x, double y, string value, double height, HAlign align = HAlign.Left, double rotation = 0,
        string layer = Layers.Text, string? key = null) =>
        Items.Add(new TextP(new(x, y), value, height, layer, align, rotation, key));

    /// <summary>
    /// Text running vertically beside a vertical line at lineX, on its right, never touching it.
    /// (Rotated text extends to the left of its baseline, so the baseline sits gap + height to the right.)
    /// </summary>
    public void TextBesideVertical(double lineX, double y, string value, double height, string layer = Layers.Text,
        string? key = null, double gap = 0.8) =>
        Items.Add(new TextP(new(lineX + gap + height, y), value, height, layer, HAlign.Left, 90, key));

    /// <summary>The movable label under a point (mm), if any, with a small tolerance.</summary>
    public TextP? FindLabel(Pt p, double tol = 1.0) =>
        Items.OfType<TextP>().Where(t => t.Key is not null).LastOrDefault(t =>
        {
            var (x1, y1, x2, y2) = t.Bounds();
            return p.X >= x1 - tol && p.X <= x2 + tol && p.Y >= y1 - tol && p.Y <= y2 + tol;
        });
    public void Dim(Pt a, Pt b, double offset, string label) => Items.Add(new DimP(a, b, offset, label));
}
