using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DTrackMcp.Manager.Core.ViewModels;

namespace DTrackMcp.Manager.Views;

/// <summary>Setup wizard and "Discover products": Connection, Products, one step per product, Summary.</summary>
public partial class ProductDiscoveryView : UserControl
{
    private SetupWizardViewModel? _vm;

    public ProductDiscoveryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
        }

        _vm = DataContext as SetupWizardViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
        }

        KeyBox.Clear();
    }

    // The API key goes from the PasswordBox straight into the view model, never through a binding;
    // the box is cleared once the view model has stored and dropped it.
    private void OnKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && _vm.ApiKey != KeyBox.Password)
        {
            _vm.ApiKey = KeyBox.Password;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is not null && _vm.ApiKey.Length == 0 && KeyBox.Password.Length > 0
            && (e.PropertyName is null or "" or nameof(SetupWizardViewModel.ApiKey) or nameof(SetupWizardViewModel.Step)))
        {
            KeyBox.Clear();
        }
    }
}
