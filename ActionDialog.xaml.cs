using System.Windows;
using System.Windows.Automation;

namespace ChatGPTDesktop;

// Focus the safe choice first. Only the explicit confirmation button accepts the action.
public partial class ActionDialog : Window
{
    private ActionDialog(Window owner, string title, string description, string dismiss)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        Description.Text = description;
        AutomationProperties.SetHelpText(this, description);
        Dismiss.Content = dismiss;
        SourceInitialized += (_, _) => NativeWindowStyle.Apply(this);
        WindowSettings.FitToWorkArea(this);
    }

    internal static bool Ask(Window owner, string title, string description, string action,
        string dismiss = "Cancel", bool destructive = false)
    {
        var dialog = new ActionDialog(owner, title, description, dismiss);
        dialog.Confirm.Content = action;
        if (destructive) dialog.Confirm.SetResourceReference(StyleProperty, "DialogDanger");
        return dialog.ShowDialog() == true;
    }

    internal static void Inform(Window owner, string title, string description)
    {
        var dialog = new ActionDialog(owner, title, description, "OK");
        dialog.Confirm.Visibility = Visibility.Collapsed;
        dialog.ShowDialog();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
