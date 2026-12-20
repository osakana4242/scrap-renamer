using System.Diagnostics;
using System.IO;
using ScrapRenamer.Views.OverwriteWindows;
using ScrapRenamer.Views.ProgressWindows;

namespace ScrapRenamer.Views.MainWindows;

class LineContainer {
	RenameMode _mode;
	public List<Line> Lines { get; set; } = new();

	public LineContainer(RenameMode mode) {
		_mode = mode;
	}

	public void SetMode(RenameMode mode) {
		foreach (var line in Lines) {
			line.Mode = mode;
		}
		_mode = mode;
	}

	public bool Add(Line line) {
		if (null != Lines.Find(l => l.origPath == line.origPath)) {
			return false;
		}
		Lines.Add(line);
		return true;
	}

	public void Reset() {
		foreach (var line in Lines) {
			line.Reset();
		}
	}

	public void Sort(SortType sortType = SortType.FullPath) {
		Debug.WriteLine($"Sort, sortType: {sortType}");
		switch (sortType) {
		case SortType.FileName:
			Lines.Sort((a, b) => {
				var cmp = Path.GetFileName(a.origPath).
					CompareTo(Path.GetFileName(b.origPath));
				if (cmp != 0) return cmp;

				return a.origPath.CompareTo(b.origPath);
			});
			break;
		case SortType.EditedFileName:
			Lines.Sort((a, b) => {
				var cmp = a.editedLine.CompareTo(b.editedLine);
				if (cmp != 0) return cmp;
				return a.origPath.CompareTo(b.origPath);
			});
			break;
		case SortType.ExtensionFileName:
			Lines.Sort((a, b) => {
				var aExt = Path.GetExtension(a.origPath);
				var bExt = Path.GetExtension(b.origPath);
				var cmp = aExt.CompareTo(bExt);
				if (cmp != 0) return cmp;

				cmp = Path.GetFileName(a.origPath).
					CompareTo(Path.GetFileName(b.origPath));
				if (cmp != 0) return cmp;

				return a.origPath.CompareTo(b.origPath);
			});
			break;
		case SortType.FullPath:
			Lines.Sort((a, b) => {
				return a.origPath.CompareTo(b.origPath);
			});
			break;
		case SortType.FullPathExtension:
			Lines.Sort((a, b) => {
				var aDir = Path.GetDirectoryName(a.origPath) ?? "";
				var bDir = Path.GetDirectoryName(b.origPath) ?? "";
				var cmp = aDir.CompareTo(bDir);
				if (cmp != 0) return cmp;

				var aExt = Path.GetExtension(a.origPath);
				var bExt = Path.GetExtension(b.origPath);
				cmp = aExt.CompareTo(bExt);
				if (cmp != 0) return cmp;

				return a.origPath.CompareTo(b.origPath);
			});
			break;
		}
	}

	// リネーム実行
	public async Task Apply(ProgressContext context) {
		var renameContext = new RenameContext(this, context);
		await renameContext.Apply();
	}

	// リネームのパターン
	//
	// Chain
	// 末尾から解決してけば衝突しない
	//
	// 1.
	// a -> b
	//
	// 2.
	// a -> b
	// b -> c
	// 
	// 3.
	// a -> b
	// b -> c
	// c -> d
	//
	// Cycle
	// どこかで一時的な名前を経由しないと解決できない
	//
	// 1. (リネームしてない)
	// a -> a
	//
	// 2.
	// a -> b
	// b -> a
	//
	// 3.
	// a -> b
	// b -> c
	// c -> a
	//
	class RenameContext {
		readonly List<WorkItem> _workList = new();
		readonly Dictionary<string, WorkItem> _beforeDirectoryDict = new();
		readonly Dictionary<string, WorkItem> _beforePathDict = new();
		readonly Dictionary<string, WorkItem> _afterPathDict = new();
		readonly LineContainer _owner;
		readonly ProgressContext _context;

		OverwriteWindowResult? _lastOverwriteWindowResult;

		// 直前のエラー文言
		string _lastError = "";

		IReadOnlyList<Line> Lines => _owner.Lines;




