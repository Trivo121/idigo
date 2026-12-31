using System.Text.Json.Serialization;

// The same shapes as app/src/backend/types.ts, which is the source of truth and explains each one.
// Change both together, and docs/CONTRACT.md.
namespace Idigo.Contract;

public static class ContractVersion
{
    public const int Current = 2;
}

public enum ItemKind { Photo, Screenshot, Video }

public enum ItemStatus { Ok, Missing, Cloud, Unreadable, NeedsExtension }

public enum DateSource { Taken, Modified }

public record ItemSummary
{
    public required long Id { get; init; }
    public required string Name { get; init; }
    public required ItemKind Kind { get; init; }
    public required string Date { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public required string Colour { get; init; }
    public bool Favourite { get; init; }
    public ItemStatus Status { get; init; }
    public long? DurationMs { get; init; }
    public int ThumbVersion { get; init; }
}

public sealed record ItemDetails : ItemSummary
{
    public required string Path { get; init; }
    public required string FolderName { get; init; }
    public DateSource DateSource { get; init; }
    public long SizeBytes { get; init; }
    public string? Camera { get; init; }
    public Location? Location { get; init; }
    public long[] AlbumIds { get; init; } = [];
    public RecognisedText Text { get; init; } = new(TextStatus.Waiting, []);
}

public sealed record Location(double Latitude, double Longitude);

public enum TextStatus { Waiting, Done, None, Skipped }

public sealed record RecognisedText(TextStatus Status, IReadOnlyList<TextLine> Lines);

/// <summary>Box: left, top, width and height as fractions of the upright picture.</summary>
public sealed record TextLine(string Text, double[] Box, double? Tilt = null);

// ---------------------------------------------------------------- what to show

public enum ViewType { All, Recent, Favourites, Screenshots, Videos, Album, Folder }

public sealed record View(ViewType Type, long Id = 0);

public sealed record ItemFilter(View View)
{
    public ItemKind[]? Kinds { get; init; }
    public long[]? FolderIds { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    public bool? Favourite { get; init; }
}

public enum GroupBy { Day, Month, Year }

public sealed record Timeline(int Total, IReadOnlyList<TimelineGroup> Groups);

public sealed record TimelineGroup(string Key, int Count);

// ---------------------------------------------------------------- search

public enum SearchMode { Fast, Full }

public sealed record SearchRequest(string Text, ItemFilter Filter, string[] IgnoredChips, SearchMode Mode, int Limit);

public enum ChipKind { Date, Type, Folder, Favourite }

public sealed record SearchChip(string Id, ChipKind Kind, string Label, string Source);

public enum MatchReason { Text, Picture, Both, Name }

public sealed record Snippet(string Text, int[][] Ranges);

public sealed record Mark(int Line, int[][] Ranges);

public sealed record SearchHit(ItemSummary Item, MatchReason Reason, Snippet? Snippet = null);

public enum PictureSearch { Used, NotAsked, NoModel, TurnedOff, Loading }

public sealed record SearchResponse(IReadOnlyList<SearchHit> Hits, IReadOnlyList<SearchChip> Chips, PictureSearch PictureSearch);

// ---------------------------------------------------------------- folders

public enum FolderStatus { Ok, Scanning, Unavailable }

public sealed record Folder(long Id, string Path, string Name, bool Enabled, IReadOnlyList<string> Excluded, int ItemCount, FolderStatus Status, string? LastScan);

public sealed record FolderSuggestion(
    string Path, string Name, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? ItemCount, bool Recommended);

// ---------------------------------------------------------------- albums and deleted items

public sealed record Album(long Id, string Name, int ItemCount, AlbumCover? Cover);

public sealed record AlbumCover(long Id, int ThumbVersion, string Colour);

public sealed record DeletedItem(ItemSummary Item, string OriginalPath, string DeletedAt, int DaysLeft, bool RecycleBin);

public sealed record ActionResult(IReadOnlyList<long> Done, IReadOnlyList<ActionFailure> Failed, string? Notice = null);

public sealed record ActionFailure(long Id, ErrorCode Reason, string Message);

// ---------------------------------------------------------------- indexing and model

public enum IndexState { Scanning, Working, Paused, Done, Stopped }

public enum PausedBy { User, Battery, Fullscreen, DiskFull }

public sealed record IndexStatus(
    IndexState State, PausedBy? PausedBy, int Total, int TextReady, int PictureReady, int Skipped,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? MinutesLeft);

public sealed record SkippedFile(long Id, string Path, string Stage, string Message);

public enum ModelState { NotInstalled, Downloading, Paused, Checking, Ready, Failed }

public sealed record ModelStatus(ModelState State, long SizeBytes, long DownloadedBytes, string? Message = null);

// ---------------------------------------------------------------- settings

public enum Theme { System, Light, Dark }

public enum TileSize { Small, Medium, Large }

public enum TileFit { Fill, Whole }

public enum IndexSpeed { Quiet, Normal, Fast }

public sealed record Settings
{
    public Theme Theme { get; init; } = Theme.System;
    public TileSize TileSize { get; init; } = TileSize.Medium;
    public TileFit TileFit { get; init; } = TileFit.Fill;
    public GroupBy GroupBy { get; init; } = GroupBy.Month;
    public IndexSpeed IndexSpeed { get; init; } = IndexSpeed.Normal;
    public bool IndexOnBattery { get; init; }
    public bool PictureSearch { get; init; } = true;
    public string Hotkey { get; init; } = "Ctrl+Shift+Space";
    public bool StartWithWindows { get; init; }
}

public sealed record StorageUse(long ThumbnailsBytes, long IndexBytes, long ModelBytes, long DeletedItemsBytes, int DeletedItemsCount);

public enum PcLevel { Comfortable, Standard, Minimum }

public sealed record AppState(int ContractVersion, string AppVersion, bool SetupDone, PcLevel PcLevel, Settings Settings);

// ---------------------------------------------------------------- messages from the engine

public enum LibraryChange { Added, Removed, Updated }
