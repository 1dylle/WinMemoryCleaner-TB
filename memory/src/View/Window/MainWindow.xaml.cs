using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace WinMemoryCleaner
{
    /// <summary>Memory dashboard and its on-demand settings surface.</summary>
    public partial class MainWindow : View
    {
        private readonly MainViewModel _viewModel;

        /// <summary>Creates the dashboard.</summary>
        public MainWindow()
        {
            InitializeComponent();
            _viewModel = DataContext as MainViewModel;
            if (_viewModel != null)
            {
                _viewModel.OnLanguageChangeCompleted += Refresh;
                _viewModel.OnOptimizeCommandCompleted += OnOptimizeCommandCompleted;
            }
            Loaded += (s, e) => Optimize.Focus();
            IsVisibleChanged += OnWindowVisibleChanged;
        }

        internal void ShowHome()
        {
            SwitchPage(false);
        }

        private void SwitchPage(bool settings)
        {
            if (settings && SettingsHost.Content == null)
                SettingsHost.Content = new SettingsPanel();

            HomePanel.Visibility = Brand.Visibility = CompactButton.Visibility =
                settings ? Visibility.Collapsed : Visibility.Visible;
            SettingsHost.Visibility = BackHeader.Visibility =
                settings ? Visibility.Visible : Visibility.Collapsed;
            if (settings)
            {
                // A compact window can be near the bottom of a high-DPI monitor.
                var source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null && ShowInTaskbar)
                {
                    var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                    var transform = source.CompositionTarget.TransformFromDevice;
                    var bottom = transform.Transform(new Point(area.Left, area.Bottom)).Y;
                    var top = transform.Transform(new Point(area.Left, area.Top)).Y;
                    var panel = (SettingsPanel)SettingsHost.Content;
                    panel.TabBody.Height = Math.Max(120, Math.Min(408, bottom - top - 150));
                    UpdateLayout();
                    if (Top + Frame.ActualHeight > bottom)
                        Top = Math.Max(top, bottom - Frame.ActualHeight);
                }
                BackButton.Focus();
            }
            else
                Optimize.Focus();
        }

        private void OnSettings(object sender, RoutedEventArgs e)
        {
            SwitchPage(true);
        }

        private void OnBack(object sender, RoutedEventArgs e)
        {
            ShowHome();
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !SettingsHost.IsVisible)
                return;
            var combo = Keyboard.FocusedElement as ComboBox;
            if (combo != null && combo.IsDropDownOpen)
                return;

            ShowHome();
            e.Handled = true;
        }

        private void OnTitleDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void OnCloseButtonClick(object sender, RoutedEventArgs e)
        {
            App.Shutdown();
        }

        private void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
        }

        private void OnMinimizeButtonClick(object sender, RoutedEventArgs e)
        {
            if (Settings.CloseToTheNotificationArea)
                HideToTray();
            else
                WindowState = WindowState.Minimized;
        }

        private void OnCompactModeButtonClick(object sender, RoutedEventArgs e)
        {
            _viewModel.CompactMode = !_viewModel.CompactMode;
            Optimize.Focus();
        }

        private void OnHelpButtonClick(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var menu = (ContextMenu)button.Resources["HelpContextMenu"];
            menu.DataContext = DataContext;
            menu.Placement = PlacementMode.Bottom;
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }

        private void OnOptimizeCommandCompleted()
        {
            if (Settings.CloseAfterOptimization)
            {
                if (Settings.CloseToTheNotificationArea)
                    HideToTray();
                else
                    App.Shutdown();
            }
            else if (HomePanel.IsVisible)
                Optimize.Focus();
        }

        private void OnResetSettingsToDefaultConfigurationClick(object sender, RoutedEventArgs e)
        {
            var dialog = new MessageDialog(this, Localizer.String.ResetConfirmation, Enums.Dialog.Button.No, Enums.Dialog.Button.Yes);
            if (dialog.ShowDialog() == true && _viewModel.ResetSettingsToDefaultConfigurationCommand.CanExecute(null))
                _viewModel.ResetSettingsToDefaultConfigurationCommand.Execute(null);
        }

        private void OnWindowVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            foreach (var window in OwnedWindows.OfType<View>().Where(w => !w.IsDialog && w.IsLoaded))
                window.Visibility = IsVisible ? Visibility.Visible : Visibility.Hidden;
        }
    }
}
