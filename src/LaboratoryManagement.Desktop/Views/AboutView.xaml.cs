using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;
using LaboratoryManagement.Desktop.Common;

namespace LaboratoryManagement.Desktop.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
    }

    private void Website_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }
        catch (Exception ex)
        {
            Ui.HandleException(ex);
        }
    }
}