		public RenameContext(LineContainer owner, ProgressContext context) {
			_owner = owner;
			_context = context;
		}

		public async Task Apply() {
			Debug.WriteLine("Apply");
			_context.report.SetFormat(Localization.Strings.Strings.FileRenameProgress_Renaming, 0, 0);

			// リネーム対象の選別
			BuildWorkList();

			// _workList を処理する
			// Chain を片付ける
			_context.report.SetFormat(Localization.Strings.Strings.FileRenameProgress_Renaming, 0, _workList.Count);
			await ProcessChain();
			// 残りは Cycle
			await ProcessCycle();
		}

		void RemoveWorkItem(WorkItem item) {
			_workList.Remove(item);
			_beforePathDict.Remove(item.before);
			_afterPathDict.Remove(item.after);
		}

		Line GetLine(WorkItem item) => Lines[item.index];

		string GetNextPath(Line line) => line.GetNextPath();

		void BuildWorkList() {
			// エラーをリセット
			for (int i = 0; i < Lines.Count; i++) {
				var line = Lines[i];
				line.Error = "";
				line.processed = false;
			}

			// リスト内で実際に編集を行う対象を _workList に追加する
			for (int i = 0; i < Lines.Count; i++) {
				var line = Lines[i];
				if (line.origPath == line.editedLine) {
					continue;
				}
				var nextPath = GetNextPath(line);
				Debug.WriteLine($"Renaming: {line.origPath} -> {line.editedLine} ({nextPath})");
				WorkItem item = new(i, line.origPath, nextPath);
				if (item.before == item.after) {
					// リネームしてない
					continue;
				}

				line.processed = true;

				if (_afterPathDict.TryGetValue(nextPath, out var otherItem)) {
					// line.Error = $"{otherItem.index}: {otherItem.before} とリネーム先が衝突";
					line.Error = string.Format(Localization.Strings.Strings.Error_DestinationConflict, otherItem.index + 1, otherItem.before);
					var otherLine = GetLine(otherItem);
					// otherLine.Error = $"{item.index}: {item.before} とリネーム先が衝突";
					otherLine.Error = string.Format(Localization.Strings.Strings.Error_DestinationConflict, item.index + 1, item.before);
					continue;
				}
				if (line.isDirectory) {
					_beforeDirectoryDict.Add(line.origPath, item);
				}
				_afterPathDict.Add(nextPath, item);
				_beforePathDict.Add(line.origPath, item);
				_workList.Add(item);
			}
			//
			for (int i = 0; i < _workList.Count; i++) {
				var work = _workList[i];
				foreach (var kv in _beforeDirectoryDict) {
					if (IsUnderDirectory(work.before, kv.Key)) {
						var parentLine = GetLine(kv.Value);
						var childLine = GetLine(work);
						childLine.Error =
							string.Format(Localization.Strings.Strings.Error_ParentChildPathOperationNotSupported_Parent, parentLine.origPath);
						parentLine.Error =
							string.Format(Localization.Strings.Strings.Error_ParentChildPathOperationNotSupported_Child, childLine.origPath);
					}
				}
			}
		}

		async Task ProcessChain() {
			List<WorkItem> chainList = new();
			WorkItem? chainFirst;
			while ((chainFirst = FindChainFirst()) != null) {
				chainList.Clear();
				var item1 = chainFirst;
				chainList.Add(item1);
				while (_beforePathDict.TryGetValue(item1.after, out var item2)) {
					chainList.Add(item2);
					item1 = item2;
				}
				_lastError = "";
				for (int j = chainList.Count - 1; 0 <= j; j--) {
					// キャンセルチェック
					if (_context.cts.IsCancellationRequested)
						throw new OperationCanceledException();
					// 進捗更新
					_context.report.progressCount = _context.report.progressMax - _workList.Count;
					// リネーム実行
					var item = chainList[j];
					await RenameItem(item);
				}
			}
		}

