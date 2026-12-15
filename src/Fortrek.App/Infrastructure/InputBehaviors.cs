using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Fortrek.App.Infrastructure;

public static class InputBehaviors
{
    /// <summary>
    /// Pushes a TextBox value to its source when Enter is pressed or focus leaves (bindings on these boxes use
    /// UpdateSourceTrigger=LostFocus, so typing alone does not apply half-typed values).
    /// </summary>
    public static readonly AttachedProperty<bool> CommitOnEnterProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("CommitOnEnter", typeof(InputBehaviors));

    public static bool GetCommitOnEnter(TextBox t) => t.GetValue(CommitOnEnterProperty);
    public static void SetCommitOnEnter(TextBox t, bool value) => t.SetValue(CommitOnEnterProperty, value);

    static InputBehaviors()
    {
        CommitOnEnterProperty.Changed.AddClassHandler<TextBox>((tb, e) =>
        {
            tb.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            if (e.NewValue is true) tb.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        });
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox tb) return;
        Avalonia.Data.BindingOperations.GetBindingExpressionBase(tb, TextBox.TextProperty)?.UpdateSource();
        tb.SelectAll();
        e.Handled = true;
    }
}
