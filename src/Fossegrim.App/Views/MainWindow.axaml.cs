using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Views;

internal sealed partial class MainWindow : Window
{
	private MainViewModel? main;

	public MainWindow() => InitializeComponent();

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);
		if (main is not null)
			main.PropertyChanged -= LanguageChanged;
		main = DataContext as MainViewModel;
		if (main is not null)
			main.PropertyChanged += LanguageChanged;
	}

	private void LanguageChanged(object? sender, PropertyChangedEventArgs change)
	{
		// After the change, which the language box of the view makes.
		if (change.PropertyName == nameof(MainViewModel.AppLanguage))
			Dispatcher.UIThread.Post(ShowInLanguage);
	}

	/// <summary>Builds every view again: a view takes its texts when it is built.</summary>
	private void ShowInLanguage()
	{
		Title = AppTexts.WindowTitle;
		Content = new MainView();
	}
}
