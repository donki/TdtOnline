using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Tests.Fakes;

/// <summary>La pantalla principal sin Android: apunta lo que se le pide pintar.</summary>
public sealed class FakeHomeView : IHomeView
{
    public string SearchText { get; set; } = string.Empty;
    public bool SearchHasFocus { get; set; }
    public bool IsComputingLayout { get; set; }
    public bool ThrowOnShowCategories { get; set; }

    public List<Action> Posted { get; } = [];
    public string? Title { get; private set; }
    public string? SearchHint { get; private set; }
    public List<string> Statuses { get; } = [];
    public List<(string Text, bool Long)> Messages { get; } = [];
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public List<int> Marked { get; } = [];
    public IReadOnlyList<Channel> Channels { get; private set; } = [];
    public int Refreshes { get; private set; }
    public string? Hint { get; private set; } = "sin tocar";
    public string? LastChannel { get; private set; } = "sin tocar";
    public List<int> FocusedCards { get; } = [];
    public int Cleared { get; private set; }
    public int Left { get; private set; }
    public int Hidden { get; private set; }
    public List<string> Opened { get; } = [];

    public void RunOnUi(Action action) => action();
    public void Post(Action action) => Posted.Add(action);

    public void SetTexts(string title, string searchHint)
    {
        Title = title;
        SearchHint = searchHint;
    }

    public void SetStatus(string text)
    {
        lock (Statuses)
            Statuses.Add(text);
    }

    public void ShowMessage(string text, bool longDuration) => Messages.Add((text, longDuration));

    public void ShowCategories(IReadOnlyList<Category> categories)
    {
        if (ThrowOnShowCategories)
            throw new InvalidOperationException("prueba");
        Categories = categories;
    }

    public void MarkCategory(int index) => Marked.Add(index);

    public (MediaKind Kind, IReadOnlyList<LanguageOption> Languages, int Selected)? Filter { get; private set; }
    public List<bool> FilterMarks { get; } = [];
    public void ShowFilter(MediaKind kind, IReadOnlyList<LanguageOption> languages, int selected) => Filter = (kind, languages, selected);
    public void MarkFilter(bool active) => FilterMarks.Add(active);
    public void ShowChannels(IReadOnlyList<Channel> channels) => Channels = channels;
    public void RefreshCards() => Refreshes++;
    public void ShowHint(string? hint) => Hint = hint;
    public void ShowLastChannel(string? text) => LastChannel = text;
    public void FocusCardAt(int position) => FocusedCards.Add(position);

    public void ClearSearch()
    {
        Cleared++;
        SearchText = string.Empty;
    }

    public void LeaveSearch() => Left++;
    public void HideApp() => Hidden++;
    public void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist)
    {
        Opened.Add("player:" + channel.Name);
        Playlists.Add(playlist);
    }

    /// <summary>La lista que se le paso al reproductor en cada apertura.</summary>
    public List<IReadOnlyList<Channel>> Playlists { get; } = [];
    public void OpenAbout() => Opened.Add("about");
    public void OpenGuide() => Opened.Add("guide");
    public void OpenRadio() => Opened.Add("radio");
    public List<string?> NumberEntries { get; } = [];
    public void ShowNumberEntry(string? typed) => NumberEntries.Add(typed);
    public List<TimeSpan> NumberTimeouts { get; } = [];
    public void ScheduleNumberTimeout(TimeSpan after) => NumberTimeouts.Add(after);
    public int SearchFocused { get; private set; }
    public void FocusSearch() => SearchFocused++;
    public int VoiceSearches { get; private set; }
    public bool HasVoice { get; set; }
    public bool StartVoiceSearch()
    {
        VoiceSearches++;
        return HasVoice;
    }
    public List<IReadOnlyList<Category>> Surfaces { get; } = [];
    public void SurfacesChanged(IReadOnlyList<Category> categories) => Surfaces.Add(categories);
    public int Closed { get; private set; }
    public void Close() => Closed++;
}

