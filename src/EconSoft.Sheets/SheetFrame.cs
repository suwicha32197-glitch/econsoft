using EconSoft.Core.Drawing;
using EconSoft.Core.Model;

namespace EconSoft.Sheets;

/// <summary>
/// Draws the sheet border, the reference grid used by cross-references, and the
/// title block laid out like the 2024-Parameter sample.
/// </summary>
public static class SheetFrame
{
    public const double Margin = 5;      // paper edge to frame
    public const double GridBand = 5;    // band holding grid letters/numbers
    public const double TitleHeight = 35;
    public const int GridColumns = 8;    // A..H
    public const int GridRows = 6;       // 1..6

    public static (double W, double H) PaperSize(SheetSize size) => size switch
    {
        SheetSize.A4 => (297, 210),
        SheetSize.A3 => (420, 297),
        SheetSize.A2 => (594, 420),
        _ => (420, 297),
    };

    /// <summary>The free drawing area inside the grid band and above the title block.</summary>
    public static (double X1, double Y1, double X2, double Y2) DrawingArea(SheetDrawing d) =>
        (Margin + GridBand, Margin + TitleHeight, d.Width - Margin - GridBand, d.Height - Margin - GridBand);

    /// <summary>Grid cell reference like "C3" for a point on the sheet.</summary>
    public static string GridRef(SheetDrawing d, Pt p)
    {
        var (x1, y1, x2, y2) = DrawingArea(d);
        int col = Math.Clamp((int)((p.X - x1) / ((x2 - x1) / GridColumns)), 0, GridColumns - 1);
        int row = Math.Clamp((int)((y2 - p.Y) / ((y2 - y1) / GridRows)), 0, GridRows - 1);
        return $"{(char)('A' + col)}{row + 1}";
    }

    public static SheetDrawing Create(Project project, Sheet sheet)
    {
        var (w, h) = PaperSize(sheet.Size);
        var d = new SheetDrawing(w, h, sheet.Title);
        DrawBorderAndGrid(d);
        DrawTitleBlock(d, project, sheet);
        return d;
    }

    static void DrawBorderAndGrid(SheetDrawing d)
    {
        double l = Margin, b = Margin, r = d.Width - Margin, t = d.Height - Margin;
        d.Rect(l, b, r, t, Layers.Frame, 0.5);
        var (x1, y1, x2, y2) = DrawingArea(d);
        // Inner grid border (top, left, right bands; bottom is the title block).
        d.Line(x1, y1, x1, y2, Layers.Frame);
        d.Line(x2, y1, x2, y2, Layers.Frame);
        d.Line(x1, y2, x2, y2, Layers.Frame);

        double cw = (x2 - x1) / GridColumns;
        for (int i = 0; i < GridColumns; i++)
        {
            double cx = x1 + cw * i;
            if (i > 0) d.Line(cx, y2, cx, t, Layers.Frame);
            d.Text(cx + cw / 2, y2 + 1.5, ((char)('A' + i)).ToString(), 2.5, HAlign.Center, layer: Layers.Frame);
        }
        double rh = (y2 - y1) / GridRows;
        for (int j = 0; j < GridRows; j++)
        {
            double cy = y2 - rh * j;
            if (j > 0)
            {
                d.Line(l, cy, x1, cy, Layers.Frame);
                d.Line(x2, cy, r, cy, Layers.Frame);
            }
            d.Text(l + GridBand / 2, cy - rh / 2 - 1.2, (j + 1).ToString(), 2.5, HAlign.Center, layer: Layers.Frame);
            d.Text(r - GridBand / 2, cy - rh / 2 - 1.2, (j + 1).ToString(), 2.5, HAlign.Center, layer: Layers.Frame);
        }
    }

    static void DrawTitleBlock(SheetDrawing d, Project project, Sheet sheet)
    {
        const string L = Layers.TitleBlock;
        double l = Margin, b = Margin, r = d.Width - Margin, t = Margin + TitleHeight;
        double rowH = TitleHeight / 3;
        // Column edges as fractions of the frame width, measured from the sample (A3).
        double[] f = [0, 0.1145, 0.2275, 0.3575, 0.395, 0.436, 0.4785, 0.7295, 0.787, 0.8475, 0.904, 1];
        double fw = r - l;
        double X(int i) => l + f[i] * fw;

        d.Rect(l, b, r, t, L, 0.5);
        foreach (var i in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }) d.Line(X(i), b, X(i), t, L);
        // Row lines: revision area and customer/project/title area span columns 2..9.
        for (int k = 1; k <= 2; k++)
        {
            double y = t - rowH * k;
            d.Line(X(2), y, X(9), y, L);
        }
        // QTY / Sheet No. row and the DWG No. box.
        d.Line(X(9), t - rowH, r, t - rowH, L);
        // QTY | Sheet No. divider runs in the top row only; the DWG No. box below spans both.
        d.Line(X(10), t - rowH, X(10), t, L);

        double th = 2.5, pad = 1.5;
        double Row(int k) => t - rowH * k + (rowH - th) / 2; // baseline of row k (1-based from top)

        d.Text((X(0) + X(1)) / 2, b + rowH, project.TitleBlock.LeftLogoText, 5, HAlign.Center, layer: L);
        d.Text((X(1) + X(2)) / 2, b + rowH * 1.2, project.TitleBlock.RightLogoText, 6, HAlign.Center, layer: L);

        d.Text(X(2) + pad, Row(1), "Description", th, layer: L);
        d.Text(X(3) + pad, Row(1), "Date", th, layer: L);
        d.Text(X(4) + pad, Row(1), "Draw", th, layer: L);
        if (!string.IsNullOrEmpty(sheet.Revision)) d.Text(X(2) + pad, Row(2), sheet.Revision, th, layer: L);

        d.Text(X(6) + pad, Row(1), "Customer :", th, layer: L);
        d.Text(X(6) + 30, Row(1), project.TitleBlock.Customer, th, layer: L);
        d.Text(X(6) + pad, Row(2), "Project :", th, layer: L);
        d.Text(X(6) + 30, Row(2), project.TitleBlock.ProjectName, th, layer: L);
        d.Text(X(6) + pad, Row(3), "Title:", th, layer: L);
        d.Text(X(6) + 30, Row(3), sheet.Title, th, layer: L);

        d.Text(X(7) + pad, Row(1), "Design By", th, layer: L);
        d.Text(X(7) + pad, Row(2), "Check By", th, layer: L);
        d.Text(X(7) + pad, Row(3), "Approve By", th, layer: L);
        d.Text(X(8) + pad, Row(1), project.TitleBlock.DesignBy, th, layer: L);
        d.Text(X(8) + pad, Row(2), project.TitleBlock.CheckBy, th, layer: L);
        d.Text(X(8) + pad, Row(3), project.TitleBlock.ApproveBy, th, layer: L);

        d.Text(X(9) + pad, Row(1), "QTY " + project.TitleBlock.Quantity, th, layer: L);
        d.Text(X(10) + pad, Row(1), $"Sheet No. {project.SheetNumber(sheet)}/{project.Sheets.Count}", th, layer: L);
        d.Text(X(9) + pad, Row(2), "DWG No. " + project.TitleBlock.DrawingNumber, th, layer: L);
    }
}
