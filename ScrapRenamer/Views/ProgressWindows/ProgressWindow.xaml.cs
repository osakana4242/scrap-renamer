using System.Diagnostics;
using System.Windows;
using ScrapRenamer.Common;

namespace ScrapRenamer.Views.ProgressWindows;

public sealed partial class ProgressWindow : Window {

	readonly ProgressContext _context;
	readonly Task _task;

	public ProgressWindow(ProgressContext context, Task task) {
		InitializeComponent();
		ThemeManager.Add(this);
		_context = context;
		_task = task;
		Loaded += OnLoaded;
	}

	protected override void OnClosed(EventArgs e) {
		if (!_task.IsCompleted) {
			// 閉じる、キャンセルボタンによるキャンセル
			_context.cts.Cancel();
		}
		base.OnClosed(e);
	}

	// 100ms 置きにステータスを更新する
	// ここで発生する例外は ShowDialog 呼び出し側で処理する
	async void OnLoaded(object sender, RoutedEventArgs args) {
		Title = _context.report.text;
		while (!_task.IsCompleted) {
			Debug.Print($"Poling...");
			Title = _context.report.text;
			ProgressBar.IsIndeterminate = _context.report.progressMax == 0;
			ProgressBar.Value = _context.report.progressCount;
			ProgressBar.Maximum = _context.report.progressMax;

			await Task.Delay(ProgressContext.IntervalMsec);
		}
		Title = _context.report.text;
		ProgressBar.IsIndeterminate = _context.report.progressMax == 0;
		ProgressBar.Value = _context.report.progressCount;
		ProgressBar.Maximum = _context.report.progressMax;
		
		await Task.Delay(ProgressContext.LastDelayMsec);
		Close();
	}

	void OnCancelClick(object sender, RoutedEventArgs e) {
		Close();
	}
}
