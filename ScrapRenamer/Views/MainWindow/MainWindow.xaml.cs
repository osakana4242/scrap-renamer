using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using ScrapRenamer.Common;
using ScrapRenamer.Lib.MiniJSON;
using ScrapRenamer.Views.ProgressWindow;

namespace ScrapRenamer.Views.MainWindow;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window {
	static bool s_isDebug =
#if DEBUG
		true;
#else
		false;
#endif
	static bool s_openDevToolsWindow = true;

	Commands _commands;

	readonly Editor _editor;
	LineContainer _lineContainer;
	// 起動一発目のファイル
	string[] _startupPaths = Array.Empty<string>();
	// 起動一発目のファイルオープン
	bool _needsStartupFileOpen;
	State _state;


	internal LineContainer LineContainer => _lineContainer;



	public MainWindow(string[] args) {
		SetState(State.Startup_WindowLoading);
		InitializeComponent();
		ThemeManager.Add(this);
		_startupPaths = args;
		_needsStartupFileOpen = 0 < args.Length;
		_editor = new Editor(this);
		_lineContainer = new(Settings.Instance.renameMode.Value);

		Loaded += MainWindow_Loaded;
	}

	void SetState(State state) {
		Debug.Print($"SetState, {_state} to {state}");
		_state = state;
	}

	void UpdateTheme() {
		if (!_editor.Loaded) return;
		_editor.SetTheme(Settings.Instance.themeProp.Value.MonacoEditorTheme);
	}

	void CloseMenuAndFocusParent(MenuItem menuItem) {
		var parentMenuItem = WpfUtil.FindParent<MenuItem>(menuItem);

		menuItem.IsSubmenuOpen = false;

		if (parentMenuItem != null) {
			parentMenuItem.Focus();
			return;
		}

		EditorView.Focus();
	}

	async void MainWindow_Loaded(object sender, RoutedEventArgs e) {
		try {
			if (_state != State.Startup_WindowLoading) {
				Debug.Fail($"MainWindow_Loaded, state: {_state}");
				return;
			}
			SetState(State.Startup_Preparing);
			// 外部のイベント登録
			Settings.Instance.themeProp.OnChanged += OnThemeChanged;
			Settings.Instance.fontFamilyProp.OnChanged += OnFontFamilyChanged;
			Settings.Instance.fontSizeProp.OnChanged += OnFontSizeChanged;
			Settings.Instance.renameMode.OnChanged += OnRenameModeChanged;
			Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
			Closed += (_, _) => {
				Settings.Instance.themeProp.OnChanged -= OnThemeChanged;
				Settings.Instance.fontFamilyProp.OnChanged -= OnFontFamilyChanged;
				Settings.Instance.fontSizeProp.OnChanged -= OnFontSizeChanged;
				Settings.Instance.renameMode.OnChanged -= OnRenameModeChanged;
				Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
			};

			// コマンドの作成
			_commands.quit = new MyCommand(_ => Quit());
			_commands.openAbout = new MyCommand(_ => OpenAbout());
			_commands.openSettings = new MyCommand(_ => OpenSettings());
			_commands.openFile = new MyCommand(_ => OpenFileDialog());
			_commands.apply = new MyCommand(_ => Apply());
			_commands.clear = new MyCommand(_ => Clear());
			_commands.sort = new MyCommand(_ => Sort());
			_commands.reset = new MyCommand(_ => Reset());

			// コマンド、キーの割り当て
			Menu_OpenAbout.Command = _commands.openAbout;
			Menu_OpenSettings.Command = _commands.openSettings;
			Menu_Quit.Command = _commands.quit;
			{
				var gesture = new KeyGesture(Key.S, ModifierKeys.Control);
				var keyBinding = new KeyBinding(_commands.apply, gesture);
				InputBindings.Add(keyBinding);

				ApplyButton.Command = _commands.apply;
				ApplyButton.ToolTip = gesture.GetDisplayStringForCulture(System.Globalization.CultureInfo.CurrentCulture);
			}
			ResetButton.Command = _commands.reset;
			ClearButton.Command = _commands.clear;
			SortButton.Command = _commands.sort;

			foreach (var mode in RenameModeUtil.Values) {
				var item = new MenuItem {
					Header = mode.GetDisplayName(),
					Tag = mode,
					IsCheckable = true,
				};
				item.Click += OnRenameModeMenuClick;
				RenameModeMenu.Items.Add(item);
			}

			OnRenameModeChanged(Settings.Instance.renameMode.Value);

			PreviewLostKeyboardFocus += Window_PreviewLostKeyboardFocus;
			PreviewGotKeyboardFocus += Window_PreviewGotKeyboardFocus;
			PreviewKeyDown += Window_PreviewKeyDown;

			DragOver += OnDragOver;
			Drop += OnDrop;

			UpdateVisibility(false);
			using var context = new ProgressContext(this);
			context.report.SetFormat(Localization.Strings.Strings.Startup_Preparing);
			var preparationTask = CreateEditorView(context.cts.Token);
// #if DEBUG
//			// ロード中にファイルがドロップされたときの挙動確認のために、
//			// ロード時間を遅延させる
//			preparationTask = Task.WhenAll(preparationTask, Task.Delay(5000, context.cts.Token));
// #endif
			while (!preparationTask.IsCompleted) {
				await Task.Delay(100, context.cts.Token);
				if (0 < _startupPaths.Length) {
					// ロード中にファイルがドロップされた場合は
					// 「ここにファイルをドロップ」の受付をやめて、
					// プログレスウィンドウを出す
					try {
						await context.Show(preparationTask);
					} catch (OperationCanceledException) {
						// 起動をキャンセルされたら終了するしかない
						Quit();
						return;
					}
				}
			}
			// task はここでは Completed だが、
			// 例外を拾うには await が必要
			await preparationTask;

			SetState(State.Ready);

			// 引数があればパスを追加する
			if (0 < _startupPaths.Length) {
				OpenFilesOrSerachDirectory(_startupPaths);
			}
		} catch (Exception ex) {
			Debug.Print($"ex: {ex}");
			var w = new ResultWindow.ResultWindow(ex.ToString()) {
				Owner = this
			};
			w.ShowDialog();
		}
	}

