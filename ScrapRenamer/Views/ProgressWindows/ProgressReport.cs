namespace ScrapRenamer.Views.ProgressWindows;

public sealed class ProgressReport {

	Data _data = new Data();

	public string format => _data.format;

	public string text => _data.text;

	public int progressCount {
		get => _data.progressCount;
		set => _data.progressCount = value;
	}

	public int progressMax {
		get => _data.progressMax;
		set => _data.progressMax = value;
	}

	public void SetFormat(string format, int progressCount = 0, int progressMax = 0) {
		// フォーマットとカウントの関係がくずれないように、一括で変更する
		_data = new Data() {
			format = format,
			progressCount = progressCount,
			progressMax = progressMax,
		};
	}

	sealed class Data {
		public string format = "";
		public int progressCount;
		// 0 の場合は進捗バーを表示しない
		public int progressMax;
		public string text => progressMax == 0 ?
			string.Format(format, progressCount) :
			string.Format(format, progressCount, progressMax);
	}
}
