using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Fossegrim.Core.Settings;
using Fossegrim.Server.Chat;

namespace Fossegrim.Server.Tests;

/// <summary>The resources of the chat texts: complete in both languages.</summary>
public sealed class ChatTextsTests
{
	private static readonly TrackInfo Zoo = new("youtube", "https://www.youtube.com/watch?v=jNQXAC9IVRw", "Me at the zoo",
		TimeSpan.FromSeconds(19));

	private static readonly QueueItem Item = new(Guid.NewGuid(), Zoo.Link, new RequestedBy("alice-unique-id=", "Alice"), Zoo);

	/// <summary>Each kind of notice, and each reason and problem it can carry.</summary>
	private static readonly ChatNotice[] Notices =
	[
		new ChatNotice.Added(Zoo, 3),
		new ChatNotice.Added(Zoo with { Duration = null }, 1),
		new ChatNotice.PlaylistAdded(12, 100),
		new ChatNotice.NowPlaying(Zoo, "Alice"),
		.. Enum.GetValues<Refusal>().Select(reason => new ChatNotice.Refused(reason)),
		.. Enum.GetValues<MediaProblem>().Select(problem => new ChatNotice.NotFound(Zoo.Link, new MediaFailure(problem, "Private video"))),
		.. Enum.GetValues<MediaProblem>().Select(problem => new ChatNotice.TrackFailed(Zoo, new MediaFailure(problem, "Private video"))),
		new ChatNotice.Current(new PlayerView(PlayerState.Idle, null, 50)),
		new ChatNotice.Current(new PlayerView(PlayerState.Playing, Item, 50)),
		new ChatNotice.Current(new PlayerView(PlayerState.Paused, Item with { Track = Zoo with { Duration = null } }, 50)),
		new ChatNotice.Queue([], 0),
		new ChatNotice.Queue([Item, Item with { Track = null }], 5),
		new ChatNotice.Help(),
		new ChatNotice.PlayUsage(),
		new ChatNotice.Paused(),
		new ChatNotice.Resumed(),
		new ChatNotice.Stopped(),
		new ChatNotice.VolumeSet(30),
		new ChatNotice.Removed(Item),
		new ChatNotice.Skipped(Item),
	];

	[Fact]
	public void EveryKeyExistsInBothLanguages()
	{
		var english = ChatTexts.Keys(Language.English);
		var german = ChatTexts.Keys(Language.German);

		Assert.NotEmpty(english);
		Assert.Equal(english.Order(), german.Order());
	}

	[Fact]
	public void SamplesCoverEveryKindOfNotice()
	{
		var kinds = typeof(ChatNotice).GetNestedTypes().Where(type => type.IsSubclassOf(typeof(ChatNotice)));

		Assert.Equal(kinds.Select(kind => kind.Name).Order(), Notices.Select(notice => notice.GetType().Name).Distinct().Order());
	}

	[Theory]
	[InlineData(Language.English)]
	[InlineData(Language.German)]
	public void EveryNoticeHasItsWordsInEachLanguage(Language language)
	{
		var texts = new ChatTexts();

		Assert.All(Notices, notice =>
		{
			var text = texts.Format(notice, language);
			Assert.InRange(text.Length, 1, ChatTexts.MaxLength);
			Assert.DoesNotContain("{", text);
		});
	}

	/// <summary>Refusals that only the app gets, never a chat command; they share one text.</summary>
	private static readonly Refusal[] OnlyInTheApp =
	[
		Refusal.BotNotFound, Refusal.InvalidServerAddress, Refusal.InvalidNickname, Refusal.InvalidChannel,
		Refusal.InvalidPassword, Refusal.InvalidIdentity, Refusal.DeviceNotFound, Refusal.InvalidDeviceName,
		Refusal.OwnerCannotBeDemoted, Refusal.LastOwner, Refusal.InvalidPlaylistLimit, Refusal.InvalidToolPath,
		Refusal.InvalidChatRoles, Refusal.InvalidPosition,
	];

	[Theory]
	[InlineData(Language.English)]
	[InlineData(Language.German)]
	public void EveryRefusalOfAChatCommandHasWordsOfItsOwn(Language language)
	{
		var texts = new ChatTexts();
		var other = texts.Format(new ChatNotice.Refused(Refusal.InvalidIdentity), language);

		Assert.All(Enum.GetValues<Refusal>().Except(OnlyInTheApp), reason =>
			Assert.NotEqual(other, texts.Format(new ChatNotice.Refused(reason), language)));
		Assert.All(OnlyInTheApp, reason => Assert.Equal(other, texts.Format(new ChatNotice.Refused(reason), language)));
	}

	[Fact]
	public void GermanIsWrittenInGerman()
	{
		var texts = new ChatTexts();

		Assert.Equal("Hinzugefügt: Me at the zoo (0:\u206019), Platz 3", texts.Format(new ChatNotice.Added(Zoo, 3), Language.German));
		Assert.Equal("Das darfst du nicht.", texts.Format(new ChatNotice.Refused(Refusal.Forbidden), Language.German));
		Assert.Equal(
			"Me at the zoo übersprungen: Der Stream ist abgebrochen.",
			texts.Format(new ChatNotice.TrackFailed(Zoo, new MediaFailure(MediaProblem.StreamBroke, "The stream broke off.")), Language.German));
		Assert.Equal(
			"Warteschlange (1):\n1. Me at the zoo (0:\u206019), gewünscht von Alice",
			texts.Format(new ChatNotice.Queue([Item], 1), Language.German));
	}

	[Theory]
	[InlineData(19, "0:⁠19")]
	[InlineData(185, "3:⁠05")]
	[InlineData(11156, "3:⁠05:⁠56")]
	public void DurationsKeepTheClientFromMakingEmoticonsOfThem(int seconds, string written)
	{
		var texts = new ChatTexts();
		var track = Zoo with { Duration = TimeSpan.FromSeconds(seconds) };

		var text = texts.Format(new ChatNotice.Added(track, 1), Language.English);

		Assert.Equal($"Added: Me at the zoo ({written}), position 1", text);
		Assert.DoesNotContain(":0", text, StringComparison.Ordinal);
	}

	[Fact]
	public void WordsOfTheSourceAreShownAsTheySaidThem()
	{
		var texts = new ChatTexts();

		Assert.Equal(
			$"{Zoo.Link} kann ich nicht abspielen: Private video",
			texts.Format(new ChatNotice.NotFound(Zoo.Link, new MediaFailure(MediaProblem.Unavailable, "Private video")), Language.German));
	}
}
