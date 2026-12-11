using System.Windows;

namespace CloudFileManage.Wpf;

/// <summary>Explains the window and its safety rules. Opened with F1 or the help button, without blocking the main window.</summary>
public partial class HelpWindow : Window
{
    public HelpWindow() => InitializeComponent();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
