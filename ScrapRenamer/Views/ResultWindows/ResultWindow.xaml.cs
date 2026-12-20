using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using ScrapRenamer.Common;

namespace ScrapRenamer.Views.ResultWindows;

public partial class ResultWindow : Window {

	public ResultWindow(string text) {
		InitializeComponent();
		ThemeManager.Add(this);
		ResultTextBox.Text = text;
	}

	void OnOkClick(
		object sender,
		RoutedEventArgs e) {
		Close();
	}

	private void OnRequestNavigate(
		object sender,
		RequestNavigateEventArgs e) {
		Process.Start(new ProcessStartInfo {
			FileName = e.Uri.AbsoluteUri,
			UseShellExecute = true,
		});

		e.Handled = true;
	}
}
