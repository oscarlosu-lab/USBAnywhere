using Avalonia.Controls;
using USBAnywhere.Linux.ViewModels;

namespace USBAnywhere.Linux.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
        : this(new MainViewModel())
    {
    }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
