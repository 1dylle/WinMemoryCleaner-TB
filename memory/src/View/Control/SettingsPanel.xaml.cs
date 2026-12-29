using System;
using System.Windows.Controls;

namespace WinMemoryCleaner
{
    /// <summary>Constructed only when the user opens settings.</summary>
    public partial class SettingsPanel : UserControl
    {
        /// <summary>Creates the settings surface.</summary>
        public SettingsPanel()
        {
            InitializeComponent();
        }

        private void OnProcessesDropDownOpened(object sender, EventArgs e)
        {
            var model = DataContext as MainViewModel;
            if (model != null)
                Processes.ItemsSource = model.Processes;
        }
    }
}
