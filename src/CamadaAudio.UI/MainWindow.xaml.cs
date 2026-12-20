using System.Windows;
using CamadaAudio.UI.ViewModels;

namespace CamadaAudio.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }
    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e) => _viewModel.Dispose();
}
