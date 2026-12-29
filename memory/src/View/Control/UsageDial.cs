using System;
using System.Windows;
using System.Windows.Media;

namespace WinMemoryCleaner
{
    /// <summary>Draws the physical memory scale without a visual element per tick.</summary>
    public sealed class UsageDial : FrameworkElement
    {
        private const int TickCount = 100;
        private static readonly Pen Inactive = CreatePen(Color.FromRgb(53, 65, 76));
        private static readonly Pen[] Active = MakePalette();

        /// <summary>Identifies the memory percentage on the dial.</summary>
        public static readonly DependencyProperty PercentageProperty = DependencyProperty.Register(
            "Percentage", typeof(int), typeof(UsageDial),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Gets or sets physical memory usage, in percent.</summary>
        public int Percentage
        {
            get { return (int)GetValue(PercentageProperty); }
            set { SetValue(PercentageProperty, value); }
        }

        private static Pen CreatePen(Color color)
        {
            var pen = new Pen(new SolidColorBrush(color), 3.1);
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            return pen;
        }

        private static Pen[] MakePalette()
        {
            var pens = new Pen[TickCount];
            for (int i = 0; i < TickCount; ++i)
            {
                double t = (double)i / (TickCount - 1);
                pens[i] = CreatePen(Color.FromRgb((byte)(55 + 121 * t), (byte)(191 + 59 * t), (byte)(221 - 69 * t)));
            }
            return pens;
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext context)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            double radius = Math.Min(center.X, center.Y) - 3;
            if (radius < 20)
                return;

            int used = Percentage;
            for (int i = 0; i < TickCount; ++i)
            {
                double angle = 2 * Math.PI * i / TickCount;
                var direction = new Vector(Math.Sin(angle), -Math.Cos(angle));
                context.DrawLine(i < used ? Active[i] : Inactive,
                    center + direction * (radius - 14), center + direction * radius);
            }
        }
    }
}
