using System.IO;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Xps;
using System.Windows.Xps.Packaging;
using LaboratoryManagement.Desktop.Common;
using LaboratoryManagement.Application.Services;
using Microsoft.Win32;

namespace LaboratoryManagement.Desktop.Views;

public partial class DocumentPreviewWindow : Window
{
    private readonly Func<FixedDocument> _builder;
    private readonly string _title;
    private readonly Action? _onPrinted;
    private readonly ReportModel? _reportModel;
    private bool _initializing = true;

    public DocumentPreviewWindow(Func<FixedDocument> builder, string title, Action? onPrinted = null, ReportModel? reportModel = null)
    {
        InitializeComponent();
        SetResourceReference(StyleProperty, typeof(Window));
        _builder = builder; _title = title; _onPrinted = onPrinted; _reportModel = reportModel;
        Title = title;
        if (reportModel != null)
        {
            PaperModeLabel.Visibility = Visibility.Visible;
            PaperMode.Visibility = Visibility.Visible;
            PaperMode.SelectedIndex = reportModel.UsePreprintedPad ? 1 : 0;
        }
        Viewer.Document = builder();
        _initializing = false;
    }

    private void PaperMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _reportModel == null || PaperMode.SelectedIndex < 0) return;
        _reportModel.UsePreprintedPad = PaperMode.SelectedIndex == 1;
        Viewer.Document = _builder();
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new PrintDialog();
            if (dlg.ShowDialog() != true) return;
            var doc = _builder(); // fresh copy: a document already shown in the viewer cannot be re-parented
            dlg.PrintDocument(doc.DocumentPaginator, _title);
            _onPrinted?.Invoke();
        }
        catch (Exception ex) { Ui.HandleException(ex); }
    }

    private void Xps_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new SaveFileDialog { Filter = "XPS document (*.xps)|*.xps", FileName = _title.Replace(' ', '_') + ".xps" };
            if (dlg.ShowDialog() != true) return;
            if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
            var doc = _builder();
            using var xps = new XpsDocument(dlg.FileName, FileAccess.ReadWrite);
            var writer = XpsDocument.CreateXpsDocumentWriter(xps);
            writer.Write(doc.DocumentPaginator);
            Ui.Info("Saved to " + dlg.FileName);
        }
        catch (Exception ex) { Ui.HandleException(ex); }
    }
}
