using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace CursorLook.App;

/// <summary>
/// Язык интерфейса. В XAML — <c>{l:Tr Ключ}</c> (обновляется при смене языка на лету),
/// в коде — <see cref="T"/> и <see cref="F"/>. Строки — в <see cref="Strings"/>.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();
    public static readonly string[] Languages = { "ru", "en" };

    private static volatile string _lang = "ru";
    public static string Lang => _lang;

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Вызывается после смены языка (в потоке, который её вызвал).</summary>
    public static event Action? Changed;

    /// <summary>Индексатор для привязок XAML.</summary>
    public string this[string key] => T(key);

    public static string T(string key) => Strings.Get(key, _lang);

    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);

    /// <summary>Язык по умолчанию — язык Windows (русский/английский).</summary>
    public static string Detect(string? saved)
    {
        if (!string.IsNullOrEmpty(saved) && Languages.Contains(saved)) return saved;
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "uk" or "be" or "kk" ? "ru" : "en";
    }

    public static void Set(string lang)
    {
        if (!Languages.Contains(lang)) lang = "en";
        _lang = lang;
        var culture = CultureInfo.GetCultureInfo(lang == "ru" ? "ru-RU" : "en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        I.PropertyChanged?.Invoke(I, new PropertyChangedEventArgs("Item[]"));
        Changed?.Invoke();
    }
}

/// <summary>Переведённая строка в XAML: <c>Text="{l:Tr Nav_Overview}"</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }
    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.I, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
