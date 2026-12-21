using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DBExplorer.Controls;

public partial class ExcelDataBar : UserControl
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(ExcelDataBar),
            new PropertyMetadata(0, OnVisualPropertyChanged));

    public static readonly DependencyProperty RatioProperty =
        DependencyProperty.Register(nameof(Ratio), typeof(double), typeof(ExcelDataBar),
            new PropertyMetadata(0.0, OnVisualPropertyChanged));

    public static readonly DependencyProperty BarThemeProperty =
        DependencyProperty.Register(nameof(BarTheme), typeof(string), typeof(ExcelDataBar),
            new PropertyMetadata("Received", OnThemeChanged));

    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Ratio
    {
        get => (double)GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public string BarTheme
    {
        get => (string)GetValue(BarThemeProperty);
        set => SetValue(BarThemeProperty, value);
    }

    public ExcelDataBar()
    {
        InitializeComponent();
        ApplyTheme();
        UpdateBarVisual();
    }

    private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ExcelDataBar bar) bar.UpdateBarVisual();
    }

    private static void OnThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ExcelDataBar bar) bar.ApplyTheme();
    }

    private void OnTrackSizeChanged(object sender, SizeChangedEventArgs e) => UpdateBarVisual();

    private void ApplyTheme()
    {
        var (startHex, endHex, borderHex) = BarTheme switch
        {
            "Pending" => ("#F59E0B", "#FDE68A", "#D97706"),
            "Completed" => ("#10B981", "#A7F3D0", "#059669"),
            "BusinessException" => ("#F97316", "#FED7AA", "#EA580C"),
            "AppException" => ("#EF4444", "#FECACA", "#DC2626"),
            "SnowTickets" => ("#E11D48", "#FECDD3", "#BE123C"),
            _ => ("#2563EB", "#93C5FD", "#2563EB") // Received (Blue)
        };

        FillBar.Background = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(startHex),
            (Color)ColorConverter.ConvertFromString(endHex),
            new Point(0, 0.5),
            new Point(1, 0.5));

        FillBar.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(borderHex));
    }

    private void UpdateBarVisual()
    {
        ValueText.Text = Value.ToString("N0");

        if (Value <= 0 || Ratio <= 0 || TrackBorder.ActualWidth <= 0)
        {
            FillBar.Width = 0;
            FillBar.Visibility = Visibility.Collapsed;
            return;
        }

        var clamped = Math.Clamp(Ratio, 0.0, 1.0);
        // Reserve a small minimum visible width for non-zero values (like Excel DataBars)
        var maxBarWidth = Math.Max(0, TrackBorder.ActualWidth - 2);
        var width = Math.Max(6, maxBarWidth * clamped);
        FillBar.Width = Math.Min(width, maxBarWidth);
        FillBar.Visibility = Visibility.Visible;
    }
}
