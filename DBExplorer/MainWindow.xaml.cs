using System.Windows;
using DBExplorer.Models;
using DBExplorer.ViewModels;
using DBExplorer.Views;

namespace DBExplorer;

public partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }

    public MainWindow()
    {
        InitializeComponent();
        ViewModel = new MainViewModel();
        DataContext = ViewModel;

        ViewModel.OpenConfigRequested += OnOpenConfigRequested;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
    }

    private async void OnOpenConfigRequested()
    {
        var dialog = new ConfigWindow(ViewModel.Config)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && dialog.ResultConfig is not null)
        {
            await ViewModel.ApplyConfigAsync(dialog.ResultConfig);
        }
    }

    private async void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FileTreeNode node && !node.IsFolder)
        {
            await ViewModel.SelectTreeNodeAsync(node);
        }
    }
}
