using System.Windows;
using DBExplorer.Models;
using DBExplorer.ViewModels;

namespace DBExplorer.Views;

public partial class ConfigWindow : Window
{
    public ConfigViewModel ViewModel { get; }
    public AppConfig? ResultConfig { get; private set; }

    public ConfigWindow(AppConfig currentConfig)
    {
        InitializeComponent();
        ViewModel = new ConfigViewModel(currentConfig);
        DataContext = ViewModel;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ResultConfig = ViewModel.BuildConfig();
        DialogResult = true;
        Close();
    }
}
