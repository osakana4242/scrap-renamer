using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using ScrapRenamer.Lib.MiniJSON;
using ScrapRenamer.Views.MainWindows;

namespace ScrapRenamer.Common;

public class Settings {
	public static readonly Settings Instance = new Settings();

	public ObservableProperty<CultureInfo> languageProp = new(CultureInfoUtil.Default);
	public ObservableProperty<ThemeMode> themeProp = new(ThemeMode.System);
	public ObservableProperty<string> fontFamilyProp = new("Lucida Console");
	public ObservableProperty<int> fontSizeProp = new(14);
	public ObservableProperty<RenameMode> renameMode = new(RenameMode.FileName);
	public ObservableProperty<bool> sortOnAdd = new(true);
	public ObservableProperty<SortType> sortType = new(SortType.EditedFileName);


	bool _isInLoad = false;


	public FontFamily FontFamily => new FontFamily(Instance.fontFamilyProp.Value);


	Settings() {
		languageProp.OnChanged += v => OnChanged();
		themeProp.OnChanged += v => OnChanged();
		fontFamilyProp.OnChanged += v => OnChanged();
		fontSizeProp.OnChanged += v => OnChanged();
		renameMode.OnChanged += v => OnChanged();
		sortOnAdd.OnChanged += v => OnChanged();
		sortType.OnChanged += v => OnChanged();
	}

	public void Load() {
		var path = GetPath();
		if (!File.Exists(path)) {
			return;
		}

		try {
			var json = File.ReadAllText(path);

			var data = Data.FromJson(json);
			languageProp.Value = CultureInfoUtil.Parse(data.language);
			themeProp.Value = data.theme == ThemeMode.Dark.Value ?
				ThemeMode.Dark :
				data.theme == ThemeMode.Light.Value ?
					ThemeMode.Light :
					ThemeMode.System;
			fontFamilyProp.Value = data.fontFamily;
			fontSizeProp.Value = data.fontSize;
			renameMode.Value = (RenameMode)data.renameMode;
		} catch (Exception ex) {
			Debug.Print(ex.ToString());
		}
	}

	public void Save() {
		try {
			var path = GetPath();
			var directory = Path.GetDirectoryName(path);

			if (!string.IsNullOrEmpty(directory)) {
				Directory.CreateDirectory(directory);
			}

			var data = new Data() {
				language = languageProp.Value.TwoLetterISOLanguageName,
				theme = themeProp.Value.Value,
				fontFamily = fontFamilyProp.Value,
				fontSize = fontSizeProp.Value,
				renameMode = (int)renameMode.Value,
			};
			var json = data.ToJson();

			File.WriteAllText(path, json);
		} catch (Exception ex) {
			Debug.Print(ex.ToString());
		}
	}

	void OnChanged() {
		if (_isInLoad) return;
		Save();
	}

	static string GetPath() {
		return Path.Combine(
			AppContext.BaseDirectory,
			"ScrapRenamer.json");
	}

	// Json シリアライズ用
	class Data {
		public string language = CultureInfoUtil.Default.TwoLetterISOLanguageName;
		public string theme = ThemeMode.System.Value;
		public string fontFamily = "";
		public int fontSize;
		public int renameMode;

		public static Data FromJson(string json) {
			var inst = new Data();
			if (Json.Deserialize(json) is not Dictionary<string, object> dict) return inst;
			dict.TryGetValue_Ext(nameof(inst.language), ref inst.language);
			dict.TryGetValue_Ext(nameof(inst.theme), ref inst.theme);
			dict.TryGetValue_Ext(nameof(inst.fontFamily), ref inst.fontFamily);
			dict.TryGetValue_Ext(nameof(inst.fontSize), ref inst.fontSize);
			dict.TryGetValue_Ext(nameof(inst.renameMode), ref inst.renameMode);
			return inst;
		}

		public string ToJson() {
			var data = new Dictionary<string, object>() {
				{ nameof(language), language },
				{ nameof(theme), theme },
				{ nameof(fontFamily), fontFamily },
				{ nameof(fontSize), fontSize },
				{ nameof(renameMode), renameMode },
			};
			return Json.Serialize(data, true);
		}

	}

	public class ObservableProperty<T> {
			T _value;

			public ObservableProperty(T value) {
				_value = value;
			}

			public event System.Action<T>? OnChanged;

			public virtual T Value {
				get => _value;
				set {
					if (EqualityComparer<T>.Default.Equals(_value, value)) return;
					Debug.Print($"SetValue {value}");
					_value = value;
					OnChanged?.Invoke(_value);
				}
			}
		}
}

