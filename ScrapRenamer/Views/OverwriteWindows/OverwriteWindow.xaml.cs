namespace ScrapRenamer.Views.OverwriteWindows;

using System.Windows;
using ScrapRenamer.Common;

public partial class OverwriteWindow : Window {
	public OverwriteWindowResult Result { get; private set; }

	public OverwriteWindow(string overwritePath, string beforeFilePath, string afterFilePath) {
		InitializeComponent();
		ThemeManager.Add(this);
		MessageTextBox.Text = string.Format(
			ScrapRenamer.Localization.Strings.Strings.OverwriteWindow_Message,
			overwritePath,
			beforeFilePath,
			afterFilePath);
	}
	protected override void OnContentRendered(EventArgs e) {
		base.OnContentRendered(e);
		SkipAllButton.Focus();
	}

	void OnOverwriteClicked(object sender, RoutedEventArgs e) {
		Result = OverwriteWindowResult.Overwrite;
		DialogResult = true;
	}

	void OnOverwriteAllClicked(object sender, RoutedEventArgs e) {
		Result = OverwriteWindowResult.OverwriteAll;
		DialogResult = true;
	}

	void OnSkipClicked(object sender, RoutedEventArgs e) {
		Result = OverwriteWindowResult.Skip;
		DialogResult = true;
	}

	void OnSkipAllClicked(object sender, RoutedEventArgs e) {
		Result = OverwriteWindowResult.SkipAll;
		DialogResult = true;
	}

	void OnCancelClicked(object sender, RoutedEventArgs e) {
		Result = OverwriteWindowResult.Cancel;
		DialogResult = false;
	}
}