		async Task ProcessCycle() {
			List<WorkItem> cycleList = new();
			HashSet<string> visited = new();
			while (0 < _workList.Count) {
				cycleList.Clear();
				visited.Clear();
				{
					var item1 = _workList[0];
					cycleList.Add(item1);
					visited.Add(item1.before);
					while (_beforePathDict.TryGetValue(item1.after, out var item2)) {
						var isCycle = visited.Contains(item2.after);
						cycleList.Add(item2);
						visited.Add(item2.before);
						if (isCycle) {
							break;
						}
						item1 = item2;
					}
				}

				var last = cycleList[cycleList.Count - 1];
				cycleList.RemoveAt(cycleList.Count - 1);

				// キャンセルチェック
				if (_context.cts.IsCancellationRequested)
					throw new OperationCanceledException();
				// 進捗更新
				_context.report.progressCount = _context.report.progressMax - _workList.Count;

				// 工程を2つに分割する
				// 1. 最初に一時的なパスに変更
				// before -> tmp
				var suffix = ".tmp_" + Guid.NewGuid().ToString("N");
				var tmpPath = $"{last.after}{suffix}";
				var lastBeforeToTmp = new WorkItem(last.index, last.before, tmpPath);
				// 2. 最後に目的のパスに変更
				// tmp -> after
				var lastTmpToAfter = new WorkItem(last.index, tmpPath, last.after);
				RemoveWorkItem(last);

				_lastError = "";

				await RenameItem(lastBeforeToTmp);
				for (int j = cycleList.Count - 1; 0 <= j; j--) {
					var item = cycleList[j];
					await RenameItem(item);
				}
				await RenameItem(lastTmpToAfter);
			}
		}

		async Task RenameItem(WorkItem item) {
			// 想定できるエラー
			// - before が存在しない
			// - before がロックされている
			// - after がすでに存在する

			var line = GetLine(item);
			try {
				if (line.Error != "") {
					_lastError = line.Error;
				} else if (_lastError != "") {
					line.Error = _lastError;
				} else {
					Debug.WriteLine($"Move, '{item.before}' to '{item.after}'");

					if (line.Mode == RenameMode.FullPath) {
						var parent = Path.GetDirectoryName(item.after);
						if (parent != null) {
							Directory.CreateDirectory(parent);
						}
					}

					var protectedDirectory = GetProtectedDirectory(item.before, item.after);

					if (line.isDirectory) {
						if (Directory.Exists(item.after)) {
							// ディレクトリのマージはたいへんなのでサポートしない
							line.Error = Localization.Strings.Strings.Error_DestinationDirectoryExists;
							throw new Exception(line.Error);
						} else {
							Directory.Move(item.before, item.after);
							DeleteEmptyDirectories(
								item.before,
								protectedDirectory);
						}
					} else {
						bool overwrite = false;

						if (File.Exists(item.after)) {
							switch (_lastOverwriteWindowResult) {
							case OverwriteWindowResult.SkipAll:
							case OverwriteWindowResult.OverwriteAll:
								// 前回の結果を流用する
								break;
							default:
								await _context.InvokeAsync(() => {
									// ユーザーに対応方法を確認する
									var window = new OverwriteWindow(
										item.after,
										line.OrigLine,
										line.editedLine) {
										Owner = _context.FrontWindow,
									};
									window.ShowDialog();
									_lastOverwriteWindowResult = window.Result;
								});
								break;
							}

							switch (_lastOverwriteWindowResult) {
							case OverwriteWindowResult.Skip:
							case OverwriteWindowResult.SkipAll:
								line.Error = Localization.Strings.Strings.Error_DestinationFileExists;
								return;
							case OverwriteWindowResult.Overwrite:
							case OverwriteWindowResult.OverwriteAll:
								overwrite = true;
								break;
							case OverwriteWindowResult.Cancel:
								throw new OperationCanceledException();
							}
						}
						if (overwrite) {
							File.Delete(item.after);
						}
						File.Move(item.before, item.after);
						DeleteEmptyDirectories(
							Path.GetDirectoryName(item.before),
							protectedDirectory);
					}

					line.origPath = item.after;
				}
			} catch (OperationCanceledException) {
				throw;
			} catch (Exception ex) {
				if (string.IsNullOrEmpty(line.Error)) {
					switch (ex) {
					case FileNotFoundException:
						// 移動元のファイルが存在しません
						line.Error = Localization.Strings.Strings.Error_SrcFileNotFound;
						break;
					case DirectoryNotFoundException:
						if (!Directory.Exists(line.origPath)) {
							// 移動元のディレクトリが存在しません
							line.Error = Localization.Strings.Strings.Error_SrcDirectoryNotFound;
						} else {
							// 移動先のディレクトリが存在しません
							line.Error = Localization.Strings.Strings.Error_DestinationDirectoryNotFound;
						}
						break;
					case IOException ex2:
						if (line.isDirectory) {
							// 移動元のディレクトリ以下が使用中の可能性があります
							line.Error = Localization.Strings.Strings.Error_SrcDirectoryLocked;
						} else {
							// 移動元のファイルが使用中の可能性があります
							line.Error = Localization.Strings.Strings.Error_SrcFileLocked;
						}
						break;
					case UnauthorizedAccessException:
						if (line.isDirectory) {
							// Error_DirectoryUnautorizedAccess: ディレクトリを移動する権限がありません
							line.Error = Localization.Strings.Strings.Error_DirectoryMoveUnautorizedAccess;
						} else {
							// Error_FileUnautorizedAccess: ファイルを移動する権限がありません
							line.Error = Localization.Strings.Strings.Error_FileMoveUnautorizedAccess;
						}
						break;
					default:
						line.Error = $"{ex.Message}";
						break;
					}
				}

				// preError = $"{line.origPath} の移動失敗に引きずられて失敗しました";
				_lastError = string.Format(Localization.Strings.Strings.Error_AnotherPathMoveErrorChained, line.origPath);
				Debug.WriteLine($"ex: {ex}, before: {item.before}, after: {item.after}");
			} finally {
				RemoveWorkItem(item);
			}
		}