	async Task CreateEditorView(CancellationToken cts) {
		EditorView.DefaultBackgroundColor = Settings.Instance.themeProp.Value.IsDarkMode() ?
			System.Drawing.Color.Black :
			System.Drawing.Color.White;
		

		// Windows11の文字入力中にマウスカーソルを消す設定がオンの場合、
		// マウスカーソルが消えたままCtrl+Sすると、消えたままになってしまう。
		// この不具合を回避するために、
		// WebView2 のホスティングモードを変更する
		Environment.SetEnvironmentVariable(
			"COREWEBVIEW2_FORCED_HOSTING_MODE",
			"COREWEBVIEW2_HOSTING_MODE_WINDOW_TO_VISUAL");

		var env = await CoreWebView2Environment.CreateAsync(
				userDataFolder: Path.Combine(
					Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
					"ScrapRenamer",
					"WebView2"));

		await EditorView.EnsureCoreWebView2Async(env);

		Debug.WriteLine($"BrowserVersionString: {EditorView.CoreWebView2.Environment.BrowserVersionString}");

		EditorView.WebMessageReceived += _editor.WebMessageReceived;
		EditorView.AllowExternalDrop = true;

		// ブラウザに備わる下記の様なショーットカットキーを無効にする。エディターで拾えるようにするため。
		// 例:
		// - Ctrl+R によるリロード
		// - Ctrl+Plus, Minus によるズームインアウト
		EditorView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;


		if (s_isDebug && s_openDevToolsWindow) {
			EditorView.CoreWebView2.OpenDevToolsWindow();
		}

		var editorParams = new Dictionary<string, object>() {
				{ "isDebug", s_isDebug },
				// ja, en...
				{ "language", Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName },
				// フルパスを行末に表示するか
				{ "showFullPathInAfter", false },
				{ "theme", Settings.Instance.themeProp.Value.MonacoEditorTheme },
			};

		await EditorView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
			$$"""
				window.scrapRenamer = {{Json.Serialize(editorParams)}};
				""");

		var path = Path.Combine(
				AppContext.BaseDirectory,
				"bin",
				"Editor",
				"index.html");
		EditorView.Source = new Uri(path);

