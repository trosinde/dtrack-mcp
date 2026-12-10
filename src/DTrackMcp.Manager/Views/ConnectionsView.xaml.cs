using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DTrackMcp.Manager.Core.ViewModels;

namespace DTrackMcp.Manager.Views;

public partial class ConnectionsView : UserControl
{
    private ConnectionsViewModel? _vm;

    public ConnectionsView()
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

        _vm = DataContext as ConnectionsViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
        }

        KeyBox.Clear();
    }

    // The API key never travels through a binding: it goes from the PasswordBox into the view model and
    // the box is cleared as soon as the view model drops it (after save or on another selection).
    private void OnKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && _vm.NewApiKey != KeyBox.Password)
        {
            _vm.NewApiKey = KeyBox.Password;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConnectionsViewModel.NewApiKey) or nameof(ConnectionsViewModel.ReplacingKey)
            && _vm is not null && _vm.NewApiKey.Length == 0 && KeyBox.Password.Length > 0)
        {
            KeyBox.Clear();
        }
    }
}