/// <summary>El reproductor sin ExoPlayer.</summary>
public sealed class FakePlayerView : IPlayerView
{
    public bool HasPlayer { get; set; } = true;
    public string? Title { get; private set; }
    public List<bool> Favorite { get; } = [];
    public List<string> Messages { get; } = [];
    public List<(string Info, string? Description)> Programs { get; } = [];
    public List<string?> Errors { get; } = [];
    public List<string> Played { get; } = [];

    public void RunOnUi(Action action) => action();
    public void SetTitle(string name) => Title = name;
    public void SetFavorite(bool isFavorite) => Favorite.Add(isFavorite);
    public void ShowMessage(string text) => Messages.Add(text);
    public void ShowProgram(string info, string? description) => Programs.Add((info, description));
    public int ProgramsCleared { get; private set; }
    public void ClearProgram() => ProgramsCleared++;
    public int Banners { get; private set; }
    public void ShowChannelBanner() => Banners++;
    public void ShowError(string? text) => Errors.Add(text);
    public void PlayUrl(string url) => Played.Add(url);
    public List<string?> Artwork { get; } = [];
    public void ShowArtwork(string? logoUrl) => Artwork.Add(logoUrl);
    public List<string?> NumberEntries { get; } = [];
    public void ShowNumberEntry(string? typed) => NumberEntries.Add(typed);
    public List<TimeSpan> NumberTimeouts { get; } = [];
    public void ScheduleNumberTimeout(TimeSpan after) => NumberTimeouts.Add(after);
    public List<TimeSpan?> SleepChecks { get; } = [];
    public void ScheduleSleep(TimeSpan? after) => SleepChecks.Add(after);
    public List<string?> SleepStatuses { get; } = [];
    public void ShowSleepStatus(string? text) => SleepStatuses.Add(text);
    public int SleepsFinished { get; private set; }
    public void SleepFinished() => SleepsFinished++;
}

/// <summary>La parrilla sin Android.</summary>
public sealed class FakeGuideView : IGuideView
{
    public string? Clock { get; private set; }
    public List<IReadOnlyList<Channel>> Rows { get; } = [];
    public string? Empty { get; private set; } = "sin tocar";
    public List<string> Opened { get; } = [];

    public void RunOnUi(Action action) => action();
    public void SetClock(string text) => Clock = text;
    public void ShowRows(IReadOnlyList<Channel> channels)
    {
        lock (Rows)
            Rows.Add(channels);
    }

    public void ShowEmpty(string? text) => Empty = text;
    public void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist)
    {
        Opened.Add(channel.Name);
        Playlists.Add(playlist);
    }

    public List<IReadOnlyList<Channel>> Playlists { get; } = [];
    public string? Title { get; private set; }
    public void SetTitle(string text) => Title = text;
    public string? Detail { get; private set; } = "sin tocar";
    public void ShowDetail(string? text) => Detail = text;
    public List<string> Messages { get; } = [];
    public void ShowMessage(string text) => Messages.Add(text);
    public int Refreshes { get; private set; }
    public void RefreshPrograms() => Refreshes++;
    public List<(ProgramReminder Reminder, bool On)> Reminders { get; } = [];
    public void ScheduleReminder(ProgramReminder reminder, bool on) => Reminders.Add((reminder, on));
}

/// <summary>Ajustes sin Android.</summary>
public sealed class FakeSettingsView : ISettingsView
{
    public List<string> Messages { get; } = [];
    public IReadOnlyList<(string Url, string? Label)> Lists { get; private set; } = [];
    public int Cleared { get; private set; }

    public void ShowMessage(string text) => Messages.Add(text);
    public void ShowLists(IReadOnlyList<(string Url, string? Label)> lists) => Lists = lists;
    public void ClearInput() => Cleared++;
    public bool? StartWithLast { get; private set; }
    public void ShowStartWithLast(bool on) => StartWithLast = on;
    public PreviewMode? Preview { get; private set; }
    public void ShowPreview(PreviewMode? mode) => Preview = mode;
}
