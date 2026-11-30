using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CursorLook.App.Controls;

/// <summary>Строка настройки: подпись, ползунок, числовое поле, единицы и подсказка.</summary>
public partial class SettingSlider : UserControl
{
    public SettingSlider()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateBox();
        // Смена языка меняет и формат чисел (запятая / точка).
        Loc.Changed += () => Dispatcher.BeginInvoke(UpdateBox);
    }

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingSlider), new PropertyMetadata(""));
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(SettingSlider), new PropertyMetadata(""));
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(nameof(Unit), typeof(string), typeof(SettingSlider), new PropertyMetadata(""));
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(SettingSlider), new PropertyMetadata(0.0));
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(SettingSlider), new PropertyMetadata(1.0));
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public static readonly DependencyProperty StepProperty =
        DependencyProperty.Register(nameof(Step), typeof(double), typeof(SettingSlider), new PropertyMetadata(0.1));
    public double Step { get => (double)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    public static readonly DependencyProperty SnapProperty =
        DependencyProperty.Register(nameof(Snap), typeof(bool), typeof(SettingSlider), new PropertyMetadata(false));
    public bool Snap { get => (bool)GetValue(SnapProperty); set => SetValue(SnapProperty, value); }

    public static readonly DependencyProperty DecimalsProperty =
        DependencyProperty.Register(nameof(Decimals), typeof(int), typeof(SettingSlider),
            new PropertyMetadata(2, (d, _) => ((SettingSlider)d).UpdateBox()));
    public int Decimals { get => (int)GetValue(DecimalsProperty); set => SetValue(DecimalsProperty, value); }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(SettingSlider),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, _) => ((SettingSlider)d).UpdateBox()));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private void UpdateBox()
    {
        if (PART_Box == null || PART_Box.IsKeyboardFocused) return;
        PART_Box.Text = Value.ToString("F" + Decimals, CultureInfo.CurrentCulture);
    }

    private void Commit()
    {
        var text = PART_Box.Text.Trim().Replace(',', '.');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            Value = Math.Clamp(v, Minimum, Maximum);
        PART_Box.Text = Value.ToString("F" + Decimals, CultureInfo.CurrentCulture);
    }

    private void Box_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Commit();
            PART_Box.SelectAll();
        }
        else if (e.Key == Key.Escape)
        {
            PART_Box.Text = Value.ToString("F" + Decimals, CultureInfo.CurrentCulture);
        }
    }

    private void Box_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => Commit();
}
