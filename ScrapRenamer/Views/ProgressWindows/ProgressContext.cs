using System.Diagnostics;
using System.Windows;

namespace ScrapRenamer.Views.ProgressWindows;

// 進捗表示の流れ
public class ProgressContext : IDisposable {

	// 表示を開始するまでの遅延時間
	public const int FirstDelayMsec = 200;
	// 進捗の更新間隔
	public const int IntervalMsec = 100;
	// 表示終了までの遅延時間
	public const int LastDelayMsec = 200;

	public readonly ProgressReport report;
	public readonly CancellationTokenSource cts;
	public readonly Window owner;

	ProgressWindow? _frontWindow;

	// InvokeAsync中か
	bool _isInvoking;

	// タスク内で確認ダイアログなどを表示する場合は、ProgressWindowContext.FrontWindow を使って親ウィンドウを指定する
	public Window FrontWindow => _frontWindow ?? owner;

	public ProgressContext(Window owner) {
		this.owner = owner;
		report = new ProgressReport();
		cts = new CancellationTokenSource();
	}

	public void Dispose() {
		cts.Dispose();
	}

	// タスクの終了を待つ
	// 一定時間経過してもタスクが終わらない場合は進行状況の表示をする
	public async Task Show(Task task) {
		try {
			owner.IsEnabled = false;
			await Task.Delay(FirstDelayMsec, cts.Token);

			// タスク側のUI処理を待つ
			while (_isInvoking) {
				await Task.Delay(IntervalMsec, cts.Token);
			}

			Debug.Print($"ProgressWindow5, " + task.IsCompleted);
			if (!task.IsCompleted) {
				var wnd = new ProgressWindow(this, task);
				_frontWindow = wnd;
				try {
					wnd.Owner = owner;
					wnd.ShowDialog();
				} finally {
					wnd.Close();
				}
			}
			await task;
		} finally {
			Debug.Print($"ProgressWindow6");
			owner.IsEnabled = true;
			Debug.Print($"ProgressWindow7");
		}
	}

	// タスクの終了を待つ
	// 一定時間経過してもタスクが終わらない場合は進行状況の表示をする
	public async Task<T> Show<T>(Task<T> task) {
		await Show((Task)task);
		return await task;
	}

	// UI スレッドで action を実行する
	public async Task InvokeAsync(Action action) {
		_isInvoking = true;
		await owner.Dispatcher.InvokeAsync(() => {
			action();
			_isInvoking = false;
		});
	}


}
