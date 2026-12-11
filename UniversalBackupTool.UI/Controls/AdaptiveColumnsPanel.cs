using System.Windows;
using System.Windows.Controls;

namespace UniversalBackupTool.UI.Controls
{
    /// <summary>
    /// Lays its children out in as many equal columns as fit (at least <see cref="MinColumnWidth"/> wide, at most
    /// <see cref="MaxColumns"/>), filling row by row. One column on a small window, more when maximized. Children of one
    /// row get the same height, so neighbouring cards line up. Vertical gaps come from the children's own margins.
    /// </summary>
    public class AdaptiveColumnsPanel : Panel
    {
        public static readonly DependencyProperty MinColumnWidthProperty =
            DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(AdaptiveColumnsPanel),
                new FrameworkPropertyMetadata(540.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty MaxColumnsProperty =
            DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(AdaptiveColumnsPanel),
                new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ColumnSpacingProperty =
            DependencyProperty.Register(nameof(ColumnSpacing), typeof(double), typeof(AdaptiveColumnsPanel),
                new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinColumnWidth
        {
            get => (double)this.GetValue(MinColumnWidthProperty);
            set => this.SetValue(MinColumnWidthProperty, value);
        }

        public int MaxColumns
        {
            get => (int)this.GetValue(MaxColumnsProperty);
            set => this.SetValue(MaxColumnsProperty, value);
        }

        public double ColumnSpacing
        {
            get => (double)this.GetValue(ColumnSpacingProperty);
            set => this.SetValue(ColumnSpacingProperty, value);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var columns = this.GetColumnCount(availableSize.Width);
            var rowHeight = 0.0;
            var totalHeight = 0.0;
            var maxChildWidth = 0.0;
            var column = 0;

            foreach (var child in this.GetVisibleChildren())
            {
                var width = double.PositiveInfinity;

                if (!double.IsInfinity(availableSize.Width))
                    width = this.GetColumnBounds(column, columns, availableSize.Width).Width;

                child.Measure(new Size(width, double.PositiveInfinity));

                maxChildWidth = Math.Max(maxChildWidth, child.DesiredSize.Width);
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);

                if (++column == columns)
                {
                    totalHeight += rowHeight;
                    rowHeight = 0;
                    column = 0;
                }
            }

            totalHeight += rowHeight;

            if (double.IsInfinity(availableSize.Width))
                return new Size(maxChildWidth, totalHeight);

            return new Size(availableSize.Width, totalHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var columns = this.GetColumnCount(finalSize.Width);
            var children = this.GetVisibleChildren();
            var top = 0.0;

            for (var rowStart = 0; rowStart < children.Count; rowStart += columns)
            {
                var row = children.Skip(rowStart).Take(columns).ToList();
                var rowHeight = row.Max(child => child.DesiredSize.Height);

                for (var column = 0; column < row.Count; column++)
                {
                    var bounds = this.GetColumnBounds(column, columns, finalSize.Width);
                    row[column].Arrange(new Rect(bounds.Left, top, bounds.Width, rowHeight));
                }

                top += rowHeight;
            }

            return finalSize;
        }

        private List<UIElement> GetVisibleChildren() =>
            [.. this.InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)];

        private int GetColumnCount(double width)
        {
            if (double.IsInfinity(width))
                return 1;

            var fitting = (int)Math.Floor((width + this.ColumnSpacing) / (this.MinColumnWidth + this.ColumnSpacing));

            return Math.Clamp(fitting, 1, Math.Max(1, this.MaxColumns));
        }

        /// <summary>
        /// Column edges on whole pixels so card borders stay sharp; the last column ends exactly at the panel's right edge,
        /// in line with the full-width cards above and below.
        /// </summary>
        private (double Left, double Width) GetColumnBounds(int column, int columns, double totalWidth)
        {
            var step = (totalWidth + this.ColumnSpacing) / columns;
            var left = Math.Round(column * step);
            var right = totalWidth;

            // The last column takes the rest, so rounding never leaves a gap at the right edge.
            if (column < columns - 1)
                right = Math.Round((column + 1) * step) - this.ColumnSpacing;

            return (left, Math.Max(0, right - left));
        }
    }
}