		// 空ディレクトリを再帰的に削除する。
		// ただし protectedDirectory は削除しない。
		static void DeleteEmptyDirectories(
			string? directory,
			string protectedDirectory) {
			try {
				while (!string.IsNullOrEmpty(directory)) {
					if (string.Equals(
							directory,
							protectedDirectory,
							StringComparison.OrdinalIgnoreCase)) {
						// protectedDirectory なら処理を抜ける
						break;
					}

					if (Directory.EnumerateFileSystemEntries(directory).Any()) {
						// ディレクトリ内になにか入ってるので、処理を抜ける
						break;
					}

					Directory.Delete(directory);

					directory = Path.GetDirectoryName(directory);
				}
			} catch (Exception ex) {
				Debug.Print($"ex: {ex}, directory: {directory}");
			}
		}

		static string GetProtectedDirectory(string before, string after) {
			var beforeDir = Path.GetDirectoryName(before)!;
			var afterDir = Path.GetDirectoryName(after)!;

			var beforeParts = beforeDir.Split('\\');
			var afterParts = afterDir.Split('\\');

			int count = Math.Min(beforeParts.Length, afterParts.Length);

			int sameCount = 0;
			while (sameCount < count &&
				string.Equals(
					beforeParts[sameCount],
					afterParts[sameCount],
					StringComparison.OrdinalIgnoreCase)) {

				sameCount++;
			}

			if (sameCount == 0) {
				return "";
			}
			return string.Join("\\", beforeParts.AsSpan()[..sameCount].ToArray());
		}


		WorkItem? FindChainFirst() {

			for (int i = 0; i < _workList.Count; i++) {
				var item1 = _workList[i];
				var isChainFirst = !_afterPathDict.ContainsKey(item1.before);
				if (isChainFirst) {
					return item1;
				}
			}
			return null;
		}

		// 指定ディレクトリ自身を除いた、その配下にあるパス
		static bool IsUnderDirectory(string path, string directory) {
			string prefix = directory
				.TrimEnd(Path.DirectorySeparatorChar)
				+ Path.DirectorySeparatorChar;

			return path
				.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
		}

		record class WorkItem(int index, string before, string after);
	}
}