		// エディターのロード待機
		while (!_editor.Loaded) {
			await Dispatcher.Yield();
			cts.ThrowIfCancellationRequested();
		}
	}

	void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Escape) {
			var focusedElement = Keyboard.FocusedElement;
			if (null == focusedElement) {
				// Editor 内で置換ウィンドウを開いてるときに Esc を押したタイミング
				// _editor.EditorView.Focus();
				// e.Handled = true;
				Debug.Print($"A Window_PreviewKeyDown: {e}");
				return;
			}
			if (focusedElement is MenuItem menuItem) {
				CloseMenuAndFocusParent(menuItem);
				e.Handled = true;
				Debug.Print($"A Window_PreviewKeyDown: {e}, focused: {focusedElement}, type: {focusedElement.GetType().Name}, _editor.HasFocus: {_editor.HasFocus}");
				return;
			}
			Debug.Print($"C Window_PreviewKeyDown: {e}, focused: {focusedElement}, type: {focusedElement.GetType().Name}, _editor.HasFocus: {_editor.HasFocus}");
		} else if (e.Key == Key.A && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) {
			AppMenu.Focus();
			AppMenu.IsSubmenuOpen = !AppMenu.IsSubmenuOpen;
			e.Handled = true;
			Debug.Print($"Window_PreviewKeyDown: {e}");
		} else if (e.Key == Key.M && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) {
			RenameModeMenu.Focus();
			RenameModeMenu.IsSubmenuOpen = !RenameModeMenu.IsSubmenuOpen;
			e.Handled = true;
			Debug.Print($"Window_PreviewKeyDown: {e}");
		}
	}

	void Window_PreviewLostKeyboardFocus(
		object sender,
		KeyboardFocusChangedEventArgs e) {
		if (e.NewFocus is DependencyObject newFocus) {
			Debug.Print($"Window_PreviewLostKeyboardFocus: {newFocus}");
		}
	}

	void Window_PreviewGotKeyboardFocus(
		object sender,
		KeyboardFocusChangedEventArgs e) {
		if (e.NewFocus is DependencyObject newFocus) {
			Debug.Print($"Window_PreviewGotKeyboardFocus: {newFocus}");
		}
	}

	void OpenFileDialog() {
		var dialog = new Microsoft.Win32.OpenFileDialog {
			Title = "ファイルを選択",
			Multiselect = true,
			CheckFileExists = true
		};
		if (dialog.ShowDialog(this) != true) {
			return;
		}

		OpenFilesOrSerachDirectory(dialog.FileNames);
	}

	void Quit() {
		Application.Current.Shutdown();
	}

	void OnRenameModeMenuClick(
		object sender,
		RoutedEventArgs e) {
		if (sender is not MenuItem menuItem) return;
		if (menuItem.Tag is not RenameMode mode) return;
		Settings.Instance.renameMode.Value = mode;
	}

	void OpenAbout() {
		var window = new AboutWindow() {
			Owner = this
		};
		window.ShowDialog();
	}

	void OpenSettings() {
		var window = new SettingsWindow.SettingsWindow() {
			Owner = this
		};
		window.ShowDialog();
	}

	void OnUserPreferenceChanged(
		object? sender,
		Microsoft.Win32.UserPreferenceChangedEventArgs e) {
		Debug.WriteLine($"UserPreferenceChanged: {e.Category}");
		if (e.Category == Microsoft.Win32.UserPreferenceCategory.General) {
			UpdateTheme();
		}
	}

	void OnDragOver(object sender, DragEventArgs e) {
		// Debug.Print($"OnDragOver: {e}");
		if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
			e.Effects = DragDropEffects.Copy;
		} else {
			e.Effects = DragDropEffects.None;
		}

		e.Handled = true;
	}

	void OnDrop(object sender, DragEventArgs e) {
		if (!e.Data.GetDataPresent(DataFormats.FileDrop))
			return;
		Debug.Print($"OnDrop, sender: {sender}, e: {e}");
		var files = (string[])e.Data.GetData(DataFormats.FileDrop);
		OpenFilesOrSerachDirectory(files);
	}

	List<string> SearchDirectory(
		string directory,
		ProgressReport report,
		CancellationToken token) {

		List<string> entries = new List<string>();
		SearchDirectory(directory, entries, report, token);
		return entries;
	}

	void SearchDirectory(
		string directory,
		List<string> entries,
		ProgressReport report,
		CancellationToken token) {
		token.ThrowIfCancellationRequested();

		foreach (var entry in Directory.GetFileSystemEntries(directory)) {
			token.ThrowIfCancellationRequested();

			entries.Add(entry);
			report.SetFormat(Localization.Strings.Strings.FileOpenProgress_DirectorySearching, entries.Count);

			if (Directory.Exists(entry)) {
				SearchDirectory(entry, entries, report, token);
			}
		}

	}


	// 主にファイルやディレクトリがドロップされたときに呼ばれる
	// 実行時の引数から読み取ることもある
	async void OpenFilesOrSerachDirectory(string[] files) {
		// フォーカスを他のアプリ(エクスプローラーなど)からこのアプリに移す
		Activate();

		// ロードがまだ終わってない
		// ロード後にファイルを読む予約をする
		switch (_state) {
		case State.Startup_Preparing:
			Debug.Print("ロード中にドロップを検出");
			_startupPaths = _startupPaths.Concat(files).ToArray();
			_needsStartupFileOpen = true;
			UpdateVisibility(false);
			return;
		case State.Ready:
			// 通常
			break;
		default:
			Debug.Fail($"{nameof(OpenFilesOrSerachDirectory)}, 想定外の state: {_state}");
			return;
		}

		_needsStartupFileOpen = false;
		SetState(State.FilelistLoading);
		UpdateVisibility(false);

		using var context = new ProgressContext(this);

		Task<List<Line>> task;
		if (files.Length == 1 && Directory.Exists(files[0])) {
			// ディレクトリひとつのときは中を掘る
			var rootDirectory = files[0];

			// サブディレクトリが含まれるときはそれ以下を掘るか確認する
			var firstSubDirectory = Directory.EnumerateDirectories(rootDirectory).FirstOrDefault();
			var result = DirectorySearchConfirmWindow.Result.CurrentDirectory;
			if (null != firstSubDirectory) {
				var message = string.Format(Localization.Strings.Strings.DirectorySearchConfirmWindow_Message, rootDirectory);
				var confirmWnd = new DirectorySearchConfirmWindow(message) {
					Owner = this,
				};
				confirmWnd.ShowDialog();
				result = confirmWnd.GetResult();
			}
			if (result == DirectorySearchConfirmWindow.Result.Cancel) {
				return;
			}
			switch (result) {
			case DirectorySearchConfirmWindow.Result.CurrentDirectory:
				task = Task.Run<List<Line>>(() => {
					List<string> files3 = Directory.GetFileSystemEntries(rootDirectory).ToList();
					return GetLines(files3, context.report, context.cts.Token);
				});
				break;
			case DirectorySearchConfirmWindow.Result.IncludeSubdirectories:
				task = Task.Run<List<Line>>(() => {
					List<string> files2 = SearchDirectory(rootDirectory, context.report, context.cts.Token);
					return GetLines(files2, context.report, context.cts.Token);
				});
				break;
			default:
				throw new NotSupportedException($"result: {result}");
			}
		} else {
			task = Task.Run(() => {
				return GetLines(files, context.report, context.cts.Token);
			});
		}

		try {
			var lines = await context.Show(task);

			if (Settings.Instance.sortOnAdd.Value) {
				_lineContainer.Sort(Settings.Instance.sortType.Value);
			}

			_editor.SetLines();
			UpdateVisibility(false);
			SetState(State.Ready);
			EditorView.Focus();
		} catch (OperationCanceledException) {
			// キャンセルはスルー
		} catch (Exception ex) {
			// エラーダイアログ
			Debug.Print($"ex: {ex}");
			var resultWnd = new ResultWindow.ResultWindow(string.Format(Localization.Strings.Strings.Error_DirectorySearchFailed, ex.Message)) {
				Owner = this
			};
			resultWnd.ShowDialog();
		} finally {
			SetState(State.Ready);
		}
	}

	List<Line> GetLines(IReadOnlyList<string> files, ProgressReport report, CancellationToken cancellationToken) {
		List<Line> lines = new List<Line>();
		foreach (var file in files) {
			cancellationToken.ThrowIfCancellationRequested();
			//Debug.WriteLine(file);
			var line = new Line(file, Settings.Instance.renameMode.Value);
			if (!_lineContainer.Add(line))
				continue;
			lines.Add(line);
			report.SetFormat(Localization.Strings.Strings.FileOpenProgress_FileChecking, lines.Count);
		}
		return lines;
	}

	async Task SyncTextFromEditorAsync() {
		var text = await _editor.GetTextAsync();
		string[] editedLines = null == text ?
			new string[] {} :
			text.Split('\n').ToArray();

		for (int i = 0; i < editedLines.Length; i++) {
			if (_lineContainer.Lines.Count <= i)
				break;
			var line = _lineContainer.Lines[i];
			line.editedLine = editedLines[i];
		}
	}

	// リネーム実行
	async void Apply() {
		await SyncTextFromEditorAsync();

		try {
			using var context = new ProgressContext(this);
			var task = Task.Run(async () => {
				await _lineContainer.Apply(context);
			});
			await context.Show(task);
		} catch (OperationCanceledException) {
			// キャンセルはスルー
		} catch (Exception ex) {
			// エラーダイアログ
			Debug.Print($"ex: {ex}");
			var resultWnd = new ResultWindow.ResultWindow(string.Format(Localization.Strings.Strings.Error_DirectorySearchFailed, ex.Message)) {
				Owner = this
			};
			resultWnd.ShowDialog();
		}

		var lines = _lineContainer.Lines.
			Select((elem, i) => new {index = i, elem}).
			Where((elem) => elem.elem.processed).ToList();
		var errorLines = lines.Where(i => "" != i.elem.Error).ToList();
		var successLines = lines.Where(i => "" == i.elem.Error).ToList();
		if (0 < errorLines.Count) {
			var doc = new FlowDocument();

			if (0 < errorLines.Count) {
				{
					var p = CreateParagraph();
					p.Foreground = Brushes.Red;
					// $"⛔{errorLines.Count} 件のリネームに失敗しました";
					var s = string.Format(
						Localization.Strings.Strings.RenameErrorDiloag_Summary,
						errorLines.Count);
					p.Inlines.Add(new Run(s));
					doc.Blocks.Add(p);
				}

				foreach (var line in errorLines) {
					// AddParagraph(doc, $"行 {line.index}: ⛔失敗 {System.IO.Path.GetFileName(line.elem.origPath)} → {line.elem.editedLine}");
					AddParagraph(doc, string.Format(
						Localization.Strings.Strings.RenameErrorDiloag_Line,
						line.index,
						System.IO.Path.GetFileName(line.elem.origPath),
						line.elem.editedLine));

					// AddParagraph(doc, $"フルパス: {line.elem.origPath}");
					AddParagraph(doc, string.Format(
						Localization.Strings.Strings.RenameErrorDiloag_FullPath,
						line.elem.origPath));

					// AddParagraph(doc, $"理由: {line.elem.Error}");
					AddParagraph(doc, string.Format(
						Localization.Strings.Strings.RenameErrorDiloag_Reason,
						line.elem.Error));

					AddParagraph(doc, $"");
				}
				AddParagraph(doc, "");
			}

			// {
			// 	var p = CreateParagraph();
			// 	var s = $"✅成功 {successLines.Count} 件";
			// 	p.Inlines.Add(new Run(s));
			// 	doc.Blocks.Add(p);
			// }

			// foreach (var line in successLines) {

			// 	AddParagraph(doc, $"行 {line.index}: ✅成功 {System.IO.Path.GetFileName(line.elem.origPath)} → {line.elem.editedLine}");
			// }

			AddParagraph(doc, "");

			var window = new ResultWindow.ResultWindow(doc) {
				Owner = this
			};
			window.ShowDialog();
		}
		_editor.SetLines();
		EditorView.Focus();
	}

	static void AddParagraph(FlowDocument doc, string text) {
		var p = new Paragraph() {
			FontFamily = Settings.Instance.FontFamily,
			FontSize = Settings.Instance.fontSizeProp.Value,
			Margin = new Thickness(8),
		};
		p.Inlines.Add(new Run(text));
		doc.Blocks.Add(p);
	}

	static Paragraph CreateParagraph() {
		var p = new Paragraph() {
			FontFamily = Settings.Instance.FontFamily,
			FontSize = Settings.Instance.fontSizeProp.Value,
			Margin = new Thickness(8),
		};
		return p;
	}


	void OnFontFamilyChanged(string fontFamily) {
		if (null == EditorView.CoreWebView2) return;
		_editor.UpdateOptions(new {
			fontFamily = fontFamily,
		});
	}

	void OnFontSizeChanged(int fontSize) {
		if (null == EditorView.CoreWebView2) return;
		_editor.UpdateOptions(new {
			fontSize = fontSize,
		});
	}

	void OnThemeChanged(ThemeMode themeMode) {
		UpdateTheme();
	}

	async void OnRenameModeChanged(RenameMode mode) {
		foreach (var item in RenameModeMenu.Items) {
			if (item is not MenuItem menuItem2) continue;
			if (menuItem2.Tag is not RenameMode mode2) continue;
			menuItem2.IsChecked = mode2 == mode;
		}
		if (null == EditorView.CoreWebView2) {
			_lineContainer.SetMode(mode);
		} else {
			await SyncTextFromEditorAsync();
			_lineContainer.SetMode(mode);
			_editor.SetLines();
		}
	}

	void Reset() {
		_lineContainer.Reset();
		_editor.SetLines();
		UpdateVisibility(false);
		EditorView.Focus();
	}

	void Clear() {
		_lineContainer = new LineContainer(Settings.Instance.renameMode.Value);
		_editor.Clear();
		UpdateVisibility(false);
		EditorView.Focus();
	}

	async void Sort() {
		try {
			await SyncTextFromEditorAsync();

			_lineContainer.Sort(Settings.Instance.sortType.Value);
			_editor.SetLines();
		} finally {
			EditorView.Focus();
		}
	}

	internal void UpdateVisibility(bool isDragging) {
		if (0 < _lineContainer.Lines.Count && !isDragging || _needsStartupFileOpen) {
			// エディターを表示
			Debug.Print($"A, isDragging: {isDragging}, lineCount: {_lineContainer.Lines.Count}");
			EditorView.Visibility = Visibility.Visible;
			DropOverlay.Visibility = Visibility.Collapsed;
			StatusBar.Visibility = Visibility.Visible;
		} else {
			// 「ここにドロップ」を表示
			Debug.Print($"B, isDragging: {isDragging}, lineCount: {_lineContainer.Lines.Count}");
			EditorView.Visibility = Visibility.Collapsed;
			DropOverlay.Visibility = Visibility.Visible;
			StatusBar.Visibility = Visibility.Collapsed;
		}
	}

	// -------------------------------------------------------- MARK: override

	protected override void OnSourceInitialized(EventArgs e) {
		base.OnSourceInitialized(e);
		UpdateTheme();
	}

	protected override void OnActivated(EventArgs e) {
		base.OnActivated(e);
		Debug.Print($"OnActivated: {e}");
	}
	protected override void OnDeactivated(EventArgs e) {
		base.OnDeactivated(e);
		Debug.Print($"OnDeactivated: {e}");
	}
	protected override void OnGotFocus(RoutedEventArgs e) {
		base.OnGotFocus(e);
		Debug.Print($"OnGotFocus: {e}");
	}

	protected override void OnLostFocus(RoutedEventArgs e) {
		base.OnLostFocus(e);
		Debug.Print($"OnLostFocus: {e}");
	}

	// ------------------------------------------------------------------------

	public enum State {
		None,
		Startup_WindowLoading,
		Startup_Preparing,
		Ready,
		FilelistLoading,
	}

	public class MyCommand : ICommand {
		public event EventHandler? CanExecuteChanged;


		Func<object, bool> _canExecute;
		Action<object> _execute;


		public MyCommand(Action<object> execute) :
			this(execute, _ => true) {
		}

		public MyCommand(Action<object> execute, Func<object, bool> canExecute) {
			_canExecute = canExecute;
			_execute = execute;
		}

		public bool CanExecute(object parameter) {
			return _canExecute(parameter);
		}

		public void Execute(object parameter) {
			_execute.Invoke(parameter);
		}
	}
	
	record struct Commands(
		MyCommand openFile,
		MyCommand openAbout,
		MyCommand openSettings,
		MyCommand quit,
		MyCommand apply,
		MyCommand reset,
		MyCommand clear,
		MyCommand sort
	);

}
