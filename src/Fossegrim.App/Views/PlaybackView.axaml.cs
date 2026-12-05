using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fossegrim.App.Bots;

namespace Fossegrim.App.Views;

internal sealed partial class PlaybackView : UserControl
{
	public PlaybackView()
	{
		InitializeComponent();
		// Before the slider moves to where it is pressed, so that the position is sent once, when it is let go.
		PositionSlider.AddHandler(PointerPressedEvent, (_, _) => Playback?.BeginSeek(), RoutingStrategies.Tunnel, handledEventsToo: true);
		PositionSlider.AddHandler(PointerReleasedEvent, (_, _) => Playback?.EndSeek(), RoutingStrategies.Tunnel, handledEventsToo: true);
		PositionSlider.AddHandler(PointerCaptureLostEvent, (_, _) => Playback?.EndSeek(), RoutingStrategies.Direct | RoutingStrategies.Bubble,
			handledEventsToo: true);
	}

	private PlaybackViewModel? Playback => DataContext as PlaybackViewModel;
}
