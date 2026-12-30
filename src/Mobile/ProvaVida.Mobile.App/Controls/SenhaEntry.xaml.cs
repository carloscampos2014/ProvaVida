using System.Windows.Input;

namespace ProvaVida.Mobile.App.Controls;

/// <summary>
/// Campo de senha reutilizável com botão de olho para
/// revelar/ocultar o texto digitado. Começa sempre
/// oculto; cada instância alterna de forma independente,
/// sem limpar o texto nem perder o binding.
/// </summary>
public partial class SenhaEntry : ContentView
{
    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(
            nameof(Text),
            typeof(string),
            typeof(SenhaEntry),
            defaultValue: string.Empty,
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly BindableProperty PlaceholderProperty =
        BindableProperty.Create(
            nameof(Placeholder),
            typeof(string),
            typeof(SenhaEntry),
            defaultValue: string.Empty);

    public static readonly BindableProperty PlaceholderColorProperty =
        BindableProperty.Create(
            nameof(PlaceholderColor),
            typeof(Color),
            typeof(SenhaEntry));

    public static readonly BindableProperty TextColorProperty =
        BindableProperty.Create(
            nameof(TextColor),
            typeof(Color),
            typeof(SenhaEntry));

    public static readonly BindableProperty FontSizeProperty =
        BindableProperty.Create(
            nameof(FontSize),
            typeof(double),
            typeof(SenhaEntry),
            defaultValue: 14d);

    public static readonly BindableProperty ReturnTypeProperty =
        BindableProperty.Create(
            nameof(ReturnType),
            typeof(ReturnType),
            typeof(SenhaEntry),
            defaultValue: ReturnType.Default);

    public static readonly BindableProperty ReturnCommandProperty =
        BindableProperty.Create(
            nameof(ReturnCommand),
            typeof(ICommand),
            typeof(SenhaEntry));

    public static readonly BindableProperty HintProperty =
        BindableProperty.Create(
            nameof(Hint),
            typeof(string),
            typeof(SenhaEntry),
            defaultValue: "Campo de senha");

    public SenhaEntry()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    public Color? PlaceholderColor
    {
        get => (Color?)GetValue(PlaceholderColorProperty);
        set => SetValue(PlaceholderColorProperty, value);
    }

    public Color? TextColor
    {
        get => (Color?)GetValue(TextColorProperty);
        set => SetValue(TextColorProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public ReturnType ReturnType
    {
        get => (ReturnType)GetValue(ReturnTypeProperty);
        set => SetValue(ReturnTypeProperty, value);
    }

    public ICommand? ReturnCommand
    {
        get => (ICommand?)GetValue(ReturnCommandProperty);
        set => SetValue(ReturnCommandProperty, value);
    }

    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    private void OnOlhoClicked(object? sender, EventArgs e)
    {
        CampoSenha.IsPassword = !CampoSenha.IsPassword;
        BotaoOlho.Text = CampoSenha.IsPassword ? "👁" : "🙈";
        SemanticProperties.SetDescription(
            BotaoOlho,
            CampoSenha.IsPassword ? "Mostrar senha" : "Ocultar senha");
    }
}
