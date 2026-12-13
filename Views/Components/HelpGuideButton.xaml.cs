using System;
using System.Windows;
using System.Windows.Controls;

namespace SihyuPOSPayroll.Views.Components
{
    public partial class HelpGuideButton : UserControl
    {
        public event RoutedEventHandler? HelpClicked;

        public HelpGuideButton() => InitializeComponent();

        private void Button_Click(object sender, RoutedEventArgs e)
            => HelpClicked?.Invoke(this, e);
    }
}
