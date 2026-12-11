using System.Windows;
using System.Windows.Controls;

namespace UniversalBackupTool.UI.Controls
{
    /// <summary>
    /// A Windows 11 Settings style row: icon, header and description on the left, the content (the control) on the right.
    /// With <see cref="IsStacked"/> the content is placed below the text and stretches, for wide inputs such as paths.
    /// A card too narrow to keep its text readable next to the content moves the content below the text by itself
    /// (<see cref="IsAutoStacked"/>). The template lives in Styles/AppStyles.xaml.
    /// </summary>
    public class SettingsCard : ContentControl
    {
        /// <summary>Padding, icon column and the gap before the content.</summary>
        private const double CardChromeWidth = 90;

        private const double MinTextWidth = 260;

        private FrameworkElement? contentHost;

        private static readonly DependencyPropertyKey IsAutoStackedPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(IsAutoStacked), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

        public static readonly DependencyProperty IsAutoStackedProperty = IsAutoStackedPropertyKey.DependencyProperty;

        public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingsCard), new PropertyMetadata(null));

        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingsCard), new PropertyMetadata(null));

        public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(object), typeof(SettingsCard), new PropertyMetadata(null));

        public static readonly DependencyProperty IsStackedProperty =
            DependencyProperty.Register(nameof(IsStacked), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

        public string? Header
        {
            get => (string?)this.GetValue(HeaderProperty);
            set => this.SetValue(HeaderProperty, value);
        }

        public string? Description
        {
            get => (string?)this.GetValue(DescriptionProperty);
            set => this.SetValue(DescriptionProperty, value);
        }

        public object? Icon
        {
            get => this.GetValue(IconProperty);
            set => this.SetValue(IconProperty, value);
        }

        public bool IsStacked
        {
            get => (bool)this.GetValue(IsStackedProperty);
            set => this.SetValue(IsStackedProperty, value);
        }

        public bool IsAutoStacked => (bool)this.GetValue(IsAutoStackedProperty);

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            this.contentHost = this.GetTemplateChild("ContentHost") as FrameworkElement;
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);

            if (sizeInfo.WidthChanged)
                this.UpdateAutoStacked(sizeInfo.NewSize.Width);
        }

        /// <remarks>
        /// The content keeps its natural width in both layouts (left aligned when auto-stacked), so moving it cannot change
        /// this result and the layout does not flip back and forth.
        /// </remarks>
        private void UpdateAutoStacked(double cardWidth)
        {
            if (this.contentHost is null || this.IsStacked)
                return;

            var textWidth = cardWidth - CardChromeWidth - this.contentHost.DesiredSize.Width;

            this.SetValue(IsAutoStackedPropertyKey, textWidth < MinTextWidth);
        }
    }
}