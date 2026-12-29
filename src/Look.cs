// What is drawn by hand: steel plates and the QR itself.
// The plates come from Ram-Ming, Sys-Torming, Rec-Koning and Cap-Turing (MIT, ATLAS-XV), so that they look like a family.
using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace MissileIng
{
    /// <summary>A text in the window: {a:S 'English|Greek'}</summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class S : MarkupExtension
    {
        readonly string both;
        public S(string both) { this.both = both; }
        public override object ProvideValue(IServiceProvider p) { return L.T(both); }
    }

    static class Paint
    {
        public static readonly Brush Ink = B("#F2F5F7"), Dim = B("#9AA8B5"), Brand = B("#2EE6C8"), Plate = B("#151B21"), Steel = B("#222B34"), Line = B("#2C3742"), Calm = B("#39434D"), Warn = B("#FFC15A"), Paper = B("#F4F7F8"), InkQr = B("#0D1115");
        public static readonly Typeface Semi = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.SemiCondensed);
        public static readonly Typeface Plain = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public static Brush B(string s) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        public static FormattedText T(Visual v, string s, Typeface f, double size, Brush b, double width)
        {
            FormattedText t = new FormattedText(s, L.Culture, FlowDirection.LeftToRight, f, size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip);
            t.MaxLineCount = 1;
            t.Trimming = TextTrimming.CharacterEllipsis;
            t.MaxTextWidth = Math.Max(1, width);
            return t;
        }

        /// <summary>A plate with two corners cut off, like armour.</summary>
        public static Geometry Cut(Rect r, double cut)
        {
            cut = Math.Max(0, Math.Min(cut, Math.Min(r.Width, r.Height) * 0.45));
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(r.Left, r.Top), true, true);
                c.PolyLineTo(new[] { new Point(r.Right - cut, r.Top), new Point(r.Right, r.Top + cut), r.BottomRight, new Point(r.Left + cut, r.Bottom), new Point(r.Left, r.Bottom - cut) }, true, true);
            }
            g.Freeze();
            return g;
        }
    }

    public sealed class Plate : System.Windows.Controls.Decorator
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(Plate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty CutProperty = DependencyProperty.Register("Cut", typeof(double), typeof(Plate), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register("Edge", typeof(Brush), typeof(Plate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Fill { get { return (Brush)GetValue(FillProperty); } set { SetValue(FillProperty, value); } }
        public double Cut { get { return (double)GetValue(CutProperty); } set { SetValue(CutProperty, value); } }
        public Brush Edge { get { return (Brush)GetValue(EdgeProperty); } set { SetValue(EdgeProperty, value); } }
        protected override void OnRender(DrawingContext d)
        {
            Rect r = new Rect(RenderSize);
            if (Edge != null && r.Width > 4 && r.Height > 4) r.Inflate(-1, -1);
            d.DrawGeometry(Fill, Edge == null ? null : new Pen(Edge, 2), Paint.Cut(r, Cut));
        }
    }

    /// <summary>The QR on a light plate, with a quiet zone phones can read.</summary>
    public sealed class QrView : FrameworkElement
    {
        Qr qr;
        string empty = "";

        public string Empty { set { empty = value; InvalidateVisual(); } }

        internal void Show(Qr next)
        {
            qr = next;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawGeometry(Paint.Plate, null, Paint.Cut(new Rect(RenderSize), 16));
            if (qr == null)
            {
                FormattedText t = Paint.T(this, empty, Paint.Plain, 15, Paint.Dim, ActualWidth - 48);
                t.MaxLineCount = 3;
                t.Trimming = TextTrimming.None;
                d.DrawText(t, new Point((ActualWidth - t.Width) / 2, (ActualHeight - t.Height) / 2));
                return;
            }

            double pad = 28, side = Math.Min(ActualWidth, ActualHeight) - pad * 2;
            double x0 = (ActualWidth - side) / 2, y0 = (ActualHeight - side) / 2;
            d.DrawRectangle(Paint.Paper, null, new Rect(x0, y0, side, side));
            int quiet = 4, cells = qr.Size + quiet * 2;
            double cell = side / cells;
            for (int y = 0; y < qr.Size; y++)
                for (int x = 0; x < qr.Size; x++)
                    if (qr.Dark(x, y))
                        d.DrawRectangle(Paint.InkQr, null, new Rect(x0 + (x + quiet) * cell, y0 + (y + quiet) * cell, cell + 0.4, cell + 0.4));
        }
    }

    /// <summary>A bar for the bytes that have moved.</summary>
    public sealed class Meter : FrameworkElement
    {
        public static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(Meter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Level { get { return (double)GetValue(LevelProperty); } set { SetValue(LevelProperty, value); } }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Paint.Line, null, new Rect(RenderSize));
            if (Level > 0) d.DrawRectangle(Paint.Brand, null, new Rect(0, 0, ActualWidth * Math.Min(1, Level), ActualHeight));
        }
    }
}
