using Fortrek.Core.Model;

namespace Fortrek.App.ViewModels;

public sealed record Option<T>(string Name, T Value)
{
    public override string ToString() => Name;
}

public enum ButtonChoiceKind { Simple, Media, Shortcut, Macro }

/// <summary>An entry of the button-function list. Media presets and shortcuts are written as key combos (type 5).</summary>
public sealed record ButtonChoice(string Name, ButtonAction Action, ButtonChoiceKind Kind = ButtonChoiceKind.Simple, KeyCombo? Preset = null)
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

    /// <summary>0 is "off" (0xA7 = 0); 1..6 are the effect numbers stored at 0xA0.</summary>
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

    /// <summary>High-performance mode duration, units of 10 s (the options the vendor UI shows).</summary>
    public static readonly Option<byte>[] HighPerformanceTimes =
    [
        new("30 s", 3), new("1 min", 6), new("2 min", 12), new("5 min", 30), new("10 min", 60), new("15 min", 90),
    ];

    public static readonly ButtonChoice[] ButtonActions = BuildButtonActions();

    private static ButtonChoice[] BuildButtonActions()
    {
        var list = new List<ButtonChoice>
        {
            new("Clique esquerdo", ButtonAction.Left),
            new("Clique direito", ButtonAction.Right),
            new("Clique do scroll", ButtonAction.Middle),
            new("Voltar", ButtonAction.Back),
            new("Avançar", ButtonAction.Forward),
            new("DPI: ciclo", ButtonAction.DpiLoop),
            new("DPI +", ButtonAction.DpiUp),
            new("DPI −", ButtonAction.DpiDown),
            new("Rolar para cima", ButtonAction.ScrollUp),
            new("Rolar para baixo", ButtonAction.ScrollDown),
            new("Rolar para a esquerda", ButtonAction.ScrollLeft),
            new("Rolar para a direita", ButtonAction.ScrollRight),
            new("Trocar taxa de atualização", ButtonAction.RateSwitch),
            new("Trocar perfil do mouse", ButtonAction.ProfileSwitch),
            new("Luz: liga/desliga tudo", ButtonAction.LightToggleAll),
            new("Luz: indicador de DPI", ButtonAction.LightToggleDpi),
            new("Luz: logo", ButtonAction.LightToggleLogo),
            new("Luz: faixa de LED", ButtonAction.LightToggleStrip),
            new("Atalho de teclado…", ButtonAction.Combo, ButtonChoiceKind.Shortcut),
            new("Macro…", ButtonAction.Macro(0, 1), ButtonChoiceKind.Macro),
        };
        foreach (var u in KeyNames.ConsumerUsages)
            list.Add(new($"Mídia: {KeyNames.ConsumerName(u)}", ButtonAction.Combo, ButtonChoiceKind.Media,
                new KeyCombo([new KeyStroke(KeyKind.Consumer, u)])));
        list.Add(new("Desativar", ButtonAction.Disabled));
        return [.. list];
    }

    public static Option<T> Nearest<T>(Option<T>[] list, T value, Func<T, double> metric) =>
        list.MinBy(o => Math.Abs(metric(o.Value) - metric(value)))!;
}
