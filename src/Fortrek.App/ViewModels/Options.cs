using Fortrek.Core.Model;

namespace Fortrek.App.ViewModels;

public sealed record Option<T>(string Name, T Value)
{
    public override string ToString() => Name;
}

/// <summary>Static choice lists (names taken from the original driver's Portuguese UI).</summary>
public static class Choices
{
    public static readonly Option<ReportRate>[] ReportRates =
    [
        new("125", ReportRate.Hz125),
        new("250", ReportRate.Hz250),
        new("500", ReportRate.Hz500),
        new("1000", ReportRate.Hz1000),
        new("2000", ReportRate.Hz2000),
        new("4000", ReportRate.Hz4000),
    ];

    public static readonly Option<byte>[] LiftOff =
    [
        new("0,7 mm", 3),
        new("1 mm", 1),
        new("2 mm", 2),
    ];

    public static readonly Option<byte>[] LightModes =
    [
        new("Desligado", 0),
        new("Corrente arco-íris", 1),
        new("Respiração de cor única", 2),
        new("Arco-íris sólido", 3),
        new("Neon", 4),
        new("Arco-íris piscante", 5),
        new("Colorido", 6),
    ];

    public static readonly Option<byte>[] DpiLightModes =
    [
        new("Desligado", 0),
        new("Estável", 1),
        new("Respirando", 2),
    ];

    /// <summary>Values in units of 10 s.</summary>
    public static readonly Option<byte>[] SleepTimes =
    [
        new("10 s", 1), new("30 s", 3), new("1 min", 6), new("5 min", 30), new("10 min", 60), new("15 min", 90),
        new("20 min", 120), new("25 min", 150), new("30 min", 180), new("35 min", 210), new("40 min", 240),
    ];

    public static readonly Option<byte>[] LightOffTimes =
    [
        new("30 s", 3), new("1 min", 6), new("2 min", 12), new("5 min", 30), new("10 min", 60), new("15 min", 90),
        new("25 min", 150), new("30 min", 180), new("35 min", 210), new("40 min", 240),
    ];

    public static readonly Option<ButtonAction>[] ButtonActions =
    [
        new("Clique esquerdo", ButtonAction.Left),
        new("Clique direito", ButtonAction.Right),
        new("Clique do scroll", ButtonAction.Middle),
        new("Voltar", ButtonAction.Back),
        new("Avançar", ButtonAction.Forward),
        new("DPI: ciclo", ButtonAction.DpiLoop),
        new("DPI +", ButtonAction.DpiUp),
        new("DPI −", ButtonAction.DpiDown),
        new("Luz liga/desliga", ButtonAction.LightToggle),
        new("Mídia: reproduzir/pausar", ButtonAction.Media(0xCD)),
        new("Mídia: próxima faixa", ButtonAction.Media(0xB5)),
        new("Mídia: faixa anterior", ButtonAction.Media(0xB6)),
        new("Mídia: parar", ButtonAction.Media(0xB7)),
        new("Mídia: mudo", ButtonAction.Media(0xE2)),
        new("Mídia: aumentar volume", ButtonAction.Media(0xE9)),
        new("Mídia: abaixar volume", ButtonAction.Media(0xEA)),
        new("Desativar", ButtonAction.Disabled),
    ];

    public static Option<T> Nearest<T>(Option<T>[] list, T value, Func<T, double> metric) =>
        list.MinBy(o => Math.Abs(metric(o.Value) - metric(value)))!;
}
