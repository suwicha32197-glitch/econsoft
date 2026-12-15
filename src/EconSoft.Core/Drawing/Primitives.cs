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

public abstract record Primitive(string Layer);

public sealed record LineP(Pt A, Pt B, string Layer, double Weight = 0.25) : Primitive(Layer);

public sealed record RectP(Pt Min, Pt Max, string Layer, double Weight = 0.25) : Primitive(Layer);

public sealed record CircleP(Pt Center, double Radius, string Layer, double Weight = 0.25) : Primitive(Layer);

/// <summary>Text anchored at its baseline. Height in mm. Rotation in degrees counter-clockwise.</summary>
public sealed record TextP(Pt At, string Value, double Height, string Layer, HAlign Align = HAlign.Left, double Rotation = 0)
    : Primitive(Layer);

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
    public List<Primitive> Items { get; } = [];

    public void Line(Pt a, Pt b, string layer, double weight = 0.25) => Items.Add(new LineP(a, b, layer, weight));
    public void Line(double x1, double y1, double x2, double y2, string layer, double weight = 0.25) =>
        Items.Add(new LineP(new(x1, y1), new(x2, y2), layer, weight));
    public void Rect(double x1, double y1, double x2, double y2, string layer, double weight = 0.25) =>
        Items.Add(new RectP(new(Math.Min(x1, x2), Math.Min(y1, y2)), new(Math.Max(x1, x2), Math.Max(y1, y2)), layer, weight));
    public void Circle(double x, double y, double r, string layer, double weight = 0.25) =>
        Items.Add(new CircleP(new(x, y), r, layer, weight));
    public void Text(double x, double y, string value, double height, HAlign align = HAlign.Left, double rotation = 0, string layer = Layers.Text) =>
        Items.Add(new TextP(new(x, y), value, height, layer, align, rotation));
    public void Dim(Pt a, Pt b, double offset, string label) => Items.Add(new DimP(a, b, offset, label));
}
